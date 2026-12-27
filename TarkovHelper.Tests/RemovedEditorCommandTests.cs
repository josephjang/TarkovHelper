using System.IO;
using System.Text.RegularExpressions;

namespace TarkovHelper.Tests;

/// <summary>
/// The editor no longer has the commands of the data pipeline: the steps of tools/DataRefresh
/// replace them. A message that still names one sends the operator to a menu that is not there,
/// and the compiler cannot see that, so this reads the sources.
/// </summary>
public class RemovedEditorCommandTests
{
    private static readonly string[] SourceFolders =
        { "TarkovDataPipeline", "TarkovDBEditor", "tools/DataRefresh" };

    /// <summary>The commands as the menu showed them, without the menu and the trailing dots.</summary>
    private static readonly string[] RemovedCommands =
    {
        "Export Wiki Item Categories",
        "Export Wiki Quests",
        "Cache Tarkov Dev Data",
        "Fetch Wiki Data",
        // The menu showed "Refresh Data (from Cache)", and messages named it without the brackets.
        "Refresh Data",
        "Refresh Hideout Data",
        "Backfill external IDs from snapshot",
        "Publish DB Update",
    };

    [Fact]
    public void No_text_of_the_pipeline_the_console_or_the_editor_names_a_removed_command()
    {
        var findings = new List<string>();
        foreach (var folder in SourceFolders)
        {
            var files = SourceFiles(Path.Combine(TestRepo.Root(), folder)).ToList();
            Assert.True(files.Count > 0, $"{folder} holds no source file, so this test reads nothing there");

            foreach (var file in files)
            {
                findings.AddRange(NamedCommands(File.ReadAllText(file))
                    .Select(command => $"{Path.GetRelativePath(TestRepo.Root(), file)}: {command}"));
            }
        }

        Assert.True(findings.Count == 0, string.Join(Environment.NewLine, findings));
    }

    [Theory]
    [InlineData("throw new X(\"Run 'Debug > Cache Tarkov Dev Data' first.\");", "Cache Tarkov Dev Data")]
    [InlineData("Invoke(\"Run 'Cache Tarkov Dev Data' first.\");", "Cache Tarkov Dev Data")]
    [InlineData("\"Run Debug > Export \"\r\n    + $\"Wiki Quests first.\"", "Export Wiki Quests")]
    [InlineData("<MenuItem Header=\"Refresh Data (from Cache)\"/>", "Refresh Data")]
    public void A_text_that_names_a_command_is_found(string source, string command) =>
        Assert.Equal(new[] { command }, NamedCommands(source));

    [Theory]
    [InlineData("    /// The refresh ran as Refresh Data once.")]
    [InlineData("    #region Refresh Data")]
    [InlineData("await service.RefreshDataAsync(path);")]
    public void A_comment_and_an_identifier_are_not_texts(string source) =>
        Assert.Empty(NamedCommands(source));

    private static IEnumerable<string> NamedCommands(string source)
    {
        var lines = source.Split('\n')
            .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)
                           && !line.TrimStart().StartsWith("#region", StringComparison.Ordinal));

        // A long message is several literals with a plus between them, and a name can be cut there.
        var text = Regex.Replace(string.Join('\n', lines), "\"\\s*\\+\\s*\\$?\"", "");
        return RemovedCommands.Where(command => text.Contains(command, StringComparison.OrdinalIgnoreCase));
    }

    private static IEnumerable<string> SourceFiles(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(path => Path.GetExtension(path) is ".cs" or ".xaml")
            .Where(path => !Path.GetRelativePath(folder, path)
                .Split(Path.DirectorySeparatorChar)
                .Any(part => part is "bin" or "obj"));
}
