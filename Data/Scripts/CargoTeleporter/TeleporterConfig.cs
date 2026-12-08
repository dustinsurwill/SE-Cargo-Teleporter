using System;
using System.Collections.Generic;
using System.Text;

namespace CargoTeleporter
{
    /// <summary>
    /// A teleporter's settings, stored in the block's Custom Data as a small INI-style section:
    /// <code>
    /// [CargoTeleporter]
    /// Mode=Send
    /// Grid=Station 1
    /// Block=Cargo 1
    /// </code>
    /// Custom Data is synced by the game, so no extra networking is needed. Anything else a player
    /// keeps in Custom Data (other sections, notes) is preserved when the section is rewritten.
    /// No game dependencies, so it can be unit tested outside of Space Engineers.
    /// </summary>
    public sealed class TeleporterConfig
    {
        public const string SectionName = "CargoTeleporter";

        /// <summary>True: push this block's inventory into the target. False: pull the target's inventory in.</summary>
        public bool Sending = true;
        /// <summary>Last known target grid name; empty means the teleporter's own grid.</summary>
        public string Grid = "";
        /// <summary>Entity id of the target grid (0 = unknown). Wins over <see cref="Grid"/> so renames don't break the link.</summary>
        public long GridId;
        /// <summary>Last known target block name; empty means nothing selected.</summary>
        public string Block = "";
        /// <summary>Entity id of the target block (0 = unknown). Wins over <see cref="Block"/> so renames don't break the link.</summary>
        public long BlockId;

        public static TeleporterConfig Read(string customData)
        {
            var config = new TeleporterConfig();
            if (string.IsNullOrEmpty(customData)) return config;

            var inSection = false;
            foreach (var rawLine in customData.Split('\n'))
            {
                var line = rawLine.Trim();
                if (IsSectionHeader(line))
                {
                    inSection = string.Equals(line.Substring(1, line.Length - 2).Trim(), SectionName, StringComparison.OrdinalIgnoreCase);
                    continue;
                }

                if (!inSection) continue;

                var equals = line.IndexOf('=');
                if (equals <= 0) continue;

                var key = line.Substring(0, equals).Trim();
                var value = line.Substring(equals + 1).Trim();
                switch (key.ToLowerInvariant())
                {
                    case "mode":
                        config.Sending = !(value.StartsWith("pull", StringComparison.OrdinalIgnoreCase)
                                           || value.StartsWith("from", StringComparison.OrdinalIgnoreCase));
                        break;
                    case "grid":
                        config.Grid = value;
                        break;
                    case "gridid":
                        long.TryParse(value, out config.GridId);
                        break;
                    case "block":
                        config.Block = value;
                        break;
                    case "blockid":
                        long.TryParse(value, out config.BlockId);
                        break;
                }
            }

            return config;
        }

        /// <summary>Returns <paramref name="existingCustomData"/> with this config's section replaced (or appended).</summary>
        public string Write(string existingCustomData)
        {
            var kept = new List<string>();
            var inSection = false;
            if (!string.IsNullOrEmpty(existingCustomData))
            {
                foreach (var rawLine in existingCustomData.Split('\n'))
                {
                    var line = rawLine.TrimEnd('\r');
                    var trimmed = line.Trim();
                    if (IsSectionHeader(trimmed))
                        inSection = string.Equals(trimmed.Substring(1, trimmed.Length - 2).Trim(), SectionName, StringComparison.OrdinalIgnoreCase);

                    if (!inSection) kept.Add(line);
                }
            }

            while (kept.Count > 0 && kept[kept.Count - 1].Trim() == "") kept.RemoveAt(kept.Count - 1);

            var sb = new StringBuilder();
            foreach (var line in kept) sb.Append(line).Append('\n');
            if (kept.Count > 0) sb.Append('\n');
            sb.Append('[').Append(SectionName).Append("]\n");
            sb.Append("Mode=").Append(Sending ? "Send" : "Pull").Append('\n');
            sb.Append("Grid=").Append(Grid ?? "").Append('\n');
            if (GridId != 0) sb.Append("GridId=").Append(GridId).Append('\n');
            sb.Append("Block=").Append(Block ?? "");
            if (BlockId != 0) sb.Append("\nBlockId=").Append(BlockId);
            return sb.ToString();
        }

        /// <summary>Applies tags typed into the block name on top of the stored settings. Tags that are absent change nothing.</summary>
        public void Merge(TeleporterTarget tags)
        {
            if (tags.HasMode)
            {
                Sending = tags.Sending;
                Block = tags.Block ?? "";
                BlockId = 0; // typed by name: resolve by name, the id is filled in once the block is found
            }

            if (tags.HasGrid)
            {
                Grid = tags.Grid ?? "";
                GridId = 0;
            }
        }

        private static bool IsSectionHeader(string trimmedLine)
        {
            return trimmedLine.Length >= 2 && trimmedLine[0] == '[' && trimmedLine[trimmedLine.Length - 1] == ']';
        }
    }
}
