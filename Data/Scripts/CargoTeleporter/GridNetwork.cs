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
