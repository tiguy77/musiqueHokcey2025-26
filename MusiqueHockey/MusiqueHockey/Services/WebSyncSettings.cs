using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MusiqueHockey.Services;

internal sealed class WebSyncSettings
{
    public Guid? AccountId { get; set; }
    public string Email { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string? ProtectedToken { get; set; }
    public bool AutoSync { get; set; }
    private static string SettingsPath => Path.Combine(ArenaLibrary.SettingsFolder, "web-sync.json");

    internal static WebSyncSettings Load()
    {
        if (!File.Exists(SettingsPath)) return new();
        return JsonSerializer.Deserialize<WebSyncSettings>(File.ReadAllText(SettingsPath)) ?? new();
    }

    internal string? ReadToken()
    {
        if (string.IsNullOrWhiteSpace(ProtectedToken)) return null;
        try
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(
                Convert.FromBase64String(ProtectedToken), null, DataProtectionScope.CurrentUser));
        }
        catch (CryptographicException) { return null; }
        catch (FormatException) { return null; }
    }

    internal void SetToken(string? token)
    {
        ProtectedToken = string.IsNullOrWhiteSpace(token) ? null :
            Convert.ToBase64String(ProtectedData.Protect(
                Encoding.UTF8.GetBytes(token), null, DataProtectionScope.CurrentUser));
        if (ProtectedToken is null) AutoSync = false;
    }

    internal void Save()
    {
        Directory.CreateDirectory(ArenaLibrary.SettingsFolder);
        var temporary = SettingsPath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this));
        File.Move(temporary, SettingsPath, true);
    }
}
