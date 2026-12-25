using Adk.Mvvm;

namespace BuildersToolkit.Client.Dock.Model
{
    /// <summary>
    /// A window's content in the dock layout: a tab of a <see cref="ToolDock"/>. The view is chosen by the tool's type
    /// (a DataTemplate per view model), or given as <see cref="Content"/>, so a tool shows the same wherever it is
    /// docked or floated.
    /// </summary>
    public abstract partial class Tool : Dockable
    {
        /// <summary>A tool named by its type's name, for a layout holding one tool of each type.</summary>
        protected Tool()
        {
        }

        protected Tool(string id) : base(id)
        {
        }

        /// <summary>The close button removes it from the layout, until it is opened again.</summary>
        [ObservableProperty]
        bool _canClose = true;

        /// <summary>It can be dragged out of its dock, to another dock or to float.</summary>
        [ObservableProperty]
        bool _canDrag = true;

        [ObservableProperty]
        bool _canFloat = true;

        /// <summary>
        /// It has something to show now. An unavailable tool keeps its place in the layout but is not drawn: its tab
        /// hides, and a dock or floating window with nothing available hides with it.
        /// </summary>
        [ObservableProperty]
        bool _isAvailable = true;

        /// <summary>
        /// The dock and its floating window paint nothing behind the tool's view: what is behind it is drawn in the
        /// world, which the UI would cover.
        /// </summary>
        public virtual bool HasClearBackground => false;

        /// <summary>
        /// Its view, shown as given with its own DataContext, in place of one the dock's data templates build for the
        /// tool (as the IDE preview's design tools give theirs).
        /// </summary>
        public object Content { get; set; }

        /// <summary>The dock it was last in, where opening it again puts it back while that dock is still placed.</summary>
        internal DockBase LastOwner;
    }
}
