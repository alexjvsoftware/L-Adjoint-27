# TUTORIAL 1: USING L'ADJOINT 27

Test version (v249) · Football Manager 27 versions 27.1.1 and 27.2.0 · Windows

L'Adjoint 27 adds player ratings inside the game and can set training schedules for you. Unofficial mod, not affiliated with Sports Interactive or SEGA.

## Before you install

- This is a test version: it has not been tried on a fresh Steam or Epic installation.
- Only tried with the game set to French.
- Copy your saves somewhere safe: Documents\Sports Interactive\Football Manager 27\games
- The game's licence agreement restricts mods: you install at your own risk.
- Internet is required on the first launch.

## Install

1. Close the game.
2. Run Installer_Adjoint_27.exe, check the game folder, click "Install". (Other way: extract Adjoint_27.zip and run Installer.cmd, in French: type o for yes.)
3. Windows may warn "unknown publisher" because the file is not signed: check you took it from the official page.
4. Start the game. The first time, a black window opens while it prepares: do not close it. It takes a long time (about 3 minutes on a laptop, frozen screen), that is normal, only once. It disappears once the mod is loaded.

Other mods? An existing BepInEx 6 (IL2CPP) is kept and only L'Adjoint is added (not tried with other mods yet). Any other kind of loader: nothing is installed.

An antivirus may flag the loader (winhttp.dll): do not add an exception without checking for yourself.

Windows blocks Documents for the game ("Controlled folder access")? FM then uses C:\Users\<you>\Sports Interactive\Football Manager 27: L'Adjoint detects it at launch and copies the missing schedules there, without overwriting anything. Your tactics and saves must then be there too.

## First steps

1. Load or create a save.
2. Open a list of players (your squad, for example).
3. Wait, or press F9 to start the rating calculation (F9 again stops it).

The calculation takes a while, especially on a large database. Meanwhile the settings window ("Ratings" page and window title) shows %, time left and end time; better not to play. It slows itself down while you use the mouse or keyboard ("Quiet calculation", adjustable: unticked, it runs at full speed). After that it runs again every in-game week (adjustable).

- Shift+F9: refresh the league at once (with "Squad refreshed every day" on)
- Ctrl+F9: refresh condition (COND column) at once, even during a calculation

## The ratings

- NA: current level out of 20 (or GEN out of 99, your choice)
- POT: potential (goalkeepers have none). Needs a career created with the game's built-in editor option on (free), otherwise it stays empty.
  Since v248, it is the level the player will not pass, 9 times out of 10, at their career peak, from their age and remaining potential. About 1 player in 10 still passes it (playing time, injuries, chance): that is intended. For a youngster it aims at the career peak, not next season: over 2 or 3 years it looks generous. Past 30, POT = NA most of the time.
- RG: rank from S to E, the player's level compared with their league. Compared with players in the same position when there are at least 30 of them, otherwise with the whole league.

## Where to see them

- Player tables: the NA, POT and RG columns are added automatically. If some are missing, press F11 on the table. They move with the mouse and keep their place.
- Quick preview: hover over a player.
- Player profile: badges show the ratings (not on the transfer offer and contract screens).
- Tactics view: on the players on the pitch and in the substitutes box.

## Automatic training (off at first)

1. Open Adjoint 27 - Reglages.exe, in the game folder, and pick English in the language list at the top.
2. Training tab: tick "Automatic training on".
3. Click "Apply".

The mod then sets the schedules for the current week and the next one: based on fixtures for the first and second teams, a youth schedule for youth teams.

⚠️ The second team is managed too: set it to "Off" if you want to handle it yourself.

⚠️ Save your game to keep the schedules. Untick at the end of the season.

To go further (details in Tutorial 2):

- Style of match weeks: Belle fiche (Meta + Efficiency) or Dev Meta (Full Dev v2)
- Chained pre-season: WEEK 1, WEEK 2, then WEEKS 3-6 over six weeks for the first team
- Calendar: a given schedule for a team between two in-game dates
- Squad refreshed every day, and the COND column (condition in %)

## Updating

Close the game and run the new version's installer: settings and ratings are kept.

## Holiday keys (off at first)

Settings window, "Status and keys" page: tick "Go on holiday with keyboard keys", then "Apply".

- Ctrl+F12: until the next match; Ctrl+Shift+F12: one month; Ctrl+Alt+F12: one week (you can change them)
- Press twice: the first press shows the return date, the second one leaves
- Nothing leaves on a match day

⚠️ The game moves on: copy your save before the first try.

## Removing the mod

With the game closed, double-click Retirer.cmd. Your saves are not touched. Your settings and ratings are kept. Schedules added by the installer are removed, except those you changed.

## Good to know

- With attribute masking on, the rating of a poorly known player is approximate.
- POT uses values the game stores but does not show.
- Short freezes (1 to 2 s) can still happen, mostly at launch.
- During a full calculation, the game's message panel may stay empty (not fixed yet).
- After a game update, the launch may be long, and the mod may stop working.

## A problem?

Report it under the Discord post with:

- what you were doing when it happened
- a screenshot
- the files BepInEx\LogOutput.log and BepInEx\ErrorLog.log (game folder)

Read these logs before sending them: they may contain your Windows account name and player names from your save.

Please do not repost the package elsewhere.

## Credits

fredGob (FMDataDisplay), LaurMods (Save My Time), HarvestGreen22, Purity, CAIOGRACO, Sem Hiel (fm27-trainer), AlexJeuVideal (training schedules), RocknRolla (ideas). Details in NOTICE.txt.
