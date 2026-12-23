using Adk.Mvvm;

namespace BuildersToolkit.Client.Dock.Model
{
    /// <summary>A dockable holding others, in order. Changed through <see cref="DockFactory"/>, which keeps owners right.</summary>
    public abstract partial class DockBase : Dockable
    {
        protected DockBase(string id) : base(id)
        {
        }

        public ObservableList<Dockable> VisibleDockables { get; } = new ObservableList<Dockable>();

        /// <summary>The one shown of a tabbed dock's dockables.</summary>
        [ObservableProperty]
        Dockable _activeDockable;
    }

    public enum DockOrientation
    {
        Horizontal,
        Vertical
    }

    /// <summary>
    /// Lays its docks side by side (<see cref="DockOrientation.Horizontal"/>) or stacked, each taking its
    /// <see cref="Dockable.Proportion"/> of the length, with a splitter between every two.
    /// </summary>
    public sealed partial class ProportionalDock : DockBase
    {
        public ProportionalDock(string id, DockOrientation orientation) : base(id)
        {
            _orientation = orientation;
        }

        [ObservableProperty]
        DockOrientation _orientation;
    }

    /// <summary>Holds tools as tabs, one shown at a time; a single tool's tab is the dock's whole title band.</summary>
    public sealed partial class ToolDock : DockBase
    {
        public ToolDock(string id) : base(id)
        {
        }

        /// <summary>Folded to its title band: its tools' content hidden, its length given to the docks beside it.</summary>
        [ObservableProperty]
        bool _isCollapsed;
    }

    /// <summary>
    /// The space the docks leave clear for what is behind the host (the editor's world): drawn as nothing and letting
    /// the pointer through. Tools dock beside it, never into it, and it never moves or closes. At most one per
    /// layout, in the docked tree.
    /// </summary>
    public sealed class ViewportDock : Dockable
    {
        public ViewportDock() : base("viewport")
        {
        }
    }

    /// <summary>
    /// The layout's root: the docked tree (its one child, usually a <see cref="ProportionalDock"/>), the floating
    /// windows and the closed tools the layout knows.
    /// </summary>
    public sealed class RootDock : DockBase
    {
        public RootDock(string id) : base(id)
        {
        }

        public ObservableList<DockWindow> Windows { get; } = new ObservableList<DockWindow>();

        /// <summary>Tools out of the layout: closed, or new since the layout was saved.</summary>
        public ObservableList<Tool> HiddenTools { get; } = new ObservableList<Tool>();
    }
}
