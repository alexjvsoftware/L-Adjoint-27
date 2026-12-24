# TUTORIAL 2: SETTING UP L'ADJOINT 27

Test version v255 · Football Manager 27 version 27.2.0 · Windows

Everything is set in Adjoint 27 - Reglages.exe, in the game folder. On the first start, choose the language (Français / English), then three questions prepare your settings ("Skip" is possible).

## The window

- At the top: the game folder ("Change"), the "New version" link when there is one, and the search: type a word, for example "goalkeeper", "calendar" or "f9". Accents and capitals are ignored. Settings found are highlighted, and a counter shows on each page concerned. Esc clears the search.
- On the left, the pages: Training, Calendar, Ratings, RNK thresholds, In-game display, Colours, Team strength, Status and keys, Credits. Below them: the theme (Same as Windows, Light, Dark) and the language (Français / English).
- At the bottom: "Everything is applied" (green) or the number of changes to apply, then Close and Apply. Nothing is written until you click Apply.
- With the game running, changes are picked up within a few seconds.

## "Training" page

The settings on this page are those of the career loaded in the game (its name is shown): each career keeps its own.

- Automatic training: untick it at the end of the season.
- This week: for each team, the schedule of the current and next week, why (style, pre-season, setting…) and the state ("Checked", "Set, unchecked"…), live. Game closed: the last known state.
- First team and Second team (B / reserve): Match (follows fixtures), Physical, Semi-pro (season or pre-season), Pre-season (week 1, week 2, weeks 3 to 6) or Off
- Youth (U18 to U23): Youth, Youth: my schedule, Physical, Semi-pro, Pre-season or Off. All youth teams follow the same choice.

What the choices do:

- Match: the schedule depends on the last match of the previous week and the match days of the week. Three matches or more with no suitable schedule: full rest. Case not covered: nothing is set.
- Physical, Semi-pro, Pre-season, Youth: always the same schedule.
- Off: the mod does not touch that team.

The SEMI PRO and SEMI PRO PREPA schedules and the three pre-season ones (PREP … AJV) are installed with the package. For "Youth: my schedule", create in the game a schedule named exactly MON YOUTH.

Style of match weeks (chosen separately for the first team and for the second team + youth):

- Maximum progress: "Belle fiche" schedules, numbered
- Progress + winning: same numbers, names starting with DEV

It only applies to teams set to "Match".

Pre-season (first team):

- Automatic pre-season for the first team: the mod sets week 1, week 2, then weeks 3 to 6, timed on the first team's first competitive match read in the game (it starts after the squad holiday, at most six weeks before that match). With five weeks, week 2 is skipped; with four or fewer, only weeks 3 to 6. From the week of the first competitive match, the chosen style takes over again. Semi-pro: SEMI PRO PREPA.
- Start by hand (optional): a DD/MM/YYYY date always wins over the automatic pre-season. A date too old blocks the automatic one (red message): empty it to go back to automatic. A start on a Sunday opens the following week. Fatigue is not taken into account: if it is high, move the start back.
- Guard (off at first): keeps the style schedule if a match falls on a day the pre-season does not plan (weeks 1 and 2: no match; weeks 3 to 6: Wednesday and Sunday).
- If one of the three schedules is missing from the schedules folder, the window says so.

Check after sending: the mod checks the weeks set and sends a missing schedule again (twice at most). It is not a lock: you stay in control. Pre-season, semi-pro and your own schedules are confirmed by their name, read in the game's calendar.

After a save is loaded, the mod waits until it recognises the career (12 to 90 seconds) before setting a schedule.

⚠️ Save your game to keep the schedules.

Schedules are in Documents\Sports Interactive\Football Manager 27\schedules.

## "Calendar" page

To make a team follow a given schedule between two in-game dates, whatever style is chosen in "Training".

1. At the top, the season strip: one line per team, each phase as a named block, the game date.
2. Choose the team, then click (or drag) from the first to the last day in the two months shown. Dates can also be typed (DD/MM/YYYY, end included).
3. Choose the schedule (and the style for "match weeks"), then "Add the phase", then "Apply".
4. A phase set is a named bar: a click opens it to edit it ("Save the changes") or remove it. "Clear the chosen career's phases" and "Clear everything" empty the list.

Keyboard: arrows, Enter, Page Up/Down, Home (game date), Esc.

Good to know:

- A phase applies to the Monday-to-Sunday weeks it touches: the days added are hatched.
- Two phases of the same team cannot overlap.
- A first-team phase takes precedence over the pre-season (hatched too); a warning says so.
- With no phase, nothing changes. Automatic training must be on and the team must not be set to "Off".
- The schedules named must exist in the game's schedules folder.
- Phases are written in fm27_calendrier.txt (BepInEx\config folder).

## "Ratings" page

- Running calculation: progress bar, time left and end time (also in the window title).
- View: NA (rating out of 20), GEN (rating out of 99) or Off
- Rating engine: "HG22 (5 Dec test) + Purity (recommended)" or "HG22 (old test) + Purity + CAIOGRACO"
- Goalkeepers: "FM Match Lab (recommended)" or "Legacy"
- Calculate ratings automatically: unticked, the calculation only starts with F9
- Frequency: every week, every 2 weeks, every month, every 3 months, every 6 months or every year (game time)
- Day (in-game date): the day the calculation comes back
- Wait before starting: 5 to 60 seconds
- Quiet calculation: slows down while you use the mouse or keyboard; unticked, it is really off (full speed)

The calculation also starts on the first launch, on another career, or if the game date goes back.

💡 Large database or fast simulation? Switch to "every month": one calculation can take 6 to 11 minutes.

Squad refreshed every day (off at first): each in-game day, when the game is idle, your first team's ratings are read again and merged into the last full calculation, without recalculating everything. RG ranks are recalculated.

- Refresh my squad's ratings every in-game day
- League refreshed: every week, every day (slower), only with the full calculation, or manually (Shift+F9 in the game)
- Full calculation forced after: 2 to 12 weeks
- Also refresh the club's other teams (reserve, youth)
- Squad condition (%) column

A first full calculation is required beforehand (F9 or automatic). Changing career or calculation settings needs a new one.

## "RNK thresholds" page

RG compares each player with the players of their league who have the same best position (a position with fewer than 30 players is compared with its neighbours).

- Your league's RNK thresholds: the NA needed, position by position, for each letter (S, A, B, C, D), in the first team's league.
- First team level by position: average RG, best RG and average NA of your players at each position. A position at C or below is the first to strengthen.
- Players placed at another position: choose a club player (first team, second team, youth; outfield players) and the position he plays. He is ranked among the players of that position without changing the others' RG. Box "Also recalculate the rating, CUR and POT at the chosen position" ticked by default. The list fills after the first full calculation.

These thresholds are for the first team's league: for a second-team, youth or other-league player, compare their NA.

## "In-game display" page

- Columns in tables: Rating (NA or GEN), Potential (MMAX / POT), Rank (RG)
- Column titles: French (NA, GEN, RG) or English (CUR, OVR, RNK; POT does not change), applied at the next game start
- "Add the columns to player tables automatically"; "Colour the cells of these columns"
- Quick preview and Player profile (badges): each can be switched on or off, with Rating, Potential and Rank
- Tactics screen: for the players on the pitch and the substitutes box, show or not the rating and the rank

An unticked column is removed. Ticked again, it comes back next to the others; if not, press F11. If a "Show" box was unticked when the game started, ticking it again only works at the next start.

COND column: your squad's condition (%), from 0 to 100. Add it from the game's column menu (category "L'Adjoint 27"), after ticking the condition box on the "Ratings" page. It only shows your squad and moves like the game's columns.

Our columns move with the mouse and keep their place at the next start. F11 puts them back at the start.

## "Colours" page

- NA: the colour depends on the player's percentile (99 = in the best 1%)
- GEN: colours by rating range
- RG: default thresholds S 95, A 85, B 60, C 35, D 15 (percentiles), E below
- NA → GEN conversion: the match between the two scales
- "Restore default colours" to undo your tries

## "Team strength" page

The teams of the league of each club team, ranked by the average rating of their best XI (4-3-3, each player where he is worth most), with the substitutes and the XI's age. Your club is highlighted. The ranking appears after the next full calculation, then updates at each one.

## "Status and keys" page

- Need help?: "Copy the help report" (short summary; name, paths and addresses masked; you paste it on Discord yourself) and "Full report (zip)…" (every log, masked, shown before saving). Nothing is sent.
- In-game keys: F9 starts or stops the calculation (Shift+F9: league; Ctrl+F9: condition); "Calculation key": F5 to F9 if F9 is used by another mod; F11 adds our columns to the table on screen.
- Holiday keys (see below)
- BepInEx window (the black console): "Do not show the BepInEx window" (the log is still written)
- Ratings: the last calculation, the next one, the number of players rated; "Refresh" and "Open the game log"
- Folder and default values: "Open the settings folder" and "Recommended values" (default ratings and display; not training or colours; then "Apply")
- Updates: "Look for a new version when opening" (a single request to GitHub; the game itself never connects)

## Holiday keys ("Status and keys" page)

- The box that turns them on, then the keys for each length (AltGr = right Alt)
- Transfer offers: refused at first; or at asking price, or all accepted
- Listed players only, current tactics, team selection: your choice
- The keys never apply for a job
- Two presses: the first shows the return date, the second leaves; nothing leaves on a match day

## Small problems

- No columns: check the View is not "Off", then press F11 on a player table.
- No ratings: press F9, wait, then look at the "Ratings" page.
- F9 does nothing, or also starts another mod: set "Calculation key" to F5 to F8.
- No schedule set: training ticked? "Apply" clicked? Team not set to "Off"? Right career loaded? Look at "This week".
- The pre-season does not start: a "Start by hand" date too old blocks the automatic one: empty it.
- Calendar has no effect: is automatic training ticked? Are the dates the game's? Does the schedule exist in the schedules folder?
- Schedules missing, "no saves created" for a tactic: Windows may be blocking Documents; the game and L'Adjoint then use C:\Users\<you>\Sports Interactive\Football Manager 27 (your tactics must be there).
- A youngster passes their POT: normal for about 1 player in 10. Goalkeeper without POT: normal before 22.
- Reset: "Recommended values" (it does not change training or colours), then "Apply".
