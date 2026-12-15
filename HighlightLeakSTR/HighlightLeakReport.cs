using System;
using System.Collections.Generic;
using System.Text;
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

namespace HighlightLeakSTR
{
    // Counts leaked MyHighlightSystem.ExclusiveHighlightAccepted handlers, which mods cannot read directly:
    // - each highlight saved in the world was turned on again at load by MyHighlightSystem.BeforeStart through
    //   MyVisualScriptLogicProvider.SetHighlight, leaving one handler;
    // - each highlight this mod turns on (the block under the crosshair) leaves one more, even after it is
    //   turned off. That count restarts on every save, autosave included.
    // /slivers shows a second, separate bug, in the renderer: a highlighted armor grid drawn after a highlighted
    // block with its own model (instanced) and after another armor grid is drawn as slivers.
    [MySessionComponentDescriptor(MyUpdateOrder.AfterSimulation)]
    public sealed class HighlightLeakReport : MySessionComponentBase
    {
        const string COMMAND = "/leaks";
        const string SLIVERS_COMMAND = "/slivers";
        const string AUTHOR = "Highlight Leak";

        const string ENTRY = "<MyHighlightData>";
        const string ID_OPEN = "<EntityId>";
        const string ID_CLOSE = "</EntityId>";

        const double AIM_RANGE = 50;
        const int THICKNESS = 5;
        const string NAME_PREFIX = "HighlightLeakSTR_";
        static readonly Color HIGHLIGHT_COLOR = Color.Yellow;

        const string SLIVERS_PREFIX = "HighlightLeakSTR_Slivers_";
        const double SLIVERS_DISTANCE = 25;
        // Frames between spawning the test grids and highlighting them, so their render objects exist by then.
        const int SLIVERS_DELAY_FRAMES = 10;
        // Highlight order, which the renderer keeps while no highlight was ever removed: armor, refinery, armor.
        static readonly string[] SLIVERS_ORDER = { "A_Armor", "B_Refinery", "C_ArmorPlate" };

        bool _registered;
        IMyEntity _highlighted;
        int _turnOns;
        bool _anyTurnedOn;
        readonly List<IMyEntity> _sliverGrids = new List<IMyEntity>();
        int _sliversIn;

        public override void BeforeStart()
        {
            if (MyAPIGateway.Utilities.IsDedicated)
                return;
            MyAPIGateway.Utilities.MessageEnteredSender += OnMessage;
            _registered = true;
            MyAPIGateway.Utilities.ShowMessage(AUTHOR,
                "Aim at a block to highlight it (+1 leak each time). Type " + COMMAND + " to count the leaked highlight handlers.");
            MyAPIGateway.Utilities.ShowMessage(AUTHOR,
                "Renderer bug: right after loading, before aiming at any block, type " + SLIVERS_COMMAND + ".");
        }

        protected override void UnloadData()
        {
            if (_registered)
                MyAPIGateway.Utilities.MessageEnteredSender -= OnMessage;
            _sliverGrids.Clear();
        }

        public override void SaveData()
        {
            _turnOns = 0;
        }

        public override void UpdateAfterSimulation()
        {
            if (!_registered)
                return;
            if (_sliversIn > 0 && --_sliversIn == 0)
                HighlightSliverGrids();
            if (_sliverGrids.Count > 0)
                return;
            IMyEntity aimed = FindAimed();
            if (aimed == _highlighted)
                return;
            if (_highlighted != null && !_highlighted.MarkedForClose)
                MyVisualScriptLogicProvider.SetHighlightLocal(_highlighted.Name, -1, -1, HIGHLIGHT_COLOR);
            _highlighted = aimed;
            if (aimed == null)
                return;
            if (string.IsNullOrEmpty(aimed.Name))
            {
                aimed.Name = NAME_PREFIX + aimed.EntityId;
                MyAPIGateway.Entities.SetEntityName(aimed, true);
            }
            MyVisualScriptLogicProvider.SetHighlightLocal(aimed.Name, THICKNESS, -1, HIGHLIGHT_COLOR);
            _turnOns++;
            _anyTurnedOn = true;
        }

        // Only blocks with an entity of their own can be highlighted alone; armor has none.
        static IMyEntity FindAimed()
        {
            var camera = MyAPIGateway.Session.Camera;
            if (camera == null)
                return null;
            MatrixD view = camera.WorldMatrix;
            IHitInfo hit;
            if (!MyAPIGateway.Physics.CastRay(view.Translation, view.Translation + view.Forward * AIM_RANGE, out hit)
                || hit.HitEntity == null)
                return null;
            var grid = hit.HitEntity as IMyCubeGrid;
            if (grid == null)
            {
                for (IMyEntity entity = hit.HitEntity; entity != null; entity = entity.Parent)
                    if (entity is IMyCubeBlock)
                        return entity;
                return null;
            }
            Vector3D inside = hit.Position + view.Forward * grid.GridSize * 0.1;
            IMySlimBlock block = grid.GetCubeBlock(grid.WorldToGridInteger(inside));
            return block == null ? null : block.FatBlock;
        }

        void OnMessage(ulong sender, string text, ref bool sendToOthers)
        {
            if (text == null)
                return;
            string command = text.Trim();
            if (command.Equals(COMMAND, StringComparison.OrdinalIgnoreCase))
            {
                sendToOthers = false;
                MyAPIGateway.Utilities.ShowMessage(AUTHOR, Report());
            }
            else if (command.Equals(SLIVERS_COMMAND, StringComparison.OrdinalIgnoreCase))
            {
                sendToOthers = false;
                ToggleSliverTest();
            }
        }

        // The renderer draws highlights in the order of its MyHighlight.m_highlights dictionary, which reuses the
        // entries of removed highlights: only before any highlight was turned off does it follow the order they were
        // turned on in.
        void ToggleSliverTest()
        {
            if (_sliverGrids.Count > 0)
            {
                RemoveSliverGrids();
                MyAPIGateway.Utilities.ShowMessage(AUTHOR, "Test grids removed. Reload the world to run " + SLIVERS_COMMAND + " again.");
                return;
            }
            if (_anyTurnedOn)
            {
                MyAPIGateway.Utilities.ShowMessage(AUTHOR,
                    "A highlight was already turned on and off in this session, which can change the renderer's draw order. Reload the world and type " + SLIVERS_COMMAND + " before aiming at any block.");
                return;
            }
            if (_highlighted != null && !_highlighted.MarkedForClose)
                MyVisualScriptLogicProvider.SetHighlightLocal(_highlighted.Name, -1, -1, HIGHLIGHT_COLOR);
            _highlighted = null;

            MatrixD view = MyAPIGateway.Session.Camera.WorldMatrix;
            Vector3D center = view.Translation + view.Forward * SLIVERS_DISTANCE;
            var plate = new List<MyObjectBuilder_CubeBlock>();
            for (int x = 0; x < 3; x++)
                for (int z = 0; z < 3; z++)
                    plate.Add(Armor(x, z));
            SpawnSliverGrid(SLIVERS_ORDER[0], center - view.Right * 10, view, new List<MyObjectBuilder_CubeBlock> { Armor(0, 0) });
            SpawnSliverGrid(SLIVERS_ORDER[1], center, view,
                new List<MyObjectBuilder_CubeBlock> { new MyObjectBuilder_Refinery { SubtypeName = "LargeRefinery" } });
            SpawnSliverGrid(SLIVERS_ORDER[2], center + view.Right * 8, view, plate);
            _sliversIn = SLIVERS_DELAY_FRAMES;
        }

        static MyObjectBuilder_CubeBlock Armor(int x, int z)
        {
            return new MyObjectBuilder_CubeBlock { SubtypeName = "LargeBlockArmorBlock", Min = new SerializableVector3I(x, 0, z) };
        }

        void SpawnSliverGrid(string name, Vector3D position, MatrixD view, List<MyObjectBuilder_CubeBlock> blocks)
        {
            var builder = new MyObjectBuilder_CubeGrid
            {
                GridSizeEnum = MyCubeSize.Large,
                IsStatic = true,
                PersistentFlags = MyPersistentEntityFlags2.InScene,
                PositionAndOrientation = new MyPositionAndOrientation(position, (Vector3)view.Forward, (Vector3)view.Up)
            };
            builder.CubeBlocks.AddRange(blocks);
            IMyEntity grid = MyAPIGateway.Entities.CreateFromObjectBuilderAndAdd(builder);
            grid.Save = false;
            grid.Name = SLIVERS_PREFIX + name;
            MyAPIGateway.Entities.SetEntityName(grid, true);
            _sliverGrids.Add(grid);
        }

        void HighlightSliverGrids()
        {
            foreach (IMyEntity grid in _sliverGrids)
                MyVisualScriptLogicProvider.SetHighlightLocal(grid.Name, THICKNESS, -1, HIGHLIGHT_COLOR);
            _anyTurnedOn = true;
            MyAPIGateway.Utilities.ShowMessage(AUTHOR,
                "Highlighted, in this order: a single armor block (left), a refinery (middle), a 3x3 armor plate (right). Expected: the plate is solid yellow. Bug: the plate is drawn as thin yellow slivers. Type " + SLIVERS_COMMAND + " again to remove them.");
        }

        void RemoveSliverGrids()
        {
            foreach (IMyEntity grid in _sliverGrids)
            {
                if (grid.MarkedForClose)
                    continue;
                MyVisualScriptLogicProvider.SetHighlightLocal(grid.Name, -1, -1, HIGHLIGHT_COLOR);
                grid.Close();
            }
            _sliverGrids.Clear();
            _sliversIn = 0;
        }

        // The highlight types are prohibited for mods, so the component is read back as XML. The block this mod
        // has on now is in the checkpoint too; it is counted in _turnOns, not as a saved one.
        string Report()
        {
            MyObjectBuilder_Checkpoint checkpoint = MyAPIGateway.Session.GetCheckpoint("HighlightLeakReport");
            string xml = null;
            foreach (MyObjectBuilder_SessionComponent component in checkpoint.SessionComponents)
            {
                var manager = component as MyObjectBuilder_VisualScriptManagerSessionComponent;
                if (manager != null)
                {
                    xml = MyAPIGateway.Utilities.SerializeToXML(manager);
                    break;
                }
            }
            if (xml == null)
                return "No visual scripting data in the checkpoint (only the server has it).";

            long current = _highlighted != null ? _highlighted.EntityId : 0;
            int saved = 0;
            int orphaned = 0;
            int at = 0;
            while ((at = xml.IndexOf(ENTRY, at, StringComparison.Ordinal)) >= 0)
            {
                at += ENTRY.Length;
                int idStart = xml.IndexOf(ID_OPEN, at, StringComparison.Ordinal);
                int idEnd = idStart < 0 ? -1 : xml.IndexOf(ID_CLOSE, idStart, StringComparison.Ordinal);
                long id;
                if (idEnd < 0 || !long.TryParse(xml.Substring(idStart + ID_OPEN.Length, idEnd - idStart - ID_OPEN.Length), out id))
                {
                    saved++;
                    continue;
                }
                if (id == current)
                    continue;
                saved++;
                IMyEntity entity;
                if (!MyAPIGateway.Entities.TryGetEntityById(id, out entity))
                    orphaned++;
            }

            var text = new StringBuilder();
            text.Append("At least ").Append(saved + _turnOns).Append(" leaked OnExclusiveHighlightAccepted handlers: ")
                .Append(saved).Append(" from highlights saved in the world (").Append(orphaned)
                .Append(" of them point at entities that do not exist and can never be turned off) + ")
                .Append(_turnOns).Append(" from highlights turned on by aiming since the last save.");
            return text.ToString();
        }
    }
}
