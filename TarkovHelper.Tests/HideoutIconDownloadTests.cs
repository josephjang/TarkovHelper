using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using TarkovDBEditor.Services;

namespace TarkovHelper.Tests;

/// <summary>
/// The download of the station icons in the step 'hideout'. A failed icon does not stop the step,
/// because the app loads the picture from the web, so the station and the reason must be reported.
/// </summary>
// One case cancels a waiting download by a timer.
[Collection(SchedulingSensitiveCollection.Name)]
public sealed class HideoutIconDownloadTests : IDisposable
{
    private readonly TempStoreRoot _temp = new("hideout-icons");
    private readonly string _work;

    public HideoutIconDownloadTests() => _work = _temp.NewFolder("work");

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task A_failed_icon_is_reported_with_its_station_and_the_other_icons_arrive()
    {
        var pictures = _temp.NewFolder("pictures");
        var picture = Encoding.ASCII.GetBytes("a picture");
        File.WriteAllBytes(Path.Combine(pictures, "lavatory.png"), picture);
        using var server = new LocalFileServer(pictures);
        WriteStations(
            Station("vents", "Vents", $"http://127.0.0.1:{UnusedPort()}/vents.png"),
            Station("heating", "Heating", $"{server.BaseUrl}/heating.png"),
            Station("lavatory", "Lavatory", $"{server.BaseUrl}/lavatory.png"));
        TestSqlite.BuildDatabaseAt(WorkDatabase, "CREATE TABLE Items (Id TEXT PRIMARY KEY)");

        var output = new StringWriter();
        var error = new StringWriter();
        var code = await DataRefresh.Program.RunAsync(new[] { _work, "hideout" }, _work, output, error);

        Assert.True(code == 0, error.ToString());
        Assert.Contains("Icons: 1 downloaded, 2 failed, 0 there already", output.ToString());
        Assert.Equal(picture, File.ReadAllBytes(Assert.Single(Directory.GetFiles(IconDirectory))));

        var log = File.ReadAllText(Assert.Single(Directory.GetFiles(Path.Combine(_work, "logs"))));
        foreach (var text in new[] { output.ToString(), log })
        {
            // The reason of a refused connection is a text of the system, in its language.
            Assert.Matches(@"No icon for Vents: \S", text);
            Assert.Matches("No icon for Heating: .*404", text);
            Assert.DoesNotContain("No icon for Lavatory", text);
        }
    }

    [Fact]
    public async Task A_cancelled_download_stops_the_refresh_and_is_no_failed_icon()
    {
        using var cancellation = new CancellationTokenSource();
        // The server accepts the connection and never answers, so the download waits.
        var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        try
        {
            var port = ((IPEndPoint)server.LocalEndpoint).Port;
            WriteStations(Station("vents", "Vents", $"http://127.0.0.1:{port}/vents.png"));
            var messages = new List<string>();
            using var service = new HideoutDataService(_work);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.RefreshHideoutDataAsync(
                WorkDatabase,
                progress: message =>
                {
                    messages.Add(message);
                    if (message.StartsWith("Downloading icon", StringComparison.Ordinal))
                        cancellation.CancelAfter(TimeSpan.FromMilliseconds(100));
                },
                cancellationToken: cancellation.Token));

            Assert.Contains("Downloading icon 1/1: Vents", messages);
            Assert.DoesNotContain(messages, message => message.StartsWith("No icon for", StringComparison.Ordinal));
            Assert.DoesNotContain("Converting hideout data to DB format...", messages);
            Assert.Empty(Directory.GetFiles(IconDirectory));
        }
        finally
        {
            server.Stop();
        }
    }

    private string WorkDatabase => Path.Combine(_work, "tarkov_data.db");
    private string IconDirectory => Path.Combine(_work, "icons", "hideout");

    private static TarkovDevHideoutStation Station(string id, string name, string imageLink) => new()
    {
        Id = id,
        Name = name,
        ImageLink = imageLink,
        Levels = { new TarkovDevHideoutLevel { Level = 1 } },
    };

    private void WriteStations(params TarkovDevHideoutStation[] stations)
    {
        var cache = Path.Combine(_work, "wiki_data", "cache");
        Directory.CreateDirectory(cache);
        File.WriteAllText(
            Path.Combine(cache, "tarkov_dev_hideout.json"),
            JsonSerializer.Serialize(new TarkovDevHideoutCache
            {
                CachedAt = DateTime.UtcNow,
                Stations = stations.ToList(),
            }));
    }

    /// <summary>A port that the system just gave out and that nothing listens on now.</summary>
    private static int UnusedPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}
