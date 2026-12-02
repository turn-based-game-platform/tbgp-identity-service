using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;

namespace TurnBasedGame.IdentityService.Infrastructure.Auth;

/// <summary>
/// ASP.NET Core Identity's EF store of the accounts, but for what it keeps of a new passkey: its public key, id, name,
/// dates, sign count and flags — never the raw registration (the attestation object and the client data), which may name
/// the authenticator's model. Identity checks the registration before the store sees it, and an update of a key copies
/// only its name, count and flags — so a new key's record is the one place to drop them.
/// </summary>
public sealed class AccountStore(Data.IdentityDbContext context, IdentityErrorDescriber? describer = null)
    : UserStore<IdentityUser<Guid>, IdentityRole<Guid>, Data.IdentityDbContext, Guid>(context, describer)
{
    protected override IdentityUserPasskey<Guid> CreateUserPasskey(IdentityUser<Guid> user, UserPasskeyInfo passkey)
    {
        var record = base.CreateUserPasskey(user, passkey);
        record.Data.AttestationObject = [];
        record.Data.ClientDataJson = [];
        return record;
    }
}
