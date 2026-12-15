using System;
using Adk.Utils;
using BuildersToolkit.Common.Networking;
using Generated;
using Sandbox.Game;
using Sandbox.ModAPI;
using VRage.Utils;

namespace BuildersToolkit.Server
{
    /// <summary>
    /// Keeps each player's <see cref="PlayerOptions"/> as variables of the world's save: one per Steam id, and one
    /// for the host's seat, which the host also writes. Whoever hosts the world loads the host's: a save handed to a
    /// friend keeps the setup it was made with. A dedicated server has no host.
    /// </summary>
    public static class PlayerOptionsStore
    {
        const string PREFIX = "BuildersToolkit.Options.";
        const string HOST_KEY = PREFIX + "Host";

        [NetworkCallback(typeof(PlayerOptionsPacket), NetworkCallbackFilter.IsServer)]
        internal static void OnSave(ReceivedPacketEventArgs args)
        {
            var packet = args.UnWrap<PlayerOptionsPacket>();
            if (packet == null || packet.Options == null || MyAPIGateway.Players.TryGetIdentityId(args.SenderId) == 0)
                return;
            PlayerOptions options = packet.Options;
            if (options.Tool != null && options.Tool.Length > PlayerOptions.MAX_TOOL_LENGTH)
                options.Tool = null;
            string xml = MyAPIGateway.Utilities.SerializeToXML(options);
            MyAPIGateway.Utilities.SetVariable(PlayerKey(args.SenderId), xml);
            if (IsHost(args.SenderId))
                MyAPIGateway.Utilities.SetVariable(HOST_KEY, xml);
        }

        [NetworkCallback(typeof(PlayerOptionsRequestPacket), NetworkCallbackFilter.IsServer)]
        internal static void OnRequest(ReceivedPacketEventArgs args)
        {
            if (MyAPIGateway.Players.TryGetIdentityId(args.SenderId) == 0)
                return;
            PlayerOptions options = null;
            if (IsHost(args.SenderId))
                options = Read(HOST_KEY);
            if (options == null)
                options = Read(PlayerKey(args.SenderId));
            // sendToSender: offline and on a listen host the requester is the server itself.
            NetworkManager.Instance.TransmitToPlayer(new PlayerOptionsPacket { Options = options }, args.SenderId, true);
        }

        [NetworkCallback(typeof(ClipboardInputPacket), NetworkCallbackFilter.IsServer)]
        internal static void OnClipboardInput(ReceivedPacketEventArgs args)
        {
            var request = args.UnWrap<ClipboardInputPacket>();
            long identity = MyAPIGateway.Players.TryGetIdentityId(args.SenderId);
            if (request == null || identity == 0)
                return;
            foreach (MyStringId control in VanillaClipboardControls)
                MyVisualScriptLogicProvider.SetPlayerInputBlacklistState(control.String, identity, !request.Block);
        }

        static readonly MyStringId[] VanillaClipboardControls =
        {
            MyControlsSpace.COPY_OBJECT, MyControlsSpace.COPY_OBJECT_DETACHED,
            MyControlsSpace.COPY_OBJECT_MAGNETIC_LOCKS, MyControlsSpace.PASTE_OBJECT, MyControlsSpace.DELETE_OBJECT,
            MyControlsSpace.DELETE_OBJECT_DETACHED, MyControlsSpace.DELETE_OBJECT_MAGNETIC_LOCKS
        };

        static bool IsHost(ulong sender)
        {
            return !MyAPIGateway.Utilities.IsDedicated && sender == MyAPIGateway.Multiplayer.MyId;
        }

        static string PlayerKey(ulong sender)
        {
            return PREFIX + sender;
        }

        static PlayerOptions Read(string key)
        {
            string xml;
            if (!MyAPIGateway.Utilities.GetVariable(key, out xml) || string.IsNullOrEmpty(xml))
                return null;
            try
            {
                return MyAPIGateway.Utilities.SerializeFromXML<PlayerOptions>(xml);
            }
            catch (Exception e)
            {
                LogHelper.Log(MyLogSeverity.Error,"BuildersToolkit: saved options '" + key + "' unreadable: " + e.Message);
                return null;
            }
        }
    }
}
