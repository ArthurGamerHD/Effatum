using Acrux.Core.Input;
using Adk.Mvvm;
using BuildersToolkit.Client.Dock.Model;

namespace BuildersToolkit.Client.ViewModel.Editor
{
    /// <summary>
    /// A window of the editor: a tool of the editor's dock layout, shown while it is open (placed in the layout) and
    /// has something to show (<see cref="Tool.IsAvailable"/>). Its tab's close button closes it; the menu bar's Window
    /// menu opens it again, where it was closed from.
    /// </summary>
    public abstract class EditorWindowViewModel : Tool
    {
        // Where a window opens when the dock it was closed from is gone: floating near the top of the world view.
        const float DEFAULT_OPEN_X = 340;
        const float OPEN_Y = 60;

        bool _isOpen = true;
        DockFactory _dock;

        protected EditorWindowViewModel(string title)
        {
            Title = title;
            CloseCommand = new DelegateCommand(_ => IsOpen = false);
            OpenCommand = new DelegateCommand(_ => IsOpen = true);
            PropertyChanged += (_, property) =>
            {
                if (property == nameof(IsAvailable))
                    RaiseShownChanged();
            };
        }

        protected float OpenX { get; set; } = DEFAULT_OPEN_X;

        public ICommand CloseCommand { get; }
        public ICommand OpenCommand { get; }

        /// <summary>The layout the window is in, given by the screen once the layout is built or restored.</summary>
        public DockFactory Dock
        {
            get { return _dock; }
            set
            {
                if (_dock == value)
                    return;
                if (_dock != null)
                    _dock.LayoutChanged -= RaiseShownChanged;
                _dock = value;
                if (_dock != null)
                    _dock.LayoutChanged += RaiseShownChanged;
                RaiseShownChanged();
            }
        }

        [PreviewWith(true)]
        public bool IsOpen
        {
            get { return _dock != null ? _dock.IsPlaced(this) : _isOpen; }
            set
            {
                if (_dock == null)
                {
                    if (_isOpen != value)
                    {
                        _isOpen = value;
                        RaiseShownChanged();
                    }
                    return;
                }
                if (value)
                    _dock.OpenDockable(this, OpenX, OPEN_Y);
                else
                    _dock.CloseDockable(this);
            }
        }

        [PreviewWith(true)]
        public bool IsShown => IsOpen && IsAvailable;

        /// <summary>The Window menu can open it: closed, with something to show.</summary>
        [PreviewWith(false)]
        public bool CanOpen => !IsOpen && IsAvailable;

        void RaiseShownChanged()
        {
            RaisePropertyChanged<bool>(nameof(IsOpen));
            RaisePropertyChanged<bool>(nameof(IsShown));
            RaisePropertyChanged<bool>(nameof(CanOpen));
        }
    }
}
