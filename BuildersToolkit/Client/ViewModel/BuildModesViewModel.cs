using System;
using BuildersToolkit.Client.Keybinding;
using Acrux.Core.Input;
using Adk.Mvvm;
using BuildersToolkit.Client.Building;
using BuildersToolkit.Client.Hud;

namespace BuildersToolkit.Client.ViewModel
{
    /// <summary>
    /// The build mode toggles over the vanilla toolbar (<see cref="View.BuildModesView"/>): a click (Alt shows the
    /// cursor) or the mode's keybind switches it. The states follow <see cref="BuildModes"/>.
    /// </summary>
    public sealed partial class BuildModesViewModel : ObservableObject
    {
        public BuildModesViewModel()
        {
            FastPlaceCommand = Toggle("FastPlace", "Fast Place", () => BuildModes.FastPlace = !BuildModes.FastPlace);
            BulldozeCommand = Toggle("Bulldoze", "Bulldoze", () => BuildModes.Bulldoze = !BuildModes.Bulldoze);
            NoUpdateCommand = Toggle("NoUpdate", "No Update", () => BuildModes.NoUpdate = !BuildModes.NoUpdate);
            ReplaceCommand = Toggle("Replace", "Replace", () => BuildModes.Replace = !BuildModes.Replace);
            AngelCommand = Toggle("Angel", "Angel", () => BuildModes.Angel = !BuildModes.Angel);
            PhaseCommand = Toggle("Phase", "Phase", () => BuildModes.NoClip = !BuildModes.NoClip);
            CancelInertiaCommand = Toggle("CancelInertia", "Cancel Inertia", () => BuildModes.CancelInertia = !BuildModes.CancelInertia);
            TinkerCommand = Toggle("Tinker", "Tinker", () => BuildModes.Tinker = !BuildModes.Tinker);
            ConfigCommand = new DelegateCommand(_ => ConfigScreen.Show());
            Refresh();
        }

        // A mode button's command, and the same toggle as a "Toggle ... Mode" keybind.
        ICommand Toggle(string name, string label, Action toggle)
        {
            Action run = () =>
            {
                toggle();
                Refresh();
            };
            KeybindActions.Register("Modes", "Toggle" + name, "Toggle " + label + " Mode", run);
            return new DelegateCommand(_ => run());
        }

        public ICommand ConfigCommand { get; }
        public ICommand FastPlaceCommand { get; }
        public ICommand BulldozeCommand { get; }
        public ICommand NoUpdateCommand { get; }
        public ICommand ReplaceCommand { get; }
        public ICommand AngelCommand { get; }
        public ICommand PhaseCommand { get; }
        public ICommand CancelInertiaCommand { get; }
        public ICommand TinkerCommand { get; }

        [PreviewWith(true)] [ObservableProperty]
        bool _isShown;

        [PreviewWith(false)] [ObservableProperty]
        bool _fastPlace;

        [PreviewWith(false)] [ObservableProperty]
        bool _bulldoze;

        [PreviewWith(false)] [ObservableProperty]
        bool _noUpdate;

        [PreviewWith(false)] [ObservableProperty]
        bool _replace;

        [PreviewWith(true)] [ObservableProperty]
        bool _angel;

        [PreviewWith(false)] [ObservableProperty]
        bool _noClip;

        [PreviewWith(false)] [ObservableProperty]
        bool _cancelInertia;

        [PreviewWith(false)] [ObservableProperty]
        bool _tinker;

        /// <summary>Reads <see cref="BuildModes"/> again; unchanged values raise nothing.</summary>
        public void Refresh()
        {
            FastPlace = BuildModes.FastPlace;
            Bulldoze = BuildModes.Bulldoze;
            NoUpdate = BuildModes.NoUpdate;
            Replace = BuildModes.Replace;
            Angel = BuildModes.Angel;
            NoClip = BuildModes.NoClip;
            CancelInertia = BuildModes.CancelInertia;
            Tinker = BuildModes.Tinker;
        }
    }
}
