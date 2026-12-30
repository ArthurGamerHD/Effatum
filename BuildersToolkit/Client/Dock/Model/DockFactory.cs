using System;
using System.Collections.Generic;

namespace BuildersToolkit.Client.Dock.Model
{
    /// <summary>
    /// Changes a <see cref="RootDock"/>'s layout, keeping its invariants: every dockable's <see cref="Dockable.Owner"/>
    /// is the dock listing it; no dock is empty (an emptied dock is removed, and a floating window with it); a
    /// <see cref="ProportionalDock"/> holds at least two docks, none of its own orientation, with proportions
    /// summing to 1. <see cref="LayoutChanged"/> follows every change, for the layout to be saved.
    /// </summary>
    public sealed class DockFactory
    {
        int _nextId;

        public DockFactory(RootDock root)
        {
            Root = root;
        }

        public RootDock Root { get; }

        public event Action LayoutChanged;

        public ToolDock CreateToolDock(params Tool[] tools)
        {
            var dock = new ToolDock(NewId());
            foreach (Tool tool in tools)
                Insert(dock, dock.VisibleDockables.Count, tool);
            if (tools.Length > 0)
                dock.ActiveDockable = tools[0];
            return dock;
        }

        /// <param name="children">The docks in order; their proportions as set, NaN shared out evenly.</param>
        public ProportionalDock CreateProportionalDock(DockOrientation orientation, params Dockable[] children)
        {
            var dock = new ProportionalDock(NewId(), orientation);
            foreach (Dockable child in children)
                Insert(dock, dock.VisibleDockables.Count, child);
            Normalize(dock);
            return dock;
        }

        /// <summary>Replaces the whole layout: <paramref name="docked"/> as the root's child, no floating windows.</summary>
        public void SetLayout(Dockable docked, IEnumerable<Tool> hidden)
        {
            Clear();
            Insert(Root, 0, docked);
            foreach (Tool tool in hidden)
                Root.HiddenTools.Add(tool);
            Raise();
        }

        public void AddWindow(DockWindow window)
        {
            window.Owner = Root;
            Root.Windows.Add(window);
            Raise();
        }

        /// <summary>The tool is in the docked tree or a floating window, not closed.</summary>
        public bool IsPlaced(Dockable dockable)
        {
            Dockable top = Top(dockable);
            return top == Root || WindowOf(top) != null;
        }

        /// <summary>The floating window the dockable is in, or null when it is docked or out of the layout.</summary>
        public DockWindow WindowOf(Dockable dockable)
        {
            Dockable top = Top(dockable);
            foreach (DockWindow window in Root.Windows)
                if (window.Layout == top)
                    return window;
            return null;
        }

        public IEnumerable<Tool> PlacedTools()
        {
            var tools = new List<Tool>();
            CollectTools(Root, tools);
            foreach (DockWindow window in Root.Windows)
                CollectTools(window.Layout, tools);
            return tools;
        }

        public void ActivateDockable(Tool tool)
        {
            if (tool.Owner == null || tool.Owner.ActiveDockable == tool)
                return;
            tool.Owner.ActiveDockable = tool;
            Raise();
        }

        /// <summary>
        /// A drop of <paramref name="tool"/> on <paramref name="target"/> would change the layout: not a tool split
        /// away from, or dropped back into, a dock where it is alone.
        /// </summary>
        public bool CanDock(Tool tool, Dockable target, DockOperation operation)
        {
            if (!tool.CanDrag || target == null || !IsPlaced(target) || Contains(tool, target))
                return false;
            if (operation == DockOperation.Window)
                return tool.CanFloat;
            bool alone = tool.Owner != null && tool.Owner.VisibleDockables.Count == 1;
            if (target == tool.Owner && alone)
                return false;
            if (operation == DockOperation.Fill)
                return target is ToolDock && target != tool.Owner;
            return target is ToolDock || target is ViewportDock || target == Root;
        }

        /// <summary>Drops <paramref name="tool"/> on <paramref name="target"/>, as <see cref="CanDock"/> allows.</summary>
        public bool Dock(Tool tool, Dockable target, DockOperation operation)
        {
            if (!CanDock(tool, target, operation))
                return false;
            if (operation == DockOperation.Fill)
                MoveDockable(tool, (ToolDock)target, target.VisibleDockablesCount());
            else
                SplitDockable(tool, target, operation);
            return true;
        }

        /// <summary>Moves a tool to <paramref name="index"/> among a tool dock's tabs, its own or another.</summary>
        public void MoveDockable(Tool tool, ToolDock target, int index)
        {
            if (tool.Owner == target)
            {
                int from = target.VisibleDockables.IndexOf(tool);
                int to = Math.Max(0, Math.Min(index, target.VisibleDockables.Count - 1));
                if (from != to)
                    target.VisibleDockables.Move(from, to);
            }
            else
            {
                Remove(tool);
                Insert(target, Math.Max(0, Math.Min(index, target.VisibleDockables.Count)), tool);
            }
            target.ActiveDockable = tool;
            Raise();
        }

        /// <summary>
        /// Puts a tool in a new tool dock beside <paramref name="target"/>, sharing its length: a tool dock, the
        /// viewport, or the <see cref="Root"/> for the docked layout's edge.
        /// </summary>
        public void SplitDockable(Tool tool, Dockable target, DockOperation operation)
        {
            if (operation == DockOperation.Fill || operation == DockOperation.Window)
                throw new ArgumentException("not a split: " + operation);
            Remove(tool);
            ToolDock dock = CreateToolDock(tool);
            // Taking the tool out can collapse the root's child into another dock, so the edge's dock is read after.
            if (target == Root)
            {
                if (Root.VisibleDockables.Count == 0)
                {
                    Insert(Root, 0, dock);
                    Raise();
                    return;
                }
                target = Root.VisibleDockables[0];
            }
            DockOrientation orientation = operation == DockOperation.Left || operation == DockOperation.Right
                ? DockOrientation.Horizontal
                : DockOrientation.Vertical;
            bool before = operation == DockOperation.Left || operation == DockOperation.Top;

            var parent = target.Owner as ProportionalDock;
            if (parent != null && parent.Orientation == orientation)
            {
                float half = target.Proportion / 2;
                target.Proportion = half;
                dock.Proportion = half;
                int index = parent.VisibleDockables.IndexOf(target);
                Insert(parent, before ? index : index + 1, dock);
            }
            else
            {
                var wrapper = new ProportionalDock(NewId(), orientation) { Proportion = target.Proportion };
                Replace(target, wrapper);
                target.Proportion = 0.5f;
                dock.Proportion = 0.5f;
                Insert(wrapper, 0, before ? (Dockable)dock : target);
                Insert(wrapper, 1, before ? target : (Dockable)dock);
                var proportional = target as ProportionalDock;
                if (proportional != null)
                    Flatten(proportional);
                Flatten(wrapper);
            }
            Raise();
        }

        /// <summary>Takes a tool out to a floating window of its own, at a rectangle in the host's units.</summary>
        public DockWindow FloatDockable(Tool tool, float x, float y, float width, float height)
        {
            Remove(tool);
            var window = new DockWindow(CreateToolDock(tool)) { X = x, Y = y, Width = width, Height = height };
            AddWindow(window);
            return window;
        }

        public void CloseDockable(Tool tool)
        {
            if (!IsPlaced(tool))
                return;
            tool.LastOwner = tool.Owner;
            Remove(tool);
            Root.HiddenTools.Add(tool);
            Raise();
        }

        /// <summary>
        /// Opens a closed tool: back in the dock it was closed from while that dock is still placed, else floating
        /// at <paramref name="x"/>, <paramref name="y"/>.
        /// </summary>
        public void OpenDockable(Tool tool, float x, float y)
        {
            if (IsPlaced(tool))
                return;
            Root.HiddenTools.Remove(tool);
            var last = tool.LastOwner as ToolDock;
            if (last != null && IsPlaced(last))
            {
                Insert(last, last.VisibleDockables.Count, tool);
                last.ActiveDockable = tool;
                Raise();
                return;
            }
            FloatDockable(tool, x, y, 300, tool.OpenHeight);
        }

        /// <summary>Folds a tool dock to its title band, or unfolds it.</summary>
        public void SetCollapsed(ToolDock dock, bool collapsed)
        {
            if (dock.IsCollapsed == collapsed)
                return;
            dock.IsCollapsed = collapsed;
            Raise();
        }

        /// <summary>For the view after it changes a window's rectangle or a dock's proportions itself.</summary>
        public void NotifyLayoutChanged()
        {
            Raise();
        }

        internal string NewId()
        {
            return "dock" + ++_nextId;
        }

        void Clear()
        {
            Release(Root);
            Root.VisibleDockables.Clear();
            Root.ActiveDockable = null;
            foreach (DockWindow window in Root.Windows)
            {
                Release(window.Layout);
                window.Owner = null;
            }
            Root.Windows.Clear();
            Root.HiddenTools.Clear();
        }

        // Only what the old docks still own: a restored layout may already hold their tools in its new docks.
        static void Release(DockBase dock)
        {
            foreach (Dockable child in dock.VisibleDockables)
            {
                if (child.Owner != dock)
                    continue;
                child.Owner = null;
                var childDock = child as DockBase;
                if (childDock != null)
                    Release(childDock);
            }
        }

        void Raise()
        {
            Action handler = LayoutChanged;
            if (handler != null)
                handler();
        }

        static void Insert(DockBase dock, int index, Dockable dockable)
        {
            dockable.Owner = dock;
            dock.VisibleDockables.Insert(index, dockable);
            if (dock.ActiveDockable == null)
                dock.ActiveDockable = dockable;
        }

        // Takes a dockable out of its dock, and removes the docks that leaves empty or holding one.
        void Remove(Dockable dockable)
        {
            DockBase owner = dockable.Owner;
            if (owner == null)
            {
                Root.HiddenTools.Remove(dockable as Tool);
                return;
            }
            Detach(dockable);
            Collapse(owner);
        }

        static void Detach(Dockable dockable)
        {
            DockBase owner = dockable.Owner;
            int index = owner.VisibleDockables.IndexOf(dockable);
            owner.VisibleDockables.RemoveAt(index);
            dockable.Owner = null;
            if (owner.ActiveDockable == dockable)
            {
                int count = owner.VisibleDockables.Count;
                owner.ActiveDockable = count == 0 ? null : owner.VisibleDockables[Math.Min(index, count - 1)];
            }
            var proportional = owner as ProportionalDock;
            if (proportional != null)
                Normalize(proportional);
        }

        void Collapse(DockBase dock)
        {
            if (dock is RootDock)
                return;
            int count = dock.VisibleDockables.Count;
            if (count == 0)
            {
                DockBase parent = dock.Owner;
                if (parent == null)
                {
                    DockWindow window = WindowOf(dock);
                    if (window != null)
                    {
                        Root.Windows.Remove(window);
                        window.Owner = null;
                    }
                    return;
                }
                Detach(dock);
                Collapse(parent);
            }
            else if (count == 1 && dock is ProportionalDock)
            {
                Dockable child = dock.VisibleDockables[0];
                child.Proportion = dock.Proportion;
                Detach(child);
                Replace(dock, child);
                var proportional = child as ProportionalDock;
                if (proportional != null)
                    Flatten(proportional);
            }
        }

        // Puts a dockable where another is: in its dock at its index, as a floating window's layout or as the root's child.
        void Replace(Dockable old, Dockable replacement)
        {
            DockBase parent = old.Owner;
            if (parent != null)
            {
                int index = parent.VisibleDockables.IndexOf(old);
                parent.VisibleDockables[index] = replacement;
                replacement.Owner = parent;
                old.Owner = null;
                if (parent.ActiveDockable == old)
                    parent.ActiveDockable = replacement;
                return;
            }
            DockWindow window = WindowOf(old);
            if (window != null)
            {
                replacement.Proportion = float.NaN;
                window.Layout = replacement as DockBase ?? CreateToolDock((Tool)replacement);
            }
        }

        // A proportional dock in one of its own orientation hands its docks to it, scaled to its share.
        static void Flatten(ProportionalDock dock)
        {
            var parent = dock.Owner as ProportionalDock;
            if (parent == null || parent.Orientation != dock.Orientation)
                return;
            int index = parent.VisibleDockables.IndexOf(dock);
            float share = dock.Proportion;
            parent.VisibleDockables.RemoveAt(index);
            dock.Owner = null;
            var children = new List<Dockable>(dock.VisibleDockables);
            dock.VisibleDockables.Clear();
            for (int i = 0; i < children.Count; i++)
            {
                Dockable child = children[i];
                child.Proportion *= share;
                child.Owner = parent;
                parent.VisibleDockables.Insert(index + i, child);
            }
            if (parent.ActiveDockable == dock)
                parent.ActiveDockable = children[0];
            Normalize(parent);
        }

        static void Normalize(ProportionalDock dock)
        {
            int count = dock.VisibleDockables.Count;
            if (count == 0)
                return;
            float known = 0;
            int unknown = 0;
            foreach (Dockable child in dock.VisibleDockables)
            {
                if (float.IsNaN(child.Proportion) || child.Proportion <= 0)
                    unknown++;
                else
                    known += child.Proportion;
            }
            float fill = unknown == count ? 1f / count : known / (count - unknown);
            float total = known + fill * unknown;
            foreach (Dockable child in dock.VisibleDockables)
            {
                float proportion = float.IsNaN(child.Proportion) || child.Proportion <= 0 ? fill : child.Proportion;
                child.Proportion = proportion / total;
            }
        }

        static Dockable Top(Dockable dockable)
        {
            while (dockable.Owner != null)
                dockable = dockable.Owner;
            return dockable;
        }

        static bool Contains(Dockable ancestor, Dockable dockable)
        {
            for (Dockable current = dockable; current != null; current = current.Owner)
                if (current == ancestor)
                    return true;
            return false;
        }

        static void CollectTools(Dockable dockable, List<Tool> tools)
        {
            var tool = dockable as Tool;
            if (tool != null)
            {
                tools.Add(tool);
                return;
            }
            var dock = dockable as DockBase;
            if (dock == null)
                return;
            foreach (Dockable child in dock.VisibleDockables)
                CollectTools(child, tools);
        }
    }

    static class DockableExtensions
    {
        public static int VisibleDockablesCount(this Dockable dockable)
        {
            var dock = dockable as DockBase;
            return dock == null ? 0 : dock.VisibleDockables.Count;
        }
    }
}
