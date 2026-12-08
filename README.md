# Cargo Teleporter

## What is it?

This block will teleport items to (or from) another storage container. I cannot model, so vanilla models have been used.

Works with both laser and radio antennas.

Conveyor Sorter Based - Uses power and can be turned off.

Large Ships/Stations: Uses Large Sorter model. 1 MW Power Usage

Small Ships : Uses Small ship varient of Large Sorter model. 500 kW Power Usage

Note: Drain mode will dump to / pull from connected storage.

## How to use

Open the Cargo Teleporter's terminal. Three dropdowns are added to the block's controls:

- **Teleport Direction** - *Send to target* pushes the Teleporter's inventory into the target. *Pull from target* pulls the target's inventory into the Teleporter.
- **Target Grid** - *(This grid)*, or any grid reachable through your antenna network (radio antennas in range, connected laser antennas, and chains of them).
- **Target Block** - any block with an inventory on the selected grid.

If the target grid goes out of range (antenna off, ship moved away) the selection is **kept** and labelled `(out of range)`; the teleporter simply waits until it is back.

### Status panel

The info panel on the right of the terminal updates live and shows what the teleporter is doing:

```
Status: Teleporting            (or: Off / No target / Idle / Blocked - target inventory is full /
Mode: Send to target                 Waiting - target grid is out of range / Target block not found ...)
Grid: Station 1 (in range)
Block: Cargo 1 (found)

Teleporter inventory: Some
Target inventory: Empty
```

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

The teleporter links to its target grid and block by **id**, not by name, so renaming either one doesn't break the link. The stored names are refreshed whenever the target is found (and are what the dropdown shows while the grid is out of range). Two blocks with the same name are told apart too. If an id isn't known yet (e.g. you typed a name tag, or edited the names by hand) the teleporter falls back to the name and fills the ids in once it finds the target.

### Old name tags still work

Older versions stored the settings in the block's name. Tags written in the name are picked up, moved into the settings above and **removed from the name**:

- `[T:{Block Name}]` - send to that block. ex "Cargo Teleporter [T:Small Cargo Container 2]"
- `[F:{Block Name}]` - pull from that block.
- `[G:{Grid Name}]` - on that grid. ex "Cargo Teleporter [G:Static 7763] [T:Small Cargo Container 2]"

The tag letters are case insensitive and spaces around the letter and name are ignored.

### Note

The Teleporter and destination blocks must be owned by the same person or the same faction. 'Nobody' is a valid choice as well.

## Development

The mod is compiled by the game itself from `Data/Scripts`; the `.csproj` is only for the IDE. To test locally, copy the mod into the game's local `Mods` folder without editor/build leftovers:

```
tools/deploy-local.sh        # add -n for a dry run; set SE_MODS_DIR to override the detected folder
```

The script picks the Mods folder of the way the game was last started (native Linux / Pulsar uses `~/.config/SpaceEngineers/Mods`, Proton uses the Steam prefix). Then enable the local mod `CargoTeleporter` in the game's mod menu. The same clean folder is what to publish from the game's mod menu (Publish / update), so `.idea`, `.vs`, `bin`, `obj`, `.sln` and `.csproj` don't end up in the workshop item.

## Credits

[Original Mod](https://steamcommunity.com/sharedfiles/filedetails/?id=565601395&searchtext=cargo+teleporter) by [Peter Cashel](https://github.com/pacas00)

Rewritten by [Dustin Surwill](https://github.com/falconraptor) and [Marcus Kertesz](https://github.com/ModernMAK)
