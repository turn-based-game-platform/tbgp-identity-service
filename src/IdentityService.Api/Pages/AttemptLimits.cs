using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using TurnBasedGame.IdentityService.Application.Auth;

namespace TurnBasedGame.IdentityService.Api.Pages;

/// <summary>
/// Limits on the account pages' form posts, per client address: signing in, with the password change — whose current
/// password is a guess too — and the reset (against guessing passwords — the account lockout alone would let one client
/// lock every account it tries) and registration with requests for the confirmation email again and for a reset link
/// (against enumerating addresses and flooding mailboxes). A refused attempt is a 429 with <c>Retry-After</c> and a page saying when to try again. Limits
/// come from <see cref="AuthOptions"/>.
/// </summary>
public static class AttemptLimits
{
    public const string SignIn = "sign-in";
    public const string Registration = "registration";

    public static IServiceCollection AddAttemptLimits(this IServiceCollection services) =>
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = (context, _) =>
            {
                int? retryAfter = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait)
                    ? (int)Math.Ceiling(wait.TotalSeconds)
                    : null;
                if (retryAfter is not null)
                {
                    context.HttpContext.Response.Headers.RetryAfter = retryAfter.Value.ToString(CultureInfo.InvariantCulture);
                }

                return new ValueTask(new RazorComponentResult<TooManyAttemptsPage>(new { RetryAfterSeconds = retryAfter })
                {
                    StatusCode = StatusCodes.Status429TooManyRequests
                }.ExecuteAsync(context.HttpContext));
            };

            options.AddPolicy(SignIn, context => PerClient(context, auth => auth.SignInLimit));
            options.AddPolicy(Registration, context => PerClient(context, auth => auth.RegistrationLimit));
        });

    private static RateLimitPartition<string> PerClient(HttpContext context, Func<AuthOptions, AttemptLimit> limitOf)
    {
        var limit = limitOf(context.RequestServices.GetRequiredService<IOptions<AuthOptions>>().Value);
        // The client address as this service sees the connection: behind a reverse proxy it is the proxy's until
        // forwarded headers from the known proxies are honoured (a deployment setting).
        return RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = limit.PermitLimit, Window = limit.Window, QueueLimit = 0 });
    }
}
