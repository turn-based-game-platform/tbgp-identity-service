using System.Collections.Concurrent;
using System.Data.Common;
using System.Diagnostics;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NUnit.Framework;
using OpenIddict.Abstractions;
using OpenIddict.EntityFrameworkCore.Models;
using OpenIddict.Quartz;
using Platform.Shared.Testing;
using Quartz;
using TurnBasedGame.IdentityService.Infrastructure.Data;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// OpenIddict keeps an entry for every token it issues and never deletes one itself: its Quartz job, run by the
/// platform scheduler in this service, removes the entries that can no longer be used and are older than 14 days, and
/// keeps the live ones — reading only the old entries, by the creation-date indexes. The revocation of one account's
/// tokens — what a changed password, a reset, a changed or given back address, a removed key and a recovery do, in the
/// command's transaction — reads only that account's entries too.
/// </summary>
[TestFixture]
public sealed class TokenPruningTests : IdentityIntegrationTestBase
{
    private static readonly TimeSpan Kept = TimeSpan.FromDays(14);

    [Test]
    public async Task ThePruningJob_ShouldRemoveAnOldExpiredEntry_AndKeepALiveOne()
    {
        TestLog.Arrange("a refresh token issued a month ago and expired since, and one issued now");
        var now = DateTimeOffset.UtcNow;
        var expired = await CreateTokenAsync(created: now.AddDays(-30), expires: now.AddDays(-29));
        var live = await CreateTokenAsync(created: now, expires: now.AddDays(1));

        TestLog.Act("the scheduler — started here, as a test host leaves it — runs OpenIddict's pruning job now");
        var scheduler = await Factory.Services.GetRequiredService<ISchedulerFactory>().GetScheduler();
        await scheduler.Start();
        await scheduler.TriggerJob(OpenIddictQuartzJob.Identity);

        TestLog.Assert("the expired entry is gone, the live one stays");
        (await Eventually.TrueAsync(async () => await FindTokenAsync(expired) is null))
            .Should().BeTrue("the pruning job removes an unusable entry older than 14 days");
        (await FindTokenAsync(live)).Should().NotBeNull();
    }

    [Test]
    public async Task ThePruningJob_ShouldRunEveryHour()
    {
        // OpenIddict schedules its job itself; the documents of this service say how often — this keeps them honest.
        var scheduler = await Factory.Services.GetRequiredService<ISchedulerFactory>().GetScheduler();

        // The recurring trigger — not a one-off a test may have fired with TriggerJob.
        var trigger = (await scheduler.GetTriggersOfJob(OpenIddictQuartzJob.Identity))
            .Should().ContainSingle(t => t.NextFireTimeUtc != null).Which;

        trigger.Should().BeAssignableTo<ISimpleTrigger>().Which.RepeatInterval.Should().Be(TimeSpan.FromHours(1));
    }

    [Test]
    public async Task ThePruningQueries_ShouldReadOnlyTheOldEntries_ByTheCreationDateIndexes()
    {
        // The SQL is OpenIddict's own, recorded as EF Core sends it — not a query written here to resemble it. OpenIddict
        // takes a batch in the order of the ids, so the planner could walk the primary key instead; the statistics of a
        // table as the job meets it — two weeks of entries, the oldest ones just past the threshold — decide which.
        TestLog.Arrange("two weeks of token and authorization entries, a few past the 14 days kept, with fresh statistics");
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await SeedTwoWeeksAsync(db);
        var tokens = Table<OpenIddictEntityFrameworkCoreToken<Guid>>(db);
        var authorizations = Table<OpenIddictEntityFrameworkCoreAuthorization<Guid>>(db);
        await AnalyzeAsync(db, tokens.Name);
        await AnalyzeAsync(db, authorizations.Name);

        TestLog.Act("OpenIddict prunes as its job does, while the commands EF Core sends are recorded");
        var threshold = DateTimeOffset.UtcNow - Kept;
        var tokenCommands = await RecordCommandsAsync(services =>
            services.GetRequiredService<IOpenIddictTokenManager>().PruneAsync(threshold).AsTask());
        var authorizationCommands = await RecordCommandsAsync(services =>
            services.GetRequiredService<IOpenIddictAuthorizationManager>().PruneAsync(threshold).AsTask());

        TestLog.Assert("each pruning query reads its table by the creation-date index");
        await AssertReadByIndexAsync(db, tokenCommands, tokens, TokenPruningIndexes.Tokens);
        await AssertReadByIndexAsync(db, authorizationCommands, authorizations, TokenPruningIndexes.Authorizations);
    }

    [Test]
    public async Task TheRevocationOfAnAccountsTokens_ShouldReadThemByAnIndex_NotTheWholeTable()
    {
        // The SQL is OpenIddict's own, recorded as EF Core sends it.
        TestLog.Arrange("two weeks of the tokens of many accounts signed in to both apps, with fresh statistics");
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var subject = await SeedTwoWeeksOfSessionsAsync(db);
        var tokens = Table<OpenIddictEntityFrameworkCoreToken<Guid>>(db);
        var subjectColumn = db.Model.FindEntityType(typeof(OpenIddictEntityFrameworkCoreToken<Guid>))!
            .FindProperty(nameof(OpenIddictEntityFrameworkCoreToken<Guid>.Subject))!.GetColumnName();
        await AnalyzeAsync(db, tokens.Name);

        TestLog.Act("one account's tokens are revoked as a changed password revokes them, the commands recorded");
        var commands = await RecordCommandsAsync(services =>
            services.GetRequiredService<IOpenIddictTokenManager>().RevokeBySubjectAsync(subject).AsTask());

        TestLog.Assert("the revocation reads the tokens by an index");
        var revoking = commands.Where(c => c.CommandText.Contains(tokens.Name) && c.CommandText.Contains(subjectColumn)).ToList();
        revoking.Should().NotBeEmpty($"OpenIddict revokes by {subjectColumn}");
        foreach (var command in revoking)
        {
            var plan = await ExplainAsync(db, command);
            plan.Should().NotContain("Seq Scan", $"an account's revocation should not read every token:\n{command.CommandText}\n{plan}");
        }
    }

    /// <summary>
    /// The token entries of two weeks of sign-ins — many accounts, each signed in to one of the platform's two apps, its
    /// access tokens and refresh tokens, most of them redeemed or expired by now — what a revocation meets; returns one
    /// account's subject.
    /// </summary>
    private static async Task<string> SeedTwoWeeksOfSessionsAsync(IdentityDbContext db)
    {
        const int accounts = 800;
        const int tokensEach = 10;
        var applications = await db.Set<OpenIddictEntityFrameworkCoreApplication<Guid>>().ToListAsync();
        applications.Should().NotBeEmpty("the service seeds the apps' clients at its start");
        string[] statuses = [OpenIddictConstants.Statuses.Redeemed, OpenIddictConstants.Statuses.Valid, OpenIddictConstants.Statuses.Revoked];
        string[] types = [OpenIddictConstants.TokenTypeHints.AccessToken, OpenIddictConstants.TokenTypeHints.RefreshToken];
        var now = DateTime.UtcNow;
        var subjects = Enumerable.Range(0, accounts).Select(_ => Guid.NewGuid().ToString()).ToList();

        for (var i = 0; i < accounts * tokensEach; i++)
        {
            var created = now - Kept * i / (accounts * tokensEach);
            db.Add(new OpenIddictEntityFrameworkCoreToken<Guid>
            {
                Application = applications[i % applications.Count],
                CreationDate = created,
                ExpirationDate = created.AddDays(14),
                Status = statuses[i % statuses.Length],
                Subject = subjects[i % accounts],
                Type = types[i % types.Length]
            });
        }

        await db.SaveChangesAsync();
        return subjects[0];
    }

    private async Task<string> CreateTokenAsync(DateTimeOffset created, DateTimeOffset expires)
    {
        using var scope = Factory.Services.CreateScope();
        var tokens = scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();
        var token = await tokens.CreateAsync(new OpenIddictTokenDescriptor
        {
            CreationDate = created,
            ExpirationDate = expires,
            Status = OpenIddictConstants.Statuses.Valid,
            Subject = Guid.NewGuid().ToString(),
            Type = OpenIddictConstants.TokenTypeHints.RefreshToken
        });
        return (await tokens.GetIdAsync(token))!;
    }

    private async Task<object?> FindTokenAsync(string id)
    {
        // A scope of its own: the token manager caches the entries it has read.
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>().FindByIdAsync(id);
    }

    /// <summary>
    /// The entries of two weeks of sign-ins, spread evenly, and a few past the threshold that can no longer be used —
    /// what the hourly job finds: the old ones are a sliver of the table.
    /// </summary>
    private static async Task SeedTwoWeeksAsync(IdentityDbContext db)
    {
        const int recent = 4000;
        const int old = 20;
        var now = DateTime.UtcNow;

        for (var i = 0; i < recent; i++)
        {
            var created = now - Kept * i / recent;
            db.Add(new OpenIddictEntityFrameworkCoreAuthorization<Guid>
            {
                CreationDate = created,
                Status = OpenIddictConstants.Statuses.Valid,
                Subject = Guid.NewGuid().ToString(),
                Type = OpenIddictConstants.AuthorizationTypes.Permanent
            });
            db.Add(new OpenIddictEntityFrameworkCoreToken<Guid>
            {
                CreationDate = created,
                ExpirationDate = created.AddDays(14),
                Status = OpenIddictConstants.Statuses.Valid,
                Subject = Guid.NewGuid().ToString(),
                Type = OpenIddictConstants.TokenTypeHints.RefreshToken
            });
        }

        for (var i = 0; i < old; i++)
        {
            var created = now - Kept - TimeSpan.FromHours(i + 1);
            db.Add(new OpenIddictEntityFrameworkCoreAuthorization<Guid>
            {
                CreationDate = created,
                Status = OpenIddictConstants.Statuses.Revoked,
                Subject = Guid.NewGuid().ToString(),
                Type = OpenIddictConstants.AuthorizationTypes.Permanent
            });
            db.Add(new OpenIddictEntityFrameworkCoreToken<Guid>
            {
                CreationDate = created,
                ExpirationDate = created.AddMinutes(5),
                Status = OpenIddictConstants.Statuses.Redeemed,
                Subject = Guid.NewGuid().ToString(),
                Type = OpenIddictConstants.TokenTypeHints.RefreshToken
            });
        }

        await db.SaveChangesAsync();
    }

    private static (string Name, string CreationDate) Table<TEntity>(IdentityDbContext db)
    {
        var entity = db.Model.FindEntityType(typeof(TEntity))!;
        return (entity.GetTableName()!, entity.FindProperty("CreationDate")!.GetColumnName());
    }

    /// <summary>
    /// Fresh planner statistics, as autovacuum keeps them on a live table — a maintenance command EF Core has no form
    /// for; the table's name comes from the model.
    /// </summary>
    private static async Task AnalyzeAsync(IdentityDbContext db, string table)
    {
        var analyze = "ANALYZE " + table;
        await db.Database.ExecuteSqlRawAsync(analyze);
    }

    /// <summary>The commands EF Core sends while <paramref name="action"/> runs in a scope of its own, with their parameters.</summary>
    private async Task<IReadOnlyList<DbCommand>> RecordCommandsAsync(Func<IServiceProvider, Task> action)
    {
        var recorded = new ConcurrentQueue<DbCommand>();
        var listeners = new ListenerObserver(recorded);
        using (DiagnosticListener.AllListeners.Subscribe(listeners))
        {
            using var scope = Factory.Services.CreateScope();
            await action(scope.ServiceProvider);
        }

        listeners.Dispose();
        return recorded.ToList();
    }

    private static async Task AssertReadByIndexAsync(
        IdentityDbContext db, IReadOnlyList<DbCommand> commands, (string Name, string CreationDate) table, string index)
    {
        var pruning = commands.Where(c => c.CommandText.Contains(table.Name) && c.CommandText.Contains(table.CreationDate)).ToList();
        pruning.Should().NotBeEmpty($"OpenIddict's pruning reads {table.Name} by {table.CreationDate}");

        foreach (var command in pruning)
        {
            var plan = await ExplainAsync(db, command);
            ListChecks.PlanUsesIndex(plan, index).Should().BeTrue($"the plan should read {index}:\n{command.CommandText}\n{plan}");
        }
    }

    /// <summary>The plan of a recorded command, with its own parameters (an <c>EXPLAIN</c> runs nothing).</summary>
    private static async Task<string> ExplainAsync(IdentityDbContext db, DbCommand recorded)
    {
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync();
        }

        await using var explain = new NpgsqlCommand("EXPLAIN " + recorded.CommandText, connection);
        foreach (NpgsqlParameter parameter in recorded.Parameters)
        {
            explain.Parameters.Add(parameter.Clone());
        }

        var lines = new List<string>();
        await using var reader = await explain.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            lines.Add(reader.GetString(0));
        }

        return string.Join('\n', lines);
    }

    /// <summary>Subscribes to EF Core's diagnostic listener — every instance of it, whichever context makes one.</summary>
    private sealed class ListenerObserver(ConcurrentQueue<DbCommand> recorded) : IObserver<DiagnosticListener>, IDisposable
    {
        private readonly List<IDisposable> _subscriptions = [];

        public void OnNext(DiagnosticListener listener)
        {
            if (listener.Name == DbLoggerCategory.Name)
            {
                lock (_subscriptions)
                {
                    _subscriptions.Add(listener.Subscribe(new CommandObserver(recorded)));
                }
            }
        }

        public void OnCompleted()
        {
        }

        public void OnError(Exception error)
        {
        }

        public void Dispose()
        {
            lock (_subscriptions)
            {
                _subscriptions.ForEach(s => s.Dispose());
            }
        }
    }

    /// <summary>Keeps a copy of each command as it is about to run — its text and its parameters with their values.</summary>
    private sealed class CommandObserver(ConcurrentQueue<DbCommand> recorded) : IObserver<KeyValuePair<string, object?>>
    {
        public void OnNext(KeyValuePair<string, object?> diagnostic)
        {
            if (diagnostic.Key == RelationalEventId.CommandExecuting.Name && diagnostic.Value is CommandEventData { Command: NpgsqlCommand command })
            {
                recorded.Enqueue(command.Clone());
            }
        }

        public void OnCompleted()
        {
        }

        public void OnError(Exception error)
        {
        }
    }
}
