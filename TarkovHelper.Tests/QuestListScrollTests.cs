using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using TarkovHelper.Pages;
// The test project also references WinForms (for TarkovDBEditor); disambiguate the colliding types.
using ListBox = System.Windows.Controls.ListBox;

namespace TarkovHelper.Tests;

/// <summary>
/// The scroll to a quest that another tab opens. It waits for a layout pass, and the return to the
/// Quests tab builds every row again before that. A scroll to the old row object finds nothing, and
/// the list then stays at its top without the opened quest on the screen.
/// </summary>
// The case joins an STA thread to lay out the list.
[Collection(SchedulingSensitiveCollection.Name)]
public sealed class QuestListScrollTests
{
    private const int LastQuest = 199;

    [Fact]
    public void A_quest_that_another_tab_opens_is_scrolled_to_although_the_return_builds_new_rows()
    {
        var (rowsAreNew, shown) = StaThread.Run(() =>
        {
            var list = new ListBox { Height = 200, DisplayMemberPath = nameof(QuestViewModel.DisplayName) };
            var page = TestReflection.Uninitialized<QuestListPage>();
            TestReflection.SetPrivateField<DispatcherObject>(page, "_dispatcher", Dispatcher.CurrentDispatcher);
            TestReflection.SetPrivateField(page, "LstQuests", list);

            List<QuestViewModel> ShowNewRows()
            {
                var rows = Enumerable.Range(0, LastQuest + 1)
                    .Select(i => new QuestViewModel { Task = TestTasks.Quest($"id-{i}", $"quest-{i}"), DisplayName = $"{i}" })
                    .ToList();
                TestReflection.SetPrivateField(page, "_allQuestViewModels", rows);
                list.ItemsSource = rows;
                return rows;
            }

            var tab = new ContentControl();
            using var window = MessageOnlyWindow.Create(nameof(QuestListScrollTests), 300, 300);
            window.RootVisual = tab;
            var opened = ShowNewRows()[LastQuest];

            // As NavigateToQuest: the tab shows the page and asks for the quest in one step. Loaded
            // comes later, and the page builds its rows again there.
            var newRows = new List<QuestViewModel>();
            list.Loaded += (_, _) => newRows = ShowNewRows();
            tab.Content = list;
            typeof(QuestListPage)
                .GetMethod("ScrollQuestIntoView", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(page, new object[] { opened });
            var loadedInTheSameStep = newRows.Count > 0;
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

            var container = list.ItemContainerGenerator.ContainerFromItem(newRows[LastQuest]) as FrameworkElement;
            return (!loadedInTheSameStep && newRows.Count > 0, container is { IsLoaded: true });
        });

        Assert.True(rowsAreNew, "the page did not build new rows after the scroll was asked for");
        Assert.True(shown, "the list did not scroll to the opened quest");
    }
}
