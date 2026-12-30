using System;
using System.Collections.Generic;
using Acrux.Core.Input;
using Adk.Mvvm;
using VRageMath;

namespace BuildersToolkit.Client.ViewModel.Editor.Environment
{
    /// <summary>
    /// The editor's Environment window (<see cref="View.Editor.Environment.EnvironmentView"/>): the world's sun and the
    /// weather at the context grid. <see cref="Client.Editor.EditorEnvironment"/> feeds it and carries out its
    /// commands.
    /// </summary>
    public sealed partial class EnvironmentViewModel : EditorWindowViewModel
    {
        public EnvironmentViewModel(IReadOnlyList<string> weathers, EnvironmentCommands commands) : base("ENVIRONMENT")
        {
            Weathers = weathers;
            SunMovesCommand = new DelegateCommand(_ => commands.ToggleSunMoves());
            SetWeatherCommand = new DelegateCommand(_ => commands.SetWeather());
            ClearWeatherCommand = new DelegateCommand(_ => commands.ClearWeather());
            FreezeWeatherCommand = new DelegateCommand(_ => commands.ToggleWeatherFrozen());
        }

        public ICommand SunMovesCommand { get; }
        public ICommand SetWeatherCommand { get; }
        public ICommand ClearWeatherCommand { get; }
        public ICommand FreezeWeatherCommand { get; }

        /// <summary>The sun's place, in degrees along its daily turn: the slider sets it, or follows the sun.</summary>
        [PreviewWith(135f)] [ObservableProperty]
        float _sunAngle;

        [PreviewWith("135°")] [ObservableProperty]
        string _sunAngleText;

        [PreviewWith("Sun Movement: On")] [ObservableProperty]
        string _sunMovesText;

        /// <summary>This player sees no sun, sunlight or shadows.</summary>
        [PreviewWith(false)] [ObservableProperty]
        bool _isSunOff;

        /// <summary>The weathers a player may set, by display name; <see cref="WeatherIndex"/> picks one.</summary>
        [PreviewWith("Rain")]
        public IReadOnlyList<string> Weathers { get; }

        [PreviewWith(0)] [ObservableProperty]
        int _weatherIndex;

        /// <summary>The weather at the context grid.</summary>
        [PreviewWith("Here: clear")] [ObservableProperty]
        string _weatherText;

        /// <summary>The context grid is near a planet, where weather can be.</summary>
        [PreviewWith(true)] [ObservableProperty]
        bool _hasPlanet;

        [PreviewWith("Freeze Weather: Off")] [ObservableProperty]
        string _weatherFrozenText;

        /// <summary>
        /// This player sees <see cref="SkyboxColor"/>, with the pattern and axis labels, in place of the world's skybox.
        /// </summary>
        [PreviewWith(false)] [ObservableProperty]
        bool _isSkyboxReplaced;

        [ObservableProperty]
        Color _skyboxColor;
        
        [ObservableProperty]
        Color _skyboxPatternColor;

        /// <summary>In the order of <see cref="Client.Editor.SkyboxPattern"/>.</summary>
        [PreviewWith("None")]
        public IReadOnlyList<string> SkyboxPatterns { get; } = new[] { "None", "Cross", "Grid" };

        [PreviewWith(0)] [ObservableProperty]
        int _skyboxPatternIndex;

        /// <summary>In the order of <see cref="Client.Editor.SkyboxAxis"/>.</summary>
        [PreviewWith("None")]
        public IReadOnlyList<string> SkyboxAxes { get; } = new[] { "None", "Gray", "Colored" };

        [PreviewWith(0)] [ObservableProperty]
        int _skyboxAxisIndex;

        /// <summary>The skybox, replaced or not, lights the world with <see cref="AmbientColor"/>, not its own colors.</summary>
        [PreviewWith(false)] [ObservableProperty]
        bool _hasAmbient;

        [ObservableProperty]
        Color _ambientColor;
        
        public bool SkyboxHasPattens => _skyboxPatternIndex > 0;
    }

    /// <summary>What the Environment window's commands do, given by the editor.</summary>
    public sealed class EnvironmentCommands
    {
        public Action ToggleSunMoves = () => { };
        public Action SetWeather = () => { };
        public Action ClearWeather = () => { };
        public Action ToggleWeatherFrozen = () => { };
    }
}
