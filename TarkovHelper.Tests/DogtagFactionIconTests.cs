using System.IO;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Data.Sqlite;
using TarkovDBEditor.Services;

namespace TarkovHelper.Tests;

/// <summary>
/// The pictures of the two faction dogtags. The wiki's Dogtag picture showed a BEAR and a USEC
/// tag side by side, so a refresh cuts it in half. The tarkov.dev picture of the same item shows
/// one tag, and half of that is not a dogtag.
/// </summary>
public sealed class DogtagFactionIconTests
{
    private const string TaskId = "5c0be13186f7746309d759c8";
    private const string PraporId = "54cb50c76803fa8b248b4571";
    private const string BaseItemId = "base-dogtag";
    private const string CopyFrom = "TarkovHelper/Assets/icons";

    [Fact]
    public async Task A_picture_of_one_tag_is_not_cut_and_the_missing_files_are_named()
    {
        using var fixture = FixtureAskingForBothFactions();
        WriteBasePicture(fixture, width: 64, height: 64);

        var log = await RefreshAndReadLogAsync(fixture);

        Assert.False(File.Exists(IconPath(fixture, "dogtag-bear")));
        Assert.False(File.Exists(IconPath(fixture, "dogtag-usec")));
        Assert.Equal(new[] { "dogtag-bear.png", "dogtag-usec.png" }, ReportedFiles(log));
    }

    [Fact]
    public async Task A_picture_of_two_tags_still_gives_one_half_to_each_faction()
    {
        using var fixture = FixtureAskingForBothFactions();
        // The size of the wiki picture: an odd width, so each half is 63 wide.
        WriteBasePicture(fixture, width: 127, height: 64);

        var log = await RefreshAndReadLogAsync(fixture);

        Assert.Equal((63, 64, Colors.Red), ReadPicture(IconPath(fixture, "dogtag-bear")));
        Assert.Equal((63, 64, Colors.Blue), ReadPicture(IconPath(fixture, "dogtag-usec")));
        Assert.Empty(ReportedFiles(log));
    }

    [Fact]
    public async Task A_faction_file_that_is_there_is_kept_and_only_the_other_one_is_named()
    {
        using var fixture = FixtureAskingForBothFactions();
        WriteBasePicture(fixture, width: 64, height: 64);
        var copied = new byte[] { 1, 2, 3 };
        File.WriteAllBytes(IconPath(fixture, "dogtag-bear"), copied);

        var log = await RefreshAndReadLogAsync(fixture);

        Assert.Equal(copied, File.ReadAllBytes(IconPath(fixture, "dogtag-bear")));
        Assert.Equal(new[] { "dogtag-usec.png" }, ReportedFiles(log));
    }

    [Theory]
    [InlineData(".jpg")]
    [InlineData(".webp")]
    public async Task A_base_picture_under_another_extension_is_not_cut(string extension)
    {
        // An item icon is always <id>.png. Neither a publish nor the app reads another name.
        using var fixture = FixtureAskingForBothFactions();
        WriteBasePicture(fixture, width: 127, height: 64);
        File.Move(IconPath(fixture, BaseItemId), Path.Combine(IconDir(fixture), BaseItemId + extension));

        var log = await RefreshAndReadLogAsync(fixture);

        Assert.False(File.Exists(IconPath(fixture, "dogtag-bear")));
        Assert.False(File.Exists(IconPath(fixture, "dogtag-usec")));
        Assert.Contains(log, line => line.Contains($"Base icon not found for Id: {BaseItemId}"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task With_no_readable_base_picture_the_missing_files_are_named(bool damaged)
    {
        using var fixture = FixtureAskingForBothFactions();
        Directory.CreateDirectory(IconDir(fixture));
        if (damaged)
            File.WriteAllText(IconPath(fixture, BaseItemId), "not a picture");

        var log = await RefreshAndReadLogAsync(fixture);

        Assert.Equal(new[] { "dogtag-bear.png", "dogtag-usec.png" }, ReportedFiles(log));
    }

    [Fact]
    public void A_missing_file_is_also_named_in_the_progress_of_a_full_refresh()
    {
        // A full refresh crawls the wiki, so the step it calls is driven on its own here.
        var progress = new List<string>();
        var log = new System.Text.StringBuilder();
        using var fixture = new RefreshPipelineFixture();
        Directory.CreateDirectory(IconDir(fixture));
        File.WriteAllBytes(IconPath(fixture, "dogtag-bear"), new byte[] { 1 });

        RefreshDataService.ReportMissingDogtagIcons(IconDir(fixture), new[] { "BEAR", "USEC" }, log, progress.Add);

        Assert.Equal(new[] { "dogtag-usec.png" }, ReportedFiles(progress));
        Assert.Contains(Assert.Single(progress), log.ToString());
    }

    private static RefreshPipelineFixture FixtureAskingForBothFactions()
    {
        var fixture = new RefreshPipelineFixture()
            .WithWikiPages(("Trophies", RefreshPipelineFixture.Page()
                + "* Hand over 5 [[BEAR]] [[Dogtag|PMC dogtags]]\n"
                + "* Hand over 5 [[USEC]] [[Dogtag|PMC dogtags]]\n"))
            .WithTasks(RefreshPipelineFixture.Task(TaskId, "Trophies"))
            .WithTraders((PraporId, "Prapor"))
            .WithDatabase(("Trophies", TaskId));

        using (var connection = new SqliteConnection($"Data Source={fixture.DatabasePath}"))
        {
            connection.Open();
            using var cmd = connection.CreateCommand();
            cmd.CommandText = $"INSERT INTO Items (Id, Name) VALUES ('{BaseItemId}', 'Dogtag')";
            cmd.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();
        return fixture;
    }

    private static async Task<string[]> RefreshAndReadLogAsync(RefreshPipelineFixture fixture)
    {
        var result = await fixture.RefreshAsync();
        Assert.True(result.Success, result.ErrorMessage);
        return File.ReadAllLines(result.LogPath!);
    }

    /// <summary>The files the log tells the operator to copy, in name order.</summary>
    private static string[] ReportedFiles(IEnumerable<string> log) => log
        .Where(line => line.Contains(CopyFrom))
        .Select(line => System.Text.RegularExpressions.Regex.Match(line, @"dogtag-\w+\.png").Value)
        .OrderBy(name => name, StringComparer.Ordinal)
        .ToArray();

    private static string IconDir(RefreshPipelineFixture fixture) => Path.Combine(fixture.WikiDataDir, "icons");

    private static string IconPath(RefreshPipelineFixture fixture, string id) =>
        Path.Combine(IconDir(fixture), id + ".png");

    /// <summary>Writes the Dogtag item's picture: red left of the middle, blue from there on.</summary>
    private static void WriteBasePicture(RefreshPipelineFixture fixture, int width, int height)
    {
        var pixels = new byte[width * height * 4];
        for (var i = 0; i < width * height; i++)
        {
            var color = i % width < width / 2 ? Colors.Red : Colors.Blue;
            pixels[i * 4] = color.B;
            pixels[i * 4 + 1] = color.G;
            pixels[i * 4 + 2] = color.R;
            pixels[i * 4 + 3] = 255;
        }

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(
            BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4)));

        Directory.CreateDirectory(IconDir(fixture));
        using var stream = File.Create(IconPath(fixture, BaseItemId));
        encoder.Save(stream);
    }

    /// <summary>The size of a picture and its one color. Fails on a picture with more than one.</summary>
    private static (int Width, int Height, System.Windows.Media.Color Color) ReadPicture(string path)
    {
        using var stream = File.OpenRead(path);
        var picture = new FormatConvertedBitmap(
            BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad),
            PixelFormats.Bgra32, null, 0);
        var pixels = new byte[picture.PixelWidth * picture.PixelHeight * 4];
        picture.CopyPixels(pixels, picture.PixelWidth * 4, 0);

        var color = Assert.Single(Enumerable.Range(0, pixels.Length / 4)
            .Select(i => System.Windows.Media.Color.FromArgb(
                pixels[i * 4 + 3], pixels[i * 4 + 2], pixels[i * 4 + 1], pixels[i * 4]))
            .Distinct());
        return (picture.PixelWidth, picture.PixelHeight, color);
    }
}
