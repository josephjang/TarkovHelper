using System.ComponentModel;
using System.Runtime.CompilerServices;
using TarkovHelper.Models;
using TarkovHelper.Services;

namespace TarkovHelper.Pages.Map;

/// <summary>
/// The state behind the drawer's section chips and the hint below them. The page passes in the
/// selection and the counts on every refresh; the drawer binds to this object.
/// <para>
/// The six chips live as long as the page and change in place. New chips on each refresh would
/// drop the keyboard focus of the one the user has just pressed.
/// </para>
/// </summary>
public sealed class MapSectionFilter : MapSectionStateBase
{
    private bool _isAvailable;
    private bool _hasSelection;
    private string _selectionNote = string.Empty;
    private string? _hint;
    private IReadOnlyList<MapSectionOffer> _offers = Array.Empty<MapSectionOffer>();

    /// <summary>One chip for each section, in the order of the quest list.</summary>
    public IReadOnlyList<MapSectionChip> Chips { get; } =
        LoyaltySections.InOrder.Select(section => new MapSectionChip(section)).ToList();

    /// <summary>False when the database publishes no sections. The drawer then hides the chips.</summary>
    public bool IsAvailable { get => _isAvailable; private set => Set(ref _isAvailable, value); }

    /// <summary>Whether a chip is selected, so markers and list leave some quests out.</summary>
    public bool HasSelection { get => _hasSelection; private set => Set(ref _hasSelection, value); }

    /// <summary>The line below the chips while <see cref="HasSelection"/> is true.</summary>
    public string SelectionNote { get => _selectionNote; private set => Set(ref _selectionNote, value); }

    /// <summary>
    /// Says that the selected sections have no unfinished markers on this map, or null when one of
    /// them has some.
    /// </summary>
    public string? Hint
    {
        get => _hint;
        private set
        {
            if (Set(ref _hint, value)) Notify(nameof(ShowsHint));
        }
    }

    public bool ShowsHint => Hint != null;

    /// <summary>The hint's buttons: each section that has unfinished markers here.</summary>
    public IReadOnlyList<MapSectionOffer> Offers { get => _offers; private set => Set(ref _offers, value); }

    /// <summary>
    /// The selection that the map applies. A stored selection does nothing while the database
    /// publishes no sections, because every quest would be in the group without one.
    /// </summary>
    public static IReadOnlySet<LoyaltySection> AppliedSelection(
        IReadOnlySet<LoyaltySection> stored, bool hasSections)
        => hasSections ? stored : new HashSet<LoyaltySection>();

    /// <summary>The selection after a click on a chip or on a section that the hint names.</summary>
    public static IReadOnlySet<LoyaltySection> Toggled(
        IReadOnlySet<LoyaltySection> selected, LoyaltySection section)
    {
        var result = selected.ToHashSet();
        if (!result.Remove(section)) result.Add(section);
        return result;
    }

    /// <param name="hasSections">Whether the database publishes sections, so the drawer shows the chips.</param>
    /// <param name="selected">
    /// The result of <see cref="AppliedSelection"/>, which alone drops a stored selection while the
    /// database publishes no sections.
    /// </param>
    /// <param name="counts">
    /// The quests with an unfinished map objective in each section, or null before the map's
    /// objectives are loaded. Without them nothing is known to be missing, so there is no hint.
    /// </param>
    public void Update(
        bool hasSections,
        IReadOnlySet<LoyaltySection> selected,
        IReadOnlyDictionary<LoyaltySection, int>? counts,
        AppLanguage language)
    {
        IsAvailable = hasSections;
        HasSelection = selected.Count > 0;
        SelectionNote = LocalizationService.GetMapSectionSelectionNote(language);

        foreach (var chip in Chips)
        {
            chip.Label = LocalizationService.GetLoyaltySectionShortName(language, chip.Section);
            chip.Count = counts?.GetValueOrDefault(chip.Section) ?? 0;
            chip.IsSelected = selected.Contains(chip.Section);
        }

        var isNothingLeft = HasSelection && counts != null
            && selected.All(section => counts.GetValueOrDefault(section) == 0);
        var offers = isNothingLeft
            ? LoyaltySections.InOrder
                .Where(section => counts!.GetValueOrDefault(section) > 0)
                .Select(section => new MapSectionOffer(section,
                    LocalizationService.FormatAddMapSection(language, section, counts![section])))
                .ToList()
            : new List<MapSectionOffer>();

        // Equal offers keep their buttons, for the keyboard focus.
        if (!Offers.SequenceEqual(offers)) Offers = offers;
        Hint = isNothingLeft
            ? LocalizationService.GetMapSectionHint(language, namesSections: offers.Count > 0)
            : null;
    }
}

/// <summary>One section chip of the map's drawer.</summary>
public sealed class MapSectionChip : MapSectionStateBase
{
    private string _label = string.Empty;
    private int _count;
    private bool _isSelected;

    public MapSectionChip(LoyaltySection section) => Section = section;

    public LoyaltySection Section { get; }

    public string Label
    {
        get => _label;
        set
        {
            if (Set(ref _label, value)) Notify(nameof(AccessibleName));
        }
    }

    /// <summary>How many quests of the section have an unfinished map objective.</summary>
    public int Count
    {
        get => _count;
        set
        {
            if (!Set(ref _count, value)) return;
            Notify(nameof(IsEmpty));
            Notify(nameof(AccessibleName));
        }
    }

    /// <summary>Draws the chip dimmed. It still works, because the selection holds for every map.</summary>
    public bool IsEmpty => Count == 0;

    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }

    /// <summary>What a screen reader says for the chip.</summary>
    public string AccessibleName => $"{Label} {Count}";

    public string AutomationId => AutomationIdOf(Section);

    /// <summary>The automation id of a section's chip, for the end-to-end tests.</summary>
    public static string AutomationIdOf(LoyaltySection section) => $"MapSection_{section}";
}

/// <summary>A section that the hint names, as the text of the button that adds it.</summary>
public sealed record MapSectionOffer(LoyaltySection Section, string Text)
{
    public string AutomationId => AutomationIdOf(Section);

    /// <summary>The automation id of the button that adds a section, for the end-to-end tests.</summary>
    public static string AutomationIdOf(LoyaltySection section) => $"MapSectionAdd_{section}";
}

/// <summary>The change notification of the types above.</summary>
public abstract class MapSectionStateBase : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void Notify(string propertyName)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string propertyName = "")
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Notify(propertyName);
        return true;
    }
}
