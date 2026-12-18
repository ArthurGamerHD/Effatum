using Acrux.Controls;
using Acrux.Core;
using Acrux.Core.Input;

namespace BuildersToolkit.Client.Hud
{
    // For a window drawn by its own screen's visual tree (a MyModScreen hosting it): the platform only tracks the open
    // state.
    sealed class HostedWindowPlatform : IWindowPlatform
    {
        public static readonly HostedWindowPlatform Instance = new HostedWindowPlatform();

        public IWindowImpl CreateWindowImpl(Window window)
        {
            return new HostedWindowImpl();
        }

        sealed class HostedWindowImpl : IWindowImpl
        {
            public bool IsOpen { get; private set; }
            public void Open() { IsOpen = true; }
            public void Close() { IsOpen = false; }
            public void BindOpen(Key key) { }
            public bool UnbindOpen(Key key) { return false; }
            public void Dispose() { IsOpen = false; }
        }
    }
}
