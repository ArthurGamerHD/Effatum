using System.Collections.Generic;
using BuildersToolkit.Common;
using BuildersToolkit.Common.Networking;
using Generated;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRage.ModAPI;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>The characters the server parked, held hidden and still on this client while they stay parked.</summary>
    public static class ParkedCharacters
    {
        static readonly HashSet<long> Parked = new HashSet<long>();
        static readonly List<long> Gone = new List<long>();

        [NetworkCallback(typeof(ParkedCharacterPacket), NetworkCallbackFilter.FromServer | NetworkCallbackFilter.IsClient)]
        internal static void OnState(ReceivedPacketEventArgs args)
        {
            var packet = args.UnWrap<ParkedCharacterPacket>();
            if (packet == null)
                return;
            if (packet.Parked)
            {
                Parked.Add(packet.EntityId);
                return;
            }

            Parked.Remove(packet.EntityId);
            IMyCharacter character = Find(packet.EntityId);
            if (character != null)
                ParkedState.Release(character);
        }

        /// <summary>Each frame: hides the parked characters again; the game shows them whenever it updates them.</summary>
        public static void Update()
        {
            foreach (long id in Parked)
            {
                IMyCharacter character = Find(id);
                if (character == null)
                    Gone.Add(id);
                else
                    ParkedState.Hold(character);
            }
            foreach (long id in Gone)
                Parked.Remove(id);
            Gone.Clear();
        }

        public static void Unload()
        {
            Parked.Clear();
            Gone.Clear();
        }

        static IMyCharacter Find(long id)
        {
            IMyEntity entity;
            return MyAPIGateway.Entities.TryGetEntityById(id, out entity) && !entity.MarkedForClose
                ? entity as IMyCharacter
                : null;
        }
    }
}
