using Sandbox.ModAPI;
using VRage.Game.ModAPI;

namespace CargoTeleporter
{
    public static class OwnershipUtils
    {
        /// <summary>
        /// True when the teleporter's owner may use <paramref name="other"/> (an antenna used as a relay, or a target block).
        /// This is the game's own terminal access test, the one the terminal's remote access uses: the owner, players
        /// the block is shared with (faction / "all" share mode) and unowned blocks. Blocks of other players, and of
        /// players without a faction, are not accessible.
        /// </summary>
        public static bool CanAccess(IMyCubeBlock teleporter, IMyCubeBlock other)
        {
            if (teleporter == null || other == null) return false;

            var owner = teleporter.OwnerId;
            if (owner == 0) return other.OwnerId == 0; // an unowned teleporter only reaches unowned blocks

            var terminalBlock = other as IMyTerminalBlock;
            return terminalBlock != null && terminalBlock.HasPlayerAccess(owner);
        }
    }
}
