using System.IO;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace TarkovHelper.Tests;

/// <summary>
/// A refresh refuses a tarkov.dev cache file that another version of the pipeline wrote.
/// <para>
/// A work directory keeps its cache files between versions. A field that a file lacks reads as null,
/// and a refresh cannot tell that from a value the game does not have: the file of the version
/// before the prestige level would publish every gated quest as open to every player.
/// </para>
/// </summary>
public sealed class TarkovDevCacheShapeTests
{
    private const string StirrupId = "5c0be13186f7746309d759c8";
    private const string PraporId = "54cb50c76803fa8b248b4571";

    [Theory]
    [InlineData(null)]
    // The shape before the game variables. Read as current, it would carry none of them.
    [InlineData(1)]
    [InlineData(99)]
    public async Task A_task_cache_of_another_shape_fails_the_run_before_it_writes(int? shape)
    {
        using var fixture = new RefreshPipelineFixture()
            .WithWikiPages(("Stirrup", RefreshPipelineFixture.Page()))
            .WithTasks(RefreshPipelineFixture.Task(StirrupId, "Stirrup"))
            .WithTraders((PraporId, "Prapor"))
            .WithDatabase(("Stirrup", StirrupId));
        PublishPrestigeLevel(fixture, 2);
        SetShape(fixture.TaskCachePath, shape);

        var result = await fixture.RefreshAsync();

        Assert.Equal("2", fixture.ReadQuestColumn("RequiredPrestigeLevel")["Stirrup"]);
        Assert.False(result.Success);
        Assert.Contains("tarkov_dev_quests.json", result.ErrorMessage);
        Assert.Contains("Run the step 'fetch'", result.ErrorMessage);
    }

    [Fact]
    public async Task An_older_item_cache_fails_a_full_refresh_before_the_wiki_crawl()
    {
        using var fixture = new RefreshPipelineFixture()
            .WithTasks(RefreshPipelineFixture.Task(StirrupId, "Stirrup"))
            .WithTraders((PraporId, "Prapor"))
            .WithDatabase(("Stirrup", StirrupId));
        // As the version before the picture links wrote it: no gridImageLink and no shape.
        File.WriteAllText(Path.Combine(fixture.CacheDir, "tarkov_dev_items.json"), """
            {"cachedAt":"2026-12-26T00:00:00Z","items":{"https://escapefromtarkov.fandom.com/wiki/Roubles":
              {"BsgId":"5449016a4bdc2d6f028b456f","NameEN":"Roubles"}}}
            """);

        // The crawl announces its first request before it sends it, so a run that gets that far
        // fails here and not on the network.
        var result = await fixture.CreateService().RefreshDataAsync(fixture.DatabasePath, message =>
        {
            if (message.StartsWith("Fetching excluded category", StringComparison.Ordinal))
                throw new InvalidOperationException("The wiki crawl started.");
        });

        Assert.False(result.Success);
        Assert.Contains("tarkov_dev_items.json", result.ErrorMessage);
        Assert.Contains("Run the step 'fetch'", result.ErrorMessage);
    }

    /// <summary>Sets the file's shape number, or removes it as in a file from before the number.</summary>
    private static void SetShape(string path, int? shape)
    {
        var root = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        root.Remove("shape");
        if (shape.HasValue)
            root["shape"] = shape.Value;
        File.WriteAllText(path, root.ToJsonString());
    }

    private static void PublishPrestigeLevel(RefreshPipelineFixture fixture, int level)
    {
        using (var connection = new SqliteConnection($"Data Source={fixture.DatabasePath}"))
        {
            connection.Open();
            using var cmd = connection.CreateCommand();
            cmd.CommandText = $"UPDATE Quests SET RequiredPrestigeLevel = {level}";
            cmd.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();
    }
}
