using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Sandbox.ModAPI.Ingame;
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

            Logging.Close();
        }

        public override void UpdateBeforeSimulation100()
        {
            Process();
        }

        // The name or the Custom Data changed: pick the change up now instead of waiting for the next 100th frame.
        private void SettingsChanged(IMyTerminalBlock block)
        {
            if (_importing) return;
            Process();
        }

        private void Process()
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

                bool gridFound;
                var targetBlock = FindTarget(config, out gridFound);
                var gridCheck = gridFound ? Check.Yes : Check.No;

                if (!gridFound)
                {
                    Write("Grid Not Found");
                    SetStatus("Waiting - target grid is out of range", config, gridCheck, Check.NotChecked);
                    return;
                }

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
                string headline;
                if (config.Sending)
                    headline = _inventory.Empty() ? "Idle - teleporter is empty"
                        : targetInventory.IsFull ? "Blocked - target inventory is full"
                        : "Teleporting";
                else
                    headline = targetInventory.Empty() ? "Idle - target is empty"
                        : _inventory.IsFull ? "Blocked - teleporter inventory is full"
                        : "Teleporting";
                SetStatus(headline, config, gridCheck, Check.Yes, inventories);

                if (!targetInventory.IsFull && config.Sending)
                    targetInventory.TransferItemFrom(_inventory, 0, null, true, null, false);
                else if (!targetInventory.Empty() && !_inventory.IsFull && !config.Sending)
                    _inventory.TransferItemFrom(targetInventory, 0, null, true, null, false);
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
            return config.Grid == "" || config.Grid == _cargoTeleporter.CubeGrid.DisplayName;
        }

        private IMyEntity FindTarget(TeleporterConfig config, out bool gridFound)
        {
            Write("Looking for [" + config.Grid + "] " + config.Block);

            if (UsesOwnGrid(config))
            {
                gridFound = true;
                return _cargoTeleporter.CubeGrid.GetFatBlocks().FirstOrDefault(x =>
                    x?.DisplayNameText == config.Block && OwnershipUtils.IsSameFactionOrOwner(_cargoTeleporter, x));
            }

            gridFound = false;
            foreach (var grid in GridNetwork.Enumerate(_cargoTeleporter.CubeGrid, Write))
            {
                if (grid.DisplayName != config.Grid) continue;

                gridFound = true;
                var target = grid.GetFatBlocks<IMyCubeBlock>().FirstOrDefault(x => x?.DisplayNameText == config.Block);
                if (target != null) return target;

                Write("Block \"" + config.Block + "\" not found on grid \"" + grid.DisplayName + "\"");
            }

            return null;
        }

        private static string Describe(IMyInventory inventory)
        {
            return inventory.IsFull ? "Full" : inventory.Empty() ? "Empty" : "Some";
        }

        private void SetStatus(string headline, TeleporterConfig config, Check grid, Check block, string inventories = "")
        {
            var gridLabel = UsesOwnGrid(config) ? "(This grid)" : config.Grid + Label(grid, "in range", "OUT OF RANGE");
            var blockLabel = config.Block == "" ? "(none selected)" : config.Block + Label(block, "found", "NOT FOUND");

            var sb = new StringBuilder();
            sb.Append("Status: ").Append(headline);
            sb.Append("\nMode: ").Append(config.Sending ? "Send to target" : "Pull from target");
            sb.Append("\nGrid: ").Append(gridLabel);
            sb.Append("\nBlock: ").Append(blockLabel);
            if (inventories != "") sb.Append("\n\n").Append(inventories);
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
