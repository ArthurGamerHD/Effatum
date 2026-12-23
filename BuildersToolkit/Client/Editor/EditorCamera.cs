using System;
using BuildersToolkit.Client.Keybinding;
using Sandbox.ModAPI;
using VRage;
using VRage.Game.ModAPI;
using VRage.Utils;
using VRageMath;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>
    /// The editor's free camera: the game's spectator, held still by its own controls (SpectatorFixed) and placed by
    /// this class every frame. The movement keys and the wheel fly it, the roll keys roll it; mouse drags turn it,
    /// orbit it around a point or pan it.
    /// It is kept in the context grid's frame, so it moves and turns with the grid. Turning and orbiting both turn
    /// about the camera's own axes, with no world up, and may leave it at any angle.
    /// </summary>
    sealed class EditorCamera
    {
        // Radians per pixel of mouse motion at the game's default sensitivity.
        const double TURN_PER_PIXEL = 0.003;
        const float STEP = 1f / 60f;
        const float BOOST = 4f;
        const float SPEED_STEP = 1.25f;
        // How long a wheel notch flies, as if W or S were held that long.
        const float WHEEL_SECONDS = 0.25f;
        // Radians a second with roll held, sprint not counted.
        const double ROLL_RATE = Math.PI / 2.0;
        const float MIN_SPEED = 0.5f;
        const float MAX_SPEED = 1000f;
        // How far a drag looks for a block or voxel under the cursor to orbit or pan around; without a hit, the point
        // is this far along the cursor's ray.
        const double PICK_REACH = 1000.0;
        const double FALLBACK_DISTANCE = 20.0;

        static readonly MyStringId Forward = MyStringId.GetOrCompute("FORWARD");
        static readonly MyStringId Backward = MyStringId.GetOrCompute("BACKWARD");
        static readonly MyStringId StrafeLeft = MyStringId.GetOrCompute("STRAFE_LEFT");
        static readonly MyStringId StrafeRight = MyStringId.GetOrCompute("STRAFE_RIGHT");
        static readonly MyStringId Jump = MyStringId.GetOrCompute("JUMP");
        static readonly MyStringId Crouch = MyStringId.GetOrCompute("CROUCH");
        static readonly MyStringId Sprint = MyStringId.GetOrCompute("SPRINT");
        static readonly MyStringId RollLeft = MyStringId.GetOrCompute("ROLL_LEFT");
        static readonly MyStringId RollRight = MyStringId.GetOrCompute("ROLL_RIGHT");

        enum Drag
        {
            None,
            Rotate,
            Arcball,
            Pan
        }

        IMyCubeGrid _grid;
        // In the grid's frame; the world vectors below are worked out from them for each step and saved back after.
        Vector3D _localPosition;
        Vector3D _localForward;
        Vector3D _localCameraUp;
        Vector3D _localPivot;

        Vector3D _position;
        Vector3D _forward;
        // The camera's own up: turning and orbiting take it anywhere, upside down included.
        Vector3D _cameraUp;
        float _speed = 10f;
        Drag _drag;
        Keybind _dragBind;
        Vector3D _pivot;
        double _panDistance;
        // Held: the camera stays put in the world while the grid moves under it (HoldInWorld).
        bool _held;
        MatrixD _heldFrame;

        /// <summary>Flight speed in m/s, without the sprint boost.</summary>
        public float Speed
        {
            get { return _speed; }
            set { _speed = MathHelper.Clamp(value, MIN_SPEED, MAX_SPEED); }
        }

        public bool IsDragging => _drag != Drag.None;

        /// <summary>A speed's place on a 0 to 1 scale, logarithmic so slow speeds get as much room as fast ones.</summary>
        public static float SpeedToPosition(float speed)
        {
            return (float)(Math.Log(MathHelper.Clamp(speed, MIN_SPEED, MAX_SPEED) / MIN_SPEED) /
                           Math.Log(MAX_SPEED / MIN_SPEED));
        }

        public static float PositionToSpeed(float position)
        {
            return MIN_SPEED * (float)Math.Pow(MAX_SPEED / MIN_SPEED, MathHelper.Clamp(position, 0f, 1f));
        }

        /// <summary>Starts at the current camera's place and look, in <paramref name="grid"/>'s frame (null: the world's).</summary>
        public void Begin(IMyCubeGrid grid, MatrixD start)
        {
            _grid = grid;
            _position = start.Translation;
            _forward = start.Forward;
            _cameraUp = start.Up;
            _drag = Drag.None;
            _held = false;
            SaveLocal();
            Apply();
        }

        /// <summary>
        /// Keeps the camera where it is in the world, not on the grid, until <see cref="Follow"/>: the editor is about
        /// to move the grid itself, and the view should not jump along with it.
        /// </summary>
        public void HoldInWorld()
        {
            if (_held)
                return;
            _heldFrame = Frame;
            _held = true;
        }

        /// <summary>
        /// Rides <paramref name="grid"/> from where the camera is now in the world: after a hold, or when the context
        /// grid is replaced. Null: the camera stays in the world's frame.
        /// </summary>
        public void Follow(IMyCubeGrid grid)
        {
            LoadWorld();
            _held = false;
            _grid = grid;
            SaveLocal();
        }

        /// <summary>Drops a drag in progress: the editor lost focus or closes.</summary>
        public void EndDrag()
        {
            _drag = Drag.None;
            _dragBind = null;
        }

        /// <summary>The mouse and keys while the editor has focus.</summary>
        /// <param name="cursor">Where the cursor is, in window pixels; drags look under it.</param>
        /// <param name="overUi">The cursor is on the editor's panels: no drag starts and the wheel is theirs.</param>
        /// <param name="keys">The keys fly and roll the camera; not while a field takes them.</param>
        public void HandleInput(Vector2 cursor, bool overUi, bool keys)
        {
            var input = MyAPIGateway.Input;
            if (input == null)
                return;
            LoadWorld();
            if (!overUi)
                HandleWheel(input);
            HandleDrag(input, cursor, overUi);
            if (keys)
            {
                Fly(input);
                Roll(input);
            }
            SaveLocal();
        }

        /// <summary>Places the spectator; each frame, focused or not, so nothing else moves it meanwhile.</summary>
        public void Update()
        {
            LoadWorld();
            Apply();
        }

        MatrixD Frame => _held ? _heldFrame : _grid != null ? _grid.WorldMatrix : MatrixD.Identity;

        void LoadWorld()
        {
            MatrixD frame = Frame;
            _position = Vector3D.Transform(_localPosition, frame);
            _forward = Vector3D.TransformNormal(_localForward, frame);
            _cameraUp = Vector3D.TransformNormal(_localCameraUp, frame);
            _pivot = Vector3D.Transform(_localPivot, frame);
        }

        void SaveLocal()
        {
            MatrixD frame = Frame;
            MatrixD toLocal = MatrixD.Invert(frame);
            _localPosition = Vector3D.Transform(_position, toLocal);
            _localForward = Vector3D.Normalize(Vector3D.TransformNormal(_forward, toLocal));
            _localCameraUp = Vector3D.Normalize(Vector3D.TransformNormal(_cameraUp, toLocal));
            _localPivot = Vector3D.Transform(_pivot, toLocal);
        }

        void HandleWheel(VRage.ModAPI.IMyInput input)
        {
            int wheel = Keybinds.Editor.AdjustSpeed.Wheel();
            if (wheel != 0)
                Speed = _speed * (float)Math.Pow(SPEED_STEP, wheel / 120f);
            wheel = Keybinds.Editor.MoveCamera.Wheel();
            if (wheel != 0)
                _position += _forward * (wheel / 120f) * FlySpeed(input) * WHEEL_SECONDS;
        }

        void HandleDrag(VRage.ModAPI.IMyInput input, Vector2 cursor, bool overUi)
        {
            if (_drag != Drag.None && !_dragBind.IsHeld(false, Modifiers.Ctrl | Modifiers.Shift | Modifiers.Alt))
                EndDrag();
            if (_drag == Drag.None && !overUi)
            {
                if (Keybinds.Editor.ArcballCamera.IsNewPressed())
                    BeginDrag(Drag.Arcball, Keybinds.Editor.ArcballCamera, cursor);
                else if (Keybinds.Editor.PanCamera.IsNewPressed())
                    BeginDrag(Drag.Pan, Keybinds.Editor.PanCamera, cursor);
                else if (Keybinds.Editor.RotateCamera.IsNewPressed())
                    BeginDrag(Drag.Rotate, Keybinds.Editor.RotateCamera, cursor);
            }

            var mouse = new Vector2(input.GetMouseX(), input.GetMouseY());
            if (mouse == Vector2.Zero)
                return;
            switch (_drag)
            {
                case Drag.Rotate:
                    Turn(input, mouse);
                    break;
                case Drag.Arcball:
                    Orbit(input, mouse);
                    break;
                case Drag.Pan:
                    Pan(mouse);
                    break;
            }
        }

        void BeginDrag(Drag drag, Keybind bind, Vector2 cursor)
        {
            _drag = drag;
            _dragBind = bind;
            if (drag == Drag.Rotate)
                return;
            _pivot = PickUnder(cursor);
            _panDistance = Math.Max(Vector3D.Dot(_pivot - _position, _forward), 0.1);
        }

        // Yaw turns around the up of gravity (or of the camera, in space), pitch around the camera's right. Around a
        // pivot, the camera's place turns with its look.
        // Looks around from where the camera is, about its own up and right as they are now, the way an orbit turns:
        // no world up to keep level with, so no pole to stop at.
        void Turn(VRage.ModAPI.IMyInput input, Vector2 mouse)
        {
            double yaw, pitch;
            MouseAngles(input, mouse, out yaw, out pitch);
            Rotate(MatrixD.CreateFromAxisAngle(Right(), pitch) * MatrixD.CreateFromAxisAngle(_cameraUp, yaw));
        }

        // A trackball: the mouse turns the view around the pivot about the camera's own up and right as they are now,
        // whatever way up that is; nothing locks at the poles. Each step turns the live camera, so rolling or flying
        // during the drag carries on from where they left it.
        void Orbit(VRage.ModAPI.IMyInput input, Vector2 mouse)
        {
            double yaw, pitch;
            MouseAngles(input, mouse, out yaw, out pitch);
            MatrixD turn = MatrixD.CreateFromAxisAngle(Right(), pitch) * MatrixD.CreateFromAxisAngle(_cameraUp, yaw);
            _position = _pivot + Vector3D.TransformNormal(_position - _pivot, turn);
            Rotate(turn);
        }

        static void MouseAngles(VRage.ModAPI.IMyInput input, Vector2 mouse, out double yaw, out double pitch)
        {
            double scale = TURN_PER_PIXEL * input.GetMouseSensitivity();
            yaw = -mouse.X * scale * (input.GetMouseXInversion() ? -1 : 1);
            pitch = -mouse.Y * scale * (input.GetMouseYInversion() ? -1 : 1);
        }

        void Rotate(MatrixD turn)
        {
            _forward = Vector3D.Normalize(Vector3D.TransformNormal(_forward, turn));
            _cameraUp = Vector3D.Normalize(Vector3D.TransformNormal(_cameraUp, turn));
        }

        // The point under the cursor when the drag began stays under it: a pixel is worth more metres further away.
        void Pan(Vector2 mouse)
        {
            var camera = MyAPIGateway.Session.Camera;
            if (camera == null || camera.ViewportSize.Y <= 0f)
                return;
            double metresPerPixel = 2.0 * _panDistance * Math.Tan(MathHelper.ToRadians(camera.FieldOfViewAngle) * 0.5) /
                                    camera.ViewportSize.Y;
            Vector3D right = Right();
            _position += (-mouse.X * right + mouse.Y * _cameraUp) * metresPerPixel;
        }

        void Fly(VRage.ModAPI.IMyInput input)
        {
            var move = new Vector3D(
                input.GetGameControlAnalogState(StrafeRight) - input.GetGameControlAnalogState(StrafeLeft),
                input.GetGameControlAnalogState(Jump) - input.GetGameControlAnalogState(Crouch),
                input.GetGameControlAnalogState(Forward) - input.GetGameControlAnalogState(Backward));
            if (move == Vector3D.Zero)
                return;
            Vector3D right = Right();
            _position += (move.X * right + move.Y * _cameraUp + move.Z * _forward) * FlySpeed(input) * STEP;
        }

        float FlySpeed(VRage.ModAPI.IMyInput input)
        {
            return _speed * (input.IsGameControlPressed(Sprint) ? BOOST : 1f);
        }

        // The game's roll controls (Q and E by default) turn the camera about its own forward. A Minecraft camera has
        // no roll; a ship builder upside down under a hull wants one.
        void Roll(VRage.ModAPI.IMyInput input)
        {
            float roll = input.GetGameControlAnalogState(RollRight) - input.GetGameControlAnalogState(RollLeft);
            if (roll != 0f)
                _cameraUp = Vector3D.Normalize(Vector3D.TransformNormal(_cameraUp,
                    MatrixD.CreateFromAxisAngle(_forward, roll * ROLL_RATE * STEP)));
        }

        Vector3D PickUnder(Vector2 cursor)
        {
            var camera = MyAPIGateway.Session.Camera;
            LineD line = camera.WorldLineFromScreen(cursor);
            Vector3D direction = Vector3D.Normalize(line.To - line.From);
            IHitInfo hit;
            if (MyAPIGateway.Physics.CastRay(_position, _position + direction * PICK_REACH, out hit) && hit != null)
                return hit.Position;
            return _position + direction * FALLBACK_DISTANCE;
        }

        void Apply()
        {
            var spectator = MySpectator.Static;
            if (spectator == null)
                return;
            // Rounding drifts the two vectors apart over many turns: the up is squared to the forward again.
            _cameraUp = Vector3D.Normalize(Vector3D.Cross(Right(), _forward));
            spectator.SetViewMatrix(MatrixD.CreateLookAt(_position, _position + _forward, _cameraUp));
        }

        Vector3D Right()
        {
            return Vector3D.Normalize(Vector3D.Cross(_forward, _cameraUp));
        }
    }
}
