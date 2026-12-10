# Gazza's Valley Finder + Valley Launcher

## First time
1. Open **Valley Launcher** (desktop icon).
2. Type your Twitch channel name in the **Twitch** box and press **Save**.
3. Press **PLAY STARDEW**.
4. Load your save and press **F7** (or click **Find** bottom-left).

The finder stays locked until Twitch has connected once each time you start the game.
No password or token is needed: it only reads chat. It never posts in chat.

## In game
| Tab | What it does |
|---|---|
| People | Where every villager, pet and horse is, hearts, birthday, loved gifts |
| My stuff | Which chest, fridge, machine or building holds an item |
| Ready | Crops, machines, fruit, forage and dig spots waiting for you |
| Places | Any location or building |
| How to get | Shops, crops, fishing, forage, recipes, machines, mine tips |
| Today | Date, weather, luck, birthdays, what's ready |
| Twitch | Channel, chat settings, cooldown |
| Boosts | Energy, health, backpack and bags, money, item spawner, skills, abilities |
| Pictures | Your own images and GIFs, on screen or in the world |
| Colours | **Game menus** and **Game HUD** colours, finder window looks, show/hide the on-screen boxes |

**SHOW ME THE WAY** gives you an arrow and a marker that lead you through each door.
**F9** switches the arrow off.

### Game colours
**Colours > Game menus** repaints menus, dialogue boxes, tooltips, tabs and the toolbar.
**Colours > Game HUD** repaints the clock and money box, energy and health bars and pop-up messages.
**Original** puts it back. It works on top of interface packs. The game's files are never changed.
A few small pieces (such as the portrait frame) and text colour stay as they were.

## Boosts
Press **TURN ON BOOSTS** first (Boosts tab; works without Twitch).

| Page | What's there |
|---|---|
| Health & energy | +50 energy (up to +500), +25 health (up to +300), endless energy, health stays full, undo |
| Backpack | +12 spaces up to the game's 36, and three extra bags of 36 each |
| Money | +1,000 to +1,000,000, or type an amount; take 10,000 away |
| Spawner | Any item in the game or from your mods, with amount and quality |
| Skills | +1 level or max for each skill |
| Abilities | Fast feet, item magnet, lucky charm, fighter, freeze time, water crops, pet animals, go home |

Energy, health, spaces, bags, money, items and levels are **kept when you sleep**, and stay if the mod is removed.
Skill levels can't be taken back. The on/off abilities stop when switched off.
Bag contents are stored in the save but can only be opened with the mod installed: empty them before removing it.
"Health stays full" can't save you from a single hit bigger than your whole health bar.

## Place anywhere
Press **F6** (or **Boosts > Abilities > Place anywhere**). It starts off each time you load.

- **Left click** puts what you're holding on that square, from any distance: water, cliffs, roofs, paths, indoors or out.
- **Middle click** or **Delete** picks it back up, from any distance.
- Furniture, chests, machines, fences, paths and torches become real placed things and work as usual.
  Anything else (fish, gems, food, hats...) lies on the ground as a decoration.
- Seeds, saplings, fertiliser, bombs, crab pots, tappers, tools and wallpaper still follow the game's rules.
- Off in the mines, volcano and festivals, which get rebuilt.
- Villagers can't smash what you placed with it (they can in the plain game).
- Full chests and busy machines stay put until emptied.
- **Pick your decorations up before removing the mod**: they're stored in your save, but only the mod shows them.

## Your pictures
Add PNG, JPG or GIF files with **Add pictures** in the launcher, by dragging them onto it, or by dropping
them into `%APPDATA%\StardewValley\ValleyFinderPictures`. In game: **F7 > Pictures**.
**Add from my PC** picks them straight from your Desktop, Downloads or Pictures folder (it shows them on
screen, so mind your stream).

- **Stick on my screen** keeps it in place on the HUD, in every save.
- **Place in the world** puts it on the map you're on, in this save. It lies flat, so you walk over it.
- Left click drops it, the mouse wheel (or + / -) sizes it, right click cancels.
- **Placed here** changes how solid it is, moves, resizes or removes it. **Walk over it / Stands up**
  switches a world picture between lying flat and standing like an object you pass in front of and behind.

Only you see them (not other players in co-op). Your save file isn't changed, and works as normal without the mod.
GIFs are shown at up to 360 pixels and 120 frames.

## Chat commands
`!where abigail` `!get pufferfish` `!gift sam` `!today` `!birthday` `!love` `!finder`
`!track linus` (mods only unless you change it)

Answers appear as cards on your screen, so viewers see them on stream.

## Launcher
- **Install SMAPI** (shown when it's missing) downloads the official installer from SMAPI's GitHub releases,
  checks it against GitHub's published fingerprint, runs it on your game folder and adds Valley Finder.
  **Reinstall / update SMAPI** does the same on an existing install.
- Your existing mods are listed already. Switch them on/off, search, or remove them.
- Drag in `.zip` downloads or folders, or **Add from folder** to bring over a whole old Mods folder.
  Unpack `.rar` / `.7z` first.
- **Profiles** save which mods are on (for example Streaming and Chill).
- Saves are backed up before each Play (newest 10 kept).
- Nothing is deleted: removed and replaced mods go to `%APPDATA%\ValleyLauncher\backups`.

## Settings file
`Mods\GazzaValleyFinder\config.json` (created on first run). Change the keys there, or set
`"RequireTwitch": false` to use the finder without Twitch.

## Releasing an update
Make your changes, then pick a higher version number:

```powershell
.\release.ps1 -Version 1.1.1 -Notes "What changed"
```

It builds the installer with the mod inside and uploads it to
[valley-launcher-releases](https://github.com/ItsGazzaUK/valley-launcher-releases).
Installed copies show **UPDATE NOW**, and the app then updates the mod.
Add `-NoUpload` to build without publishing.

## Testing
Build the mod with `-p:SelfTest=true` into a scratch mods folder, set `VALLEYFINDER_TEST` (output folder)
and `VALLEYFINDER_SAVE` (save folder name), and start `StardewModdingAPI.exe --mods-path <scratch>`.
The icon is drawn by `tools\make_icon.py Launcher`.
