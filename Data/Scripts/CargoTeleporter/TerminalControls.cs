using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI;
using Sandbox.ModAPI.Interfaces.Terminal;
using VRage.Game.Components;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.Utils;

namespace CargoTeleporter
{
    /// <summary>
    /// Adds "Teleport Direction", "Target Grid" and "Target Block" dropdowns to the Cargo Teleporter's terminal.
    /// The settings live in the block's Custom Data (see <see cref="TeleporterConfig"/>). A selection is never
    /// cleared just because its grid or block is currently not connected; it stays selected and is labelled instead.
    /// </summary>
    [MySessionComponentDescriptor(MyUpdateOrder.NoUpdate)]
    public class TeleporterTerminalControls : MySessionComponentBase
    {
        private const long ThisGrid = 0;       // grid dropdown: the teleporter's own grid
        private const long NoBlock = 0;        // block dropdown: nothing selected
        private const long Unavailable = -1;   // grid/block dropdown: the saved selection can't be listed right now
        private const long HeaderKey = -100;   // block dropdown: group headers use HeaderKey, HeaderKey - 1, ... (not selectable)
        private const long Send = 0, Pull = 1; // direction dropdown

        private static readonly string[] TeleporterSubtypes = { "LargeBlockSmallSorterTeleport", "SmallBlockMediumSorterTeleport" };

        private static readonly List<IMyTerminalControl> Controls = new List<IMyTerminalControl>();
        private static IMyTerminalControlCombobox _direction, _grid, _block;
        private static IMyTerminalBlock _current;

        // Building the lists walks the antenna network, so reuse the result for a moment (the terminal asks for
        // the content and the selected value of every dropdown on each redraw).
        private static Snapshot _snapshot;

        private class Snapshot
        {
            public long TeleporterId;
            public string ConfigText;
            public int Tick;
            public TeleporterConfig Config;
            // Parent grids only: a grid and everything attached to it with rotors/pistons/hinges count as one grid.
            public readonly List<IMyCubeGrid> Grids = new List<IMyCubeGrid>();
            public IMyCubeGrid OwnParent;      // parent of the teleporter's own grid ("This grid")
            public bool OwnGrid;               // the saved selection is the teleporter's own grid
            public IMyCubeGrid SelectedGrid;   // parent of the saved grid; null when it is not connected
            public List<IMyCubeBlock> Blocks = new List<IMyCubeBlock>();
            public IMyCubeBlock SelectedBlock; // null when nothing is selected or the saved block can't be found
        }

        public override void LoadData()
        {
            if (MyAPIGateway.Utilities == null || MyAPIGateway.Utilities.IsDedicated) return;

            // Nothing is registered globally on conveyor sorters. The controls are created the first time a
            // teleporter's terminal opens and are added to that block's control list only (see CustomControlGetter).
            MyAPIGateway.TerminalControls.CustomControlGetter += CustomControlGetter;
        }

        private static void CreateControls()
        {
            if (Controls.Count > 0) return;

            Controls.Add(MyAPIGateway.TerminalControls.CreateControl<IMyTerminalControlSeparator, IMyConveyorSorter>("CargoTeleporter_Separator"));

            _direction = MyAPIGateway.TerminalControls.CreateControl<IMyTerminalControlCombobox, IMyConveyorSorter>("CargoTeleporter_Direction");
            _direction.Title = MyStringId.GetOrCompute("Teleport Direction");
            _direction.Tooltip = MyStringId.GetOrCompute("Send: push this block's inventory into the target. Pull: pull the target's inventory into this block.");
            _direction.ComboBoxContent = content =>
            {
                content.Add(Item(Send, "Send to target"));
                content.Add(Item(Pull, "Pull from target"));
            };
            _direction.Getter = b => TeleporterConfig.Read(b.CustomData).Sending ? Send : Pull;
            _direction.Setter = (b, key) =>
            {
                var config = TeleporterConfig.Read(b.CustomData);
                config.Sending = key == Send;
                Save(b, config);
            };
            Controls.Add(_direction);

            _grid = MyAPIGateway.TerminalControls.CreateControl<IMyTerminalControlCombobox, IMyConveyorSorter>("CargoTeleporter_Grid");
            _grid.Title = MyStringId.GetOrCompute("Target Grid");
            _grid.Tooltip = MyStringId.GetOrCompute("This grid, or a grid reachable through your antenna network. The selection is kept while the grid is not connected.");
            _grid.ComboBoxContent = content =>
            {
                var snap = GetSnapshot(_current);
                if (snap == null) return;

                content.Add(Item(ThisGrid, "(This grid)"));
                foreach (var grid in snap.Grids.Where(x => x.EntityId != snap.OwnParent.EntityId))
                    content.Add(Item(grid.EntityId, grid.DisplayName));

                if (snap.SelectedGrid == null)
                    content.Add(Item(Unavailable, snap.Config.Grid + " (no connection)"));
            };
            _grid.Getter = b =>
            {
                var snap = GetSnapshot(b);
                if (snap == null) return ThisGrid;
                if (snap.SelectedGrid == null) return Unavailable;
                return snap.OwnGrid ? ThisGrid : snap.SelectedGrid.EntityId;
            };
            _grid.Setter = (b, key) =>
            {
                if (key < 0) return; // Unavailable is the current selection; nothing to change

                var snap = GetSnapshot(b);
                if (snap == null) return;

                var config = snap.Config;
                var newGrid = snap.OwnParent;
                if (key != ThisGrid)
                {
                    newGrid = snap.Grids.FirstOrDefault(x => x.EntityId == key);
                    if (newGrid == null) return;
                }

                var own = newGrid.EntityId == snap.OwnParent.EntityId;
                config.Grid = own ? "" : newGrid.DisplayName;
                config.GridId = own ? 0 : newGrid.EntityId;

                // Keep the block if it (same id, or else same name) is also on the new grid; otherwise it can't mean anything there.
                var kept = config.Block == "" && config.BlockId == 0
                    ? null
                    : GridNetwork.FindBlock(GridNetwork.GetStorageBlocks(GridNetwork.ClusterOf(newGrid), b), config.BlockId, config.Block, null);
                config.BlockId = kept != null ? kept.EntityId : 0;
                config.Block = kept != null ? kept.DisplayNameText : "";
                Save(b, config);
            };
            Controls.Add(_grid);

            _block = MyAPIGateway.TerminalControls.CreateControl<IMyTerminalControlCombobox, IMyConveyorSorter>("CargoTeleporter_Block");
            _block.Title = MyStringId.GetOrCompute("Target Block");
            _block.Tooltip = MyStringId.GetOrCompute("A block with an inventory on the selected grid. The selection is kept while its grid is not connected.");
            _block.ComboBoxContent = content =>
            {
                var snap = GetSnapshot(_current);
                if (snap == null) return;

                content.Add(Item(NoBlock, "(None)"));

                // When blocks come from more than one grid (a parent and its subgrids), group them under a header
                // line per grid instead of lengthening every name. Headers are not selectable (negative keys).
                var parentId = snap.SelectedGrid != null ? snap.SelectedGrid.EntityId : 0;
                var groups = snap.Blocks
                    .GroupBy(x => x.CubeGrid.EntityId)
                    .OrderBy(x => x.Key == parentId ? 0 : 1)
                    .ThenBy(x => x.First().CubeGrid.DisplayName, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var header = HeaderKey;
                foreach (var group in groups)
                {
                    if (groups.Count > 1) content.Add(Item(header--, "-- " + group.First().CubeGrid.DisplayName + " --"));
                    foreach (var block in group) content.Add(Item(block.EntityId, block.DisplayNameText));
                }

                if (IsBlockUnavailable(snap))
                    content.Add(Item(Unavailable, snap.Config.Block + (snap.SelectedGrid == null ? " (grid not connected)" : " (not found)")));
            };
            _block.Getter = b =>
            {
                var snap = GetSnapshot(b);
                if (snap == null || (snap.Config.Block == "" && snap.Config.BlockId == 0)) return NoBlock;
                if (snap.SelectedBlock == null) return Unavailable;

                return snap.SelectedBlock.EntityId;
            };
            _block.Setter = (b, key) =>
            {
                if (key == Unavailable) return;
                if (key < 0)
                {
                    Redraw(); // a group header was clicked: show the real selection again
                    return;
                }

                var snap = GetSnapshot(b);
                if (snap == null) return;

                var config = snap.Config;
                if (key == NoBlock)
                {
                    config.Block = "";
                    config.BlockId = 0;
                }
                else
                {
                    var block = snap.Blocks.FirstOrDefault(x => x.EntityId == key);
                    if (block == null) return;
                    config.Block = block.DisplayNameText;
                    config.BlockId = block.EntityId;
                }

                Save(b, config);
            };
            Controls.Add(_block);

            foreach (var control in Controls)
            {
                var combo = control as IMyTerminalControlCombobox;
                if (combo != null) combo.SupportsMultipleBlocks = false;
            }
        }

        protected override void UnloadData()
        {
            if (MyAPIGateway.TerminalControls == null) return;

            MyAPIGateway.TerminalControls.CustomControlGetter -= CustomControlGetter;
            Controls.Clear();
            _direction = _grid = _block = null;
            _current = null;
            _snapshot = null;
        }

        /// <summary>True while the player has this teleporter's terminal open.</summary>
        public static bool IsViewing(IMyCubeBlock block)
        {
            return _current != null && block != null && _current.EntityId == block.EntityId
                   && MyAPIGateway.Gui != null && MyAPIGateway.Gui.GetCurrentScreen == MyTerminalPageEnum.ControlPanel;
        }

        /// <summary>Redraws the dropdowns if the player is looking at this teleporter's terminal.</summary>
        public static void Refresh(IMyCubeBlock block)
        {
            if (!IsViewing(block)) return;

            _snapshot = null;
            Redraw();
        }

        // Called whenever a terminal builds the control list for a block. For a teleporter we append our controls;
        // this also tells us which teleporter is shown (the dropdown content callbacks are not given a block).
        private static void CustomControlGetter(IMyTerminalBlock block, List<IMyTerminalControl> controls)
        {
            if (!IsTeleporter(block)) return;

            _current = block;
            CreateControls();
            controls.AddRange(Controls);
        }

        private static bool IsTeleporter(IMyTerminalBlock block)
        {
            if (!(block is IMyConveyorSorter) || block.SlimBlock == null || block.SlimBlock.BlockDefinition == null) return false;

            return TeleporterSubtypes.Contains(block.SlimBlock.BlockDefinition.Id.SubtypeName);
        }

        private static MyTerminalControlComboBoxItem Item(long key, string text)
        {
            return new MyTerminalControlComboBoxItem { Key = key, Value = MyStringId.GetOrCompute(text) };
        }

        private static bool IsBlockUnavailable(Snapshot snap)
        {
            return (snap.Config.Block != "" || snap.Config.BlockId != 0) && snap.SelectedBlock == null;
        }

        private static void Save(IMyTerminalBlock teleporter, TeleporterConfig config)
        {
            teleporter.CustomData = config.Write(teleporter.CustomData);
            _snapshot = null;
            Redraw();
        }

        private static void Redraw()
        {
            if (_direction != null) _direction.UpdateVisual();
            if (_grid != null) _grid.UpdateVisual();
            if (_block != null) _block.UpdateVisual();
        }

        private static Snapshot GetSnapshot(IMyTerminalBlock teleporter)
        {
            if (teleporter == null || !IsTeleporter(teleporter)) return null;

            _current = teleporter;
            var tick = MyAPIGateway.Session != null ? MyAPIGateway.Session.GameplayFrameCounter : 0;
            var configText = teleporter.CustomData ?? "";
            if (_snapshot != null && _snapshot.TeleporterId == teleporter.EntityId && _snapshot.ConfigText == configText
                && tick - _snapshot.Tick < 30 && !_snapshot.Grids.Any(x => x.MarkedForClose))
                return _snapshot;

            var snap = new Snapshot { TeleporterId = teleporter.EntityId, ConfigText = configText, Tick = tick, Config = TeleporterConfig.Read(configText) };
            // One walk gives every reachable grid (subgrids included, so a saved subgrid selection still resolves);
            // the dropdown only lists their parents.
            var all = GridNetwork.Enumerate(teleporter).ToList();
            var seen = new HashSet<long>();
            foreach (var grid in all)
            {
                var parent = GridNetwork.ParentOf(grid);
                if (seen.Add(parent.EntityId)) snap.Grids.Add(parent);
            }

            var config = snap.Config;
            snap.OwnParent = GridNetwork.ParentOf(teleporter.CubeGrid);
            snap.OwnGrid = GridNetwork.IsOwnGrid(config, teleporter.CubeGrid);
            if (snap.OwnGrid)
            {
                snap.SelectedGrid = snap.OwnParent;
            }
            else
            {
                var found = GridNetwork.FindGrid(all, config.GridId, config.Grid);
                snap.SelectedGrid = found == null ? null : GridNetwork.ParentOf(found);
            }

            if (snap.SelectedGrid != null)
            {
                snap.Blocks = GridNetwork.GetStorageBlocks(GridNetwork.ClusterOf(snap.SelectedGrid), teleporter);
                snap.SelectedBlock = GridNetwork.FindBlock(snap.Blocks, config.BlockId, config.Block, null);
            }

            _snapshot = snap;
            return snap;
        }
    }
}
