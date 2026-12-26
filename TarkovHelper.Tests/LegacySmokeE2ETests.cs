using System.IO;
using TarkovHelper.Services;

namespace TarkovHelper.Tests;

/// <summary>
/// A released build against the database that a publish is about to ship: it must load every page,
/// and progress recorded before the refresh must still show.
/// <para>
/// Every installed build that reads the data channel takes the new database within the hour, and
/// it cannot be fixed after that. So the candidate has to be proven readable by those builds
/// before it is published. Run the suite once for each release that reads the live data format.
/// The first of them is v2026.8.0; v2026.7.0 reads the frozen files under Assets, which no
/// publish changes.
/// </para>
/// <para>
/// These builds honour the harness variables, TARKOVHELPER_DISABLE_DB_UPDATE among them, so they
/// keep the staged candidate. <see cref="LegacyBuild.AssertItReadTheCandidate"/> proves it after
/// each run, because a build that downloaded the published database would pass without having
/// read the candidate.
/// </para>
/// <para>
/// Requires an extracted release folder and a candidate database, both named by environment
/// variables. The suite skips when either is absent, because neither exists on a machine that has
/// not cut a release.
/// </para>
/// </summary>
[Collection("E2E")]
[Trait("Category", "E2E")]
public sealed class LegacySmokeE2ETests : E2ETestBase
{
    /// <summary>Folder holding an extracted previous-release zip (the one with TarkovHelper.dll in it).</summary>
    public const string LegacyAppDirVariable = "TARKOVHELPER_LEGACY_APP_DIR";

    /// <summary>The regenerated database the publish is about to ship.</summary>
    public const string CandidateDbVariable = "TARKOVHELPER_CANDIDATE_DB";

    [LegacySmokeFact]
    public void The_fielded_build_loads_every_page_against_the_candidate_data()
    {
        var build = PrepareLegacyBuild();

        using (var app = LaunchLegacy(build))
        {
            // Each tab's list control is the page's own "I loaded" signal; a page that threw would
            // never publish one, and a page that read nothing would leave it empty. The Items and
            // Collector lists share one name, so the hideout tab stands between them.
            foreach (var (tab, list, bounce) in new[]
                     {
                         ("TabQuests", "LstQuests", "TabItems"),
                         ("TabItems", "LstItems", "TabQuests"),
                         ("TabHideout", "LstModules", "TabQuests"),
                         ("TabCollector", "LstItems", "TabQuests"),
                     })
            {
                app.SelectTab(tab, list, bounce);
                AppDriver.PollUntil(() => app.GetListItemCount(list) > 0, $"the list of {tab} to fill");
            }
        }

        build.AssertItReadTheCandidate();
    }

    [LegacySmokeFact]
    public void A_completion_recorded_before_the_refresh_shows_against_the_renamed_quest()
    {
        var build = PrepareLegacyBuild();
        var renamed = FindCarriedRename(CandidateDatabase());

        Assert.True(renamed is not null,
            "the candidate holds no quest whose stored NormalizedName differs from its title and " +
            "whose title is a unique search substring, so there is no carried rename to drive. " +
            "A candidate produced by the 1.1 refresh has 91 of them; one without any is either " +
            "missing the Quests.NormalizedName column or was not built by the identity pipeline.");

        // Seeded the way the app writes progress: the row key, and the normalized name of the
        // title that the quest had when the player completed it.
        E2EDb.SeedQuestProgress(
            build.ConfigDir, ProfileService.PvpProfileId, renamed!.Id, renamed.NormalizedName, "Done");

        using (var app = LaunchLegacy(build))
        {
            // The list hides a completed quest until the Done chip is selected, so a quest that
            // the build does not read as done never appears here.
            QuestTabDriver.ShowQuestDetail(app, renamed.Name, "Done");
        }

        build.AssertItReadTheCandidate();
    }

    #region Scratch build

    /// <summary>
    /// A scratch copy of the release, staged with the candidate database, plus what a run needs
    /// afterwards to prove that the build read that candidate.
    /// </summary>
    private sealed record LegacyBuild(
        string Scratch, string ConfigDir, string DatabasePath, string CandidateHash, string? VersionToken)
    {
        public void AssertItReadTheCandidate()
            => StagedDatabase.AssertStillStaged(DatabasePath, CandidateHash, VersionToken);
    }

    /// <summary>
    /// Copies the release into a scratch folder, puts the candidate database where the app reads
    /// it, and creates an empty profile. Log monitoring is off so a real game log on the machine
    /// cannot sync a quest event over the seeded state.
    /// </summary>
    private LegacyBuild PrepareLegacyBuild()
    {
        var source = Environment.GetEnvironmentVariable(LegacyAppDirVariable)!;
        var scratch = Path.Combine(NewConfigDir(), "legacy-app");
        CopyDirectory(source, scratch);

        var candidate = CandidateDatabase();
        var candidateHash = StagedDatabase.Sha256(candidate);
        var staged = Path.Combine(scratch, "Assets", "tarkov_data.db");
        File.Copy(candidate, staged, overwrite: true);
        Assert.True(StagedDatabase.Sha256(staged) == candidateHash,
            $"copying {candidate} into {staged} did not reproduce it byte for byte");

        var versionFile = Path.Combine(scratch, "Assets", StagedDatabase.VersionFileName);
        var versionToken = File.Exists(versionFile) ? File.ReadAllText(versionFile).Trim() : null;

        var configDir = Path.Combine(scratch, "SmokeConfig");
        E2EDb.CreateUserDataDb(configDir);
        E2EDb.SeedSetting(configDir, "app.logMonitoringEnabled", "False");

        return new LegacyBuild(scratch, configDir, staged, candidateHash, versionToken);
    }

    private static AppDriver LaunchLegacy(LegacyBuild build)
    {
        var dll = Path.Combine(build.Scratch, "TarkovHelper.dll");
        Assert.True(File.Exists(dll), $"{dll} is missing; point {LegacyAppDirVariable} at an extracted release");

        var app = AppDriver.Launch(dll, build.ConfigDir);
        try
        {
            app.ShowWindow(Win32.SW_MAXIMIZE);
            return app;
        }
        catch
        {
            app.Dispose();
            throw;
        }
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);

        foreach (var file in Directory.EnumerateFiles(source))
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), overwrite: true);

        foreach (var directory in Directory.EnumerateDirectories(source))
            CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)));
    }

    private static string CandidateDatabase() => Environment.GetEnvironmentVariable(CandidateDbVariable)!;

    #endregion

    #region Reading the candidate

    /// <summary>
    /// Finds a quest in the candidate database whose stored normalized name no longer matches
    /// its title: that is a rename whose row key and progress key were carried across. The name
    /// must be a unique search substring so the quest list filters to one row, which is what
    /// <see cref="E2EQuests"/> selects for.
    /// </summary>
    private static E2EQuests.Quest? FindCarriedRename(string databasePath)
        => E2EQuests.Read(databasePath).UniquelySearchable.FirstOrDefault(q => q.IsCarriedRename);

    #endregion
}

/// <summary>
/// Skips the legacy smoke unless both an extracted previous release and a candidate database
/// are named. Neither exists on a machine that has not cut a release, and the whole point of
/// the suite is to run against real artefacts rather than a fixture.
/// </summary>
public sealed class LegacySmokeFactAttribute : FactAttribute
{
    public LegacySmokeFactAttribute()
    {
        var appDir = Environment.GetEnvironmentVariable(LegacySmokeE2ETests.LegacyAppDirVariable);
        var candidate = Environment.GetEnvironmentVariable(LegacySmokeE2ETests.CandidateDbVariable);

        if (string.IsNullOrEmpty(appDir) || !Directory.Exists(appDir))
        {
            Skip = $"Set {LegacySmokeE2ETests.LegacyAppDirVariable} to an extracted previous-release folder.";
        }
        else if (string.IsNullOrEmpty(candidate) || !File.Exists(candidate))
        {
            Skip = $"Set {LegacySmokeE2ETests.CandidateDbVariable} to the candidate tarkov_data.db.";
        }
    }
}
