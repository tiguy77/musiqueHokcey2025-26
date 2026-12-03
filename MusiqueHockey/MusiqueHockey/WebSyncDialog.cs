using MusiqueHockey.Services;

namespace MusiqueHockey;

internal sealed class WebSyncDialog : Form
{
    private readonly TextBox email = new() { Dock = DockStyle.Fill, PlaceholderText = "nom@exemple.ca" };
    private readonly TextBox password = new() { Dock = DockStyle.Fill, UseSystemPasswordChar = true };
    private readonly CheckBox remember = new() { AutoSize = true, Text = "Rester connecté sur cet ordinateur" };
    private readonly CheckBox auto = new() { AutoSize = true, Text = "Synchroniser au démarrage" };
    private readonly Label status = new() { Dock = DockStyle.Fill, ForeColor = Color.DarkRed };
    private readonly Button login = new() { Text = "Se connecter", AutoSize = true };
    private readonly CancellationTokenSource lifetime = new();
    internal WebLogin? Account { get; private set; }
    internal bool Remember => remember.Checked;
    internal bool AutoSync => Remember && auto.Checked;
    internal bool ExistingSession { get; private set; }

    internal WebSyncDialog(WebSyncSettings settings, bool connected)
    {
        Text = "DJ Arena — Connexion";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(520, 370);
        MinimumSize = new Size(500, 360);
        Font = new Font("Segoe UI", 10);
        email.Text = settings.Email;
        remember.Checked = connected && settings.ReadToken() is not null;
        auto.Checked = settings.AutoSync;
        auto.Enabled = remember.Checked;
        remember.CheckedChanged += (_, _) => { auto.Enabled = remember.Checked; if (!remember.Checked) auto.Checked = false; };
        FormClosing += (_, _) => lifetime.Cancel();

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18), ColumnCount = 1, RowCount = 9 };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        foreach (int height in new[] { 24, 34, 24, 34, 30, 30, 38, 52 })
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        layout.Controls.Add(new Label { Text = connected
            ? $"Compte actuel : {settings.Email}. Synchronisez ou connectez-vous à un autre compte."
            : "Utilisez le même courriel et mot de passe que sur le site DJ Arena. Aucun code de vérification.", Dock = DockStyle.Fill }, 0, 0);
        layout.Controls.Add(new Label { Text = "Courriel", Dock = DockStyle.Fill }, 0, 1);
        layout.Controls.Add(email, 0, 2);
        layout.Controls.Add(new Label { Text = "Mot de passe", Dock = DockStyle.Fill }, 0, 3);
        layout.Controls.Add(password, 0, 4);
        layout.Controls.Add(remember, 0, 5);
        layout.Controls.Add(auto, 0, 6);
        layout.Controls.Add(status, 0, 7);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = true };
        login.Click += async (_, _) => await SignInAsync();
        var sync = new Button { Text = "Synchroniser", AutoSize = true, Enabled = connected };
        sync.Click += (_, _) => { ExistingSession = true; DialogResult = DialogResult.OK; };
        var logout = new Button { Text = "Déconnecter", AutoSize = true, Enabled = connected || settings.AccountId.HasValue };
        logout.Click += (_, _) => { DialogResult = DialogResult.Retry; };
        var cancel = new Button { Text = "Annuler", DialogResult = DialogResult.Cancel, AutoSize = true };
        buttons.Controls.Add(login); buttons.Controls.Add(sync); buttons.Controls.Add(logout); buttons.Controls.Add(cancel);
        layout.Controls.Add(buttons, 0, 8);
        Controls.Add(layout);
        AcceptButton = login; CancelButton = cancel;
    }

    private async Task SignInAsync()
    {
        if (string.IsNullOrWhiteSpace(email.Text) || string.IsNullOrEmpty(password.Text))
        { status.Text = "Saisissez votre courriel et votre mot de passe."; return; }
        login.Enabled = false;
        status.Text = "Connexion…";
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            var account = await WebMusicService.LoginAsync(email.Text, password.Text, timeout.Token);
            if (lifetime.IsCancellationRequested || IsDisposed) return;
            Account = account;
            password.Clear();
            DialogResult = DialogResult.OK;
        }
        catch (Exception error) when (!lifetime.IsCancellationRequested)
        {
            if (!IsDisposed)
            {
                status.Text = error is UnauthorizedAccessException ? error.Message : "Connexion indisponible. Réessayez.";
                login.Enabled = true;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception) when (lifetime.IsCancellationRequested) { }
    }
}
