using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CargoTeleporter
{
    /// <summary>An RGB colour (0-255 per channel); kept free of game types so it can be unit tested.</summary>
    public struct GlowColor
    {
        public readonly byte R, G, B;

        public GlowColor(byte r, byte g, byte b)
        {
            R = r;
            G = g;
            B = b;
        }

        public override string ToString()
        {
            return "#" + R.ToString("X2", CultureInfo.InvariantCulture) + G.ToString("X2", CultureInfo.InvariantCulture)
                   + B.ToString("X2", CultureInfo.InvariantCulture);
        }

        /// <summary>Parses "#RRGGBB", "RRGGBB" or "R,G,B"; false for anything else.</summary>
        public static bool TryParse(string text, out GlowColor color)
        {
            color = new GlowColor();
            if (string.IsNullOrEmpty(text)) return false;

            text = text.Trim();
            if (text.IndexOf(',') >= 0)
            {
                var parts = text.Split(',');
                int r, g, b;
                if (parts.Length != 3
                    || !int.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out r)
                    || !int.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out g)
                    || !int.TryParse(parts[2].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out b)
                    || !InRange(r) || !InRange(g) || !InRange(b))
                    return false;

                color = new GlowColor((byte) r, (byte) g, (byte) b);
                return true;
            }

            if (text.StartsWith("#")) text = text.Substring(1);
            int value;
            if (text.Length != 6 || !int.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value))
                return false;

            color = new GlowColor((byte) (value >> 16), (byte) (value >> 8), (byte) value);
            return true;
        }

        private static bool InRange(int channel)
        {
            return channel >= 0 && channel <= 255;
        }
    }

    /// <summary>
    /// Settings of the player on this machine (not the server): the glow colours of the teleporter model. Read once when a
    /// world loads from the mod's local storage; every player sees their own colours, nothing is synced.
    /// No game dependencies, so it can be unit tested outside of Space Engineers.
    /// </summary>
    public sealed class ClientConfig
    {
        public const string SectionName = "CargoTeleporter";

        /// <summary>False = leave the model's glow to the game (green when on, red when off).</summary>
        public bool CustomGlow = true;
        /// <summary>Glow while the teleporter is transferring items.</summary>
        public GlowColor WorkingGlow = new GlowColor(0, 255, 0);
        /// <summary>Glow while the teleporter is on but idle.</summary>
        public GlowColor IdleGlow = new GlowColor(255, 170, 0);

        public static ClientConfig Default
        {
            get { return new ClientConfig(); }
        }

        /// <summary>Parses the file text. Unknown keys and invalid values keep their default.</summary>
        public static ClientConfig Parse(string text)
        {
            var config = new ClientConfig();
            if (string.IsNullOrEmpty(text)) return config;

            var inSection = false;
            foreach (var rawLine in text.Split('\n'))
            {
                var line = rawLine.Trim();
                if (line.Length == 0 || line[0] == ';') continue;

                // '#' starts a comment only at the beginning of a line; "#RRGGBB" values are fine after the '='.
                if (line[0] == '#') continue;

                if (line[0] == '[' && line[line.Length - 1] == ']')
                {
                    inSection = string.Equals(line.Substring(1, line.Length - 2).Trim(), SectionName, StringComparison.OrdinalIgnoreCase);
                    continue;
                }

                if (!inSection) continue;

                var equals = line.IndexOf('=');
                if (equals <= 0) continue;

                var key = line.Substring(0, equals).Trim().ToLowerInvariant();
                var value = line.Substring(equals + 1).Trim();
                GlowColor color;
                switch (key)
                {
                    case "customglow":
                        if (string.Equals(value, "true", StringComparison.OrdinalIgnoreCase)) config.CustomGlow = true;
                        else if (string.Equals(value, "false", StringComparison.OrdinalIgnoreCase)) config.CustomGlow = false;
                        break;
                    case "workingglowcolor":
                        if (GlowColor.TryParse(value, out color)) config.WorkingGlow = color;
                        break;
                    case "idleglowcolor":
                        if (GlowColor.TryParse(value, out color)) config.IdleGlow = color;
                        break;
                }
            }

            return config;
        }

        public string ToFileText()
        {
            var sb = new StringBuilder();
            sb.Append("; Cargo Teleporter settings of this player (every player has their own file; nothing is synced).\n");
            sb.Append("; Read once when a world loads: edit this file and reload the world to apply changes.\n");
            sb.Append('[').Append(SectionName).Append("]\n");
            sb.Append("; false = leave the glow to the game (green when on, red when off).\n");
            sb.Append("CustomGlow=").Append(CustomGlow ? "true" : "false").Append('\n');
            sb.Append("; Colours as #RRGGBB or R,G,B. Red (off / no power) and black (damaged) are always the game's own.\n");
            sb.Append("; While transferring items:\n");
            sb.Append("WorkingGlowColor=").Append(WorkingGlow).Append('\n');
            sb.Append("; While on but idle:\n");
            sb.Append("IdleGlowColor=").Append(IdleGlow);
            return sb.ToString();
        }

        private static readonly string[] KnownKeys = { "customglow", "workingglowcolor", "idleglowcolor" };

        /// <summary>True when an existing file does not mention a setting at all (an older version); it is then rewritten with the same values.</summary>
        public static bool NeedsUpgrade(string text)
        {
            var present = new HashSet<string>();
            foreach (var rawLine in (text ?? "").Split('\n'))
            {
                var line = rawLine.Trim().TrimStart(';').Trim();
                var equals = line.IndexOf('=');
                if (equals > 0) present.Add(line.Substring(0, equals).Trim().ToLowerInvariant());
            }

            foreach (var key in KnownKeys)
                if (!present.Contains(key)) return true;

            return false;
        }
    }
}
