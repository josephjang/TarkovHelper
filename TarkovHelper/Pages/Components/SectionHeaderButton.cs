using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;

namespace TarkovHelper.Pages.Components;

/// <summary>
/// The button inside a section header row of the quest list. A plain Button that also tells UI
/// Automation whether its section is expanded, so a screen reader announces "expanded" or
/// "collapsed" and can change it. A ToggleButton was not used: it reports "pressed", which says
/// nothing about the rows below it.
/// </summary>
public sealed class SectionHeaderButton : Button
{
    public static readonly DependencyProperty IsExpandedProperty = DependencyProperty.Register(
        nameof(IsExpanded), typeof(bool), typeof(SectionHeaderButton), new PropertyMetadata(true));

    /// <summary>
    /// Whether the section's rows are shown. Bound to the row, never written here: a click
    /// changes the page's collapsed set, and the rebuilt row carries the new state.
    /// </summary>
    public bool IsExpanded
    {
        get => (bool)GetValue(IsExpandedProperty);
        set => SetValue(IsExpandedProperty, value);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer : ButtonAutomationPeer, IExpandCollapseProvider
    {
        public Peer(SectionHeaderButton owner) : base(owner) { }

        private SectionHeaderButton Header => (SectionHeaderButton)Owner;

        public override object GetPattern(PatternInterface patternInterface)
            => patternInterface == PatternInterface.ExpandCollapse ? this : base.GetPattern(patternInterface);

        public ExpandCollapseState ExpandCollapseState
            => Header.IsExpanded ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

        public void Expand()
        {
            if (!Header.IsExpanded) Click();
        }

        public void Collapse()
        {
            if (Header.IsExpanded) Click();
        }

        private void Click() => ((IInvokeProvider)this).Invoke();
    }
}
