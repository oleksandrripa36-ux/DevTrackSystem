using DevTrackSystem.Infrastructure;
using DevTrackSystem.Presentation;

namespace DevTrackSystem;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        var dbPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DevTrackSystem", "devtrack.db");
        Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
        using (var db = new DevTrackDbContext(dbPath))
            DatabaseInitializer.InitializeAsync(db).GetAwaiter().GetResult();
        System.Windows.Forms.Application.Run(new LoginForm(dbPath));
    }
}
