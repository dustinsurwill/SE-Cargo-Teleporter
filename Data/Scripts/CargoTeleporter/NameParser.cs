using System.Collections.Generic;

namespace CargoTeleporter
{
    /// <summary>The settings encoded in a teleporter's name, e.g. "Teleporter [G:Station] [T:Cargo 1]".</summary>
    public struct TeleporterTarget
    {
        /// <summary>True when the name contains a [T:..] or [F:..] tag.</summary>
        public bool HasMode;
        /// <summary>True for [T:..] (push into target), false for [F:..] (pull from target).</summary>
        public bool Sending;
        /// <summary>Target block name; empty when not set.</summary>
        public string Block;
        /// <summary>True when the name contains a [G:..] tag (even an empty one).</summary>
        public bool HasGrid;
        /// <summary>Target grid name; empty when not set (= the teleporter's own grid).</summary>
        public string Grid;

        public bool HasAny { get { return HasMode || HasGrid; } }
    }

    /// <summary>
    /// Parses and strips the [T:..] / [F:..] / [G:..] tags in a teleporter's name.
    /// No game dependencies, so it can be unit tested outside of Space Engineers.
    /// </summary>
    public static class NameParser
    {
        private struct Tag
        {
            public char Mode; // 'T', 'F' or 'G'
            public string Name;
            public int Start;
            public int End; // exclusive
        }

        public static TeleporterTarget Parse(string displayName)
        {
            var result = new TeleporterTarget { Block = "", Grid = "" };
            foreach (var tag in Scan(displayName))
            {
                switch (tag.Mode)
                {
                    case 'T':
                    case 'F':
                        result.Block = tag.Name;
                        result.Sending = tag.Mode == 'T';
                        result.HasMode = true;
                        break;
                    case 'G':
                        result.Grid = tag.Name;
                        result.HasGrid = true;
                        break;
                }

                if (result.Block != "" && result.Grid != "") break;
            }

            return result;
        }

        /// <summary>Returns the name with every [T:..]/[F:..]/[G:..] tag removed and the leftover spacing tidied.</summary>
        public static string Strip(string displayName)
        {
            var name = displayName ?? "";
            var tags = Scan(name);
            for (var i = tags.Count - 1; i >= 0; i--)
                name = name.Remove(tags[i].Start, tags[i].End - tags[i].Start);
            while (name.Contains("  ")) name = name.Replace("  ", " ");
            return name.Trim();
        }

        private static List<Tag> Scan(string displayName)
        {
            var tags = new List<Tag>();
            if (string.IsNullOrEmpty(displayName)) return tags;

            var index = 0;
            while (index < displayName.Length)
            {
                var start = displayName.IndexOf('[', index);
                if (start == -1) break;

                var stop = displayName.IndexOf(']', start);
                if (stop == -1) break;

                var delimiter = displayName.IndexOf(':', start, stop - start);
                if (delimiter == -1)
                {
                    index = stop + 1; // no ':' in this pair; skip the whole pair
                    continue;
                }

                var mode = displayName.Substring(start + 1, delimiter - start - 1).Trim();
                if (mode.Length != 1)
                {
                    index = start + 1; // not a mode; resume right after this '['
                    continue;
                }

                var modeChar = char.ToUpperInvariant(mode[0]);
                if (modeChar != 'T' && modeChar != 'F' && modeChar != 'G')
                {
                    index = start + 1;
                    continue;
                }

                tags.Add(new Tag
                {
                    Mode = modeChar,
                    Name = displayName.Substring(delimiter + 1, stop - delimiter - 1).Trim(),
                    Start = start,
                    End = stop + 1
                });
                index = stop + 1;
            }

            return tags;
        }
    }
}
