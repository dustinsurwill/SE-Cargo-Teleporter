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
        public static IEnumerable<IMyCubeGrid> Enumerate(IMyCubeBlock teleporter, Action<string> log = null)
        {
            var toProcess = new List<IMyCubeGrid> { teleporter.CubeGrid };
            var processed = new HashSet<IMyCubeGrid>();
            var antennaCache = new Dictionary<IMyCubeGrid, IMyRadioAntenna[]>(); // working antennas per candidate grid

            while (toProcess.Count > 0)
            {
                var processing = toProcess[toProcess.Count - 1];
                toProcess.RemoveAt(toProcess.Count - 1);
                if (processed.Contains(processing)) continue;

                processed.Add(processing); // before expanding, so the grid's own antennas don't queue it again
                if (log != null) log("Processing Grid: \"" + processing.DisplayName + "\"");
                yield return processing;

                // Grids attached with rotors, pistons, hinges or suspensions (subgrids) belong to this grid: they are
                // reachable without an antenna, and their antennas count too.
                var attached = MyAPIGateway.GridGroups.GetGroup(processing, GridLinkTypeEnum.Mechanical);
                if (attached != null)
                {
                    foreach (var subgrid in attached)
                        if (!processed.Contains(subgrid) && !toProcess.Contains(subgrid)) toProcess.Add(subgrid);
                }

                var gridBlocks = processing.GetFatBlocks<IMyCubeBlock>().ToArray();

                // Radio: both ends need a working antenna and must be in range of each other.
                foreach (var antenna in gridBlocks
                             .Where(x => x is IMyRadioAntenna && OwnershipUtils.CanAccess(teleporter, x))
                             .Cast<IMyRadioAntenna>()
                             .Where(IsWorkingBroadcaster))
                {
                    var from = antenna;
                    var sphere = new BoundingSphereD(antenna.GetPosition(), antenna.Radius);
                    QueueGrids(processing, sphere, processed, toProcess, log, grid => HasAntennaInMutualRange(grid, from, teleporter, antennaCache));
                }

                foreach (var antenna in gridBlocks
                             .Where(x => x is IMyLaserAntenna && OwnershipUtils.CanAccess(teleporter, x))
                             .Cast<IMyLaserAntenna>()
                             .Where(x => x.IsWorking && x.Status == MyLaserAntennaStatus.Connected))
                {
                    // The game only keeps a laser link Connected while both antennas are working.
                    var sphere = new BoundingSphereD(antenna.TargetCoords, 1);
                    QueueGrids(processing, sphere, processed, toProcess, log, grid => HasConnectedLaser(grid, teleporter));
                }
            }
        }

        /// <summary>
        /// The grid together with everything attached to it with rotors, pistons, hinges or suspensions (its subgrids).
        /// For the player that is one "grid"; the first element is not necessarily the parent, see <see cref="ParentOf"/>.
        /// </summary>
        public static List<IMyCubeGrid> ClusterOf(IMyCubeGrid grid)
        {
            var group = MyAPIGateway.GridGroups.GetGroup(grid, GridLinkTypeEnum.Mechanical);
            return group != null && group.Count > 0 ? group : new List<IMyCubeGrid> { grid };
        }

        /// <summary>The parent of an attached group: its biggest grid (by bounding box), the lowest id on a tie.</summary>
        public static IMyCubeGrid ParentOf(IMyCubeGrid grid)
        {
            IMyCubeGrid best = null;
            var bestVolume = -1.0;
            foreach (var candidate in ClusterOf(grid))
            {
                var volume = candidate.LocalAABB.Volume();
                if (best == null || volume > bestVolume || (volume == bestVolume && candidate.EntityId < best.EntityId))
                {
                    best = candidate;
                    bestVolume = volume;
                }
            }

            return best ?? grid;
        }

        /// <summary>Like <see cref="Enumerate"/> but one entry per attached group: only the parent grids.</summary>
        public static IEnumerable<IMyCubeGrid> EnumerateParents(IMyCubeBlock teleporter, Action<string> log = null)
        {
            var seen = new HashSet<long>();
            foreach (var grid in Enumerate(teleporter, log))
            {
                var parent = ParentOf(grid);
                if (seen.Add(parent.EntityId)) yield return parent;
            }
        }

        /// <summary>
        /// True when the config points at the teleporter's own grid or one of its subgrids (no grid selected, or one
        /// of the grids attached to the teleporter's grid).
        /// </summary>
        public static bool IsOwnGrid(TeleporterConfig config, IMyCubeGrid own)
        {
            var cluster = ClusterOf(own);
            return config.GridId != 0
                ? cluster.Any(x => x.EntityId == config.GridId)
                : (config.Grid == "" || cluster.Any(x => x.DisplayName == config.Grid));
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

        public static IMyCubeBlock FindBlockInGrids(IEnumerable<IMyCubeGrid> grids, long id, string name, Func<IMyCubeBlock, bool> allowed)
        {
            return FindBlock(grids.SelectMany(x => x.GetFatBlocks<IMyCubeBlock>()), id, name, allowed);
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
        /// Blocks with an inventory on <paramref name="grids"/> (a grid and its subgrids) that the teleporter can target,
        /// sorted by name.
        /// </summary>
        public static List<IMyCubeBlock> GetStorageBlocks(IEnumerable<IMyCubeGrid> grids, IMyCubeBlock teleporter)
        {
            return grids.SelectMany(x => x.GetFatBlocks<IMyCubeBlock>())
                .Where(x => x != null && x.EntityId != teleporter.EntityId && x.HasInventory
                            && OwnershipUtils.CanAccess(teleporter, x))
                .OrderBy(x => x.DisplayNameText, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        // Enabled, functional, powered and transmitting.
        private static bool IsWorkingBroadcaster(IMyRadioAntenna antenna)
        {
            return antenna.Enabled && antenna.IsFunctional && antenna.IsWorking && antenna.IsBroadcasting;
        }

        /// <summary>
        /// True when <paramref name="grid"/> has a working antenna that is within range of <paramref name="from"/> and
        /// that also reaches <paramref name="from"/> back, i.e. the distance is within the smaller of the two radii.
        /// </summary>
        private static bool HasAntennaInMutualRange(IMyCubeGrid grid, IMyRadioAntenna from, IMyCubeBlock teleporter,
            Dictionary<IMyCubeGrid, IMyRadioAntenna[]> cache)
        {
            IMyRadioAntenna[] candidates;
            if (!cache.TryGetValue(grid, out candidates))
            {
                // The receiving "grid" is the whole attached group: an antenna on any of its grids counts.
                candidates = ClusterOf(grid).SelectMany(x => x.GetFatBlocks<IMyCubeBlock>()).OfType<IMyRadioAntenna>()
                    .Where(IsWorkingBroadcaster).ToArray();
                cache[grid] = candidates;
            }

            var origin = from.GetPosition();
            return candidates.Any(other =>
            {
                if (!OwnershipUtils.CanAccess(teleporter, other as IMyCubeBlock)) return false;

                var range = Math.Min(from.Radius, other.Radius);
                return Vector3D.DistanceSquared(origin, other.GetPosition()) <= (double) range * range;
            });
        }

        /// <summary>True when <paramref name="grid"/> has a working, connected laser antenna the teleporter's owner may use.</summary>
        private static bool HasConnectedLaser(IMyCubeGrid grid, IMyCubeBlock teleporter)
        {
            return ClusterOf(grid).SelectMany(g => g.GetFatBlocks<IMyCubeBlock>()).Any(x =>
            {
                var laser = x as IMyLaserAntenna;
                return laser != null && laser.IsWorking && laser.Status == MyLaserAntennaStatus.Connected
                       && OwnershipUtils.CanAccess(teleporter, x);
            });
        }

        private static void QueueGrids(IMyCubeGrid from, BoundingSphereD sphere, HashSet<IMyCubeGrid> processed,
            List<IMyCubeGrid> toProcess, Action<string> log, Func<IMyCubeGrid, bool> accept)
        {
            var found = MyAPIGateway.Entities.GetEntitiesInSphere(ref sphere)
                .Where(x => x is IMyCubeGrid)
                .Cast<IMyCubeGrid>()
                .Where(x => !processed.Contains(x) && !toProcess.Contains(x))
                .Where(x => accept == null || accept(x))
                .ToArray();
            if (found.Length == 0) return;

            if (log != null) log("Found grids to check: " + string.Join(", ", found.Select(x => "\"" + x.DisplayName + "\"")));
            toProcess.AddRange(found);
        }
    }
}
