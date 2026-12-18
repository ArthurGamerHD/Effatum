using BuildersToolkit.Client.Keybinding;
using BuildersToolkit.Client.Editor;
using BuildersToolkit.Client.Hud;
using BuildersToolkit.Client.Networking;
using BuildersToolkit.Common.Networking;
using Sandbox.Definitions;
using Sandbox.Game;
using Sandbox.ModAPI;
using VRage;
using VRage.Game.ModAPI;
using VRage.Utils;
using VRageMath;

namespace BuildersToolkit.Client.Building
{
    /// <summary>
    /// NoClip: while the local character flies with its jetpack, the mod flies it from the movement keys, along the
    /// character's own axes, and puts it where it should be after every simulation frame, so walls and blocks do not stop
    /// it. It keeps its momentum as the jetpack does: the keys accelerate it and the dampeners, when on, slow it;
    /// <see cref="BuildModes.CancelInertia"/> moves it only while a key is held, at the spectator camera's speed, which
    /// Shift+wheel changes as in spectator. Leaving NoClip hands the momentum back to physics. Cancel Inertia without
    /// NoClip flies the same way but stops at walls: the move is swept against the character's box and slides along
    /// what it hits. The character stays the real one, with its physics on, so tools, terminals and buttons work as
    /// usual. Mods
    /// cannot turn a character's collisions off (MyPhysicsBody and MyCharacterProxy are prohibited, and with its physics
    /// off a character neither moves nor takes input): physics still pushes it out of blocks each frame, and each frame
    /// that push is undone, after the simulation and before the frame is drawn. While the full-screen editor is open,
    /// the same carries the character along with the editor's camera instead of the keys.
    /// </summary>
    public static class NoClip
    {
        const float SPRINT_FACTOR = 4f;
        // MySpectatorCameraController.MoveAndRotate_UserControlled: a step of 1.6667 * SpeedModeLinear a frame,
        // times 1 with Shift (or 0.35 without) and 0.3 with Ctrl; Shift+wheel scales SpeedModeLinear by 1.5.
        const float SPECTATOR_STEP = 1.6666667f * 60f;
        const float SPECTATOR_SLOW = 0.35f;
        const float SPECTATOR_FINE = 0.3f;
        const float SPECTATOR_SCALE = 1.5f;
        const float SPECTATOR_MIN = 0.0001f;
        const float SPECTATOR_MAX = 8000f;
        const float ACCELERATION = 15f;
        const float DAMPING = 15f;
        // MyGridPhysics: the ship speed limits are clamped to the speed of light / 2.
        const float SHIP_SPEED_CEILING = 149896220f;
        const float TICK_SECONDS = 1f / 60f;
        // The server's copy follows a few times a second.
        const int SYNC_TICKS = 6;
        // MyPhysics.CollisionLayers.CollisionLayerWithoutCharacter: what a character bumps into, but no character.
        const int SWEEP_LAYER = 30;
        // How far from a wall the character stops, and how far inside its body each sweep ray starts, so a wall it
        // touches is not missed by a ray that would start inside it.
        const double SKIN = 0.05;
        const double BACK = 0.1;
        const float DEFAULT_WIDTH = 1f;
        const float DEFAULT_HEIGHT = 1.8f;
        const int SLIDES = 2;

        static IMyCharacter _character;
        static Vector3D _position;
        static Vector3D _velocity;
        static float _maxSpeed;
        static IMyHudNotification _speedNotice;
        static int _syncTicks;
        static Vector3D _halfExtents;
        static bool _teleportRequested;
        static IMyCharacter _following;
        // Where the camera sat from the character when the editor opened (the eye, or behind it in third person), in
        // the character's frame: the character follows the camera at this offset, so closing puts the view back.
        static Vector3D _followOffset;

        /// <summary>After each simulation frame.</summary>
        public static void UpdateAfterSimulation()
        {
            var session = MyAPIGateway.Session;
            IMyCharacter character = session != null && session.Player != null ? session.Player.Character : null;
            if (FollowEditorCamera(session, character))
                return;
            bool active = (BuildModes.NoClip || BuildModes.CancelInertia) && CreativeState.IsCreative &&
                          character != null && !character.IsDead &&
                          character.EnabledThrusts && session.ControlledObject == character &&
                          character.Physics != null;
            if (!active)
            {
                if (_character != null)
                    Stop();
                return;
            }
            if (character != _character)
            {
                _character = character;
                _position = character.GetPosition();
                _velocity = character.Physics.LinearVelocity;
                _maxSpeed = FlyingMaxSpeed(character);
                _halfExtents = HalfExtents(character);
                _syncTicks = 0;
            }

            if (_teleportRequested)
            {
                // Vanilla's Ctrl+Space moves the character on the server, which this would undo every frame.
                _teleportRequested = false;
                _position = MySpectator.Static.Position;
                _velocity = Vector3D.Zero;
                _syncTicks = SYNC_TICKS;
            }
            else if (session.IsCameraUserControlledSpectator)
            {
                // The keys and the wheel fly the spectator camera; the character waits.
                _velocity = Vector3D.Zero;
            }
            else
            {
                Vector3D direction;
                float factor;
                ReadKeys(character, out direction, out factor);
                if (BuildModes.CancelInertia)
                    _velocity = direction * SpectatorSpeed();
                else
                    Accelerate(character, direction, factor);
                if (BuildModes.NoClip)
                    _position += _velocity * TICK_SECONDS;
                else
                    _position = Sweep(character.WorldMatrix, _position, _velocity * TICK_SECONDS);
            }
            MatrixD world = character.WorldMatrix;
            Vector3D shift = _position - world.Translation;
            world.Translation = _position;
            character.Teleport(world);
            MoveTool(character, shift);
            // Between frames the velocity is NoClip's, so the HUD's speed (MyStatControlledEntitySpeed reads the
            // controlled entity's velocity) shows it; UpdateBeforeSimulation clears it before anything simulates.
            character.Physics.LinearVelocity = _velocity;
            character.Physics.AngularVelocity = Vector3.Zero;

            if (++_syncTicks >= SYNC_TICKS)
            {
                _syncTicks = 0;
                JobClient.Notify(new PhasePacket { Position = _position });
            }
        }

        // The editor's camera flies where it likes; its character, hidden and parked by the server, goes along, so the
        // world around the camera stays loaded and closing the editor leaves the player where they were looking from.
        static bool FollowEditorCamera(IMySession session, IMyCharacter character)
        {
            bool shown = EditorScreen.IsShown && character != null && !character.IsDead &&
                         session.ControlledObject == character && character.Physics != null && session.Camera != null;
            if (!shown)
            {
                if (_following != null && !_following.MarkedForClose)
                    JobClient.Notify(new PhasePacket { Position = _following.GetPosition() });
                _following = null;
                return false;
            }
            if (_character != null)
                Stop();

            MatrixD world = character.WorldMatrix;
            Vector3D camera = session.Camera.WorldMatrix.Translation;
            if (_following != character)
            {
                _following = character;
                _syncTicks = 0;
                // From the physics body, not the entity: the game draws the entity its feet offset above the body
                // (MyCharacter.UpdateAfterSimulation) and Teleport moves the body to where it is told, so an offset
                // from the entity would raise the character by that much on every opening.
                Vector3D body = character.Physics.GetWorldMatrix().Translation;
                _followOffset = Vector3D.TransformNormal(camera - body, MatrixD.Transpose(world));
            }
            Vector3D position = camera - Vector3D.TransformNormal(_followOffset, world);
            Vector3D shift = position - world.Translation;
            world.Translation = position;
            character.Teleport(world);
            MoveTool(character, shift);
            character.Physics.LinearVelocity = Vector3.Zero;
            character.Physics.AngularVelocity = Vector3.Zero;
            if (++_syncTicks >= SYNC_TICKS)
            {
                _syncTicks = 0;
                JobClient.Notify(new PhasePacket { Position = position });
            }
            return true;
        }

        // Moves the character's box by step, stopping SKIN short of the first thing in the way, then slides the rest
        // of the step along that surface. The box is the character's collision size, upright in its own frame; rays
        // run from the points of its 3x3x3 grid that face the move, so a wall narrower than the box is still found.
        static Vector3D Sweep(MatrixD orientation, Vector3D position, Vector3D step)
        {
            for (int slide = 0; slide <= SLIDES; slide++)
            {
                double length = step.Length();
                if (length < 1e-6)
                    break;
                Vector3D direction = step / length;
                Vector3D normal;
                double free = FreeDistance(orientation, position, direction, length, out normal);
                position += direction * free;
                if (free >= length)
                    break;
                Vector3D rest = direction * (length - free);
                step = rest - normal * Vector3D.Dot(rest, normal);
            }
            return position;
        }

        static double FreeDistance(MatrixD orientation, Vector3D position, Vector3D direction, double length,
            out Vector3D normal)
        {
            normal = Vector3D.Zero;
            double free = length;
            Vector3D center = position + orientation.Up * _halfExtents.Y;
            Vector3D local = Vector3D.TransformNormal(direction, MatrixD.Transpose(orientation));
            for (int x = -1; x <= 1; x++)
            for (int y = -1; y <= 1; y++)
            for (int z = -1; z <= 1; z++)
            {
                var offset = new Vector3D(x * _halfExtents.X, y * _halfExtents.Y, z * _halfExtents.Z);
                if (Vector3D.Dot(offset, local) <= 0.0)
                    continue;
                Vector3D from = center + Vector3D.TransformNormal(offset, orientation) - direction * BACK;
                Vector3D to = from + direction * (BACK + length + SKIN);
                IHitInfo hit;
                if (!MyAPIGateway.Physics.CastRay(from, to, out hit, SWEEP_LAYER))
                    continue;
                double distance = Vector3D.Distance(from, hit.Position) - BACK - SKIN;
                if (distance < free)
                {
                    free = System.Math.Max(0.0, distance);
                    normal = hit.Normal;
                }
            }
            return free;
        }

        static Vector3D HalfExtents(IMyCharacter character)
        {
            var definition = character.Definition as MyCharacterDefinition;
            float width = definition != null && definition.CharacterCollisionWidth > 0f
                ? definition.CharacterCollisionWidth
                : DEFAULT_WIDTH;
            float height = definition != null && definition.CharacterCollisionHeight > 0f
                ? definition.CharacterCollisionHeight
                : DEFAULT_HEIGHT;
            return new Vector3D(width / 2f, height / 2f, width / 2f);
        }

        // The hand tool is its own entity, not the character's child, placed from the character in the character's
        // update (before this one): it takes the same shift, or it stays where physics pushed the character.
        static void MoveTool(IMyCharacter character, Vector3D shift)
        {
            var tool = character.EquippedTool;
            if (tool == null || tool.MarkedForClose || shift == Vector3D.Zero)
                return;
            MatrixD world = tool.WorldMatrix;
            world.Translation += shift;
            tool.WorldMatrix = world;
        }

        /// <summary>
        /// Once the HUD has read it, the velocity goes, so neither the character's own update nor the physics step
        /// moves the character or feels it hit a wall.
        /// </summary>
        public static void UpdateBeforeSimulation()
        {
            if (_character != null && !_character.MarkedForClose && _character.Physics != null)
                _character.Physics.LinearVelocity = Vector3.Zero;
            if (_following != null && !_following.MarkedForClose && _following.Physics != null)
                _following.Physics.LinearVelocity = Vector3.Zero;
        }

        /// <summary>
        /// Every frame's input: vanilla's Ctrl+Space (MyGuiScreenGamePlay: from the spectator camera, for space masters
        /// and above) moves the character to the camera; the next update does it here too.
        /// </summary>
        public static void HandleInput()
        {
            var session = MyAPIGateway.Session;
            var input = MyAPIGateway.Input;
            if (_character == null || session == null || input == null || MySpectator.Static == null)
                return;
            if (input.IsNewKeyPressed(VRage.Input.MyKeys.Space) && input.IsAnyCtrlKeyPressed() &&
                session.IsCameraUserControlledSpectator && session.PromoteLevel >= MyPromoteLevel.SpaceMaster)
                _teleportRequested = true;
        }

        public static void Unload()
        {
            _character = null;
            _following = null;
            _teleportRequested = false;
            _speedNotice = null;
        }

        // The last position goes to the server; physics takes the character back from here, with its momentum (none
        // with Cancel Inertia, which only moves while a key is held).
        static void Stop()
        {
            if (!_character.MarkedForClose)
            {
                JobClient.Notify(new PhasePacket { Position = _position });
                if (_character.Physics != null)
                    _character.Physics.LinearVelocity = BuildModes.CancelInertia ? Vector3D.Zero : _velocity;
            }
            _character = null;
        }

        // The keys push along their direction; the dampeners, as the jetpack's, slow every motion the keys do not
        // push, so letting go stops the character and turning steers it.
        static void Accelerate(IMyCharacter character, Vector3D direction, float factor)
        {
            var controllable = character as VRage.Game.ModAPI.Interfaces.IMyControllableEntity;
            bool dampers = controllable != null && controllable.EnabledDamping;
            if (dampers)
            {
                Vector3D along = direction * Vector3D.Dot(_velocity, direction);
                Vector3D drift = _velocity - along;
                double length = drift.Length();
                double slowed = System.Math.Max(0.0, length - DAMPING * factor * TICK_SECONDS);
                _velocity = along + (length > 0.0 ? drift * (slowed / length) : Vector3D.Zero);
            }
            _velocity += direction * (ACCELERATION * factor * TICK_SECONDS);
            double speed = _velocity.Length();
            if (speed > _maxSpeed)
                _velocity *= _maxSpeed / speed;
        }

        // The game's own limit for a flying character (MyCharacterProxy.CharacterFlyingMaxLinearVelocity): the
        // faster of the world's ship speed limits (MyGridPhysics.ShipMaxLinearVelocity) plus the character's fastest
        // speed on foot, the speed it may have relative to a ship (MyCharacter.UpdateCharacterPhysics).
        static float FlyingMaxSpeed(IMyCharacter character)
        {
            var environment = MyDefinitionManager.Static.EnvironmentDefinition;
            float large = MathHelper.Clamp(environment.LargeShipMaxSpeed, 0f, SHIP_SPEED_CEILING);
            float small = MathHelper.Clamp(environment.SmallShipMaxSpeed, 0f, SHIP_SPEED_CEILING);
            var definition = character.Definition as MyCharacterDefinition;
            float onFoot = definition != null
                ? System.Math.Max(definition.MaxSprintSpeed, System.Math.Max(definition.MaxRunSpeed,
                    definition.MaxBackrunSpeed))
                : 0f;
            return System.Math.Max(large, small) + onFoot;
        }

        // The spectator camera's speed now, after Shift+wheel; the setting is the spectator's own, so both keep it.
        static float SpectatorSpeed()
        {
            var input = MyAPIGateway.Input;
            var spectator = MySpectator.Static;
            if (input == null || spectator == null)
                return 0f;
            int wheel = MyAPIGateway.Gui.ActiveGamePlayScreen == null ? WheelInput.Delta(input) : 0;
            if (wheel != 0 && input.IsAnyShiftKeyPressed())
            {
                spectator.SpeedModeLinear = MathHelper.Clamp(wheel > 0
                    ? spectator.SpeedModeLinear * SPECTATOR_SCALE
                    : spectator.SpeedModeLinear / SPECTATOR_SCALE, SPECTATOR_MIN, SPECTATOR_MAX);
                ShowSpeed("Fly speed: " + (SPECTATOR_STEP * spectator.SpeedModeLinear).ToString("0.##") + " m/s");
            }
            float boost = input.IsAnyShiftKeyPressed() ? 1f : SPECTATOR_SLOW;
            if (input.IsAnyCtrlKeyPressed())
                boost *= SPECTATOR_FINE;
            return SPECTATOR_STEP * spectator.SpeedModeLinear * boost;
        }

        // One notice, shown again with the new text, so a run of wheel steps does not stack them.
        static void ShowSpeed(string text)
        {
            if (_speedNotice == null)
                _speedNotice = MyAPIGateway.Utilities.CreateNotification(text, 1000);
            _speedNotice.Hide();
            _speedNotice.Text = text;
            _speedNotice.Show();
        }

        // A unit direction (zero without keys) and the sprint factor. The keys move along the character's own axes, as
        // the jetpack does (flying, the whole body turns with the mouse): the camera only matches them in first person.
        static void ReadKeys(IMyCharacter character, out Vector3D direction, out float factor)
        {
            direction = Vector3D.Zero;
            factor = 1f;
            var input = MyAPIGateway.Input;
            if (input == null || MyAPIGateway.Gui.ChatEntryVisible || MyAPIGateway.Gui.ActiveGamePlayScreen != null)
                return;
            if (input.IsGameControlPressed(MyControlsSpace.SPRINT))
                factor = SPRINT_FACTOR;
            // X right, Y up, Z backward, as the game's position delta.
            var keys = new Vector3(Axis(input, MyControlsSpace.STRAFE_RIGHT, MyControlsSpace.STRAFE_LEFT),
                Axis(input, MyControlsSpace.JUMP, MyControlsSpace.CROUCH),
                Axis(input, MyControlsSpace.BACKWARD, MyControlsSpace.FORWARD));
            if (keys == Vector3.Zero)
                return;
            MatrixD body = character.WorldMatrix;
            direction = Vector3D.Normalize(body.Right * keys.X + body.Up * keys.Y + body.Backward * keys.Z);
        }

        static float Axis(VRage.ModAPI.IMyInput input, MyStringId positive, MyStringId negative)
        {
            return (input.IsGameControlPressed(positive) ? 1f : 0f) - (input.IsGameControlPressed(negative) ? 1f : 0f);
        }
    }
}
