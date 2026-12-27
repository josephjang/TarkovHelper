using System.IO;
using System.Windows;
using TarkovDBEditor.Services;

namespace TarkovDBEditor;

public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Length == 0)
        {
            DatabaseService.Instance.Initialize();
            return;
        }

        // A connect creates a database that does not exist. The editor would then show an empty
        // file in place of the one that the command line meant.
        var databasePath = Path.GetFullPath(e.Args[0]);
        if (!File.Exists(databasePath))
        {
            MessageBox.Show(
                $"The database does not exist:\n{databasePath}",
                "No Database",
                MessageBoxButton.OK,
                MessageBoxImage.Error);

            // Shutdown would still load the main window first, and that reads the database.
            Environment.Exit(1);
        }

        DatabaseService.Instance.Connect(databasePath);
    }
}
