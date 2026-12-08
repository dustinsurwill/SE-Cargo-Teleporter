using System;
using Sandbox.ModAPI;
using VRage.Game.Components;

namespace CargoTeleporter
{
    /// <summary>
    /// Loads the player's own settings (see <see cref="ClientConfig"/>) when a world starts. They only affect what this
    /// player sees, so every machine reads its own file from its own local storage; nothing is sent over the network.
    /// </summary>
    [MySessionComponentDescriptor(MyUpdateOrder.NoUpdate)]
    public class ClientConfigSession : MySessionComponentBase
    {
        public const string FileName = "CargoTeleporterClient.cfg";

        /// <summary>The settings in effect on this machine.</summary>
        public static ClientConfig Current = ClientConfig.Default;

        public override void BeforeStart()
        {
            // A dedicated server has no screen and no player to read settings for.
            if (MyAPIGateway.Utilities == null || MyAPIGateway.Utilities.IsDedicated) return;

            Current = Load();
        }

        protected override void UnloadData()
        {
            Current = ClientConfig.Default;
        }

        private static ClientConfig Load()
        {
            try
            {
                if (MyAPIGateway.Utilities.FileExistsInLocalStorage(FileName, typeof(ClientConfigSession)))
                {
                    string text;
                    using (var reader = MyAPIGateway.Utilities.ReadFileInLocalStorage(FileName, typeof(ClientConfigSession)))
                        text = reader.ReadToEnd();

                    var parsed = ClientConfig.Parse(text);
                    if (ClientConfig.NeedsUpgrade(text))
                    {
                        // Written by an older version: add the new settings, keeping the values.
                        using (var writer = MyAPIGateway.Utilities.WriteFileInLocalStorage(FileName, typeof(ClientConfigSession)))
                            writer.Write(parsed.ToFileText());
                    }

                    return parsed;
                }

                // First run: write the defaults, with comments, so the player has something to edit.
                using (var writer = MyAPIGateway.Utilities.WriteFileInLocalStorage(FileName, typeof(ClientConfigSession)))
                    writer.Write(ClientConfig.Default.ToFileText());
            }
            catch (Exception ex)
            {
                Logging.WriteLine("Could not read " + FileName + ": " + ex);
            }

            return ClientConfig.Default;
        }
    }
}
