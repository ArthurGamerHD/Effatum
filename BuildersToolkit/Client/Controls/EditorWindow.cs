using Acrux.Controls;
using Acrux.Controls.Primitives;
using Acrux.Core;
using Acrux.Core.Input;
using Acrux.Core.Invalidation;
using Acrux.Core.PropertySystem;
using Acrux.Layout;

namespace BuildersToolkit.Client.Controls
{
    /// <summary>
    /// One of the full-screen editor's windows: an <see cref="Expander"/> whose header is the window's title, over its
    /// content in the panels' body, scrolling when the window is shorter than it (unless <see cref="CanScroll"/> is
    /// off: content drawn in the world behind the window cannot scroll, so it shrinks with the window instead). Each
    /// window's view gives only its
    /// content, so a window can move into a dock as it is. The template (Editor.xaml) draws the title band, and a close
    /// button on it when <see cref="CloseCommand"/> is set; the class <c>clear</c> leaves the body without a
    /// background, for content drawn in 3D behind it.
    /// </summary>
    public sealed class EditorWindow : Expander
    {
        public const string BODY_CLASS = "editor-window-body";
        public const string SCROLLER_CLASS = "editor-scroller";

        public static readonly StyledProperty<ICommand> CloseCommandProperty =
            StyledProperty.Register<EditorWindow, ICommand>(nameof(CloseCommand), null);

        /// <summary>For the template's close button to bind: <see cref="CloseCommand"/> is set.</summary>
        public static readonly StyledProperty<bool> HasCloseProperty =
            StyledProperty.Register<EditorWindow, bool>(nameof(HasClose), false,
                UiInvalidation.Style | UiInvalidation.Measure);

        /// <summary>
        /// The content scrolls when the window is shorter than it; off, it is given the body's height. Read when the
        /// template is applied.
        /// </summary>
        public static readonly StyledProperty<bool> CanScrollProperty =
            StyledProperty.Register<EditorWindow, bool>(nameof(CanScroll), true);

        Border _body;

        public bool CanScroll
        {
            get { return GetValue(CanScrollProperty); }
            set { SetValue(CanScrollProperty, value); }
        }

        public ICommand CloseCommand
        {
            get { return GetValue(CloseCommandProperty); }
            set { SetValue(CloseCommandProperty, value); }
        }

        public bool HasClose
        {
            get { return GetValue(HasCloseProperty); }
            set { SetValue(HasCloseProperty, value); }
        }

        protected override void OnPropertyChanged(IStyledProperty property)
        {
            base.OnPropertyChanged(property);
            if (property == CloseCommandProperty)
                HasClose = CloseCommand != null;
        }

        protected override void UpdatePseudoClasses()
        {
            base.UpdatePseudoClasses();
            PseudoClasses.Set(":closable", HasClose);
        }

        // The template draws over the child (Decorator keeps it last), so the body and scroller are the child, built
        // here around the markup's content once both are in.
        protected override void OnApplyTemplate()
        {
            VisualElement content = Child;
            if (content != null && !ReferenceEquals(content, _body))
            {
                Child = null;
                VisualElement inner = content;
                if (CanScroll)
                {
                    var scroller = new ScrollViewer
                    {
                        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                        Child = content
                    };
                    scroller.Classes.Add(SCROLLER_CLASS);
                    inner = scroller;
                }
                _body = new Border { Child = inner };
                _body.Classes.Add(BODY_CLASS);
                Child = _body;
            }
            base.OnApplyTemplate();
        }
    }
}
