using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Sandbox.ModAPI.Ingame;
using VRage.Game;
using VRage.Game.Components;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.ObjectBuilders;
using VRageMath;
using IMyFunctionalBlock = Sandbox.ModAPI.IMyFunctionalBlock;
using IMyLaserAntenna = Sandbox.ModAPI.Ingame.IMyLaserAntenna;
using IMyRadioAntenna = Sandbox.ModAPI.Ingame.IMyRadioAntenna;
using IMyTerminalBlock = Sandbox.ModAPI.IMyTerminalBlock;

namespace CargoTeleporter
{
    [MyEntityComponentDescriptor(typeof(MyObjectBuilder_ConveyorSorter), false, "LargeBlockSmallSorterTeleport",
        "SmallBlockMediumSorterTeleport")]
    public class CargoTeleporterSorterServer : MyGameLogicComponent
    {
        private enum Check { NotChecked, Yes, No }

        private MyCubeBlock _cargoTeleporter;
        private IMyInventory _inventory;
        private MyObjectBuilder_EntityBase _objectBuilder;
        private string _status;
        private string _configText;
        private TeleporterConfig _config = new TeleporterConfig();
        private string _rangeState = "";
        private bool _importing;
        private int _stepsSinceTransfer;
        private string _targetSubgrid = ""; // name of the subgrid the target block is on; empty if on the parent grid
        private readonly List<MyInventoryItemFilter> _filters = new List<MyInventoryItemFilter>();

        private static readonly MyDefinitionId Electricity = MyDefinitionId.Parse("MyObjectBuilder_GasProperties/Electricity");
        private bool _basePowerKnown;
        private float _basePower;
        private bool _powerOverridden;
        private float _workingPower;
        private float _idlePower;
        private bool _working; // true while a transfer is possible this update (status "Teleporting")

        private IMyTerminalBlock Terminal { get { return (IMyTerminalBlock) _cargoTeleporter; } }

        public override void Init(MyObjectBuilder_EntityBase objectBuilder)
        {
            Entity.NeedsUpdate |= MyEntityUpdateEnum.EACH_100TH_FRAME;
            NeedsUpdate |= MyEntityUpdateEnum.EACH_100TH_FRAME;
            NeedsUpdate |= MyEntityUpdateEnum.BEFORE_NEXT_FRAME;
            _objectBuilder = objectBuilder;
            _cargoTeleporter = Entity as MyCubeBlock;
            base.Init(objectBuilder);
            Terminal.AppendingCustomInfo += AppendingCustomInfo;
            Terminal.CustomNameChanged += SettingsChanged;
            Terminal.CustomDataChanged += SettingsChanged;
            ServerConfigSession.Changed += ApplyPower;
        }

        // The sink exists by the first frame; this also runs after the server settings were loaded (BeforeStart).
        public override void UpdateOnceBeforeFrame()
        {
            ApplyPower();
        }

        public override MyObjectBuilder_EntityBase GetObjectBuilder(bool copy = false)
        {
            return copy ? _objectBuilder.Clone() as MyObjectBuilder_EntityBase : _objectBuilder;
        }

        public override void Close()
        {
            if (_cargoTeleporter != null)
            {
                Terminal.AppendingCustomInfo -= AppendingCustomInfo;
                Terminal.CustomNameChanged -= SettingsChanged;
                Terminal.CustomDataChanged -= SettingsChanged;
            }

            ServerConfigSession.Changed -= ApplyPower;

            Logging.Close();
        }

        public override void UpdateBeforeSimulation100()
        {
            Process(true);
        }

        // The name or the Custom Data changed: pick the change up now instead of waiting for the next 100th frame.
        private void SettingsChanged(IMyTerminalBlock block)
        {
            if (_importing) return;
            Process(false);
        }

        /// <param name="timerTick">True for the regular 100-tick update; only those count towards a transfer cycle.</param>
        private void Process(bool timerTick)
        {
            var wasWorking = _working;
            _working = false;
            ProcessCore(timerTick);
            if (_working != wasWorking) PushPower();
            UpdateGlow();
        }

        // The game colours the model red while the block is off or unpowered and black when damaged. While it is enabled
        // and powered we show the player's working / idle colours (client settings; green and amber by default),
        // re-applied every update because the game repaints its own colours whenever the block's state changes.
        private void UpdateGlow()
        {
            try
            {
                if (MyAPIGateway.Utilities != null && MyAPIGateway.Utilities.IsDedicated) return;
                if (!((IMyFunctionalBlock) _cargoTeleporter).Enabled || !_cargoTeleporter.IsWorking) return;

                var settings = ClientConfigSession.Current;
                if (!settings.CustomGlow) return;

                var glow = _working ? settings.WorkingGlow : settings.IdleGlow;
                ((IMyEntity) _cargoTeleporter).SetEmissiveParts("Emissive", new Color(glow.R, glow.G, glow.B), _working ? 1f : 0.6f);
            }
            catch (Exception ex)
            {
                Logging.WriteLine(ex.ToString());
            }
        }

        private void ProcessCore(bool timerTick)
        {
            if (_cargoTeleporter == null || _cargoTeleporter.MarkedForClose) return;

            try
            {
                if (MyAPIGateway.Session == null)
                {
                    Write("MyAPIGateway.Session is null");
                    return;
                }

                ImportNameTags();
                var config = ReadConfig();

                if (!((IMyFunctionalBlock) _cargoTeleporter).Enabled)
                {
                    SetStatus("Off", config, Check.NotChecked, Check.NotChecked);
                    return;
                }

                // Enabled but without power (or damaged / still being built): nothing is transferred.
                if (!_cargoTeleporter.IsWorking)
                {
                    SetStatus("Not working - no power, or the block is damaged", config, Check.NotChecked, Check.NotChecked);
                    return;
                }

                if (config.Block == "")
                {
                    SetStatus("No target - pick a Target Block in the terminal", config, Check.NotChecked, Check.NotChecked);
                    return;
                }

                if (_inventory == null) _inventory = _cargoTeleporter.GetInventory();

                // Looking for the target walks the antenna network, which is the expensive part. When there is
                // nothing to send and nobody is looking at the terminal, skip it.
                if (config.Sending && _inventory.Empty() && !TeleporterTerminalControls.IsViewing(_cargoTeleporter))
                {
                    SetStatus("Idle - teleporter is empty", config, Check.NotChecked, Check.NotChecked);
                    return;
                }

                bool gridFound, ownGrid;
                IMyCubeGrid targetGrid;
                var targetBlock = FindTarget(config, out gridFound, out targetGrid, out ownGrid);
                var gridCheck = gridFound ? Check.Yes : Check.No;

                if (!gridFound)
                {
                    Write("Grid Not Found");
                    SetStatus("Waiting - no connection to the target grid (out of range, or its antenna is off/unpowered)", config, gridCheck, Check.NotChecked);
                    return;
                }

                // Links are by id, so keep the stored names/ids current (follows renames).
                Remember(config, targetGrid, targetBlock, ownGrid);
                var targetCube = targetBlock as IMyCubeBlock;
                _targetSubgrid = targetCube != null && targetCube.CubeGrid.EntityId != targetGrid.EntityId ? targetCube.CubeGrid.DisplayName : "";

                if (targetBlock == null)
                {
                    Write("Target Not Found");
                    SetStatus("Target block not found on the grid", config, gridCheck, Check.No);
                    return;
                }

                var targetInventory = targetBlock.GetInventory();
                if (targetInventory == null)
                {
                    SetStatus("Target block has no inventory", config, gridCheck, Check.Yes);
                    return;
                }

                var inventories = "Teleporter inventory: " + Describe(_inventory) + "\nTarget inventory: " + Describe(targetInventory);

                // The block's own sorter filter decides which items may move.
                bool filterActive, whitelist;
                ReadFilter(out filterActive, out whitelist);
                var filterText = filterActive ? (whitelist ? "\nFilter: only listed items" : "\nFilter: all but listed items") : "";

                string headline;
                if (config.Sending)
                    headline = _inventory.Empty() ? "Idle - teleporter is empty"
                        : !HasAllowedItem(_inventory, filterActive, whitelist) ? "Idle - no items match the filter"
                        : targetInventory.IsFull ? "Blocked - target inventory is full"
                        : "Teleporting";
                else
                    headline = targetInventory.Empty() ? "Idle - target is empty"
                        : !HasAllowedItem(targetInventory, filterActive, whitelist) ? "Idle - no items match the filter"
                        : _inventory.IsFull ? "Blocked - teleporter inventory is full"
                        : "Teleporting";
                _working = headline == "Teleporting";
                SetStatus(headline, config, gridCheck, Check.Yes, inventories + filterText);

                // Only the server moves items. The logic runs on every machine that has the block loaded, and each
                // client would otherwise send the same transfer request to the server.
                if (MyAPIGateway.Multiplayer != null && !MyAPIGateway.Multiplayer.IsServer) return;

                // A transfer cycle is a whole number of regular updates (server setting).
                if (!timerTick) return;
                var settings = ServerConfigSession.Current;
                if (++_stepsSinceTransfer < settings.CycleSteps) return;
                _stepsSinceTransfer = 0;

                for (var stack = 0; stack < settings.StacksPerCycle; stack++)
                {
                    if (config.Sending)
                    {
                        if (targetInventory.IsFull || _inventory.Empty()) break;
                        if (!MoveOneStack(_inventory, targetInventory, filterActive, whitelist)) break;
                    }
                    else
                    {
                        if (targetInventory.Empty() || _inventory.IsFull) break;
                        if (!MoveOneStack(targetInventory, _inventory, filterActive, whitelist)) break;
                    }
                }
            }
            catch (Exception ex)
            {
                Logging.WriteLine(ex.ToString());
            }
        }

        /// <summary>
        /// Older versions kept the settings in the block name as [T:..] [F:..] [G:..]. Tags found in the name are
        /// moved into the settings (Custom Data) and removed from the name. Only the server does this, so that
        /// every machine doesn't rewrite the same block.
        /// </summary>
        private void ImportNameTags()
        {
            if (MyAPIGateway.Multiplayer != null && !MyAPIGateway.Multiplayer.IsServer) return;

            var name = Terminal.CustomName;
            if (name == null || name.IndexOf('[') == -1) return;

            var tags = NameParser.Parse(name);
            if (!tags.HasAny) return;

            var config = TeleporterConfig.Read(Terminal.CustomData);
            config.Merge(tags);

            _importing = true;
            try
            {
                Terminal.CustomData = config.Write(Terminal.CustomData);
                Terminal.CustomName = NameParser.Strip(name);
            }
            finally
            {
                _importing = false;
            }

            Write("Imported name tags: " + tags.Grid + ", " + tags.Block + ", " + tags.Sending);
        }

        private TeleporterConfig ReadConfig()
        {
            var text = Terminal.CustomData ?? "";
            if (text != _configText || _config == null)
            {
                _config = TeleporterConfig.Read(text);
                _configText = text;
            }

            return _config;
        }

        private bool UsesOwnGrid(TeleporterConfig config)
        {
            return GridNetwork.IsOwnGrid(config, _cargoTeleporter.CubeGrid);
        }

        /// <summary>
        /// Updates the stored names/ids to what the target is called now. Always done in memory (so the status shows
        /// current names); only the server writes it back to Custom Data.
        /// </summary>
        private void Remember(TeleporterConfig config, IMyCubeGrid grid, IMyEntity block, bool own)
        {
            var gridId = own ? 0 : grid.EntityId;
            var gridName = own ? "" : grid.DisplayName;
            var target = block as IMyCubeBlock;
            var blockId = target != null ? target.EntityId : config.BlockId;
            var blockName = target != null ? target.DisplayNameText : config.Block;

            if (config.GridId == gridId && config.Grid == gridName && config.BlockId == blockId && config.Block == blockName) return;

            config.GridId = gridId;
            config.Grid = gridName;
            config.BlockId = blockId;
            config.Block = blockName;

            if (MyAPIGateway.Multiplayer != null && !MyAPIGateway.Multiplayer.IsServer) return;

            _importing = true;
            try
            {
                Terminal.CustomData = config.Write(Terminal.CustomData);
            }
            finally
            {
                _importing = false;
            }
        }

        /// <summary>
        /// Finds the target block. The target "grid" is a grid together with everything attached to it with rotors,
        /// pistons and hinges, so the block is searched in all of them. <paramref name="grid"/> is the parent grid.
        /// </summary>
        private IMyEntity FindTarget(TeleporterConfig config, out bool gridFound, out IMyCubeGrid grid, out bool ownGrid)
        {
            Write("Looking for [" + config.Grid + " #" + config.GridId + "] " + config.Block + " #" + config.BlockId);

            IMyCubeGrid own = _cargoTeleporter.CubeGrid;
            ownGrid = GridNetwork.IsOwnGrid(config, own);
            if (ownGrid)
            {
                grid = GridNetwork.ParentOf(own);
            }
            else
            {
                var found = GridNetwork.FindGrid(GridNetwork.Enumerate(_cargoTeleporter, Write), config.GridId, config.Grid);
                grid = found == null ? null : GridNetwork.ParentOf(found);
            }

            gridFound = grid != null;
            if (grid == null) return null;

            // The teleporter's owner must have access to the target, the same as in the terminal's remote access.
            return GridNetwork.FindBlockInGrids(GridNetwork.ClusterOf(grid), config.BlockId, config.Block,
                x => x.EntityId != _cargoTeleporter.EntityId && OwnershipUtils.CanAccess(_cargoTeleporter, x));
        }

        /// <summary>Moves the first stack in <paramref name="source"/> that the filter allows and that fits; false if none moved.</summary>
        private bool MoveOneStack(IMyInventory source, IMyInventory destination, bool filterActive, bool whitelist)
        {
            var items = source.GetItems();
            var tried = 0;
            for (var i = 0; i < items.Count && tried < 20; i++)
            {
                if (!IsAllowed(filterActive, whitelist, items[i].Content.GetId())) continue;

                tried++;
                if (destination.TransferItemFrom(source, i, null, true, null, false)) return true;
            }

            return false;
        }

        /// <summary>
        /// Reads the sorter filter of this block. The filter is only applied when "Drain all" is off and the list is not
        /// empty; an empty list means "everything", as before filters were supported.
        /// </summary>
        private void ReadFilter(out bool active, out bool whitelist)
        {
            active = false;
            whitelist = true;

            var sorter = _cargoTeleporter as Sandbox.ModAPI.IMyConveyorSorter;
            if (sorter == null || sorter.DrainAll) return;

            _filters.Clear();
            sorter.GetFilterList(_filters);
            if (_filters.Count == 0) return;

            active = true;
            whitelist = sorter.Mode == MyConveyorSorterMode.Whitelist;
        }

        private bool IsAllowed(bool filterActive, bool whitelist, MyDefinitionId item)
        {
            if (!filterActive) return true;

            var listed = false;
            foreach (var filter in _filters)
            {
                if (filter.AllSubTypes ? filter.ItemId.TypeId == item.TypeId : filter.ItemId == item)
                {
                    listed = true;
                    break;
                }
            }

            return whitelist ? listed : !listed;
        }

        private bool HasAllowedItem(IMyInventory source, bool filterActive, bool whitelist)
        {
            if (!filterActive) return !source.Empty();

            foreach (var item in source.GetItems())
                if (IsAllowed(filterActive, whitelist, item.Content.GetId())) return true;

            return false;
        }

        // "Empty", "Some (74%)" or "Full (100%)". "Full" is the game's own verdict (volume, mass or item count), so it can
        // show a little under 100% when the next stack simply doesn't fit.
        private static string Describe(IMyInventory inventory)
        {
            var label = inventory.IsFull ? "Full" : inventory.Empty() ? "Empty" : "Some";
            if (inventory.Empty()) return label;

            var max = (double) (float) inventory.MaxVolume;
            if (max <= 0 || max > 1e9) return label; // unlimited volume: a percentage means nothing

            var percent = (int) Math.Round(100.0 * (float) inventory.CurrentVolume / max);
            return label + " (" + Math.Min(100, Math.Max(0, percent)) + "%)";
        }

        private void SetStatus(string headline, TeleporterConfig config, Check grid, Check block, string inventories = "")
        {
            var gridLabel = UsesOwnGrid(config) ? "(This grid)" : config.Grid + Label(grid, "connected", "NO CONNECTION");
            var blockLabel = config.Block == "" ? "(none selected)"
                : config.Block + Label(block, block == Check.Yes && _targetSubgrid != "" ? "found, on " + _targetSubgrid : "found", "NOT FOUND");

            var sb = new StringBuilder();
            sb.Append("Status: ").Append(headline);
            sb.Append("\nMode: ").Append(config.Sending ? "Send to target" : "Pull from target");
            sb.Append("\nGrid: ").Append(gridLabel);
            sb.Append("\nBlock: ").Append(blockLabel);
            if (inventories != "") sb.Append("\n\n").Append(inventories);
            sb.Append("\n\n").Append(SettingsLine());
            var status = sb.ToString();

            // Only redraw the dropdowns when something they display changed; redrawing while the player has a
            // dropdown open would close it.
            var rangeState = (UsesOwnGrid(config) ? "own" : grid.ToString()) + "|" + block + "|" + config.Grid + "|" + config.Block;
            if (rangeState != _rangeState)
            {
                _rangeState = rangeState;
                TeleporterTerminalControls.Refresh(_cargoTeleporter);
            }

            if (status == _status) return;
            _status = status;
            Terminal.RefreshCustomInfo(); // refreshes the info panel live while the terminal is open
        }

        // "Speed: 1 stack / 1.7 s, Power: 1 MW" - what the server settings currently give this block.
        private string SettingsLine()
        {
            var settings = ServerConfigSession.Current;
            var seconds = Math.Round(settings.CycleSteps * ServerConfig.StepTicks / 60.0, 1);
            var speed = "Speed: " + settings.StacksPerCycle + (settings.StacksPerCycle == 1 ? " stack / " : " stacks / ") + seconds + " s";
            if (!_basePowerKnown && !_powerOverridden) return speed;

            var working = _powerOverridden ? _workingPower : _basePower;
            var idle = _powerOverridden ? _idlePower : _basePower;
            var current = _working ? working : idle;
            return speed + "\nPower: " + Math.Round(current, 2) + " MW"
                   + (Math.Abs(working - idle) > 0.0001f ? " (idle " + Math.Round(idle, 2) + " / working " + Math.Round(working, 2) + ")" : "");
        }

        /// <summary>
        /// Applies the server's power setting to this block's power sink. Does nothing while the setting equals the
        /// block definition's own power use, so default servers keep the game's untouched behaviour.
        /// </summary>
        private void ApplyPower()
        {
            try
            {
                if (_cargoTeleporter == null || _cargoTeleporter.MarkedForClose) return;

                var sink = ((IMyCubeBlock) _cargoTeleporter).ResourceSink; // the mod API exposes the power sink on the block
                if (sink == null)
                {
                    LogPower("no power sink found on " + _cargoTeleporter.DisplayNameText + "; power settings are not applied");
                    return;
                }

                if (!_basePowerKnown)
                {
                    _basePower = sink.MaxRequiredInputByType(Electricity);
                    _basePowerKnown = true;
                }

                var settings = ServerConfigSession.Current;
                var large = _cargoTeleporter.CubeGrid.GridSizeEnum == MyCubeSize.Large;
                var working = large ? settings.PowerLargeMW : settings.PowerSmallMW;
                var idle = large ? settings.EffectiveIdleLargeMW : settings.EffectiveIdleSmallMW;
                var unchanged = !_powerOverridden && Math.Abs(working - _basePower) < 0.0001f && Math.Abs(idle - _basePower) < 0.0001f;
                LogPower(_cargoTeleporter.DisplayNameText + ": definition power " + _basePower + " MW, settings working " + working
                             + " MW / idle " + idle + " MW -> " + (unchanged ? "definition left untouched" : "override applied"));
                if (unchanged) return;

                _workingPower = working;
                _idlePower = idle;
                _powerOverridden = true;
                sink.SetMaxRequiredInputByType(Electricity, Math.Max(working, idle));
                sink.SetRequiredInputFuncByType(Electricity, RequiredPower);
                sink.SetRequiredInputByType(Electricity, RequiredPower());
                _status = null; // so the next status refresh shows the new numbers
            }
            catch (Exception ex)
            {
                Logging.WriteLine(ex.ToString());
            }
        }

        // One line per call (rare: at world start and when the settings arrive) in the mod's log file.
        private void LogPower(string message)
        {
            Logging.WriteLine("Power: " + message);
        }

        // Off: 0. Enabled and transferring: working power. Enabled otherwise: idle power.
        private float RequiredPower()
        {
            if (!((IMyFunctionalBlock) _cargoTeleporter).Enabled || !_cargoTeleporter.IsFunctional) return 0f;
            return _working ? _workingPower : _idlePower;
        }

        // The working/idle state changed: tell the sink right away instead of waiting for it to poll.
        private void PushPower()
        {
            if (!_powerOverridden) return;

            try
            {
                var sink = ((IMyCubeBlock) _cargoTeleporter).ResourceSink; // the mod API exposes the power sink on the block
                if (sink != null) sink.SetRequiredInputByType(Electricity, RequiredPower());
            }
            catch (Exception ex)
            {
                Logging.WriteLine(ex.ToString());
            }
        }

        private static string Label(Check check, string yes, string no)
        {
            return check == Check.Yes ? " (" + yes + ")" : check == Check.No ? " (" + no + ")" : "";
        }

        private void AppendingCustomInfo(IMyTerminalBlock block, StringBuilder sb)
        {
            sb.Clear();
            sb.Append(_status);
        }

        private void Write(string v)
        {
            if (Config.enableDebug) Logging.WriteLine(_cargoTeleporter.CubeGrid.DisplayName + " - " + _cargoTeleporter.DisplayNameText + ": " + v);
        }
    }
}
