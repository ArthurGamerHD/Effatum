using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using VRage.Game.Entity;
using VRage.ModAPI;

namespace BuildersToolkit.Client.Helpers
{
    /// <summary>
    /// The mod's sounds, all played flat (2D) through one emitter on the local player's entity, made again when that
    /// entity changes: MyGuiAudio, which the game's own HUD uses, is prohibited to mods (as in Arthur's LCD mod,
    /// AudioHelper).
    /// </summary>
    public static class AudioHelper
    {
        /// <summary>The toolbar's slot click (MyToolbar.ActivateItemAtSlot).</summary>
        public static readonly MySoundPair HudClick = new MySoundPair("HudClick");

        public static readonly MySoundPair HudMouseClick = new MySoundPair("HudMouseClick");

        /// <summary>A refused action.</summary>
        public static readonly MySoundPair HudUnable = new MySoundPair("HudUnable");

        /// <summary>The cube builder's turn of a block (MyCubeBuilder.RotateAxis).</summary>
        public static readonly MySoundPair HudRotateBlock = new MySoundPair("HudRotateBlock");

        public static readonly MySoundPair HudColorBlock = new MySoundPair("HudColorBlock");

        public static readonly MySoundPair HudItem = new MySoundPair("HudItem");

        static MyEntity3DSoundEmitter _sEmitter;
        static IMyEntity _sOwner;

        public static void Play(MySoundPair sound)
        {
            var session = MyAPIGateway.Session;
            IMyEntity entity = session != null && session.ControlledObject != null ? session.ControlledObject.Entity
                : session != null && session.Player != null ? session.Player.Character : null;
            var owner = entity as MyEntity;
            if (owner == null || owner.MarkedForClose)
                return;
            if (_sOwner != entity || _sEmitter == null)
            {
                Unload();
                _sEmitter = new MyEntity3DSoundEmitter(owner, dopplerScaler: 0f);
                // Not muffled by helmet, vacuum or distance: a HUD sound.
                _sEmitter.EmitterMethods[(int)MyEntity3DSoundEmitter.MethodsEnum.CanHear].ClearImmediate();
                _sEmitter.EmitterMethods[(int)MyEntity3DSoundEmitter.MethodsEnum.ImplicitEffect].ClearImmediate();
                _sOwner = entity;
            }
            _sEmitter.PlaySound(sound, force2D: true);
        }

        public static void Unload()
        {
            if (_sEmitter != null)
                _sEmitter.Cleanup();
            _sEmitter = null;
            _sOwner = null;
        }
    }
}
