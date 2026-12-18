using System.Collections.Generic;
using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel.Editor.Footer
{
    /// <summary>
    /// The editor's footer (<see cref="View.Editor.Footer.FooterView"/>): keybind tips and the flight speed.
    /// </summary>
    public sealed partial class FooterViewModel : ObservableObject
    {
        public FooterViewModel(IReadOnlyList<HintViewModel> hints)
        {
            Hints = hints;
        }

        [PreviewWith(6)]
        public IReadOnlyList<HintViewModel> Hints { get; }

        /// <summary>The flight speed slider's place, 0 to 1 along a logarithmic scale (the editor maps it).</summary>
        [PreviewWith(0.4f)] [ObservableProperty]
        float _speedPosition;

        [PreviewWith("10 m/s")] [ObservableProperty]
        string _speedText;
    }
}
