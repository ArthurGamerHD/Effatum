using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using MyShipConnectorStatus = Sandbox.ModAPI.Ingame.MyShipConnectorStatus;

namespace BuildersToolkit.Common.Editing
{
    /// <summary>The parts Link joins, and which joins which.</summary>
    public enum LinkPart
    {
        None,
        RotorBase,
        RotorHead,
        PistonBase,
        PistonHead,
        Connector
    }

    public static class LinkParts
    {
        /// <remarks>
        /// By the game's families, so modded parts count too: rotor bases are rotors, hinges and suspensions, rotor
        /// heads are rotor and hinge heads and wheels. Which head a base takes is the game's to decide.
        /// </remarks>
        public static LinkPart KindOf(IMyCubeBlock block)
        {
            if (block is IMyMotorBase)
                return LinkPart.RotorBase;
            if (block is IMyMotorRotor)
                return LinkPart.RotorHead;
            if (block is IMyPistonBase)
                return LinkPart.PistonBase;
            if (block is IMyPistonTop)
                return LinkPart.PistonHead;
            if (block is IMyShipConnector)
                return LinkPart.Connector;
            return LinkPart.None;
        }

        public static bool Matches(LinkPart first, LinkPart second)
        {
            switch (first)
            {
                case LinkPart.RotorBase: return second == LinkPart.RotorHead;
                case LinkPart.RotorHead: return second == LinkPart.RotorBase;
                case LinkPart.PistonBase: return second == LinkPart.PistonHead;
                case LinkPart.PistonHead: return second == LinkPart.PistonBase;
                case LinkPart.Connector: return second == LinkPart.Connector;
                default: return false;
            }
        }

        /// <summary>The part joined to this one now: a base's head, a head's base, a locked connector's other; or null.</summary>
        public static IMyCubeBlock HeldBy(IMyCubeBlock part)
        {
            var connector = part as IMyShipConnector;
            if (connector != null)
                return connector.Status == MyShipConnectorStatus.Connected ? connector.OtherConnector : null;
            var mechanical = part as IMyMechanicalConnectionBlock;
            if (mechanical != null)
                return mechanical.IsAttached ? mechanical.Top : null;
            var top = part as IMyAttachableTopBlock;
            return top != null ? top.Base : null;
        }

        public static bool IsBase(LinkPart part)
        {
            return part == LinkPart.RotorBase || part == LinkPart.PistonBase;
        }
    }
}
