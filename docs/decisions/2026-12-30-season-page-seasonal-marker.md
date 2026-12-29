# Change Proposal: Recognize the season page link that marks a seasonal quest

## Problem

A data refresh stops before it writes the database (issue #71). The JSON API has
no record for the quests of a season. The refresh therefore reads a mark on the
wiki page: the link in the Requirements line "Must be playing in the ...".
`WikiQuestService.ExtractIsSeasonal` accepts a link target that starts with
`Seasons#`, and the target `PvP Season`.

The wiki now has a page for each season, and the link names that page:

| Date | Line on the wiki page |
|---|---|
| Before | `* Must be playing in the [[Seasons#Season 1: KORD BREACH\|Seasonal mode]].` |
| 2026-12-30 | `* Must be playing in the [[Season 2: UNTAR Control\|Seasonal mode]].` |

Three quest pages carry the new line: "Lay the Cable", "Peace Begins with Me"
and "Rerouting...". The parser recognizes none of them. The guard
`RefreshGuards.AssertSeasonalMarkerStillMatches` then stops the run, as it
should. The published data and the installed apps are not affected, but no new
data can be published.

## Goals

- A refresh runs to the end with the wiki pages of today.
- The quests of Season 2 are in the refreshed database.
- The quests of the next season need no change here, when their link has the same
  form.

## Non-Goals

- Publishing new data. That is a separate change with its own review of the
  comparison report.
- Raising the 25% limit of the guard. The guard found this change.
- Bringing back the quests of Season 1. Their pages have the new link form too,
  but the wiki lists them as historical content, and the refresh excludes that
  category (`2026-12-26-quest-data-refresh-1-3.md`).

## Requirements

- R1: A page is seasonal when the link of its line "Must be playing in the ..."
  has a target of the form `Season <number>: <name>`.
- R2: The two earlier link forms still mark a page as seasonal. In all three
  forms, an underscore counts as a space, and a colon before the target does not
  count. MediaWiki reads such links as the same page.
- R3: A page that mentions or links a season anywhere else is not seasonal.
- R4: A page with the new link form and no game record becomes a quest without a
  game ID.
- R5: The guard still stops a run when more than 25% of the pages that mention a
  seasonal mode do not match. Three things in the Requirements section count as
  such a mention:
  - the words "seasonal mode"
  - the sentence "Must be playing in the ...", with any target
  - a link whose target or text names a season

## Decisions

- **D1: The parser matches the form of the link target, not the name of the
  season.** A list of season names would need a change for each season. Any target
  that starts with "Season" would also accept a page about something else. Revisit
  when the wiki names a season page in another way. The guard reports that case
  while the line keeps one of the three mentions in R5.
- **D2: The guard's loose check does not depend on the form of the link.**
  `WikiQuestService.MentionsSeasonalMode` looks for the three mentions in R5. A
  list of known link forms would miss the next new form, and the quests of that
  season would leave the data without a message. The cost is that a page which
  links a season for another reason counts as a mismatch. That stops a run only
  above the limit, and a person then reads the message. The message names up to
  ten of the pages and says that a link can have another reason.

## Risks

- A person edits the wiki by hand. A new wording still stops the refresh until
  someone updates the parser, while the line keeps one of the three mentions in
  R5. This is intended: the alternative is that quests leave the app without a
  message. A line that keeps none of them is not noticed.
