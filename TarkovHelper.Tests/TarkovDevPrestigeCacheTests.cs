using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using TarkovDBEditor.Services;

namespace TarkovHelper.Tests;

/// <summary>
/// A task file that names a prestige without a level fails the task part of the cache step and
/// leaves the previous task cache as it was.
/// </summary>
public sealed class TarkovDevPrestigeCacheTests
{
    [Fact]
    public async Task A_required_prestige_with_no_level_keeps_the_previous_task_cache()
    {
        var baseDir = Path.Combine(Path.GetTempPath(), "tarkovdev-prestige-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var server = new TaskServer { Prestige = """[{"id":"p1","prestigeLevel":1}]""" };
            using var client = new TarkovDevJsonClient(
                Path.Combine(baseDir, "cache"), "https://json.tarkov.dev/", handler: server);
            using var service = new TarkovDevDataService(baseDir, client);
            var first = (await service.CacheAllDataAsync()).Quests;
            Assert.True(first.Success, first.Error);

            // The refresh takes the age of the task cache from the write time, so a failed fetch
            // that moved it would make the kept file look current.
            var path = Path.Combine(baseDir, "cache", "tarkov_dev_quests.json");
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-3));
            var writtenAt = File.GetLastWriteTimeUtc(path);
            var body = File.ReadAllBytes(path);

            server.Prestige = "[]";
            var part = (await service.CacheAllDataAsync()).Quests;

            Assert.False(part.Success);
            Assert.True(part.Kept);
            Assert.Contains("p1", part.Error);
            Assert.Equal(body, File.ReadAllBytes(path));
            Assert.Equal(writtenAt, File.GetLastWriteTimeUtc(path));
            var kept = Assert.Single((await service.LoadCachedQuestsAsync())!);
            Assert.Equal(1, kept.RequiredPrestigeLevel);
        }
        finally
        {
            if (Directory.Exists(baseDir))
                Directory.Delete(baseDir, recursive: true);
        }
    }

    /// <summary>Serves one task that requires prestige p1, and no other endpoint.</summary>
    private sealed class TaskServer : HttpMessageHandler
    {
        /// <summary>The prestige list of the task file, as JSON.</summary>
        public required string Prestige { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath.TrimStart('/');
            if (!path.StartsWith(TarkovDevJsonClient.TasksPath, StringComparison.Ordinal))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));

            var body = path == TarkovDevJsonClient.TasksPath
                ? """{"data":{"tasks":{"t1":{"id":"t1","name":"t1 name","requiredPrestige":"p1"}},"prestige":"""
                    + Prestige + "}}"
                : """{"data":{"t1 name":"New Beginning"}}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json"),
            });
        }
    }
}
