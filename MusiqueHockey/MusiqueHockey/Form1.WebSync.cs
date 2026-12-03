using MusiqueHockey.Services;

namespace MusiqueHockey;

public partial class Form1
{
    private WebSyncSettings webSettings = new();
    private string? webToken;
    private bool webSyncRunning;
    private readonly CancellationTokenSource webSyncLifetime = new();

    private void ConfigureWebSync()
    {
        try
        {
            webSettings = WebSyncSettings.Load();
            webToken = webSettings.AccountId.HasValue ? webSettings.ReadToken() : null;
        }
        catch (Exception) { webSettings = new(); webToken = null; }

        SyncButton.Enabled = true;
        SyncButton.Text = "☁  DJ Arena Sync";
        UserLabel.Text = "Mode local";
        StatusLabel.Text = $"Mode local • {playlist.Count} pistes";
        FormClosing += (_, _) => webSyncLifetime.Cancel();
        Shown += async (_, _) =>
        {
            if (webSettings.AccountId.HasValue && !string.IsNullOrEmpty(webToken))
            {
                if (SelectLibrary(webSettings.AccountId))
                {
                    UserLabel.Text = webSettings.DisplayName;
                    StatusLabel.Text = "Bibliothèque du compte • disponible hors ligne";
                    if (webSettings.AutoSync) await SyncWebAsync();
                }
            }
        };
    }

    private bool SelectLibrary(Guid? account)
    {
        if (originalTeams is null) return false;
        try
        {
            var library = new ArenaLibrary(basePath, account);
            library.Load();
            arenaLibrary = library;
            ApplyPersonalization();
            return true;
        }
        catch (Exception error)
        {
            MessageBox.Show(this, $"Bibliothèque indisponible : {error.Message}");
            return false;
        }
    }

    private async Task ConfigureAndSyncWebAsync()
    {
        if (webSyncRunning) return;
        if (AllKnownTracks().Any(track => track.IsPlaying))
        {
            MessageBox.Show(this, "Arrêtez la musique avant de gérer le compte ou la synchronisation.");
            return;
        }
        using var dialog = new WebSyncDialog(webSettings, !string.IsNullOrEmpty(webToken));
        var result = dialog.ShowDialog(this);
        if (result == DialogResult.Retry)
        {
            var oldToken = webToken;
            ResetButton.PerformClick();
            if (!SelectLibrary(null)) return;
            webToken = null;
            webSettings = new();
            try { webSettings.Save(); }
            catch (Exception error) { MessageBox.Show(this, $"Impossible d'enregistrer la déconnexion : {error.Message}"); }
            UserLabel.Text = "Mode local";
            StatusLabel.Text = "Déconnecté • fichiers du compte conservés hors ligne";
            if (!string.IsNullOrEmpty(oldToken)) await RevokeSessionAsync(oldToken);
            return;
        }
        if (result != DialogResult.OK) return;

        if (dialog.Account is WebLogin login)
        {
            var oldToken = webToken;
            ResetButton.PerformClick();
            if (!SelectLibrary(login.User.Id))
            {
                await RevokeSessionAsync(login.Token);
                return;
            }
            webToken = login.Token;
            webSettings.AccountId = login.User.Id;
            webSettings.Email = login.User.Email;
            webSettings.DisplayName = login.User.DisplayName;
            if (!string.IsNullOrEmpty(oldToken) && oldToken != webToken)
                await RevokeSessionAsync(oldToken);
        }
        else if (!dialog.ExistingSession) return;

        try
        {
            webSettings.SetToken(dialog.Remember ? webToken : null);
            webSettings.AutoSync = dialog.AutoSync;
            webSettings.Save();
        }
        catch (Exception error)
        {
            MessageBox.Show(this, $"Impossible de mémoriser les réglages : {error.Message}. Vous pouvez synchroniser cette session.");
        }
        UserLabel.Text = webSettings.DisplayName;
        await SyncWebAsync();
    }

    private async Task RevokeSessionAsync(string token)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(webSyncLifetime.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            await new WebMusicService(WebMusicService.OfficialServer, token).LogoutAsync(timeout.Token);
        }
        catch (Exception)
        {
            if (!IsDisposed && !webSyncLifetime.IsCancellationRequested)
                StatusLabel.Text = "Session locale fermée; révocation serveur non confirmée (connexion indisponible).";
        }
    }

    private async Task SyncWebAsync()
    {
        if (webSyncRunning || string.IsNullOrEmpty(webToken) || !webSettings.AccountId.HasValue) return;
        if (arenaLibrary is null)
        {
            MessageBox.Show(this, "La bibliothèque locale n'est pas disponible.");
            return;
        }
        webSyncRunning = true;
        SyncButton.Enabled = false;
        SyncButton.Text = "Synchronisation…";
        try
        {
            var service = new WebMusicService(WebMusicService.OfficialServer, webToken);
            var progress = new Progress<(int current, int total, string title)>(item =>
            {
                if (!IsDisposed && webSyncRunning)
                    StatusLabel.Text = $"Synchronisation {item.current}/{item.total} • {item.title}";
            });
            StatusLabel.Text = "Connexion à DJ Arena…";
            var result = await service.SyncAsync(arenaLibrary.ImportedRoot, progress, webSyncLifetime.Token);
            if (IsDisposed || webSyncLifetime.IsCancellationRequested) return;

            foreach (var item in result.Items)
            {
                // Preserve a local title customized by the DJ.
                if (!arenaLibrary.Preferences.Titles.ContainsKey(item.Path))
                    arenaLibrary.Preferences.Titles[item.Path] = item.Title;
            }
            arenaLibrary.Save();
            ApplyPersonalization();
            int downloaded = result.Items.Count(item => item.Downloaded);
            int existing = result.Items.Count - downloaded;
            UserLabel.Text = webSettings.DisplayName;
            StatusLabel.Text = result.Errors.Count == 0
                ? $"DJ Arena • {downloaded} nouvelles, {existing} déjà présentes"
                : $"Synchronisation partielle • {downloaded} nouvelles, {existing} présentes, {result.Errors.Count} erreurs";
            if (result.Errors.Count > 0)
                MessageBox.Show(this, string.Join("\n", result.Errors.Take(5)) +
                    "\n\nLes MP3 locaux restent disponibles. Relancez la synchronisation pour reprendre.", "DJ Arena Sync",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (OperationCanceledException) when (webSyncLifetime.IsCancellationRequested) { }
        catch (Exception error)
        {
            if (!IsDisposed && !webSyncLifetime.IsCancellationRequested)
            {
                UserLabel.Text = webSettings.DisplayName;
                StatusLabel.Text = "Synchronisation indisponible • musiques locales conservées";
                MessageBox.Show(this, error.Message, "DJ Arena Sync", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        finally
        {
            webSyncRunning = false;
            if (!IsDisposed && !webSyncLifetime.IsCancellationRequested)
            {
                SyncButton.Enabled = true;
                SyncButton.Text = "☁  DJ Arena Sync";
            }
        }
    }
}
