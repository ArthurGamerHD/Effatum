using System.Collections.Generic;
using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel.Editor.Footer
{
    /// <summary>
    /// The editor's footer (<see cref="View.Editor.Footer.FooterView"/>): keybind tips, the current
    /// tool's status and the flight speed.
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

        /// <summary>What the current tool counts or measures, or the click it waits for; empty for none.</summary>
        [PreviewWith("Box: 12 x 3 x 8, 214 blocks")] [ObservableProperty]
        string _status = "";

        /// <summary>How far a long edit has gone on the server ("Running job 2/9"); empty while none runs.</summary>
        [PreviewWith("Running job 2/9")] [ObservableProperty]
        string _jobText = "";

        [PreviewWith(true)] [ObservableProperty]
        bool _hasJob;
    }
}
