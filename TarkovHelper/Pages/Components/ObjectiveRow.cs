using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TarkovHelper.Services;

namespace TarkovHelper.Pages.Components;

/// <summary>
/// One objective of the quest detail pane: a checkbox, the "Optional" badge where the wiki marks
/// the objective so, and the text. The text wraps at the width that the row gets. The row owns the
/// line through its text, because the pane is not built again when the player checks an objective.
/// The page used to look for the text among the checkbox's siblings, which held only for one
/// arrangement of them.
/// </summary>
public sealed class ObjectiveRow : DockPanel
{
    private static readonly Color OptionalColor = Color.FromRgb(255, 193, 7);

    private readonly TextBlock _text;

    /// <param name="objective">The objective as the data has it, in wiki markup.</param>
    /// <param name="isCompleted">Whether the player has already checked it.</param>
    /// <param name="optionalLabel">The word on the badge, in the app's language.</param>
    public ObjectiveRow(
        string objective, bool isCompleted, string optionalLabel, Brush textBrush, Brush linkBrush)
    {
        Margin = new Thickness(0, 2, 0, 2);

        var checkBox = new CheckBox
        {
            IsChecked = isCompleted,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 2, 8, 0),
        };
        SetDock(checkBox, Dock.Left);
        Children.Add(checkBox);

        if (WikiMarkupHelper.IsOptional(objective))
        {
            var badge = OptionalBadge(optionalLabel);
            SetDock(badge, Dock.Left);
            Children.Add(badge);
        }

        // Added last, so it fills the rest of the row.
        _text = WikiMarkupHelper.CreateRichTextBlockWithoutBullet(
            WikiMarkupHelper.RemoveOptionalMarker(objective), textBrush, linkBrush);
        Children.Add(_text);

        ShowCompleted(isCompleted);
        checkBox.Checked += (_, _) => OnCheckedChanged(true);
        checkBox.Unchecked += (_, _) => OnCheckedChanged(false);
    }

    /// <summary>Raised after the player checks or unchecks the objective, with the new state.</summary>
    public event EventHandler<bool>? CompletedChanged;

    private void OnCheckedChanged(bool isCompleted)
    {
        ShowCompleted(isCompleted);
        CompletedChanged?.Invoke(this, isCompleted);
    }

    private void ShowCompleted(bool isCompleted)
    {
        _text.TextDecorations = isCompleted ? TextDecorations.Strikethrough : null;
        _text.Opacity = isCompleted ? 0.6 : 1.0;
    }

    private static Border OptionalBadge(string label)
    {
        var text = new TextBlock
        {
            Text = label,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(OptionalColor),
        };
        // A live reference, as the text of the row has: the badge follows the font size setting.
        text.SetResourceReference(TextBlock.FontSizeProperty, "FontSizeTiny");

        return new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(60, OptionalColor.R, OptionalColor.G, OptionalColor.B)),
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(6, 2, 6, 2),
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Top,
            Child = text,
        };
    }
}
