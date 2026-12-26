using System.Windows;
using System.Windows.Controls;

namespace TarkovHelper.Pages
{
    /// <summary>
    /// The container style of a quest list row: a section header's container takes no focus of its
    /// own, which is what keeps a click and the arrow keys from selecting it.
    /// </summary>
    public sealed class QuestRowStyleSelector : StyleSelector
    {
        public Style? QuestStyle { get; set; }
        public Style? SectionHeaderStyle { get; set; }

        public override Style? SelectStyle(object item, DependencyObject container)
            => item is QuestSectionHeader ? SectionHeaderStyle : QuestStyle;
    }
}
