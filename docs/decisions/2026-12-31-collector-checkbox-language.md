# Change Proposal: Keep the Collector checkbox in the current language

## Problem

The checkbox "Include prerequisites" on the Collector tab keeps its old label and
its old tooltip after a language change on another tab (issue #74). The rest of
the texts that the tab localizes shows the new language. A player who changes the
language on the Quests tab and returns sees two languages side by side. This lasts
until the next language change on the Collector tab or a restart.

The app keeps one instance of each page. `CollectorPage` drops its service events
when the user leaves the tab, so it does not hear `LanguageChanged`. On the
return, `CollectorPage_Loaded` subscribes again and calls `ReloadItems`. That
builds the items, the stats line and the unlock panel again, but only
`ApplyLocalizedTexts` writes the checkbox, and the return does not call it.

The return also keeps the old item data after a database update while another tab
shows. The page misses `DataRefreshed` too, and `ReloadItems` does not read the
item data again. The list then leaves out new items, and changed items keep their
old names.

## Goals

- The Collector tab shows one language after a change on any tab.
- The Collector tab shows the current item data after a database update, whichever
  tab was open.

## Non-Goals

- Localizing the texts of the tab that are English in every language, such as the
  column headers. `feature-kappa-collector-1-1.md` leaves them out.
- Changing when the page subscribes to its events.

## Requirements

- R1: After a language change on another tab, a return to the Collector tab shows
  the label of the checkbox in the new language.
- R2: The same is true for the tooltip of the checkbox.
- R3: The return does not change whether the checkbox is checked.
- R4: After a database update while another tab shows, a return to the Collector tab
  shows the current items and names.

## Decisions

- **D1: The return to the tab writes the texts again.** The page could also keep
  its `LanguageChanged` subscription while another tab shows. It would then build
  its items again for a tab that nobody sees, and the return builds them anyway.
  `QuestListPage_Loaded` already writes its texts on the return. Revisit when the
  pages stop dropping their events.
- **D2: The return and the database event share one reload.** Both run
  `CollectorPage.ReloadFromDatabase`, which reads the item data and then calls
  `ReloadItems`. The quest page does the same with
  `QuestListPage.ReloadFromDatabase`. `ReloadItems` could also read the item data
  itself. But it also runs on a change of the language, the progress or the
  checkbox, and none of these changes the item data. Revisit when the pages stop
  dropping their events.
