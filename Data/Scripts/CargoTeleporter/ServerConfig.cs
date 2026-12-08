using System;
using System.Globalization;
using System.Text;

namespace CargoTeleporter
{
    /// <summary>
    /// Server-wide settings, read once from a file when a world loads (not editable in game). The defaults are exactly
    /// the behaviour of the block definitions, so nothing changes until the file is edited.
    /// No game dependencies, so it can be unit tested outside of Space Engineers.
    /// </summary>
    public sealed class ServerConfig
    {
        public const string SectionName = "CargoTeleporter";

        /// <summary>The logic runs every this many game ticks; a transfer cycle is a whole number of these.</summary>
        public const int StepTicks = 100;

        public const float DefaultPowerLargeMW = 1f;
        public const float DefaultPowerSmallMW = 0.5f;
        public const int DefaultStacksPerCycle = 1;
        public const float DefaultCycleSeconds = 1.67f; // one step

        /// <summary>Power use in megawatts of the Large grid teleporter while it is transferring ("working").</summary>
        public float PowerLargeMW = DefaultPowerLargeMW;
        /// <summary>Power use in megawatts of the Small grid teleporter while it is transferring ("working").</summary>
        public float PowerSmallMW = DefaultPowerSmallMW;
        /// <summary>Idle power of the Large grid teleporter; null = same as <see cref="PowerLargeMW"/>.</summary>
        public float? IdlePowerLargeMW;
        /// <summary>Idle power of the Small grid teleporter; null = same as <see cref="PowerSmallMW"/>.</summary>
        public float? IdlePowerSmallMW;

        /// <summary>Power use of the Large grid teleporter while enabled but not transferring.</summary>
        public float EffectiveIdleLargeMW
        {
            get { return IdlePowerLargeMW ?? PowerLargeMW; }
        }

        /// <summary>Power use of the Small grid teleporter while enabled but not transferring.</summary>
        public float EffectiveIdleSmallMW
        {
            get { return IdlePowerSmallMW ?? PowerSmallMW; }
        }
        /// <summary>How many item stacks are moved per transfer cycle.</summary>
        public int StacksPerCycle = DefaultStacksPerCycle;
        /// <summary>Seconds between transfer cycles (rounded to a whole number of steps, see <see cref="CycleSteps"/>).</summary>
        public float CycleSeconds = DefaultCycleSeconds;

        /// <summary>The settings in effect when there is no file (or a part of it is invalid).</summary>
        public static ServerConfig Default
        {
            get { return new ServerConfig(); }
        }

        /// <summary>Number of 100-tick steps between transfer cycles (at least 1).</summary>
        public int CycleSteps
        {
            get { return Math.Max(1, (int) Math.Round(CycleSeconds * 60f / StepTicks)); }
        }

        /// <summary>Parses the file text. Unknown or invalid values keep their default; out of range values are clamped.</summary>
        public static ServerConfig Parse(string text)
        {
            var config = new ServerConfig();
            if (string.IsNullOrEmpty(text)) return config;

            var inSection = false;
            foreach (var rawLine in text.Split('\n'))
            {
                var line = rawLine.Trim();
                if (line.Length == 0 || line[0] == ';' || line[0] == '#') continue;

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
                float number;
                if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number)
                    || float.IsNaN(number) || float.IsInfinity(number))
                    continue;

                switch (key)
                {
                    case "powerlargeblockmw":
                        config.PowerLargeMW = Clamp(number, 0f, 1000f);
                        break;
                    case "powersmallblockmw":
                        config.PowerSmallMW = Clamp(number, 0f, 1000f);
                        break;
                    case "idlepowerlargeblockmw":
                        config.IdlePowerLargeMW = Clamp(number, 0f, 1000f);
                        break;
                    case "idlepowersmallblockmw":
                        config.IdlePowerSmallMW = Clamp(number, 0f, 1000f);
                        break;
                    case "stackspercycle":
                        config.StacksPerCycle = (int) Clamp((float) Math.Round(number), 1f, 100f);
                        break;
                    case "cycleseconds":
                        config.CycleSeconds = Clamp(number, 0.1f, 3600f);
                        break;
                }
            }

            return config;
        }

        /// <summary>The settings as file text with explanatory comments (also what is sent to clients).</summary>
        public string ToFileText()
        {
            var sb = new StringBuilder();
            sb.Append("; Cargo Teleporter server settings.\n");
            sb.Append("; Read once when a world loads: edit this file and reload the world to apply changes.\n");
            sb.Append("; The values below are the defaults.\n");
            sb.Append('[').Append(SectionName).Append("]\n");
            sb.Append("; Power use in megawatts while the teleporter is transferring items (working).\n");
            sb.Append("PowerLargeBlockMW=").Append(Format(PowerLargeMW)).Append('\n');
            sb.Append("PowerSmallBlockMW=").Append(Format(PowerSmallMW)).Append('\n');
            sb.Append("; Power use in megawatts while it is enabled but not transferring (nothing to move, target full,\n");
            sb.Append("; no target or no connection). While a line is commented out (starts with ;) it is the same as the\n");
            sb.Append("; working power. Remove the ; and change the number to set it.\n");
            sb.Append(IdlePowerLargeMW.HasValue ? "" : "; ").Append("IdlePowerLargeBlockMW=").Append(Format(EffectiveIdleLargeMW)).Append('\n');
            sb.Append(IdlePowerSmallMW.HasValue ? "" : "; ").Append("IdlePowerSmallBlockMW=").Append(Format(EffectiveIdleSmallMW)).Append('\n');
            sb.Append("; How many item stacks are moved per transfer cycle (1 - 100).\n");
            sb.Append("StacksPerCycle=").Append(StacksPerCycle.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("; Seconds between transfer cycles. Rounded to a whole number of steps of 100 game ticks\n");
            sb.Append("; (about 1.67 s); the minimum is one step. Larger values make the teleporter slower.\n");
            sb.Append("CycleSeconds=").Append(Format(CycleSeconds));
            return sb.ToString();
        }

        private static readonly string[] KnownKeys =
        {
            "powerlargeblockmw", "powersmallblockmw", "idlepowerlargeblockmw", "idlepowersmallblockmw", "stackspercycle", "cycleseconds"
        };

        /// <summary>
        /// True when an existing file does not mention one of the settings at all (not even commented out), e.g. because
        /// it was created by an older version. The file is then rewritten with the same values plus the new keys.
        /// </summary>
        public static bool NeedsUpgrade(string text)
        {
            var present = new System.Collections.Generic.HashSet<string>();
            foreach (var rawLine in (text ?? "").Split('\n'))
            {
                var line = rawLine.Trim().TrimStart(';', '#').Trim();
                var equals = line.IndexOf('=');
                if (equals > 0) present.Add(line.Substring(0, equals).Trim().ToLowerInvariant());
            }

            foreach (var key in KnownKeys)
                if (!present.Contains(key)) return true;

            return false;
        }

        private static float Clamp(float value, float min, float max)
        {
            return value < min ? min : value > max ? max : value;
        }

        private static string Format(float value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }
    }
}
