using System.Diagnostics.CodeAnalysis;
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

        var argument = e.Args[0];
        if (string.IsNullOrWhiteSpace(argument))
        {
            StopWithMessage("The first argument is empty. It must name the database to open.");
        }

        try
        {
            // A connect creates a database that does not exist. The editor would then show an empty
            // file in place of the one that the command line meant.
            var databasePath = Path.GetFullPath(argument);
            if (!File.Exists(databasePath))
            {
                StopWithMessage($"The database does not exist:\n{databasePath}");
            }

            // The connection string reads the text after a semicolon as its next option, so a connect
            // fails or opens another file.
            if (databasePath.Contains(';'))
            {
                StopWithMessage(
                    $"The database cannot be opened:\n{argument}\n\n" +
                    "The editor cannot open a path with a semicolon.");
            }

            DatabaseService.Instance.Connect(databasePath);

            // The main window reads the tables first, outside this block. A connect alone does not
            // read them, so it accepts some damaged files.
            DatabaseService.Instance.GetAllTableSchemas();
        }
        catch (Exception ex)
        {
            StopWithMessage($"The database cannot be opened:\n{argument}\n\n{ex.Message}");
        }
    }

    /// <summary>Shows why the named database cannot be used, and ends the program.</summary>
    [DoesNotReturn]
    private static void StopWithMessage(string message)
    {
        MessageBox.Show(message, "No Database", MessageBoxButton.OK, MessageBoxImage.Error);

        // Shutdown would still load the main window first, and that reads the database.
        Environment.Exit(1);
    }
}
