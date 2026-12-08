using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRageMath;
using IMyLaserAntenna = Sandbox.ModAPI.Ingame.IMyLaserAntenna;
using IMyRadioAntenna = Sandbox.ModAPI.Ingame.IMyRadioAntenna;
using MyLaserAntennaStatus = Sandbox.ModAPI.Ingame.MyLaserAntennaStatus;

namespace CargoTeleporter
{
    /// <summary>Finds the grids reachable from a teleporter through the owner's antenna network.</summary>
    public static class GridNetwork
    {
        /// <summary>
        /// Lazily walks the antenna network starting at <paramref name="start"/> (which is yielded first).
        /// Neighbours of a grid are only looked up when the consumer asks for the next grid, so stopping
        /// early (e.g. once the target was found) avoids the antenna/sphere queries.
        /// </summary>
        public static IEnumerable<IMyCubeGrid> Enumerate(IMyCubeGrid start, Action<string> log = null)
        {
            var toProcess = new List<IMyCubeGrid> { start };
            var processed = new HashSet<IMyCubeGrid>();

            while (toProcess.Count > 0)
            {
                var processing = toProcess[toProcess.Count - 1];
                toProcess.RemoveAt(toProcess.Count - 1);
                if (processed.Contains(processing)) continue;

                if (log != null) log("Processing Grid: \"" + processing.DisplayName + "\"");
                yield return processing;

                var gridBlocks = processing.GetFatBlocks<IMyCubeBlock>().ToArray();

                foreach (var antenna in gridBlocks
                             .Where(x => x is IMyRadioAntenna && OwnershipUtils.IsSameFactionOrOwner(processing, x))
                             .Cast<IMyRadioAntenna>()
                             .Where(x => x.Enabled && x.IsFunctional && x.IsBroadcasting))
                {
                    var sphere = new BoundingSphereD(antenna.GetPosition(), antenna.Radius);
                    QueueGrids(processing, sphere, processed, toProcess, log);
                }

                foreach (var antenna in gridBlocks
                             .Where(x => x is IMyLaserAntenna && OwnershipUtils.IsSameFactionOrOwner(processing, x))
                             .Cast<IMyLaserAntenna>()
                             .Where(x => x.Status == MyLaserAntennaStatus.Connected))
                {
                    var sphere = new BoundingSphereD(antenna.TargetCoords, 1);
                    QueueGrids(processing, sphere, processed, toProcess, log);
                }

                processed.Add(processing);
            }
        }

        /// <summary>True when the config points at the teleporter's own grid (no grid selected, or that grid itself).</summary>
        public static bool IsOwnGrid(TeleporterConfig config, IMyCubeGrid own)
        {
            return config.GridId != 0 ? config.GridId == own.EntityId : (config.Grid == "" || config.Grid == own.DisplayName);
        }

        /// <summary>Finds the configured grid among <paramref name="grids"/>: by id first, then by name. Stops early on an id match.</summary>
        public static IMyCubeGrid FindGrid(IEnumerable<IMyCubeGrid> grids, long id, string name)
        {
            IMyCubeGrid byName = null;
            foreach (var grid in grids)
            {
                if (id != 0 && grid.EntityId == id) return grid;
                if (byName != null || string.IsNullOrEmpty(name) || grid.DisplayName != name) continue;

                if (id == 0) return grid; // no id to wait for
                byName = grid;            // keep looking in case the id turns up
            }

            return byName;
        }

        public static IMyCubeBlock FindBlock(IMyCubeGrid grid, long id, string name, Func<IMyCubeBlock, bool> allowed)
        {
            return FindBlock(grid.GetFatBlocks<IMyCubeBlock>(), id, name, allowed);
        }

        /// <summary>Finds the configured block: by id first, then by name.</summary>
        public static IMyCubeBlock FindBlock(IEnumerable<IMyCubeBlock> blocks, long id, string name, Func<IMyCubeBlock, bool> allowed)
        {
            IMyCubeBlock byName = null;
            foreach (var block in blocks)
            {
                if (block == null || (allowed != null && !allowed(block))) continue;
                if (id != 0 && block.EntityId == id) return block;
                if (byName != null || string.IsNullOrEmpty(name) || block.DisplayNameText != name) continue;

                if (id == 0) return block;
                byName = block;
            }

            return byName;
        }

        /// <summary>
        /// Blocks with an inventory on <paramref name="grid"/> that the teleporter can target, sorted by name.
        /// </summary>
        public static List<IMyCubeBlock> GetStorageBlocks(IMyCubeGrid grid, IMyCubeBlock teleporter)
        {
            // Same-grid targets must be owned by the same owner/faction (see the same-grid lookup in the
            // logic component); targets on other grids are only restricted at grid level.
            var sameGrid = grid == teleporter.CubeGrid;
            return grid.GetFatBlocks<IMyCubeBlock>()
                .Where(x => x != null && x != teleporter && x.HasInventory
                            && (!sameGrid || OwnershipUtils.IsSameFactionOrOwner(teleporter, x)))
                .OrderBy(x => x.DisplayNameText, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static void QueueGrids(IMyCubeGrid from, BoundingSphereD sphere, HashSet<IMyCubeGrid> processed,
            List<IMyCubeGrid> toProcess, Action<string> log)
        {
            var found = MyAPIGateway.Entities.GetEntitiesInSphere(ref sphere)
                .Where(x => x is IMyCubeGrid)
                .Cast<IMyCubeGrid>()
                .Where(x => !processed.Contains(x) && !toProcess.Contains(x) && OwnershipUtils.IsSameFactionOrOwner(from, x))
                .ToArray();
            if (found.Length == 0) return;

            if (log != null) log("Found grids to check: " + string.Join(", ", found.Select(x => "\"" + x.DisplayName + "\"")));
            toProcess.AddRange(found);
        }
    }
}
