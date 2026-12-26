using System.IO;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace TarkovHelper.Tests;

/// <summary>
/// Source-level guards on the MainWindow handlers that post their UI work to the
/// dispatcher. The behavioural versions need a real window and a pumped dispatcher, so
/// the shape is asserted structurally, the same way ProfileAttributionSourceTests pins
/// OnQuestEventDetected.
/// </summary>
public class MainWindowDataUpdateHandlerTests
{
    private static readonly string MainWindowSource =
        File.ReadAllText(Path.Combine(TestRepo.Root(), "TarkovHelper", "MainWindow.xaml.cs"));

    /// <summary>
    /// The defect this pins: DatabaseUpdateService.RaiseCompleted contains a throwing
    /// UpdateCheckCompleted subscriber precisely so one cannot escape the service's
    /// async void timer callback. Posting the UI work steps back out of that containment
    /// (the body runs later, on the dispatcher), where an escaping exception reaches
    /// DispatcherUnhandledException, which App.xaml.cs leaves unhandled, ending the
    /// process. So the posted body has to contain itself.
    /// </summary>
    [Fact]
    public void The_posted_update_check_ui_refresh_contains_its_own_failures()
    {
        AssertThePostedBodyContainsItsOwnFailures(
            MemberSource("private void OnDatabaseCheckCompleted("), "UpdateVersionChipUI()");
    }

    /// <summary>
    /// The same defect one layer over: the three monitoring handlers below are raised off
    /// the UI thread, so they hand the chip repaint to the dispatcher, and UiDispatch.Post
    /// posts it with Dispatcher.BeginInvoke. BeginInvoke's legacy semantics rethrow an
    /// action exception through DispatcherUnhandledException, which App.xaml.cs leaves
    /// unhandled, so an unguarded posted body ends the process. Simplifying the helper
    /// back to a bare `UiDispatch.Post(Dispatcher, () => UpdateSyncStatusChip())` fails
    /// this test.
    /// </summary>
    [Fact]
    public void The_posted_sync_status_chip_refresh_contains_its_own_failures()
    {
        AssertThePostedBodyContainsItsOwnFailures(
            MemberSource("private void PostSyncStatusChipRefresh("), "UpdateSyncStatusChip()");
    }

    /// <summary>
    /// All three background-raised monitoring handlers must route through that one
    /// contained post. A handler that hops on its own (Dispatcher.InvokeAsync) or repaints
    /// inline reintroduces exactly the crash path the helper exists to close, and does it
    /// where the test above cannot see it.
    /// </summary>
    [Theory]
    [InlineData("private void OnLogMonitoringStatusChanged(", "private void OnRaidMonitoringStateChanged(")]
    [InlineData("private void OnRaidMonitoringStateChanged(", "private void OnRaidEvent(")]
    [InlineData("private void OnRaidEvent(", null)]
    public void Every_background_raised_monitoring_handler_delegates_to_the_contained_post(
        string signature, string? until)
    {
        var body = MemberSource(signature, until);

        Assert.Contains("PostSyncStatusChipRefresh()", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Dispatcher.", body, StringComparison.Ordinal);
        Assert.DoesNotContain("UpdateSyncStatusChip(", body, StringComparison.Ordinal);
    }

    /// <summary>
    /// The defect this pins: a data publish swaps the database under a running session, and
    /// QuestDbService reloads NEW task objects, but the two services that are HANDED their tasks
    /// (QuestProgressService, QuestGraphService) do not reload themselves. Without a republish
    /// here, every quest surface (they all render <c>QuestProgressService.AllTasks</c>) and the
    /// Kappa denominator stay on the previous publish until restart, beside a freshly reloaded
    /// item table. Behaviourally untestable without a real window, so the shape is pinned in
    /// source the way the posting handlers above are.
    /// <para>
    /// <c>QuestProgressService.Initialize</c> is forbidden rather than merely unused: it ends in
    /// the store read that blocks the dispatcher and re-runs the startup-only "which profile is
    /// selected" read ProfileAttributionSourceTests allows exactly once.
    /// </para>
    /// </summary>
    [Fact]
    public void The_quest_data_refresh_republishes_the_task_set_before_rebuilding_the_roster()
    {
        var body = MemberSource("private void OnQuestDataRefreshed(");

        var publish = body.IndexOf("QuestProgressService.Instance.PublishTasks(", StringComparison.Ordinal);
        var graph = body.IndexOf("QuestGraphService.Instance.Initialize(", StringComparison.Ordinal);
        var roster = body.IndexOf("BuildLoyaltyGroup()", StringComparison.Ordinal);

        Assert.True(publish >= 0, "The refreshed task set must be republished to QuestProgressService.");
        Assert.True(graph >= 0, "The refreshed task set must be republished to QuestGraphService.");
        Assert.True(roster > publish && roster > graph,
            "The roster is built FROM the republished tasks, so both republishes must precede it.");

        Assert.DoesNotContain("QuestProgressService.Instance.Initialize(", body, StringComparison.Ordinal);

        // Inline, not posted: the three pages queue their own reload with BeginInvoke/InvokeAsync,
        // so running the republish inline is what makes it win regardless of subscriber order.
        Assert.Contains("Dispatcher.Invoke(", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Dispatcher.BeginInvoke(", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Dispatcher.InvokeAsync(", body, StringComparison.Ordinal);
    }

    /// <summary>
    /// The DSP selector is on screen only while a loaded quest has a decode count. It starts
    /// hidden in the markup, and both paths that load quests decide again after they hand over
    /// the new task set. A path that skipped it would leave a selector that controls nothing, or
    /// hide the only input that unlocks a returned quest.
    /// </summary>
    [Fact]
    public void The_dsp_selector_follows_the_loaded_quests()
    {
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var group = XDocument
            .Load(Path.Combine(TestRepo.Root(), "TarkovHelper", "MainWindow.xaml"))
            .Descendants()
            .Single(e => (string?)e.Attribute(xaml + "Name") == "DspGroup");
        var names = group.Descendants().Select(e => (string?)e.Attribute(xaml + "Name")).ToList();

        Assert.Equal("Collapsed", (string?)group.Attribute("Visibility"));
        Assert.All(new[] { "TxtDspLabel", "BtnDsp0", "BtnDsp1", "BtnDsp2", "BtnDsp3" },
            name => Assert.Contains(name, names));

        var decide = SourceGuards.MemberBody(MainWindowSource, "private void UpdateDspGroupVisibility()");
        Assert.Matches(
            @"DspGroup\.Visibility = QuestProgressService\.Instance\.HasDecodeCountQuest\s*"
            + @"\? Visibility\.Visible\s*: Visibility\.Collapsed;",
            decide);

        AssertDecidesAfter("private async Task LoadAndShowQuestListAsync()", "InitializeFromDbAsync()");
        AssertDecidesAfter("private void OnQuestDataRefreshed(", "PublishTasks(");
    }

    private static void AssertDecidesAfter(string signature, string handOver)
    {
        var body = SourceGuards.MemberBody(MainWindowSource, signature);
        var publish = body.IndexOf(handOver, StringComparison.Ordinal);
        var decide = body.IndexOf("UpdateDspGroupVisibility();", StringComparison.Ordinal);

        Assert.True(publish >= 0, $"'{signature}' no longer calls {handOver}; update this test with it.");
        Assert.True(decide > publish,
            $"'{signature}' must decide whether the DSP selector shows after {handOver}.");
    }

    /// <summary>
    /// The one rule both posting handlers owe: the UI work runs inside the posted lambda,
    /// a statement-position try opens before it, and a catch logs whatever it raises.
    /// </summary>
    private static void AssertThePostedBodyContainsItsOwnFailures(string body, string uiWork)
    {
        var post = body.IndexOf("UiDispatch.Post(", StringComparison.Ordinal);
        Assert.True(post >= 0, "The handler must hand its UI work to the dispatcher without blocking.");

        var work = body.IndexOf(uiWork, StringComparison.Ordinal);
        // A statement-position try, not the word inside some later comment.
        var tryKeyword = Regex.Match(body, @"^\s*try\s*$", RegexOptions.Multiline);
        var guard = tryKeyword.Success ? tryKeyword.Index : -1;
        var handler = body.IndexOf("catch (Exception", StringComparison.Ordinal);

        Assert.True(work > post, $"{uiWork} must run inside the posted lambda.");
        Assert.True(guard > post && guard < work,
            "The posted body must open its try INSIDE the lambda and before the UI work, "
            + "or a throw escapes to DispatcherUnhandledException and ends the process.");
        Assert.True(handler > work, "The posted body must catch every exception the UI work raises.");
        Assert.Contains("_log.Error(", body[handler..], StringComparison.Ordinal);
    }

    /// <summary>
    /// Everything from the named declaration up to the doc comment of the next member, or
    /// to <paramref name="until"/> when the next member carries no doc comment.
    /// </summary>
    private static string MemberSource(string signature, string? until = null)
    {
        var start = MainWindowSource.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, $"'{signature}' no longer exists; update this test with it.");

        var next = MainWindowSource.IndexOf("\n    /// <summary>", start, StringComparison.Ordinal);
        if (until is not null)
        {
            var stop = MainWindowSource.IndexOf(until, start + signature.Length, StringComparison.Ordinal);
            Assert.True(stop >= 0, $"'{until}' no longer follows '{signature}'; update this test with it.");
            next = next < 0 ? stop : Math.Min(next, stop);
        }

        return next < 0 ? MainWindowSource[start..] : MainWindowSource[start..next];
    }
}
