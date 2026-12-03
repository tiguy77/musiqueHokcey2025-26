namespace MusiqueHockey;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        // Local music is always available. Web access uses the user's revocable
        // HTTPS sync token, never a database connection string on the desktop.
        Application.Run(new Form1());
    }
}
