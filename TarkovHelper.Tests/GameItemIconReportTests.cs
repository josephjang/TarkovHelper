using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using TarkovDBEditor.Services;

namespace TarkovHelper.Tests;

/// <summary>
/// What a refused run tells the operator about the game items that got no icon. The error is
/// shown in a dialog and stays short, so the run log is the only place that names every item.
/// </summary>
public sealed class GameItemIconReportTests : IDisposable
{
    private readonly string _basePath =
        Path.Combine(Path.GetTempPath(), "icon-report-" + Guid.NewGuid().ToString("N"));
    private readonly StringBuilder _log = new();

    [Fact]
    public async Task The_log_names_every_item_and_the_error_only_the_first_ten()
    {
        var items = Items(11);

        var error = await RefuseAsync(items);

        Assert.Contains("11 item(s)", error.Message);
        Assert.Contains("Item 10 (", error.Message);
        Assert.DoesNotContain("Item 11", error.Message);
        Assert.Contains("The run log lists all of them", error.Message);

        var lines = LogLines();
        Assert.Equal(12, lines.Length);
        Assert.All(items, item => Assert.Single(lines, line => line.Contains($"{item.Name}: {item.Id}.png")));
        Assert.Contains("https://assets.tarkov.dev/key-11.webp", lines[^1]);
        Assert.Contains("403", lines[^1]);
    }

    [Fact]
    public async Task Ten_items_fit_in_the_error_and_are_in_the_log_too()
    {
        var error = await RefuseAsync(Items(10));

        Assert.Contains("Item 10 (", error.Message);
        Assert.DoesNotContain("run log", error.Message);
        Assert.Equal(11, LogLines().Length);
    }

    [Fact]
    public async Task An_item_without_a_picture_link_is_listed_with_that_reason()
    {
        var item = new WikiItem { Id = "key", Name = "Tarkolas figurine", IconUrl = null };

        await RefuseAsync(new[] { item });

        Assert.Equal("  Tarkolas figurine: key.png (no picture link)", LogLines()[^1]);
    }

    [Fact]
    public void Nothing_is_logged_when_every_item_has_its_icon()
    {
        using var service = new WikiCacheService(_basePath);
        Directory.CreateDirectory(Path.Combine(_basePath, "icons"));
        File.WriteAllBytes(Path.Combine(_basePath, "icons", "key-1.png"), new byte[] { 1 });

        RefreshDataService.RequireGameItemIcons(Items(1), service, _log);

        Assert.Equal("", _log.ToString());
    }

    public void Dispose()
    {
        if (Directory.Exists(_basePath))
            Directory.Delete(_basePath, recursive: true);
    }

    private static WikiItem[] Items(int count) => Enumerable.Range(1, count)
        .Select(n => new WikiItem
        {
            Id = $"key-{n}",
            Name = $"Item {n}",
            IconUrl = $"https://assets.tarkov.dev/key-{n}.webp",
        })
        .ToArray();

    /// <summary>Downloads from a server that refuses every picture, then runs the check.</summary>
    private async Task<InvalidOperationException> RefuseAsync(WikiItem[] items)
    {
        using var service = new WikiCacheService(_basePath);
        var field = typeof(WikiCacheService).GetField(
            "_httpClient", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.True(field != null, "WikiCacheService no longer has an _httpClient field to stub.");
        (field!.GetValue(service) as HttpClient)?.Dispose();
        field.SetValue(service, new HttpClient(new RefusingServer()));

        await service.DownloadIconsAsync(items.Select(i => (i.Id, i.IconUrl)));

        return Assert.Throws<InvalidOperationException>(
            () => RefreshDataService.RequireGameItemIcons(items, service, _log));
    }

    private string[] LogLines() =>
        _log.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

    private sealed class RefusingServer : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
    }
}
