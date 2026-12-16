using Acrux.Controls;
using Acrux.Core;
using Acrux.Layout;

namespace BuildersToolkit.Client.View
{
    public sealed partial class ConfigView : Window
    {
        public ConfigView()
        {
            InitializeComponent();
            ConfirmHost.Child = ConfirmElement;
        }

        // ConfigScreen places and sizes these with the screen (see ConfigScreen.Layout).
        internal Grid LayoutElement => Layout;
        internal TextBlock CaptionElement => Caption;
        internal Button CloseElement => CloseX;
        internal Border TopSeparatorElement => TopSeparator;
        internal Border MiddleSeparatorElement => MiddleSeparator;
        internal Border BottomSeparatorElement => BottomSeparator;
        internal ComboBox CategoryElement => Category;
        internal Button DefaultsElement => Defaults;
        internal Grid ColumnsElement => Columns;
        internal ScrollViewer ScrollerElement => Scroller;
        internal Button OkElement => OkButton;
        internal Button CancelElement => CancelButton;
        internal readonly MessageBox ConfirmElement = new MessageBox();
        internal Grid SelectOverlayElement => SelectOverlay;
        internal Border SelectBoxElement => SelectBox;
        internal TextBlock SelectCaptionElement => SelectCaption;
        internal Border SelectTopSeparatorElement => SelectTopSeparator;
        internal TextBlock SelectMessageElement => SelectMessage;
        internal TextBlock SelectNameElement => SelectName;
        internal TextBlock SelectKeysElement => SelectKeys;
        internal Border SelectBottomSeparatorElement => SelectBottomSeparator;
        internal TextBlock SelectEscapeElement => SelectEscape;
    }
}
