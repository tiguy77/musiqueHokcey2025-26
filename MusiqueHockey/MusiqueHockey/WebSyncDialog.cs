using MusiqueHockey.Services;

namespace MusiqueHockey;

internal sealed class WebSyncDialog : Form
{
    private readonly TextBox server = new() { Dock = DockStyle.Fill, PlaceholderText = "https://..." };
    private readonly TextBox token = new() { Dock = DockStyle.Fill, UseSystemPasswordChar = true };
    private readonly CheckBox remember = new() { AutoSize = true, Text = "Mémoriser le jeton sur cet ordinateur" };
    private readonly CheckBox auto = new() { AutoSize = true, Text = "Synchroniser au démarrage" };
    internal string Server => server.Text.Trim();
    internal string Token => token.Text.Trim();
    internal bool Remember => remember.Checked;
    internal bool AutoSync => remember.Checked && auto.Checked;

    internal WebSyncDialog(WebSyncSettings settings, string? activeToken)
    {
        Text = "DJ Arena Sync — bibliothèque web";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(510, 320);
        MinimumSize = new Size(470, 320);
        Font = new Font("Segoe UI", 10);
        server.Text = settings.Server;
        token.Text = activeToken ?? "";
        remember.Checked = settings.ReadToken() is not null;
        auto.Checked = settings.AutoSync;
        auto.Enabled = remember.Checked;
        remember.CheckedChanged += (_, _) => { auto.Enabled = remember.Checked; if (!remember.Checked) auto.Checked = false; };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18), ColumnCount = 1, RowCount = 8 };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        foreach (int height in new[] { 24, 32, 24, 32, 30, 30, 44 })
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        layout.Controls.Add(new Label { Text = "Connectez-vous sur le site DJ Arena et générez un jeton de synchronisation. Les MP3 seront ajoutés à votre bibliothèque locale, sans effacer vos musiques.", Dock = DockStyle.Fill }, 0, 0);
        layout.Controls.Add(new Label { Text = "Adresse HTTPS du site", Dock = DockStyle.Fill }, 0, 1);
        layout.Controls.Add(server, 0, 2);
        layout.Controls.Add(new Label { Text = "Jeton de synchronisation", Dock = DockStyle.Fill }, 0, 3);
        layout.Controls.Add(token, 0, 4);
        layout.Controls.Add(remember, 0, 5);
        layout.Controls.Add(auto, 0, 6);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        var sync = new Button { Text = "Synchroniser", AutoSize = true };
        sync.Click += (_, _) =>
        {
            try { _ = new WebMusicService(Server, Token); }
            catch (ArgumentException error) { MessageBox.Show(this, error.Message, Text); return; }
            DialogResult = DialogResult.OK;
        };
        var cancel = new Button { Text = "Annuler", DialogResult = DialogResult.Cancel, AutoSize = true };
        var disconnect = new Button { Text = "Déconnecter", DialogResult = DialogResult.Retry, AutoSize = true };
        buttons.Controls.Add(sync); buttons.Controls.Add(cancel); buttons.Controls.Add(disconnect);
        layout.Controls.Add(buttons, 0, 7);
        Controls.Add(layout);
        AcceptButton = sync; CancelButton = cancel;
    }
}
