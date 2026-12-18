using Acrux.Core.Input;
using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel.Editor
{
    /// <summary>
    /// A window of the editor: shown while it is open and has something to show. Its close button closes it; the
    /// menu bar's Window menu opens it again.
    /// </summary>
    public abstract class EditorWindowViewModel : ObservableObject
    {
        bool _isOpen = true;
        bool _isAvailable = true;

        protected EditorWindowViewModel()
        {
            CloseCommand = new DelegateCommand(_ => IsOpen = false);
            OpenCommand = new DelegateCommand(_ => IsOpen = true);
        }

        public ICommand CloseCommand { get; }
        public ICommand OpenCommand { get; }

        [PreviewWith(true)]
        public bool IsOpen
        {
            get { return _isOpen; }
            set
            {
                if (RaiseAndSetIfChanged(ref _isOpen, value, nameof(IsOpen)))
                    RaiseShownChanged();
            }
        }

        /// <summary>
        /// The window has something to show now: the selection's options need a confirmed selection, for example.
        /// </summary>
        [PreviewWith(true)]
        public bool IsAvailable
        {
            get { return _isAvailable; }
            set
            {
                if (RaiseAndSetIfChanged(ref _isAvailable, value, nameof(IsAvailable)))
                    RaiseShownChanged();
            }
        }

        [PreviewWith(true)]
        public bool IsShown => _isOpen && _isAvailable;

        /// <summary>The Window menu can open it: closed, with something to show.</summary>
        [PreviewWith(false)]
        public bool CanOpen => !_isOpen && _isAvailable;

        void RaiseShownChanged()
        {
            RaisePropertyChanged<bool>(nameof(IsShown));
            RaisePropertyChanged<bool>(nameof(CanOpen));
        }
    }
}
