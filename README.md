# Cargo Teleporter

## Changelog

**2.1 (2026-12-07)**
Server owners can set the power use (working and idle) and the transfer speed in a config file. Teleporters now need power, follow the block's sorter filter, show how full both inventories are, and glow green while transferring and amber while idle. A grid and the grids attached to it with rotors or pistons count as one target grid, and antennas on subgrids work. Each player can change the glow colors in a small settings file of their own.

**2.0 (2026-12-07)**
The target is now chosen with dropdowns in the terminal (direction, grid, block); tags typed in the name are converted automatically. Targets are linked by id, so renaming a grid or block no longer breaks the link. Radio links need a working, powered antenna at both ends, and access follows the terminal's remote access, so other players' blocks are never reachable. Both teleporters are unlocked after the radio antenna in the research tree and cost 100 PCU.

## What is it?

This block will teleport items to (or from) another storage container. I cannot model, so vanilla models have been used.

Works with both laser and radio antennas.

Conveyor Sorter Based - Uses power and can be turned off.

Large Ships/Stations: Uses Large Sorter model. 1 MW Power Usage

Small Ships : Uses Small ship varient of Large Sorter model. 500 kW Power Usage

Note: Drain mode will dump to / pull from connected storage.

The Cargo Teleporter is a conveyor sorter, so its **filter** works: with *Drain all* off and a whitelist or blacklist set, only the items the filter allows are moved, in both directions. *Drain all*, or an empty filter list, moves everything.

It needs power: a teleporter without power (or damaged) does nothing, and the status says so. Its model glows **green while it is transferring**, **amber while it is on but idle**, red when it is off or has no power, and dark when damaged.

Research: in worlds with research enabled the Cargo Teleporters are unlocked by the radio antenna (the same research that unlocks laser antennas).

## How to use

Open the Cargo Teleporter's terminal. Three dropdowns are added to the block's controls:

- **Teleport Direction** - *Send to target* pushes the Teleporter's inventory into the target. *Pull from target* pulls the target's inventory into the Teleporter.
- **Target Grid** - *(This grid)*, or any grid connected to this one through your antenna network (see *Antenna connections* below).
- **Target Block** - any block with an inventory on the selected grid.

If the target grid loses its connection (out of range, antenna off or unpowered) the selection is **kept** and labelled `(no connection)`; the teleporter simply waits until it is back.

### Antenna connections

Grids are connected through antennas you (or your faction) own, and connections can be chained through intermediate grids:

- **Radio antennas:** *both* grids need an antenna that is enabled, functional, **powered** and broadcasting, and each antenna must be within the other's range (i.e. the distance is at most the smaller of the two ranges). A grid with no antenna, a switched-off antenna or no power is not reachable, even when it is sitting right next to you.
- **Laser antennas:** the link has to be *Connected* (the game only keeps a laser link up while both ends are working).
- **Subgrids:** grids attached with rotors, pistons, hinges or suspensions count as part of the grid: reachable without an antenna, and their antennas are used too. A grid and its subgrids are one *Target Grid* (only the parent is listed), and the *Target Block* list covers all of them, grouped under a `-- <grid> --` header per grid when there is more than one, and the status panel says which subgrid the selected block is on. A receiving grid is reachable when any grid of it has a working antenna in range.

### Status panel

The info panel on the right of the terminal updates live and shows what the teleporter is doing:

```
Status: Teleporting            (or: Off / No target / Idle / Blocked - target inventory is full /
Mode: Send to target                 Waiting - no connection to the target grid / Target block not found ...)
Grid: Station 1 (connected)
Block: Cargo 1 (found)

Teleporter inventory: Some (74%)
Target inventory: Empty
```

The percentages are the fill of the inventories by volume. "Full" is the game's own verdict, so it can show a little under 100% when the next stack doesn't fit.

### Where the settings are stored

The selection is saved in the block's **Custom Data**:

```
[CargoTeleporter]
Mode=Send
Grid=Station 1
GridId=123456789
Block=Cargo 1
BlockId=987654321
```

`Mode` is `Send` or `Pull`, an empty `Grid` means the Teleporter's own grid. You can edit it by hand; anything else you keep in Custom Data is left alone.

### Renaming targets

The teleporter links to its target grid and block by **id**, not by name, so renaming either one doesn't break the link. The stored names are refreshed whenever the target is found (and are what the dropdown shows while the grid has no connection). Two blocks with the same name are told apart too. If an id isn't known yet (e.g. you typed a name tag, or edited the names by hand) the teleporter falls back to the name and fills the ids in once it finds the target.

### Old name tags still work

Older versions stored the settings in the block's name. Tags written in the name are picked up, moved into the settings above and **removed from the name**:

- `[T:{Block Name}]` - send to that block. ex "Cargo Teleporter [T:Small Cargo Container 2]"
- `[F:{Block Name}]` - pull from that block.
- `[G:{Grid Name}]` - on that grid. ex "Cargo Teleporter [G:Static 7763] [T:Small Cargo Container 2]"

The tag letters are case insensitive and spaces around the letter and name are ignored.

### Note

Access follows the terminal's remote access: the Teleporter's owner needs access to the antennas used and to the target block, i.e. blocks they own, blocks shared with their faction (or with everyone) and unowned blocks. Blocks of other players, including other players without a faction, are never reachable. An unowned ('Nobody') Teleporter only reaches unowned blocks.

## Server settings

Power use and transfer speed are server-wide settings. They are read **once when a world loads** (there is no in-game editing), from the file `CargoTeleporter.cfg` in the mod's local storage folder inside the Space Engineers data folder. The folder is named after the mod's script, so it differs between the workshop and a local copy:

- workshop version: `Storage/2450039916.sbm_CargoTeleporter/CargoTeleporter.cfg`
- local copy in a `Mods/CargoTeleporter` folder: `Storage/CargoTeleporter_CargoTeleporter/CargoTeleporter.cfg`

(On Linux the data folder is `~/.config/SpaceEngineers`; on Windows `%AppData%\SpaceEngineers`.) The file is created with the defaults the first time a world loads, and rewritten with your values plus any settings an update added. Edit it and reload the world to apply changes. Players on a server get the values from the server. The same folder holds `CargoTeleport.log`, where the mod reports problems and which power values it applied.

```
[CargoTeleporter]
PowerLargeBlockMW=1      ; power use of the large grid block while transferring ("working"), in megawatts
PowerSmallBlockMW=0.5    ; power use of the small grid block while transferring, in megawatts
; IdlePowerLargeBlockMW=1   ; power use while enabled but not transferring (nothing to move, target full,
; IdlePowerSmallBlockMW=0.5 ;   no target, no connection). Commented out = same as the working power;
;                              remove the leading ; and change the number to set it.
StacksPerCycle=1         ; item stacks moved per transfer cycle (1 - 100)
CycleSeconds=1.67        ; seconds between cycles, rounded to whole steps of 100 game ticks (about 1.67 s)
```

A teleporter that is switched off uses no power. The defaults are exactly the block definitions' behaviour (idle = working), so nothing changes until the file is edited; for example `IdlePowerLargeBlockMW=0.2` makes an idle teleporter cheap and only a busy one expensive. A faster teleporter (more stacks, shorter cycle) or a slower, cheaper one (fewer stacks, longer cycle, less power) is just a different file. The status panel shows the speed and power the block currently has.

## Player settings (glow colors)

The glow colors are a setting of each player, not of the server: every player sees their own colors and nothing is synced. They are read once when a world loads from `CargoTeleporterClient.cfg`, in the same mod storage folder as the server file (see above), on the player's own computer. It is created with the defaults the first time a world loads; edit it and reload the world to apply changes.

```
[CargoTeleporter]
CustomGlow=true              ; false = leave the glow to the game (green when on, red when off)
WorkingGlowColor=#00FF00     ; while transferring; #RRGGBB or R,G,B
IdleGlowColor=#FFAA00        ; while on but idle
```

Red (off or no power) and black (damaged) are always the game's own.

## Development

The mod is compiled by the game itself from `Data/Scripts`; the `.csproj` is only for the IDE. To test locally, copy the mod into the game's local `Mods` folder without editor/build leftovers:

```
tools/deploy-local.sh        # add -n for a dry run; set SE_MODS_DIR to override the detected folder
```

The script picks the Mods folder of the way the game was last started (native Linux / Pulsar uses `~/.config/SpaceEngineers/Mods`, Proton uses the Steam prefix). Then enable the local mod `CargoTeleporter` in the game's mod menu. The same clean folder is what to publish from the game's mod menu (Publish / update), so `.idea`, `.vs`, `bin`, `obj`, `.sln` and `.csproj` don't end up in the workshop item.

### Steam description

`steam-description.txt` is the Steam (BBCode) version of this README, shortened to fit Steam's 8000 character limit; paste it into the workshop page's description box. When releasing, update its changelog together with this file's and `<ModVersion>` in `metadata.mod`; `tools/check-repo.py` checks that the versions match, that the tags are balanced, that no Markdown is left and that the size fits.

### Tests and checks

The logic that has no game dependencies (name parsing, the Custom Data settings, the server and client config files) has unit tests in `tests/CargoTeleporter.Tests`; they compile the same source files the game uses:

```
dotnet test tests/CargoTeleporter.Tests
python3 tools/check-repo.py      # definitions are valid XML, the csproj lists every script, changelog version = mod version
```

Both run in CI (`.github/workflows/ci.yml`) on every push to `main` and every pull request. The code that talks to the game (terminal controls, antenna network, power) can only be checked by loading the mod in the game, so keep an eye on the game log after a change.

## Credits

[Original Mod](https://steamcommunity.com/sharedfiles/filedetails/?id=565601395&searchtext=cargo+teleporter) by [Peter Cashel](https://github.com/pacas00)

Rewritten by [Dustin Surwill](https://github.com/falconraptor) and [Marcus Kertesz](https://github.com/ModernMAK)
