<p align="center"><img src="mod/Windows/art/hall_crest.png" alt="" width="360"></p>

# BlunderQOL

Quality of life for Tainted Grail: The Fall of Avalon, in one mod. Turn each part on or off in the game's own settings.

- **Fast travel**: travel from anywhere on the map to the fast travel points you've found, even while encumbered. Combat and water still stop you.
- **Backpack**: every item in one window, with tabs. Click to equip or use. Hovering compares an item with what you're wearing. A bar shows how close you are to your carry limit, and your coins grow from a few loose ones to stacks, a hoard and gold bars.
- **Character**: a small window with your character in 3D, wearing what you're wearing. Click a slot to see everything in your backpack that fits it, compare, and put it on. Drag the character to turn it and scroll to zoom.
- **Skills**: every proficiency with its level out of the maximum and progress to the next, your attributes, and an Abilities page with every talent and its levels.
- **Standing**: a page in the Skills window for how each faction feels about you, from Hated to Exalted, with your bounty beside it. Quests and slain foes raise it, crimes and killing their people lower it. The game's story and prices don't react to it.
- **Ledger**: your total money with a line graph, what you earned and spent this session, sale by sale, with your past sessions. Click your coins in the Backpack to open it.
- **Sell by Filter**: at a shop's sell page, tick the qualities and kinds you want gone, look over the list and sell it all at once. Anything worn, in a loadout, starred, stolen, unidentified or for a quest is never included.
- **Hunter's Sense**: creatures you spot keep a small mark over their head, even behind cover. The marks are soft wisps of golden smoke: a mote is prey, a chevron hasn't noticed you, an eye is suspicious and an ember-red spike is fighting. Faint arrows warn about threats out of view, and tracked creatures show on the minimap.
- **Quest list**: your quests on the right, in groups you can fold, by main and side or by region. Get the cursor with L, then click a quest to track it. Drag the title to move the list, or click it to fold everything but the tracked quest.
- **Will-o'-wisp**: if you want it, a golden wisp leads you to the tracked quest along real paths, leaving a trail of smoke.
- **Deposit by filter**: at your stash, tick qualities and kinds and put them all away at once. Ammo, meals, potions and buffs stay with you. Selling by filter leaves ammo alone too.
- **Crafting counts**: each recipe shows how many times you can make it, like x12, with what's in your bags and your stash.
- **Mining and Woodcutting**: two new skills that rise as you gather. One more ore or two more wood at each of 25, 50, 70 and 100, with nearby veins on the minimap, faster restocking logs and a chance of double ore along the way. Levels are kept in your save.
- **The Viking Hearth**: in a home you own, put it down in decor mode at the decor table. Fast travel, rest, stash and cook at the flame. A home you own has a gold glow on the map, and its icon takes you inside
- **Better Loot**: bodies you haven't looted sparkle in the color of the best thing on them, and rare things on a loot table drop a little more often, and there is a little more gold. Sliders set how much
- **Bow ring**: a small thin ring that fills around your crosshair as you draw, and turns gold when the bow is at full strength.
- **Live portrait**: your character, filmed live, beside the health, mana and stamina bars, with the special ability's diamond at its foot. It flinches and flashes red when you're hit.
- **XP and skill lines**: two more lines under stamina, gold for your level and purple for the skill you're using. Experience flies to the gold line as a wisp. Each line glows softly on a gain and surges on a new level. They can also sit above the compass.
- **Minimap and clock**: the area around you, with the game's own map icons. The sun and moon move along its rim, the time is underneath, and a glow warns you before Wyrdnight. Unexplored places stay dark. Where the game has no map, such as caves and dungeons, it draws one as you explore.
- **Combat text**: damage numbers over enemies with the icon of whatever did the damage, including damage over time. A killing blow shows its full damage and the overkill.

**This is an early version, and some of it has had very little play testing.** If something looks wrong, open an issue.

## Settings

Open your inventory and click **BlunderQOL**, next to Character and Quests. Every part of the mod is there, and so are its keys. The same settings are in the game's settings under **Other**, below Credits.

These are the default keys.

| Key | What it does |
| --- | --- |
| B | Backpack |
| U | Character |
| K | Skills |
| L | Cursor for the quest list |
| F9 | Sell by Filter, at a shop's sell page |
| F7 | Show or hide the minimap and clock. Shift+F7 changes when they show, Ctrl+F7 moves them. |
| F10 | All combat text settings, with a live preview |

Drag the Backpack and Character windows by their titles. They stay where you put them.

Everything is also in `BepInEx/config/BlunderQOL`, including the keys.

BlunderQOL also appears in the game's Mod Manager. That entry is only a label, so switching it off there does nothing. Use the settings above.

## Install it

1. Download **[BlunderQOL.zip](https://github.com/Kuldren-source/BlunderQOL/releases/latest/download/BlunderQOL.zip)**.
2. In Steam, right-click the game, then **Manage**, then **Browse local files**. Extract the zip into the folder that opens.

That's it. `winhttp.dll` should now sit next to `Fall of Avalon.exe`. Start the game as usual.

**The first start takes several minutes** and needs an internet connection, because the mod loader sets itself up. The game may look stuck. Leave it be. Later starts are normal.

If you have the separate Avalon Clock or Avalon Combat Text mods, delete their folders from `BepInEx/plugins`. Your settings are kept.

Windows and the Steam version only. A game update can break it until the mod is updated.

Fast travelling away in the middle of a quest could leave the quest in a state the game didn't expect, so keep a save from before.

## Take it off

Delete `BepInEx/plugins/BlunderQOL`, and `%LocalAppData%Low\Questline\Fall of Avalon\Mods\BlunderQOL` to clear the Mod Manager entry. To remove the mod loader too, delete `winhttp.dll`.

## Build it

With the game and loader installed, run `dotnet build -c Release` in `mod`. Pass `-p:GameDir="..."` if your game is somewhere else. The loader is in the release zip. [About the loader](loader/README.md).

Combat text is inspired by [Nameplate Scrolling Combat Text](https://www.curseforge.com/wow/addons/nameplate-scrolling-combat-text), the World of Warcraft addon by mpstark. The code and art are written from scratch.

This is a fan mod. It isn't made or endorsed by the game's developers.
