using System.Collections.Generic;
using BuildersToolkit.Common;
using BuildersToolkit.Common.Networking;
using Generated;
using Sandbox.Game;
using Sandbox.Game.Components;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRage.Utils;

namespace BuildersToolkit.Server
{
    /// <summary>
    /// Parks the character of a player in the full-screen editor: hidden from everyone and immune to damage. Its
    /// oxygen, hydrogen and energy are full and its stats (health, food, radiation) as a fresh character's, so the game
    /// plays no low-fuel line and no hunger or wound effect meanwhile; release gives back the values it parked with.
    /// Its owner's client carries it along with the editor's camera (<c>NoClip</c>). The character stays the player's
    /// controlled entity, so the game never sees a player without one, and a save made meanwhile keeps it.
    /// </summary>
    public static class CharacterParking
    {
        const int HOLD_TICKS = 10;
        const int RESEND_TICKS = 300;

        sealed class Parked
        {
            public IMyCharacter Character;
            public ulong Owner;
            public long Identity;
            public float Oxygen;
            public float Hydrogen;
            public float Energy;
            public readonly Dictionary<MyStringHash, float> Stats = new Dictionary<MyStringHash, float>();
            public readonly HashSet<ulong> Told = new HashSet<ulong>();
        }

        static readonly Dictionary<ulong, Parked> ByOwner = new Dictionary<ulong, Parked>();
        static readonly List<IMyPlayer> Players = new List<IMyPlayer>();
        static readonly List<ulong> Gone = new List<ulong>();
        static bool _damageHandler;
        static int _tick;

        public static void Unload()
        {
            _damageHandler = false;
            ByOwner.Clear();
            Players.Clear();
            Gone.Clear();
        }

        [NetworkCallback(typeof(EditorParkPacket), NetworkCallbackFilter.IsServer)]
        internal static void OnRequest(ReceivedPacketEventArgs args)
        {
            var request = args.UnWrap<EditorParkPacket>();
            if (request == null)
                return;
            if (!request.Park)
            {
                Release(args.SenderId);
                return;
            }

            string denied;
            IMyPlayer player = FindPlayer(args.SenderId);
            IMyCharacter character = player != null ? player.Character : null;
            if (character == null || character.IsDead || !JobServer.CanUseTools(args.SenderId, out denied) ||
                ByOwner.ContainsKey(args.SenderId))
                return;
            Park(player, character);
        }

        static void Park(IMyPlayer player, IMyCharacter character)
        {
            var parked = new Parked
            {
                Character = character,
                Owner = player.SteamUserId,
                Identity = player.IdentityId,
                Oxygen = MyVisualScriptLogicProvider.GetPlayersOxygenLevel(player.IdentityId),
                Hydrogen = MyVisualScriptLogicProvider.GetPlayersHydrogenLevel(player.IdentityId),
                Energy = MyVisualScriptLogicProvider.GetPlayersEnergyLevel(player.IdentityId)
            };
            var stats = Stats(character);
            if (stats != null)
                foreach (MyEntityStat stat in stats.Stats)
                    parked.Stats[stat.StatId] = stat.Value;
            ByOwner[parked.Owner] = parked;
            ParkedState.Hold(character);
            FillNeeds(parked);
            Tell(parked);
        }

        static void Release(ulong owner)
        {
            Parked parked;
            if (!ByOwner.TryGetValue(owner, out parked))
                return;
            ByOwner.Remove(owner);
            if (!parked.Character.MarkedForClose && !parked.Character.IsDead)
                RestoreNeeds(parked);
            ParkedState.Release(parked.Character);
            Broadcast(new ParkedCharacterPacket { EntityId = parked.Character.EntityId, Parked = false });
        }

        /// <summary>Each simulation frame: holds the parked characters and drops those whose player left them.</summary>
        public static void Update()
        {
            // The damage system does not exist yet while the mods load; each session has its own.
            if (!_damageHandler && MyAPIGateway.Session.DamageSystem != null)
            {
                _damageHandler = true;
                MyAPIGateway.Session.DamageSystem.RegisterBeforeDamageHandler(0, BeforeDamage);
            }
            if (ByOwner.Count == 0 || ++_tick < HOLD_TICKS)
                return;
            bool resend = _tick % RESEND_TICKS == 0;
            if (_tick >= RESEND_TICKS)
                _tick = 0;

            foreach (var pair in ByOwner)
            {
                Parked parked = pair.Value;
                IMyPlayer player = FindPlayer(pair.Key);
                if (player == null || player.Character != parked.Character || parked.Character.MarkedForClose ||
                    parked.Character.IsDead)
                {
                    Gone.Add(pair.Key);
                    continue;
                }
                ParkedState.Hold(parked.Character);
                FillNeeds(parked);
                if (resend)
                    Tell(parked);
            }
            foreach (ulong owner in Gone)
                Release(owner);
            Gone.Clear();
        }

        static void FillNeeds(Parked parked)
        {
            SetGases(parked.Identity, 1f, 1f, 1f);
            var stats = Stats(parked.Character);
            if (stats == null)
                return;
            // A fresh character's values: full health and food, but no radiation, whose full would be the worst. A
            // stat that starts full fills to its maximum now, which buffs and mods can raise past the definition's.
            foreach (MyEntityStat stat in stats.Stats)
            {
                float healthy = Healthy(stat);
                if (stat.Value != healthy)
                    stat.Value = healthy;
            }
        }

        static float Healthy(MyEntityStat stat)
        {
            var definition = stat.StatDefinition;
            if (definition == null || definition.DefaultValue >= definition.MaxValue)
                return stat.MaxValue;
            return definition.DefaultValue;
        }

        static void RestoreNeeds(Parked parked)
        {
            SetGases(parked.Identity, parked.Oxygen, parked.Hydrogen, parked.Energy);
            var stats = Stats(parked.Character);
            if (stats == null)
                return;
            foreach (var pair in parked.Stats)
            {
                MyEntityStat stat;
                if (stats.TryGetStat(pair.Key, out stat))
                    stat.Value = pair.Value;
            }
        }

        // A character's is a MyCharacterStatComponent, filed under that type: Get<MyEntityStatComponent> misses it.
        static MyEntityStatComponent Stats(IMyCharacter character)
        {
            foreach (var component in character.Components)
            {
                var stats = component as MyEntityStatComponent;
                if (stats != null)
                    return stats;
            }
            return null;
        }

        static void SetGases(long identity, float oxygen, float hydrogen, float energy)
        {
            MyVisualScriptLogicProvider.SetPlayersOxygenLevel(identity, oxygen);
            MyVisualScriptLogicProvider.SetPlayersHydrogenLevel(identity, hydrogen);
            MyVisualScriptLogicProvider.SetPlayersEnergyLevel(identity, energy);
        }

        static void BeforeDamage(object target, ref MyDamageInformation info)
        {
            var character = target as IMyCharacter;
            if (character == null || ByOwner.Count == 0)
                return;
            foreach (Parked parked in ByOwner.Values)
                if (parked.Character == character)
                {
                    info.Amount = 0;
                    return;
                }
        }

        // Players who joined after the parking are told on the next round.
        static void Tell(Parked parked)
        {
            var packet = new ParkedCharacterPacket { EntityId = parked.Character.EntityId, Parked = true };
            Players.Clear();
            MyAPIGateway.Players.GetPlayers(Players);
            foreach (IMyPlayer player in Players)
                if (parked.Told.Add(player.SteamUserId))
                    Send(packet, player.SteamUserId);
            Players.Clear();
        }

        static void Broadcast(ParkedCharacterPacket packet)
        {
            Players.Clear();
            MyAPIGateway.Players.GetPlayers(Players);
            foreach (IMyPlayer player in Players)
                Send(packet, player.SteamUserId);
            Players.Clear();
        }

        static void Send(ParkedCharacterPacket packet, ulong steamId)
        {
            bool local = !MyAPIGateway.Utilities.IsDedicated && steamId == MyAPIGateway.Multiplayer.MyId;
            NetworkManager.Instance.TransmitToPlayer(packet, steamId, local);
        }

        static IMyPlayer FindPlayer(ulong steamId)
        {
            Players.Clear();
            MyAPIGateway.Players.GetPlayers(Players, p => p.SteamUserId == steamId);
            IMyPlayer player = Players.Count > 0 ? Players[0] : null;
            Players.Clear();
            return player;
        }
    }
}
