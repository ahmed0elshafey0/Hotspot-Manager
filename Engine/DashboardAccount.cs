namespace HotspotManager.Engine;

// Credential contains a version-compatible PBKDF2 hash with a random salt.
// Never return this record directly from HTTP handlers or include it in profile exports.
public sealed record DashboardAccount(string Username,string Credential,string Role,bool Enabled,
    string? Device=null,bool ManageRules=false,DateTimeOffset? LastLogin=null)
{
    internal bool CanExecute(string action) => Role switch
    {
        "Administrator" => Username=="admin",
        "Operator" => action is "state" or "reports" or "icons" or "access" or "limits" or "quota" or "rename" or "resetSession" or "saveGroup" or "saveProfile" ||
            ManageRules && action is "global" or "add" or "switch" or "remove" or "editFull" or "group" or "master" or "filter",
        "Viewer" => action is "state" or "reports" or "icons",
        "Client" => action=="state" && !string.IsNullOrWhiteSpace(Device),
        _ => false
    };
}
