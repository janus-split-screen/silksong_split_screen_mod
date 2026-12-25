# Split Screen for Hollow Knight: Silksong

Local co-op for up to four players. Everybody is a real, fully playable Hornet in the same room.
Players share a view that zooms out as they spread out; the screen only splits when that isn't enough.

## Install

Download `silksong-split-screen-installer.zip` from the [newest release](https://github.com/janus-split-screen/silksong_split_screen_mod/releases/latest) and unpack it. Then:

| System | |
| --- | --- |
| Windows | Double click `install_windows.bat`. If Windows warns about an unknown program: *More info*, *Run anyway* |
| macOS | Double click `install_mac.command`. If macOS refuses: *System Settings*, *Privacy & Security*, *Open Anyway* |
| Linux, Steam Deck | Run `bash install_linux.sh` in the unpacked folder |

That's all: the installer finds the game (Steam or GOG), puts [BepInEx 5](https://github.com/BepInEx/BepInEx) and the newest version of
the mod in, backs up your saves once, and on Linux and macOS sets the Steam launch options (it asks you to close Steam for that).
Start the game as usual.

- **Update:** run the installer again.
- **Remove:** `install_windows.bat -Uninstall`, `bash install_mac.command --uninstall` or `bash install_linux.sh --uninstall`.
- **Not found:** the installer asks for the game's folder. It can also be given: `-GameDir "D:\Games\..."` or `--game-dir "..."`.

Your saves: what you do together is saved in player 1's normal save file.

Tried so far: the installer on Linux, Windows and macOS against stand-ins for a game folder, the mod in the real game only on Linux.

## Janus Split Screen

`janus/hk-silksong-split-screen` is a handler for [Janus Split Screen](https://janus-split-screen.org) (1.0.4 or newer): choose the players and launch,
and everybody is in the same game with their own controller.

1. Unpack `hk-silksong-split-screen-janus.zip` from the [newest release](https://github.com/janus-split-screen/silksong_split_screen_mod/releases/latest) into `~/.config/janus/games/`.
   The mod and BepInEx needn't be installed in the game: the handler downloads them, and every new release of the mod by itself at the next launch.
   While the repository is private, that needs GitHub's `gh`, logged in with access to it.
2. It has to be the Linux version of the game: don't force a Proton version in Steam.
3. Set the game's controller setting in Steam to *Disable Steam Input*. Janus says so if it isn't.

- Your Steam install and your real saves are never written. Every profile has its own saves and split screen options; player 1's are used.
  The option *Copy my Steam saves* starts a profile that has none with a copy of yours. There are no Steam achievements in these sessions.
- *Start with* chooses between the last save, a new game and the main menu.
- If your version of Janus supports it (`Game.localJoin`), Start on another controller joins during play.
- Stopping the session from Janus closes the game at once: what happened since the game last saved is lost. *Quit to menu* saves.
- The handler hub has another one for this game, `hollow-knight-silksong`, with a game for every player and a different mod. Both can be installed;
  Janus then uses this one, because it comes first by name. Move the folder `hk-silksong-split-screen` away to have the other one back. They use the same saves of a profile.

Other launchers can use the same arguments: `--ss-players 2`, `--ss-load last` (or `new`, `menu`), `--ss-size 1920x1080`, `--ss-names Ann,Bo`.
Without them nothing changes. With *Player 1 uses keyboard only* one controller fewer is enough.

## Playing

- **Join:** in a room, press Start on a free controller, or use *Add a Player* in the pause menu.
  If player 1 plays on the keyboard, turn on *Player 1 uses keyboard only* to free their controller: three can then play with two controllers.
  Turned off again, player 1 gets a free controller, or the next one somebody gives up.
  Controllers can be plugged in at any time, also while the pause menu is open.
- **Leave:** *Remove Player ...* in the pause menu. Player 1 can't leave. Whoever comes back has the masks and silk they left with, or full health if somebody has rested since.
- Each Hornet's cloak has its own colour: red, blue, green and gold for players 1 to 4. Nothing else about them changes. The colour also shows when they fall into spikes and on the bell beast, which carries the one who asked for the ride. To pick others: *Split Screen Options*, *Player colours*. Everybody has the game's own health and silk display in their corner. Anybody can open the pause menu, the inventory, shops and talk.
- If a controller disconnects the game pauses. Press Start on any free one to take over again.
- **Zoom:** right stick down zooms out, up zooms in, pressing it resets. On the keyboard: `-`, `=` and `0`.
- **Look up and down:** D-pad up and down, while several play. The D-pad also still counts as a direction, so up next to a bench sits down, and up beside a fallen player helps them.
- **Revive:** stand next to a fallen player and hold Up.

## Rules

| Situation | What happens |
| --- | --- |
| Players touch | They pass through each other |
| One reaches an exit or door | They wait there until everybody has come. Jump goes back |
| Players pick different exits | All wait. You move on once you agree |
| One dies | They lie where they fell. Somebody beside them with at least two masks can hold Up to split their masks between the two. If the others leave the room, they take the body along. When something important starts there (a fight, a boss, a memory), the fallen player gets up with one mask. Rosaries are kept |
| Everybody dead | The normal death: back to the bench, with one cocoon for player 1's rosaries |
| Somebody rests at a bench, or you wake from a memory | Everybody is healed, and the dead come back |
| A room locks for a fight | Players stop at the entrance until all have come; Jump goes back. Where the game has no entrance to stop at, the others are brought inside when the gates shut |
| Enemies | Bosses and strong enemies have 50% more health for each player after the first, ordinary ones 25% |
| Cutscenes | One full view; the others step out until it is over. Whoever sets a scene off is the one in it |

Health and silk are separate. Rosaries, shards, items, tools, crests, abilities and the map are shared, and so is the ammunition of tools.

*Split Screen Options* in the pause menu changes the rules for death, locked rooms, tougher enemies and exits, splitting, the dividing line,
automatic zoom, cloak colours and keyboard only. The return time and the keys are in `BepInEx/config/splitscreen.coop.cfg`.

## Known limits

- Crests and tools are the same for everybody, and so is what is left of the tools. Tougher enemies are done by making hits weaker, so a hit takes less than the needle's normal damage.
- The game darkens what is far from Hornet. It does that around player 1 only, so in dark rooms the others may see less of their surroundings.
- Some rooms hold the camera in one place, such as a part of Bone Bottom early in the story. Like alone, players can walk out of the picture there.
- The sand centipedes of a room can hold only one player at a time. Whoever steps on them meanwhile loses a mask and is back on safe ground at once.
- If something that held a player is gone or has forgotten them, they are let go after a few seconds. Should somebody stay stuck anyway, quit to the menu and reload.
- More views cost more: at 1280x720 a frame took 1.3 ms alone, 2.2 ms with four players together and 6.9 ms with four separate views on the test computer.
- Tested by script, not by people playing it through; see below.

## What has been tested

All of it by script with virtual controllers, with two, three or four players. Story progress was set rather than earned, players were put where a
scene or fight begins, and in fights extra hits and healing shortened things. So this shows that things work for several players, not how hard they are.

- **Basics:** a new game, joining, leaving and coming back, lost controllers, the menus (also by player 2), every rule for death and locked rooms, reviving,
  taking a body along, doors, benches, the quick map, bellway travel, shops, conversations, quitting and loading, and the game alone with the mod installed.
- **Rooms:** 536 rooms entered one after the other without errors, and more than a dozen rounds of random play with two, three and four players across several areas.
- **Surroundings:** slides, wind, cold, conveyor currents, water, maggots, spikes and other hazards, sand centipedes, biting traps.
- **Hornet's own things:** all crests, tools and silk skills, changing the crest at a bench, the needolin, memories (everybody gets back the masks and silk they came with).
- **Fights to the end:** Moss Mother, Lace (both), Widow, Sister Splinter, Fourth Chorus, Moorwing, Skull King, Last Judge with the way into the Citadel,
  Cogwork Dancers, Disgraced Chef Lugoli, Phantom with the last parry done by player 1 or player 2, Trobbio, Groal, Clover Dancers, First Sinner, Skarrsinger Karmelita, Crust King Khann, Lost Lace.
- **Starts of fights,** watched in pictures with two or three players: nobody is left standing after the roar or the talk at Moss Mother, Fourth Chorus, Moorwing, Cogwork Dancers, Lace (both), Trobbio,
  Skull King, Last Judge, Sister Splinter, Widow, Clover Dancers, First Sinner, Phantom, Karmelita, Khann and Grand Mother Silk. Not looked at this way: Lugoli, Groal and Lost Lace.
- **Endings:** the first one through to the credits and the main menu with three players; with only player 2 alive at the end, up to where its film starts.
- **Janus:** the handler in a real Janus session on an invisible screen, from launch to playing, with two, three and four controllers made like
  Janus's own: each moves only its own Hornet, a late joiner, the start options, copied saves, kept options. Button presses were
  put in inside the game. Not yet from Janus's own menu, or with real controllers.

Not tested: a whole playthrough; the other endings; the bosses not in the list, such as Nyleth, Crawfather, Pinstress, Broodmother and the Bell Eater; races and
other contests; the ship and submersible scenes; salt water; Steel Soul; and the Windows version.

## Development

The build needs the .NET SDK and a copy of the game. Paths of your computer go into `tools/local.env` (see `tools/env.sh`).

`SplitScreen/` is the mod. `Harness/` is a test-only plugin that runs C# snippets inside the game and provides
virtual controllers; it does nothing unless `$SSSS_BOX` is set, and isn't in the package.

- `tools/build.sh SplitScreen Harness` builds into the dev copy of the game.
- `tools/run-headless.sh` runs the dev copy in an invisible session without sound or input devices.
- `tools/snippet.sh tests/random.cs 240` plays at random and checks the rules in every frame.
- `tools/play.sh` plays the dev copy on the desktop, with its own saves.
- `studio/play.sh` plays it with a menu for making videos: any room or boss, abilities, equipment, hiding the display, recording. See `studio/README.md`.
- `tools/package.sh` makes what a release consists of, `tools/release.sh` publishes it; `tools/janus-session.sh` runs the handler in a real Janus session on an invisible screen.
- `SplitScreen/Scripts.cs` lists the game's scripts that keep "the" Hornet in mind and have to be told which one is meant; after a game update, look there first.
