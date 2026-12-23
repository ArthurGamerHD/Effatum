using Adk.Mvvm;

namespace BuildersToolkit.Client.Dock.Model
{
    /// <summary>
    /// Anything the dock layout holds: a <see cref="Tool"/> (a window's content) or a <see cref="DockBase"/> that holds
    /// others. Its place in the tree is <see cref="Owner"/>; <see cref="DockFactory"/> moves it.
    /// </summary>
    public abstract partial class Dockable : ObservableObject
    {
        readonly string _id;

        protected Dockable()
        {
        }

        protected Dockable(string id)
        {
            _id = id;
        }

        /// <summary>
        /// Names the dockable in a saved layout, unique among a layout's tools: the type's name unless given.
        /// </summary>
        public string Id => _id ?? GetType().Name;

        /// <summary>The dock that holds it, or null while it is out of the layout (closed or not placed yet).</summary>
        public DockBase Owner { get; internal set; }

        /// <summary>
        /// Its share of its <see cref="ProportionalDock"/> owner's length, the shares of one dock summing to 1. NaN
        /// until the owner gives it one.
        /// </summary>
        [ObservableProperty]
        float _proportion = float.NaN;

        [ObservableProperty]
        string _title = "";
    }
}
