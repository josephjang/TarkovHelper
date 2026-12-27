using TarkovDBEditor.Services;

namespace DataRefresh;

/// <summary>
/// The command line of a data refresh. It checks every argument before the first step runs, also
/// the value of an option that no given step uses. A valid option without a use is accepted. The
/// steps themselves are in <see cref="RefreshSteps"/>.
/// <code>dotnet run --project tools/DataRefresh -- &lt;work-dir&gt; &lt;step&gt; [&lt;step&gt; ...]</code>
/// </summary>
public static class Program
{
    private const int StepFailed = 1;
    private const int BadCommandLine = 2;

    private const string Usage =
        "Usage: DataRefresh <work-dir> <step> [<step> ...] [--version <token>] [--repo <path>]\n"
        + "\n"
        + "Runs the steps in the order given and stops at the first step that fails.\n"
        + "\n"
        + "  prepare   Copy the published database and the icons into the work directory.\n"
        + "  fetch     Download the game data and the wiki quest pages into the caches.\n"
        + "  refresh   Build the items, the quests and the traders from the caches and the wiki.\n"
        + "  hideout   Build the hideout data from the caches.\n"
        + "  compare   Print what a publish would write. Writes nothing.\n"
        + "  publish   Write the database, its documents and the assets into the repository.\n"
        + "\n"
        + "  --version <token>  The version token of the data. publish needs it when the database\n"
        + "                     changed.\n"
        + "  --repo <path>      The root of the repository. Without it, the program looks for the\n"
        + "                     root from the current directory upwards.\n";

    public static Task<int> Main(string[] args)
    {
        // The progress quotes names that the code page of the machine cannot always hold.
        Console.OutputEncoding = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        return RunAsync(args, Directory.GetCurrentDirectory(), Console.Out, Console.Error);
    }

    /// <summary>
    /// Runs one command line and returns the exit code: 0 when every step completed, 1 when a
    /// step failed, and 2 when the command line is wrong and no step ran.
    /// </summary>
    public static async Task<int> RunAsync(
        string[] args, string currentDirectory, TextWriter output, TextWriter error)
    {
        var positional = new List<string>();
        string? version = null;
        string? repository = null;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--version":
                    if (!TryReadValue(args, ref i, out version)) return Fail("--version needs a token.");
                    break;
                case "--repo":
                    if (!TryReadValue(args, ref i, out repository)) return Fail("--repo needs a path.");
                    break;
                case "-h":
                case "--help":
                    output.Write(Usage);
                    return 0;
                default:
                    if (args[i].StartsWith('-')) return Fail($"Unknown option: {args[i]}");
                    positional.Add(args[i]);
                    break;
            }
        }

        if (positional.Count == 0 || string.IsNullOrWhiteSpace(positional[0]))
            return Fail("The work directory is missing.");
        // Without this, a command line that forgets the work directory uses its first step as one.
        if (RefreshSteps.Names.Contains(positional[0]))
            return Fail($"The first argument is the step '{positional[0]}'. Put the work directory before it.");

        var steps = positional.Skip(1).ToList();
        if (steps.Count == 0) return Fail("No step is given.");

        var unknown = steps.Where(step => !RefreshSteps.Names.Contains(step)).ToList();
        if (unknown.Count > 0) return Fail($"Unknown step: {string.Join(", ", unknown)}");

        // The publish refuses such a token too, but only after the long steps before it.
        if (version != null && !DataPublishService.IsPublishableVersionToken(version))
        {
            return Fail(
                $"\"{version}\" is not a version token that the channel can publish. "
                + "Use letters, digits and . - _ + only, for example 1.0.11.");
        }

        var workDirectory = Path.GetFullPath(positional[0], currentDirectory);
        string? repositoryRoot = null;
        if (repository != null)
        {
            repositoryRoot = Path.GetFullPath(repository, currentDirectory);
            if (!IsRepositoryRoot(repositoryRoot))
                return Fail($"{repositoryRoot} is not the root of the repository.");
        }
        else if (steps.Any(RefreshSteps.NeedsRepository))
        {
            repositoryRoot = FindRepositoryRoot(currentDirectory);
            if (repositoryRoot == null)
                return Fail(
                    $"No repository found from {currentDirectory} upwards. "
                    + "Run the program inside the repository, or give its root with --repo.");
        }

        var unusable = new[] { workDirectory, repositoryRoot }.FirstOrDefault(HasSemicolon);
        if (unusable != null)
        {
            return Fail(
                $"The pipeline cannot open a database below {unusable}, because the path has a semicolon. "
                + "Use a folder without one in its path.");
        }

        var refresh = new RefreshSteps(workDirectory, repositoryRoot, version, output, error);
        return await refresh.RunAsync(steps) ? 0 : StepFailed;

        int Fail(string message)
        {
            error.WriteLine($"DataRefresh: {message}");
            error.Write(Usage);
            return BadCommandLine;
        }

        // The pipeline puts the path of a database unescaped into a connection string, where a
        // semicolon ends the value.
        static bool HasSemicolon(string? path) => path != null && path.Contains(';');
    }

    /// <summary>Reads the value of the option at <paramref name="i"/>. Another option is no value.</summary>
    private static bool TryReadValue(string[] args, ref int i, out string? value)
    {
        value = i + 1 < args.Length ? args[++i] : null;
        return !string.IsNullOrWhiteSpace(value) && !value.StartsWith('-');
    }

    private static string? FindRepositoryRoot(string directory)
    {
        for (var dir = new DirectoryInfo(directory); dir != null; dir = dir.Parent)
        {
            if (IsRepositoryRoot(dir.FullName)) return dir.FullName;
        }

        return null;
    }

    /// <summary>
    /// The folder TarkovHelper has a solution file of the same name, so the data channel beside
    /// the file decides.
    /// </summary>
    private static bool IsRepositoryRoot(string directory) =>
        File.Exists(Path.Combine(directory, "TarkovHelper.sln"))
        && Directory.Exists(Path.Combine(directory, "data"));
}
