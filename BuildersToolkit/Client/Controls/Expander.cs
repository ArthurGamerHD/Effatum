using Acrux.Core;
using Acrux.Core.Input;
using Acrux.Core.Invalidation;
using Acrux.Core.PropertySystem;
using Acrux.Layout;
using Acrux.Styling;
using Adk.Mvvm;

namespace BuildersToolkit.Client.Controls
{
    /// <summary>
    /// A titled section that folds away, as Avalonia's Expander: a header band that toggles <see cref="IsExpanded"/>
    /// over its one content child. Lookless: the template in Data/Gui/Styles/Controls/Expander.xaml draws the header
    /// (StyleInclude it where it is used). The header is a band over the control's top, which the style's top Padding
    /// keeps the content clear of; folded, the content is hidden and the control is only as tall as the band. The
    /// :expanded pseudo-class lights the matching chevron.
    /// </summary>
    public class Expander : Decorator
    {
        public static readonly StyledProperty<string> HeaderProperty =
            StyledProperty.Register<Expander, string>(nameof(Header), null, UiInvalidation.Render);

        public static readonly StyledProperty<bool> IsExpandedProperty =
            StyledProperty.Register<Expander, bool>(nameof(IsExpanded), true,
                UiInvalidation.Style | UiInvalidation.Measure);

        /// <summary>
        /// The header's command, for the template's button to bind: it toggles <see cref="IsExpanded"/>.
        /// </summary>
        public static readonly StyledProperty<ICommand> ToggleCommandProperty =
            StyledProperty.Register<Expander, ICommand>(nameof(ToggleCommand), null);

        // Each chevron's fill, set by the styles from :expanded and bound by the template.
        public static readonly StyledProperty<BackgroundBrush> ExpandedGlyphFillProperty =
            StyledProperty.Register<Expander, BackgroundBrush>(nameof(ExpandedGlyphFill), null, UiInvalidation.Render);

        public static readonly StyledProperty<BackgroundBrush> CollapsedGlyphFillProperty =
            StyledProperty.Register<Expander, BackgroundBrush>(nameof(CollapsedGlyphFill), null, UiInvalidation.Render);

        public Expander()
        {
            ToggleCommand = new DelegateCommand(_ => IsExpanded = !IsExpanded);
        }

        public string Header
        {
            get { return GetValue(HeaderProperty); }
            set { SetValue(HeaderProperty, value); }
        }

        public bool IsExpanded
        {
            get { return GetValue(IsExpandedProperty); }
            set { SetValue(IsExpandedProperty, value); }
        }

        public ICommand ToggleCommand
        {
            get { return GetValue(ToggleCommandProperty); }
            set { SetValue(ToggleCommandProperty, value); }
        }

        public BackgroundBrush ExpandedGlyphFill
        {
            get { return GetValue(ExpandedGlyphFillProperty); }
            set { SetValue(ExpandedGlyphFillProperty, value); }
        }

        public BackgroundBrush CollapsedGlyphFill
        {
            get { return GetValue(CollapsedGlyphFillProperty); }
            set { SetValue(CollapsedGlyphFillProperty, value); }
        }

        protected override void OnPropertyChanged(IStyledProperty property)
        {
            base.OnPropertyChanged(property);
            if (property == IsExpandedProperty)
                ShowContent();
        }

        // Markup sets IsExpanded before it adds the content; the template is applied after both.
        protected override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            ShowContent();
        }

        protected void ShowContent()
        {
            var content = Child as Control;
            if (content != null)
                content.IsVisible = IsExpanded;
        }

        protected override void UpdatePseudoClasses()
        {
            base.UpdatePseudoClasses();
            PseudoClasses.Set(":expanded", IsExpanded);
        }
    }
}
