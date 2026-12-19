# TUTORIAL 2: SETTING UP L'ADJOINT 27

Test version v249 · Football Manager 27 versions 27.1.1 and 27.2.0 · Windows

Everything is set in Adjoint 27 - Reglages.exe, in the game folder. Start the game at least once with the mod first.

## The window

- On the left, the list of pages: Training, Calendar, Ratings, Columns and badges, Tactics, Colours, Status and keys, Credits. Each setting sits in a card; "More details" opens the rest of a note.
- Search (top right): type a word, for example "goalkeeper", "calendar" or "f9". Accents and capitals are ignored. Settings found are highlighted, and a counter shows on each page concerned. Esc clears the search.
- Bottom left: "Everything is applied" (green) or "N changes to apply" (orange). Nothing is written until you click Apply.
- Game folder, theme (Light, Dark, Same as Windows) and language (Français / English).
- Bottom: "Apply" (saves your choices), "Recommended values", "Open folder", "Close".
- With the game running, changes are picked up within a few seconds.

## "Training" page

- Automatic training on: unticked at first. Untick it at the end of the season.
- First team and Second team (B / reserve): Match (follows fixtures), Physical, Semi-pro (season or pre-season), Pre-season (week 1, week 2, weeks 3 to 6) or Off
- Youth (U18 to U23): Youth, Youth: my schedule, Physical, Semi-pro, Pre-season or Off. All youth teams follow the same choice.

What the choices do:

- Match: the schedule depends on the last match of the previous week and the match days of the week. Three matches or more with no suitable schedule: full rest. Case not covered: nothing is set.
- Physical, Semi-pro, Pre-season, Youth: always the same schedule. In pre-season, move from one week to the next yourself, then go back to "Match" (or use the chained pre-season below).
- Off: the mod does not touch that team.

The SEMI PRO and SEMI PRO PREPA schedules and the three pre-season ones are installed with the package. For "Youth: my schedule", create in the game a schedule named exactly MON YOUTH.

Style of match weeks (chosen separately for the first team and for the second team + youth):

- Belle fiche (Meta + Efficiency): numbered schedules
- Dev Meta (Full Dev v2): same numbers, names starting with DEV

It only applies to teams set to "Match".

Chained pre-season (first team): tick it and give the start (DD/MM/YYYY). The mod sets WEEK 1, WEEK 2, then WEEKS 3-6 for the remaining weeks (six weeks in all), then the chosen style takes over again. A start on a Sunday opens the following week. The start is set by hand (no detection). If fatigue is high, move it back by a week.

- Guard (off at first): keeps the style schedule if a match falls on a day the pre-season does not plan (WEEK 1 and WEEK 2: no match; WEEKS 3-6: Wednesday and Sunday).
- If one of the three schedules is missing from the schedules folder, the window says so.

Check after sending: the mod reads the weeks back and sends a missing schedule again (twice at most). It is not a lock: you stay in control.

⚠️ Save your game to keep the schedules.

Schedules are in Documents\Sports Interactive\Football Manager 27\schedules.

## "Calendar" page

To make a team follow a given schedule between two in-game dates, whatever style is chosen in "Training".

1. Click the first day of the phase in the calendar, then the last: the dates fill in (‹ › arrows to change month). The coloured bands show the phases already set, one colour per team.
2. Choose the career, the team and the schedule. The style (Dev Meta or Belle fiche) only applies to "match weeks".
3. Type the dates as digits only (DD/MM/YYYY, end included), then Add.
4. Click a phase in the list to replace or remove it. "Clear the chosen career's phases" and "Clear everything" empty the list.

Good to know:

- A phase applies to the Monday-to-Sunday weeks it touches (a start on a Sunday opens the following week).
- Two phases of the same team cannot overlap.
- A first-team phase takes precedence over the chained pre-season; a warning says so.
- With no phase, nothing changes. Automatic training must be on and the team must not be set to "Off".
- The schedules named must exist in the game's schedules folder.
- Phases are written in fm27_calendrier.txt (BepInEx\config folder).

## "Ratings" page

- View: NA (rating out of 20), GEN (rating out of 99) or Off
- Rating engine: "HG22 (5 Dec test) + Purity (recommended)" or "HG22 (old test) + Purity + CAIOGRACO"
- Goalkeepers: "FM Match Lab (recommended)" or "Legacy"
- Calculate ratings automatically: unticked, the calculation only starts with F9
- Frequency: every week, every 2 weeks, every month, every 3 months, every 6 months or every year (game time)
- Day (in-game date): the day the calculation comes back
- Wait before starting: 5 to 60 seconds
- Quiet calculation: slows down while you use the mouse or keyboard; unticked, it is really off (full speed)

During a calculation, this page shows a progress bar, the step, the time left and the end time (also in the window title, visible from anywhere).

The calculation also starts on the first launch, on another career, or if the game date goes back.

💡 Large database or fast simulation? Switch to "every month": one calculation can take 6 to 11 minutes.

Squad refreshed every day (off at first): each in-game day, when the game is idle, your first team's ratings are read again and merged into the last full calculation, without recalculating everything. RG ranks are recalculated.

- Refresh my squad's ratings every in-game day
- League refreshed: every week, every day (slower), only with the full calculation, or manually (Shift+F9 in the game)
- Full calculation forced after: 2 to 12 weeks
- Also refresh the club's other teams (reserve, youth)
- Squad condition (%) column

A first full calculation is required beforehand (F9 or automatic). Changing career or calculation settings needs a new one.

In the game: Shift+F9 refreshes the league at once, whatever the choice above; Ctrl+F9 refreshes condition at once, even during a full calculation.

## "Columns and badges" page

- Pick the columns: Rating (NA or GEN), Potential (MMAX / POT), Rank (RG)
- Column titles: French (NA, GEN, RG) or English (CUR, OVR, RNK; POT does not change), applied at the next game start
- "Add the columns to player tables automatically"
- "Colour the cells of these columns"
- Quick preview on hover and badges on the player profile: each can be switched on or off, with Rating, Potential and Rank

An unticked column is removed. Ticked again, it comes back next to the others; if not, press F11.

COND column: your squad's condition (%), from 0 to 100. Add it from the game's column menu (category "L'Adjoint 27"), after ticking the condition box on the "Ratings" page. It only shows your squad and moves like the game's columns.

## "Tactics" page

Players on the pitch and the substitutes box are set separately: show or not, rating, rank.

If a "Show" box was unticked when the game started, ticking it again only works at the next start.

## "Colours" page

- NA: the colour depends on the player's percentile (99 = in the best 1%)
- GEN: colours by rating range
- RG: default thresholds S 95, A 85, B 60, C 35, D 15 (percentiles in the league), E below
- NA → GEN conversion: the match between the two scales
- "Restore default colours" to undo your tries

## "Status and keys" page

- F9: start or stop the rating calculation (Shift+F9: league; Ctrl+F9: condition)
- F11: add our columns to the table on screen
- "Do not show the BepInEx window": the black window no longer opens (the log is still written)
- You can read the last calculation, the next one, the number of players rated and the schedules prepared for the second team and youth
- "Refresh" and "Open the game log"
- "Prepare a diagnostic report…": prepares a zip on your computer, names and paths masked. You see its content before saving it, and nothing is sent: you attach it to your message yourself.

## Holiday keys ("Status and keys" page)

- The box that turns them on, then the keys for each length (AltGr = right Alt)
- Transfer offers: refused at first; or at asking price, or all accepted
- Listed players only, current tactics, team selection: your choice
- The keys never apply for a job
- Two presses: the first shows the return date, the second leaves; nothing leaves on a match day

## Small problems

- No columns: check the View is not "Off", then press F11 on a player table.
- No ratings: open a list of players, press F9, wait, then look at "Status and keys".
- No schedule set: training ticked? "Apply" clicked? Team not set to "Off"?
- Calendar has no effect: is automatic training ticked? Are the dates the game's? Does the schedule exist in the schedules folder?
- Schedules missing, "no saves created" for a tactic: Windows may be blocking Documents; the game and L'Adjoint then use C:\Users\<you>\Sports Interactive\Football Manager 27 (your tactics must be there).
- A youngster passes their POT: normal for about 1 player in 10.
- Reset: "Recommended values" (it does not change training or colours), then "Apply".
