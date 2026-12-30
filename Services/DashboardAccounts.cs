using HotspotManager.Engine;

namespace HotspotManager.Services;

internal sealed record AccountEdit(string Username,string Role,bool Enabled,string? Password=null,string? Device=null,bool ManageRules=false,bool Existing=false,Guid Revision=default);

// All calls are serialized by the dashboard credential gate. Publish the new
// directory only after durable storage acknowledges the update.
internal sealed class DashboardAccounts(IEnumerable<DashboardAccount> saved,
    Func<DashboardAccount[],Action,Task> persist, Func<string,Task<bool>> knownDevice)
{
    private DashboardAccount[] _accounts=saved.ToArray();
    // A sign-in updates LastLogin without invalidating an open permissions editor.
    private readonly Dictionary<string,Guid> _revisions = new(StringComparer.OrdinalIgnoreCase);
    private Guid Revision(string name)
    {
        if (!_revisions.TryGetValue(name, out var id)) _revisions[name] = id = Guid.NewGuid();
        return id;
    }

    internal DashboardAccount? Find(string username) => _accounts.FirstOrDefault(a=>string.Equals(a.Username,username,StringComparison.OrdinalIgnoreCase));
    internal object Summary() => _accounts.OrderBy(a=>a.Username).Select(a=>new {
        a.Username,a.Role,a.Enabled,a.Device,a.ManageRules,a.LastLogin,Revision=Revision(a.Username)
    }).ToArray();

    private async Task Store(DashboardAccount account, Action validate)
    {
        var next=_accounts.Where(a=>!string.Equals(a.Username,account.Username,StringComparison.OrdinalIgnoreCase)).Append(account).ToArray();
        if(next.Length>128) throw new InvalidOperationException("Account limit");
        await persist(next, validate);
        _accounts=next;
    }

    internal Task RecordLogin(DashboardAccount account) => Store(account with { LastLogin=DateTimeOffset.UtcNow }, static () => { });

    internal async Task Save(AccountEdit edit, Action validate)
    {
        var name=edit.Username.Trim().ToLowerInvariant();
        if(name is "admin" || name.Length is <1 or >48 ||
           name.Any(c=>!char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-' or '.')) ||
           edit.Role is not ("Viewer" or "Operator" or "Client"))
            throw new ArgumentException("Invalid account");
        var old=Find(name);
        if(edit.Existing!=(old!=null)) throw new ArgumentException("Account has changed");
        if (old != null && edit.Revision != Revision(name)) throw new DashboardConflictException();
        string? mac=edit.Role=="Client"?edit.Device?.ToUpperInvariant():null;
        if(edit.Role=="Client" && (string.IsNullOrWhiteSpace(mac) || (edit.Enabled && !await knownDevice(mac))))
            throw new ArgumentException("Unknown device");
        var credential=old?.Credential;
        if (!string.IsNullOrEmpty(edit.Password))
        {
            if (!LanDashboard.ValidNewPassword(edit.Password)) throw new ArgumentException("Invalid password");
            credential=LanDashboard.CreateCredential(edit.Password);
        }
        if (credential==null) throw new ArgumentException("Missing credential");
        await Store(new(name,credential,edit.Role,edit.Enabled,mac,edit.Role=="Operator" && edit.ManageRules,old?.LastLogin), validate);
        _revisions[name] = Guid.NewGuid();
    }
}
