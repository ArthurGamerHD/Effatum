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

        // ConfigScreen reaches these at run time.
        internal ComboBox CategoryElement => Category;
        internal readonly MessageBox ConfirmElement = new MessageBox();
    }
}
