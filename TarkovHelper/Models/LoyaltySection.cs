namespace TarkovHelper.Models;

/// <summary>
/// A quest's place in the task screen of the 1.1 game: one of a trader's four loyalty levels, or
/// the trader's main tasks. <see cref="Other"/> holds every quest the published data gives no
/// section, and is the default for that reason: a quest nobody placed is in it.
/// <para>
/// This is a display category. It is not the loyalty gate
/// (<see cref="TarkovTask.TraderLoyaltyRequirements"/>), and no status is computed from it.
/// </para>
/// </summary>
public enum LoyaltySection
{
    Other = 0,
    LL1,
    LL2,
    LL3,
    LL4,
    Main,
}

/// <summary>
/// The order the sections are shown in, and the text they are published and stored under.
/// </summary>
public static class LoyaltySections
{
    /// <summary>
    /// Every section in the order the game shows them, with <see cref="LoyaltySection.Other"/>
    /// last. The quest list, the map's chips and the drawer's sort all read this one list.
    /// </summary>
    public static IReadOnlyList<LoyaltySection> InOrder { get; } = new[]
    {
        LoyaltySection.LL1,
        LoyaltySection.LL2,
        LoyaltySection.LL3,
        LoyaltySection.LL4,
        LoyaltySection.Main,
        LoyaltySection.Other,
    };

    private const char SetSeparator = ',';

    /// <summary>
    /// The section a <c>Quests.LoyaltySection</c> value names. NULL and any text this build does
    /// not know read as <see cref="LoyaltySection.Other"/>, so later data can add a value without
    /// breaking a released build.
    /// </summary>
    public static LoyaltySection Parse(string? published)
        => TryParseName(published, out var section) ? section : LoyaltySection.Other;

    /// <summary>The position of a section in <see cref="InOrder"/>, as a sort key.</summary>
    public static int Rank(LoyaltySection section)
    {
        for (var position = 0; position < InOrder.Count; position++)
        {
            if (InOrder[position] == section) return position;
        }

        // Not reached while the list holds every section, which a test checks.
        return InOrder.Count;
    }

    /// <summary>
    /// A set of sections as one setting value: the published names joined by commas, with "Other"
    /// for the quests without one. Written in display order, so equal sets are equal text.
    /// </summary>
    public static string FormatSet(IReadOnlySet<LoyaltySection> sections)
        => string.Join(SetSeparator, InOrder.Where(sections.Contains));

    /// <summary>
    /// Reads what <see cref="FormatSet"/> wrote. A name this build does not know is skipped: it
    /// must not turn into <see cref="LoyaltySection.Other"/>, which is a section of its own here.
    /// </summary>
    public static IReadOnlySet<LoyaltySection> ParseSet(string? stored)
    {
        var sections = new HashSet<LoyaltySection>();
        foreach (var name in (stored ?? string.Empty).Split(
                     SetSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (TryParseName(name, out var section)) sections.Add(section);
        }
        return sections;
    }

    /// <summary>
    /// Compares names rather than calling <c>Enum.TryParse</c>, which also accepts numbers: a
    /// published "5" would read as <see cref="LoyaltySection.Main"/>.
    /// </summary>
    private static bool TryParseName(string? name, out LoyaltySection section)
    {
        foreach (var candidate in InOrder)
        {
            if (string.Equals(candidate.ToString(), name, StringComparison.Ordinal))
            {
                section = candidate;
                return true;
            }
        }

        section = LoyaltySection.Other;
        return false;
    }
}
