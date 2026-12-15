using System;
using System.Collections.Generic;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Game;
using Sandbox.ModAPI;
using VRage;
using VRage.Game;
using VRage.Game.Components;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.ObjectBuilders;
using VRageMath;

namespace HighlightFlickerSTR
{
    // Reproduces a renderer bug: a highlighted armor grid is drawn as slivers (or not at all) when the renderer draws
    // it after a highlighted block with its own, instanced model (a refinery), itself drawn after another highlighted
    // armor grid. MyHighlightPass caches the last material it bound (Locals.MatTexturesID) and skips binding the
    // armor's textures again, while MyHighlightSpecialPass.DrawInstanceComponent has bound the refinery's alpha mask in
    // between without the pass knowing.
    // The renderer draws highlights in the order of its MyHighlight.m_highlights dictionary, which refills the entries
    // of removed highlights last-in-first-out, and keeps those entries between sessions of one game run: the order the
    // grids start in is unknown. Each colour change turns all three off in one order and on in another, which rotates
    // them through their three entries, so every third change puts the refinery between the two armor grids and
    // breaks one of them, whatever the starting order.
    [MySessionComponentDescriptor(MyUpdateOrder.AfterSimulation)]
    public sealed class HighlightFlickerReport : MySessionComponentBase
    {
        const string COMMAND = "/flicker";
        const string AUTHOR = "Highlight Flicker";
        const string NAME_PREFIX = "HighlightFlickerSTR_";

        const double DISTANCE = 25;
        const int THICKNESS = 3;
        const int OFF = -1;
        const int NO_PULSE = -1;
        const byte ALPHA = 140;
        // Frames between colour changes, and between spawning the grids and highlighting them (their render objects
        // must exist by then).
        const int CYCLE_FRAMES = 6;
        const int SPAWN_DELAY_FRAMES = 60;
        const int HIGHLIGHT_DELAY_FRAMES = 10;
        const double CYCLE_SECONDS = 4.0;

        static readonly Color FIRST = new Color(70, 140, 255);
        static readonly Color SECOND = new Color(255, 70, 70);

        readonly List<IMyEntity> _grids = new List<IMyEntity>();
        bool _registered;
        int _spawnIn = SPAWN_DELAY_FRAMES;
        int _highlightIn;
        bool _cycling;
        int _frame;

        public override void BeforeStart()
        {
            if (MyAPIGateway.Utilities.IsDedicated)
                return;
            MyAPIGateway.Utilities.MessageEnteredSender += OnMessage;
            _registered = true;
        }

        protected override void UnloadData()
        {
            if (_registered)
                MyAPIGateway.Utilities.MessageEnteredSender -= OnMessage;
            _grids.Clear();
        }

        public override void UpdateAfterSimulation()
        {
            if (!_registered)
                return;
            if (_spawnIn > 0)
            {
                // Waits for the character: in a new empty world it appears a little after the session starts.
                if (MyAPIGateway.Session.Player == null || MyAPIGateway.Session.Player.Character == null
                    || MyAPIGateway.Session.Camera == null || --_spawnIn > 0)
                    return;
                Spawn();
                _highlightIn = HIGHLIGHT_DELAY_FRAMES;
                return;
            }
            if (_highlightIn > 0)
            {
                if (--_highlightIn == 0)
                {
                    if (_grids.Count < ON_ORDER.Length)
                        return;
                    TurnOn(Cycle());
                    _cycling = true;
                    MyAPIGateway.Utilities.ShowMessage(AUTHOR,
                        "Left: one armor block. Middle: a refinery. Right: a 3x3 armor plate. All three should stay solid while their colour changes; instead, on every third change, the block or the plate is drawn as slivers or not at all, which shows as flicker. Type " + COMMAND + " to stop or restart the colour changes.");
                }
                return;
            }
            if (_cycling && ++_frame % CYCLE_FRAMES == 0)
            {
                TurnOff();
                TurnOn(Cycle());
            }
        }

        void Spawn()
        {
            MatrixD view = MyAPIGateway.Session.Camera.WorldMatrix;
            Vector3D center = view.Translation + view.Forward * DISTANCE;
            var plate = new List<MyObjectBuilder_CubeBlock>();
            for (int x = 0; x < 3; x++)
                for (int z = 0; z < 3; z++)
                    plate.Add(Armor(x, z));
            SpawnGrid("A_ArmorBlock", center - view.Right * 10, view, new List<MyObjectBuilder_CubeBlock> { Armor(0, 0) });
            SpawnGrid("B_Refinery", center, view,
                new List<MyObjectBuilder_CubeBlock> { new MyObjectBuilder_Refinery { SubtypeName = "LargeRefinery" } });
            SpawnGrid("C_ArmorPlate", center + view.Right * 8, view, plate);
        }

        static MyObjectBuilder_CubeBlock Armor(int x, int z)
        {
            return new MyObjectBuilder_CubeBlock { SubtypeName = "LargeBlockArmorBlock", Min = new SerializableVector3I(x, 0, z) };
        }

        // Only for looking at: no physics (nothing can collide with them), not saved, not synced.
        void SpawnGrid(string name, Vector3D position, MatrixD view, List<MyObjectBuilder_CubeBlock> blocks)
        {
            var builder = new MyObjectBuilder_CubeGrid
            {
                GridSizeEnum = MyCubeSize.Large,
                IsStatic = true,
                CreatePhysics = false,
                DestructibleBlocks = false,
                PersistentFlags = MyPersistentEntityFlags2.InScene,
                PositionAndOrientation = new MyPositionAndOrientation(position, (Vector3)view.Forward, (Vector3)view.Up)
            };
            builder.CubeBlocks.AddRange(blocks);
            MyAPIGateway.Entities.RemapObjectBuilder(builder);
            IMyEntity grid = MyAPIGateway.Entities.CreateFromObjectBuilder(builder);
            if (grid == null)
                return;
            grid.Save = false;
            grid.Flags &= ~EntityFlags.Sync;
            MyAPIGateway.Entities.AddEntity(grid);
            grid.Name = NAME_PREFIX + name;
            MyAPIGateway.Entities.SetEntityName(grid, true);
            _grids.Add(grid);
        }

        // _grids holds the block, the refinery and the plate: on in that order, off as block, plate, refinery.
        static readonly int[] ON_ORDER = { 0, 1, 2 };
        static readonly int[] OFF_ORDER = { 0, 2, 1 };

        void TurnOn(Color color)
        {
            color.A = ALPHA;
            foreach (int i in ON_ORDER)
                MyVisualScriptLogicProvider.SetHighlightLocal(_grids[i].Name, THICKNESS, NO_PULSE, color);
        }

        void TurnOff()
        {
            foreach (int i in OFF_ORDER)
                MyVisualScriptLogicProvider.SetHighlightLocal(_grids[i].Name, OFF, NO_PULSE, FIRST);
        }

        static Color Cycle()
        {
            double t = DateTime.UtcNow.TimeOfDay.TotalSeconds / CYCLE_SECONDS;
            return Color.Lerp(FIRST, SECOND, (float)(0.5 - 0.5 * Math.Cos(t * 2.0 * Math.PI)));
        }

        void OnMessage(ulong sender, string text, ref bool sendToOthers)
        {
            if (text == null || !text.Trim().Equals(COMMAND, StringComparison.OrdinalIgnoreCase))
                return;
            sendToOthers = false;
            if (_grids.Count < ON_ORDER.Length || _highlightIn > 0)
            {
                MyAPIGateway.Utilities.ShowMessage(AUTHOR, "The test grids are not there yet.");
                return;
            }
            _cycling = !_cycling;
            MyAPIGateway.Utilities.ShowMessage(AUTHOR, _cycling
                ? "Colour changes restarted."
                : "Colour changes stopped: the highlights now stay as they are (whole or broken, depending on the last order).");
        }
    }
}
