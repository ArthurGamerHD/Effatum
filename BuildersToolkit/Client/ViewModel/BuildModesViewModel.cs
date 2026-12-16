using System;
using BuildersToolkit.Client.Keybinding;
using Acrux.Core.Input;
using Adk.Mvvm;
using BuildersToolkit.Client.Building;
using BuildersToolkit.Client.Hud;
using VRageMath;

namespace BuildersToolkit.Client.ViewModel
{
    /// <summary>
    /// The build mode toggles over the vanilla toolbar (<see cref="View.BuildModesView"/>): square icon buttons whose
    /// border and fill show the state, with the mode's name and what it does as their tooltip; a click (Alt shows the
    /// cursor) switches it. The states follow <see cref="BuildModes"/>.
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

        [PreviewWith(32f)] [ObservableProperty]
        float _buttonSize = 32f;

        [PreviewWith(4f)] [ObservableProperty]
        float _buttonSpacing = 4f;

        [PreviewWith("4")] [ObservableProperty]
        Vector4 _iconMargin = new Vector4(4f);

        [PreviewWith("1")] [ObservableProperty]
        Vector4 _borderThickness = new Vector4(1f);

        [PreviewWith("BuildersToolkit_Mode_FastPlace")] [ObservableProperty]
        string _fastPlaceIcon = "BuildersToolkit_Mode_FastPlace";

        [PreviewWith("Fast Place\nHolding the place click places a block every few frames.")] [ObservableProperty]
        string _fastPlaceTip = "Fast Place\nHolding the place click places a block every few frames.";

        [PreviewWith("BuildersToolkit_Mode_Bulldoze")] [ObservableProperty]
        string _bulldozeIcon = "BuildersToolkit_Mode_Bulldoze";

        [PreviewWith("Bulldoze\nHolding the remove click removes a block every few frames. Pieces left disconnected split off, unless No Update is on.")] [ObservableProperty]
        string _bulldozeTip = "Bulldoze\nHolding the remove click removes a block every few frames. Pieces left disconnected split off, unless No Update is on.";

        [PreviewWith("BuildersToolkit_Mode_NoUpdate")] [ObservableProperty]
        string _noUpdateIcon = "BuildersToolkit_Mode_NoUpdate";

        [PreviewWith("No Update\nThe remove click removes the block without the game testing the grid for a split.")] [ObservableProperty]
        string _noUpdateTip = "No Update\nThe remove click removes the block without the game testing the grid for a split.";

        [PreviewWith("BuildersToolkit_Mode_Replace")] [ObservableProperty]
        string _replaceIcon = "BuildersToolkit_Mode_Replace";

        [PreviewWith("Replace\nThe place click replaces the aimed block with the one in hand.")] [ObservableProperty]
        string _replaceTip = "Replace\nThe place click replaces the aimed block with the one in hand.";

        [PreviewWith("BuildersToolkit_Mode_Angel")] [ObservableProperty]
        string _angelIcon = "BuildersToolkit_Mode_Angel";

        [PreviewWith("Angel\nAimed at nothing, the place click puts the block in the nearest grid, in front of the camera.")] [ObservableProperty]
        string _angelTip = "Angel\nAimed at nothing, the place click puts the block in the nearest grid, in front of the camera.";

        [PreviewWith("BuildersToolkit_Mode_Ghost")] [ObservableProperty]
        string _phaseIcon = "BuildersToolkit_Mode_Ghost";

        [PreviewWith("No Clip\nFlying with the jetpack goes through walls and blocks.")] [ObservableProperty]
        string _phaseTip = "No Clip\nFlying with the jetpack goes through walls and blocks.";

        [PreviewWith("BuildersToolkit_Mode_Dampeners")] [ObservableProperty]
        string _cancelInertiaIcon = "BuildersToolkit_Mode_Dampeners";

        [PreviewWith("Cancel Inertia\nThe jetpack moves only while a movement key is held, at the spectator camera's speed, with no momentum. Without No Clip it stops at walls.")] [ObservableProperty]
        string _cancelInertiaTip = "Cancel Inertia\nThe jetpack moves only while a movement key is held, at the spectator camera's speed, with no momentum. Without No Clip it stops at walls.";

        [PreviewWith("BuildersToolkit_Config")] [ObservableProperty]
        string _configIcon = "BuildersToolkit_Config";

        [PreviewWith("Config\nSettings and keybinds.")] [ObservableProperty]
        string _configTip = "Config\nSettings and keybinds.";

        [PreviewWith("BuildersToolkit_Mode_Tinker")] [ObservableProperty]
        string _tinkerIcon = "BuildersToolkit_Mode_Tinker";

        [PreviewWith("Tinker\nThe remove click does quick action instead: Open/Close doors, Reverse pistons/rotors, Reset turrets, Toggle Functional blocks.")] [ObservableProperty]
        string _tinkerTip = "Tinker\nThe remove click does quick action instead: Open/Close doors, Reverse pistons/rotors, Reset turrets, Toggle Functional blocks.";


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
