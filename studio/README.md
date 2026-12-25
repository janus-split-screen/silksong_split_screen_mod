# Studio: for making videos of the mod

The modded game on your desktop with an extra menu (**F2**): go to any room or boss, change what the players can do and have, hide the display, record.
It has its own saves and no Steam. Players of the mod don't need it, and it isn't in the package.

## Start

1. Once, and after changes: `tools/build.sh SplitScreen studio` (needs the dev copy of the game, see the main README).
2. Plug in the controllers, then `studio/play.sh` (fullscreen, 1920x1080) or `studio/play.sh --window` (1600x900).
3. The first time a new game begins. Once you can move, press F2 and go wherever you like. Player 2 joins with Start.

## Keys

They are also listed on the left of the menu, where they can be clicked.

| Key | |
| --- | --- |
| F2 | Open or close the menu (Esc closes it too) |
| F3 | Hide the display and texts |
| F4 | Heal everybody, fill the silk |
| F5 | Again from the marked spot: loads the room again and puts everybody back |
| F6 | Mark this spot |
| F7 | Remove the enemies here |
| F8 | Nobody can be hurt |
| F9 | Start or stop recording |
| F10 | Slow motion |
| F11 | Freeze the game |
| 1, 2, 3, 4 | Next colour for player 1, 2, 3 or 4; with Shift the one before. Colours show while at least two play. |

Others can be set in `BepInEx/config/splitscreen.studio.cfg` of the dev copy.

## Recording

Videos go to `silksong-studio` in your folder for videos (or `$STUDIO_VIDEOS`), with the size of the window, 60 fps and only the game's sound.
The game plays at normal speed meanwhile, limited to 60 fps. The menu is never in the video: recording pauses while it is open. The red light at the
top isn't in it either. Needs ffmpeg; the graphics card compresses if it can (VAAPI), otherwise the processor.

## Good to know

- Everything the menu changes is saved in the studio's own save, like in a normal game.
- *Room as if never visited* brings back enemies, walls and fights in that room. *Fights* also forgets that the boss was beaten.
- `Rooms.Fights` lists the bosses. Each was checked to be in its room; the fights themselves were not all played from here. `At` starts a fight inside its arena, for those that are locked from outside until the story opens them; `Met` marks what must have happened before.
- Some rooms expect more of the story than has happened in this save and may look or behave unusually.
