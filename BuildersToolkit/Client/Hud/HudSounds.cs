using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using VRage.Game.Entity;
using VRage.ModAPI;

namespace BuildersToolkit.Client.Hud
{
    /// <summary>
    /// The vanilla HUD sounds, played flat (2D) on the local player's entity: MyGuiAudio, which the game's toolbar uses,
    /// is prohibited to mods (as in Arthur's LCD mod, AudioHelper).
    /// </summary>
    public static class HudSounds
    {
        static readonly MySoundPair ClickSound = new MySoundPair("HudClick");

        static MyEntity3DSoundEmitter _sEmitter;
        static IMyEntity _sOwner;

        /// <summary>The toolbar's slot click (MyToolbar.ActivateItemAtSlot).</summary>
        public static void Click()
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
            _sEmitter.PlaySound(ClickSound, force2D: true);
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
