namespace TarkovHelper.Models;

/// <summary>
/// A game edition that a quest can require or bar. The account can own both.
/// </summary>
public enum GameEdition
{
    Eod,
    Unheard,
}

/// <summary>
/// Reads the edition values of the quest data, <see cref="TarkovTask.RequiredEdition"/> and
/// <see cref="TarkovTask.ExcludedEdition"/>.
/// </summary>
public static class GameEditions
{
    /// <summary>
    /// The edition a value names, without regard to case. Null when the quest names no edition, or
    /// one that the app does not know.
    /// <para>
    /// The only place that lists the spellings. The status walk and the name that the pane shows
    /// both read it. A quest is therefore never barred by an edition that the pane cannot name.
    /// </para>
    /// </summary>
    public static GameEdition? Parse(string? edition) => edition?.ToLowerInvariant() switch
    {
        "eod" or "edge_of_darkness" => GameEdition.Eod,
        "unheard" or "the_unheard" => GameEdition.Unheard,
        _ => null,
    };
}
