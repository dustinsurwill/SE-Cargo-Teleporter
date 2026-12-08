using System;
using System.Text;
using Sandbox.ModAPI;
using VRage.Game.Components;

namespace CargoTeleporter
{
    /// <summary>
    /// Loads the server-wide settings (see <see cref="ServerConfig"/>) when a world starts. The server (or a single
    /// player's game) reads them from the mod's local storage, creating the file with the defaults if it doesn't exist.
    /// Clients ask the server for them over a mod message so that everyone computes with the same values; until the
    /// answer arrives (or if it never does) a client uses the defaults, i.e. the block definitions.
    /// </summary>
    [MySessionComponentDescriptor(MyUpdateOrder.NoUpdate)]
    public class ServerConfigSession : MySessionComponentBase
    {
        public const string FileName = "CargoTeleporter.cfg";

        private const ushort Channel = 39916; // mod message channel (the workshop id's last digits)
        private static readonly byte[] RequestMessage = { 1 };

        private static bool _registered;

        /// <summary>The settings in effect on this machine.</summary>
        public static ServerConfig Current = ServerConfig.Default;

        /// <summary>Raised when <see cref="Current"/> was replaced (on the server at start, on a client when it arrives).</summary>
        public static event Action Changed;

        public override void BeforeStart()
        {
            try
            {
                if (MyAPIGateway.Multiplayer == null || MyAPIGateway.Utilities == null) return;

                MyAPIGateway.Multiplayer.RegisterSecureMessageHandler(Channel, OnMessage);
                _registered = true;

                if (MyAPIGateway.Multiplayer.IsServer)
                {
                    Current = Load();
                    Notify();
                }
                else
                {
                    MyAPIGateway.Multiplayer.SendMessageToServer(Channel, RequestMessage);
                }
            }
            catch (Exception ex)
            {
                Logging.WriteLine(ex.ToString());
            }
        }

        protected override void UnloadData()
        {
            try
            {
                if (_registered && MyAPIGateway.Multiplayer != null)
                    MyAPIGateway.Multiplayer.UnregisterSecureMessageHandler(Channel, OnMessage);
            }
            catch (Exception ex)
            {
                Logging.WriteLine(ex.ToString());
            }

            _registered = false;
            Current = ServerConfig.Default;
        }

        private static ServerConfig Load()
        {
            try
            {
                if (MyAPIGateway.Utilities.FileExistsInLocalStorage(FileName, typeof(ServerConfigSession)))
                {
                    string text;
                    using (var reader = MyAPIGateway.Utilities.ReadFileInLocalStorage(FileName, typeof(ServerConfigSession)))
                        text = reader.ReadToEnd();

                    var parsed = ServerConfig.Parse(text);
                    if (ServerConfig.NeedsUpgrade(text))
                    {
                        // Written by an older version: add the new settings, keeping the values.
                        using (var writer = MyAPIGateway.Utilities.WriteFileInLocalStorage(FileName, typeof(ServerConfigSession)))
                            writer.Write(parsed.ToFileText());
                    }

                    return parsed;
                }

                // First run: write the defaults, with comments, so the server owner has something to edit.
                using (var writer = MyAPIGateway.Utilities.WriteFileInLocalStorage(FileName, typeof(ServerConfigSession)))
                    writer.Write(ServerConfig.Default.ToFileText());
            }
            catch (Exception ex)
            {
                Logging.WriteLine("Could not read " + FileName + ": " + ex);
            }

            return ServerConfig.Default;
        }

        private static void OnMessage(ushort channel, byte[] data, ulong sender, bool fromServer)
        {
            try
            {
                if (data == null) return;

                if (MyAPIGateway.Multiplayer.IsServer)
                {
                    // A client asking for the settings.
                    if (!fromServer && data.Length == RequestMessage.Length && data[0] == RequestMessage[0])
                        MyAPIGateway.Multiplayer.SendMessageTo(Channel, Encoding.UTF8.GetBytes(Current.ToFileText()), sender);
                }
                else if (fromServer && data.Length > RequestMessage.Length)
                {
                    Current = ServerConfig.Parse(Encoding.UTF8.GetString(data));
                    Notify();
                }
            }
            catch (Exception ex)
            {
                Logging.WriteLine(ex.ToString());
            }
        }

        private static void Notify()
        {
            var changed = Changed;
            if (changed != null) changed();
        }
    }
}
