using Adk.Mvvm;

namespace BuildersToolkit.Client.Dock.Model
{
    /// <summary>
    /// A floating window over the docked layout: its rectangle in the dock host's 1080p units, and the docks it holds
    /// (a <see cref="ToolDock"/>, or a <see cref="ProportionalDock"/> once something is docked beside it).
    /// </summary>
    public sealed partial class DockWindow : ObservableObject
    {
        public DockWindow(DockBase layout)
        {
            _layout = layout;
        }

        public RootDock Owner { get; internal set; }

        [ObservableProperty]
        DockBase _layout;

        [ObservableProperty]
        float _x;

        [ObservableProperty]
        float _y;

        [ObservableProperty]
        float _width = 300;

        [ObservableProperty]
        float _height = 240;
    }

    /// <summary>Where a dragged tool goes, relative to the dock it is dropped on.</summary>
    public enum DockOperation
    {
        /// <summary>Into the dock, as a tab.</summary>
        Fill,
        Left,
        Right,
        Top,
        Bottom,
        /// <summary>Out of the layout, in a floating window of its own.</summary>
        Window
    }
}
