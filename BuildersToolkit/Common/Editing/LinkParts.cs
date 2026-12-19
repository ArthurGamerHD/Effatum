using Sandbox.ModAPI;
using VRage.Game.ModAPI;

namespace BuildersToolkit.Common.Editing
{
    /// <summary>The parts the editor's Link joins, and which joins which.</summary>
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

        public static bool IsBase(LinkPart part)
        {
            return part == LinkPart.RotorBase || part == LinkPart.PistonBase;
        }
    }
}
