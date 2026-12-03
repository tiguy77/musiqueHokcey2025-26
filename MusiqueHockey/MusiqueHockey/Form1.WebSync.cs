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
            webToken = webSettings.ReadToken();
        }
        catch (Exception) { webSettings = new(); webToken = null; }

        SyncButton.Enabled = true;
        SyncButton.Text = "☁  DJ Arena Sync";
        UserLabel.Text = "Mode local";
        StatusLabel.Text = $"Mode local • {playlist.Count} pistes";
        FormClosing += (_, _) => webSyncLifetime.Cancel();
        Shown += async (_, _) =>
        {
            if (webSettings.AutoSync && !string.IsNullOrEmpty(webToken))
                await SyncWebAsync();
        };
    }

    private async Task ConfigureAndSyncWebAsync()
    {
        if (webSyncRunning) return;
        using var dialog = new WebSyncDialog(webSettings, webToken);
        var result = dialog.ShowDialog(this);
        if (result == DialogResult.Retry)
        {
            webToken = null;
            webSettings.SetToken(null);
            try { webSettings.Save(); }
            catch (Exception error) { MessageBox.Show(this, $"Impossible d'enregistrer la déconnexion : {error.Message}"); }
            UserLabel.Text = "Mode local";
            StatusLabel.Text = "Déconnecté • fichiers locaux conservés";
            return;
        }
        if (result != DialogResult.OK) return;

        webSettings.Server = dialog.Server;
        webToken = dialog.Token;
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
        await SyncWebAsync();
    }

    private async Task SyncWebAsync()
    {
        if (webSyncRunning || string.IsNullOrEmpty(webToken)) return;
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
            var service = new WebMusicService(webSettings.Server, webToken);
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
            UserLabel.Text = result.Errors.Count == 0 ? "DJ Arena connecté" : "Mode local";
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
                UserLabel.Text = "Mode local";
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
