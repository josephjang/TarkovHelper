using System.IO;

namespace TarkovHelper.Tests;

/// <summary>
/// The map files of a repository in a test. A comparison fails when their folders are missing, so
/// each suite that compares or publishes needs them in its repository.
/// </summary>
internal static class TestMapFiles
{
    /// <summary>
    /// Creates the folders of the map drawings and the marker icons without a file, and the same
    /// map configuration in the source and in the target. The map files are then nothing to publish.
    /// </summary>
    internal static void WritePublished(string repoRoot)
    {
        var source = Path.Combine(repoRoot, "TarkovDBEditor", "Resources");
        Directory.CreateDirectory(Path.Combine(source, "Maps"));
        Directory.CreateDirectory(Path.Combine(source, "Icons"));

        foreach (var data in new[]
        {
            Path.Combine(source, "Data"),
            Path.Combine(repoRoot, "TarkovHelper", "Assets", "DB", "Data"),
        })
        {
            Directory.CreateDirectory(data);
            File.WriteAllText(Path.Combine(data, "map_configs.json"), "{}");
        }
    }
}
