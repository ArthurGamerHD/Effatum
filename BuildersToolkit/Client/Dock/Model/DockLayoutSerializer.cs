using System.Collections.Generic;

namespace BuildersToolkit.Client.Dock.Model
{
    /// <summary>Saves a factory's layout to a <see cref="DockLayoutState"/> and restores it.</summary>
    public static class DockLayoutSerializer
    {
        public const int VERSION = 1;

        const string SPLIT = "split";
        const string TOOLS = "tools";
        const string TOOL = "tool";
        const string VIEWPORT = "viewport";

        public static DockLayoutState Save(DockFactory factory)
        {
            RootDock root = factory.Root;
            var state = new DockLayoutState();
            if (root.VisibleDockables.Count > 0)
                state.Docked = SaveNode(root.VisibleDockables[0]);
            foreach (DockWindow window in root.Windows)
                state.Windows.Add(new DockWindowState
                {
                    X = window.X, Y = window.Y, Width = window.Width, Height = window.Height,
                    Layout = SaveNode(window.Layout)
                });
            foreach (Tool tool in root.HiddenTools)
                state.Hidden.Add(tool.Id);
            return state;
        }

        /// <summary>
        /// Replaces the factory's layout with a saved one. A tool the state does not name (new since it was saved) is
        /// closed; one it names twice, or does not know, fails the load, and so does a viewport the state places twice,
        /// in a window, or without <paramref name="viewport"/> given. Returns false, leaving the layout as it was, when
        /// the state does not fit.
        /// </summary>
        public static bool Load(DockFactory factory, DockLayoutState state, IReadOnlyList<Tool> tools,
            ViewportDock viewport = null)
        {
            if (state == null || state.Version != VERSION)
                return false;
            var byId = new Dictionary<string, Tool>();
            foreach (Tool tool in tools)
                byId[tool.Id] = tool;
            // Checked whole before any tool moves: building a dock takes the tool from the layout it is in.
            if (!IsValid(state, byId, viewport != null))
                return false;
            var used = new HashSet<string>();
            var builder = new DockFactory(new RootDock("scratch"));
            Dockable docked = null;
            if (state.Docked != null && (docked = LoadNode(builder, state.Docked, byId, used, viewport)) == null)
                return false;
            var windows = new List<KeyValuePair<DockWindowState, DockBase>>();
            foreach (DockWindowState window in state.Windows)
            {
                var layout = window.Layout == null ? null : LoadNode(builder, window.Layout, byId, used, null) as DockBase;
                if (layout == null)
                    return false;
                layout.Proportion = float.NaN;
                windows.Add(new KeyValuePair<DockWindowState, DockBase>(window, layout));
            }
            var hidden = new List<Tool>();
            foreach (string id in state.Hidden)
            {
                Tool tool;
                if (!byId.TryGetValue(id, out tool) || !used.Add(id))
                    return false;
                hidden.Add(tool);
            }
            foreach (Tool tool in tools)
                if (!used.Contains(tool.Id))
                    hidden.Add(tool);

            if (docked != null)
            {
                docked.Proportion = float.NaN;
                factory.SetLayout(docked, hidden);
            }
            else
                factory.SetLayout(factory.CreateToolDock(), hidden);
            foreach (KeyValuePair<DockWindowState, DockBase> window in windows)
                factory.AddWindow(new DockWindow(window.Value)
                {
                    X = window.Key.X, Y = window.Key.Y, Width = window.Key.Width, Height = window.Key.Height
                });
            return true;
        }

        static bool IsValid(DockLayoutState state, Dictionary<string, Tool> tools, bool hasViewport)
        {
            var used = new HashSet<string>();
            if (state.Docked != null && (state.Docked.Kind == TOOL || !IsValid(state.Docked, tools, used)))
                return false;
            if (used.Contains(VIEWPORT) && !hasViewport)
                return false;
            foreach (DockWindowState window in state.Windows)
                if (window.Layout == null || window.Layout.Kind == TOOL || window.Layout.Kind == VIEWPORT ||
                    !IsValid(window.Layout, tools, used))
                    return false;
            if (used.Contains(VIEWPORT) && !hasViewport)
                return false;
            foreach (string id in state.Hidden)
                if (id == null || !tools.ContainsKey(id) || !used.Add(id))
                    return false;
            return true;
        }

        // The viewport is counted in used under its kind's name, which no tool takes: it may be placed once.
        static bool IsValid(DockNodeState node, Dictionary<string, Tool> tools, HashSet<string> used)
        {
            if (node.Kind == TOOL)
                return node.Id != null && node.Id != VIEWPORT && tools.ContainsKey(node.Id) && used.Add(node.Id);
            if (node.Kind == VIEWPORT)
                return used.Add(VIEWPORT);
            if (node.Kind == TOOLS)
            {
                if (node.Children.Count == 0)
                    return false;
                foreach (DockNodeState child in node.Children)
                    if (child.Kind != TOOL || !IsValid(child, tools, used))
                        return false;
                return true;
            }
            if (node.Kind != SPLIT || node.Children.Count < 2)
                return false;
            foreach (DockNodeState child in node.Children)
                if (child.Kind == TOOL || !IsValid(child, tools, used))
                    return false;
            return true;
        }

        static DockNodeState SaveNode(Dockable dockable)
        {
            var node = new DockNodeState { Proportion = dockable.Proportion };
            var proportional = dockable as ProportionalDock;
            var tools = dockable as ToolDock;
            if (dockable is ViewportDock)
            {
                node.Kind = VIEWPORT;
                return node;
            }
            if (proportional != null)
            {
                node.Kind = SPLIT;
                node.Orientation = proportional.Orientation;
            }
            else if (tools != null)
            {
                node.Kind = TOOLS;
                node.Active = System.Math.Max(0, tools.VisibleDockables.IndexOf(tools.ActiveDockable));
                node.Collapsed = tools.IsCollapsed;
            }
            else
            {
                node.Kind = TOOL;
                node.Id = dockable.Id;
                return node;
            }
            foreach (Dockable child in ((DockBase)dockable).VisibleDockables)
                node.Children.Add(SaveNode(child));
            return node;
        }

        static Dockable LoadNode(DockFactory builder, DockNodeState node, Dictionary<string, Tool> tools,
            HashSet<string> used, ViewportDock viewport)
        {
            if (node.Kind == VIEWPORT)
            {
                if (viewport != null)
                    viewport.Proportion = node.Proportion;
                return viewport;
            }
            if (node.Kind == TOOL)
            {
                Tool tool;
                if (node.Id == null || !tools.TryGetValue(node.Id, out tool) || !used.Add(node.Id))
                    return null;
                return tool;
            }
            var children = new List<Dockable>();
            foreach (DockNodeState child in node.Children)
            {
                Dockable loaded = LoadNode(builder, child, tools, used, viewport);
                if (loaded == null)
                    return null;
                children.Add(loaded);
            }
            if (node.Kind == TOOLS)
            {
                var toolList = new List<Tool>();
                foreach (Dockable child in children)
                {
                    var tool = child as Tool;
                    if (tool == null)
                        return null;
                    toolList.Add(tool);
                }
                if (toolList.Count == 0)
                    return null;
                ToolDock dock = builder.CreateToolDock(toolList.ToArray());
                dock.ActiveDockable = toolList[System.Math.Max(0, System.Math.Min(node.Active, toolList.Count - 1))];
                dock.IsCollapsed = node.Collapsed;
                dock.Proportion = node.Proportion;
                return dock;
            }
            if (node.Kind == SPLIT)
            {
                if (children.Count < 2)
                    return null;
                foreach (Dockable child in children)
                    if (child is Tool)
                        return null;
                ProportionalDock dock = builder.CreateProportionalDock(node.Orientation, children.ToArray());
                dock.Proportion = node.Proportion;
                return dock;
            }
            return null;
        }
    }
}
