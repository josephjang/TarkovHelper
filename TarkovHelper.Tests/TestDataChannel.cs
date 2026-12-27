using System.IO;
using System.Text.Json;

namespace TarkovHelper.Tests;

/// <summary>
/// A data channel endpoint in the repository of a test, as the publish tool writes it. The suites
/// that publish take it from here, so the shape of the manifest they start from has one home.
/// </summary>
internal static class TestDataChannel
{
    internal const string DatabaseFile = "tarkov_data.db";
    internal const string VersionFile = "db_version.txt";
    internal const string ManifestFile = "manifest.json";

    internal static void WriteEndpoint(string dir, string version, byte[] database)
    {
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, DatabaseFile), database);
        File.WriteAllText(Path.Combine(dir, VersionFile), version);
    }

    /// <summary>
    /// A channel endpoint as a completed publish leaves it: database, version stamp, and a
    /// manifest that describes them both. Fixtures that mean "this endpoint is fully
    /// published" have to use this, because a channel whose manifest does not match its
    /// database is itself a publishable change now.
    /// </summary>
    internal static void WritePublishedChannel(string dir, int format, string version, byte[] database)
    {
        WriteEndpoint(dir, version, database);
        WriteManifest(dir, format, version, database);
    }

    /// <summary>
    /// <paramref name="version"/> is nullable so a manifest that records no version at
    /// all can be written: the app's reader rejects that document, so the tool has to
    /// report it rather than matching it against an equally absent db_version.txt.
    /// </summary>
    internal static void WriteManifest(
        string dir, int format, string? version, byte[] database,
        string? digest = null, long? size = null, int schemaVersion = 1)
    {
        var manifest = new
        {
            schemaVersion,
            dataFormatVersion = format,
            version,
            database = new
            {
                file = DatabaseFile,
                digest = digest ?? TestDigest.Sha256Digest(database),
                size = size ?? database.LongLength,
            },
        };

        Directory.CreateDirectory(dir);
        File.WriteAllText(
            Path.Combine(dir, ManifestFile),
            JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }) + "\n");
    }
}
