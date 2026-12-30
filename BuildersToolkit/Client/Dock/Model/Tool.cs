using Adk.Mvvm;

namespace BuildersToolkit.Client.Dock.Model
{
    /// <summary>A window's content in the dock layout: a tab of a <see cref="ToolDock"/>.</summary>
    public abstract partial class Tool : Dockable
    {
        protected Tool()
        {
        }

        protected Tool(string id) : base(id)
        {
        }

        [ObservableProperty]
        bool _canClose = true;

        [ObservableProperty]
        bool _canDrag = true;

        [ObservableProperty]
        bool _canFloat = true;

        /// <summary>It has something to show now; while not, it keeps its place in the layout but is hidden.</summary>
        [ObservableProperty]
        bool _isAvailable = true;

        /// <summary>Its view, in place of one built from the dock's data templates.</summary>
        public object Content { get; set; }

        /// <summary>How tall its own window is when it opens with no dock to go back to.</summary>
        public float OpenHeight { get; set; } = 240;

        internal DockBase LastOwner;
    }
}
