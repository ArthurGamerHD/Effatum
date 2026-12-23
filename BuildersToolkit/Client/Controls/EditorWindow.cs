using Acrux.Controls;
using Acrux.Core.Invalidation;
using Acrux.Core.PropertySystem;

namespace BuildersToolkit.Client.Controls
{
    /// <summary>
    /// The body of one of the full-screen editor's windows: its content in the panels' colour, scrolling when the
    /// window is shorter than it (unless <see cref="CanScroll"/> is off: content drawn in the world behind the window
    /// cannot scroll, so it shrinks with the window instead). The window's title and close button are its tab in the
    /// dock (Client/Dock), which places the view. The template is in Editor.xaml; the class <c>clear</c> leaves the
    /// body without a background, for content drawn in 3D behind it. An Expander kept open, for its content
    /// presenter. Pseudo-class :fixed while <see cref="CanScroll"/> is off.
    /// </summary>
    public sealed class EditorWindow : Expander
    {
        /// <summary>The content scrolls when the window is shorter than it; off, it is given the body's height.</summary>
        public static readonly StyledProperty<bool> CanScrollProperty =
            StyledProperty.Register<EditorWindow, bool>(nameof(CanScroll), true,
                UiInvalidation.Style | UiInvalidation.Measure);

        public EditorWindow()
        {
            IsExpanded = true;
        }

        public bool CanScroll
        {
            get { return GetValue(CanScrollProperty); }
            set { SetValue(CanScrollProperty, value); }
        }

        protected override void UpdatePseudoClasses()
        {
            base.UpdatePseudoClasses();
            PseudoClasses.Set(":fixed", !CanScroll);
        }
    }
}
