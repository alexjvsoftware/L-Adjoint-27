# TUTORIAL 2: SETTING UP L'ADJOINT 27

Everything is set in Adjoint 27 - Reglages.exe, in the game folder. Start the game at least once with the mod first.

- Top: "Game folder", "Theme", "Language / Langue" (Français / English).
- Bottom: "Apply" (saves your choices), "Recommended values", "Open folder", "Close".
- With the game running, changes are picked up within a few seconds.

## "ratings" tab

- View: NA (rating out of 20), GEN (rating out of 99) or Off
- Rating engine: "HG22 + Purity + CAIOGRACO (recommended)" or "HG22 + Purity (v1 reference)"
- Goalkeepers: "FM Match Lab (recommended)" or "Legacy"
- Calculate ratings automatically: unticked, the calculation only starts with F9
- Frequency: every week, every 2 weeks, every month, every 3 months, every 6 months or every year (game time)
- Day (in-game date): the day the calculation comes back
- Wait before starting: 5 to 60 seconds
- Quiet calculation: slows down while you use the mouse or keyboard

The calculation also starts on the first launch, on another career, or if the game date goes back.

💡 Large database or fast simulation? Switch to "every month": one calculation can take 6 to 11 minutes.

## "training" tab

- Automatic training on: unticked at first. Untick it at the end of the season.
- First team and Second team (B / reserve): Match (follows fixtures), Physical, Semi-pro or Off
- Youth (U18 to U23): Youth, Physical, Semi-pro or Off. All youth teams follow the same choice.

What the choices do:

- Match: the schedule depends on the last match of the previous week and the match days of the week. Three matches or more with no suitable schedule: full rest. Case not covered: nothing is set.
- Physical, Semi-pro, Youth: always the same schedule.
- Off: the mod does not touch that team.

Semi-pro: the SEMI PRO schedule is installed with the package. If you use your own, keep that exact name.

Check after sending: the mod reads the weeks back and sends a missing schedule again (twice at most). It is not a lock: you stay in control.

⚠️ Save your game to keep the schedules.

Schedules are in Documents\Sports Interactive\Football Manager 27\schedules.

## "columns and badges" tab

- Pick the columns: Rating (NA or GEN), Potential (MMAX / POT), Rank (RG)
- "Add the columns to player tables automatically"
- "Colour the cells of these columns"
- Quick preview on hover and badges on the player profile: each can be switched on or off, with Rating, Potential and Rank

An unticked column is removed. Ticked again, it comes back next to the others; if not, press F11.

## "tactics" tab

Players on the pitch and the substitutes box are set separately: show or not, rating, rank.

If a "Show" box was unticked when the game started, ticking it again only works at the next start.

## "colours" tab

- NA: the colour depends on the player's percentile (99 = in the best 1%)
- GEN: colours by rating range
- RG: default thresholds S 95, A 85, B 60, C 35, D 15 (percentiles in the league), E below
- NA → GEN conversion: the match between the two scales
- "Restore default colours" to undo your tries

## "status and keys" tab

- F9: start or stop the rating calculation
- F11: add our columns to the table on screen
- "Do not show the BepInEx window": the black window no longer opens (the log is still written)
- You can read the last calculation, the next one, the number of players rated and the schedules prepared for the second team and youth
- "Refresh" and "Open the game log"

## Small problems

- No columns: check the View is not "Off", then press F11 on a player table.
- No ratings: open a list of players, press F9, wait, then look at "Status and keys".
- No schedule set: training ticked? "Apply" clicked? Team not set to "Off"?
- Reset: "Recommended values" (it does not change training or colours), then "Apply".
