using System;
using System.Collections.Generic;
using BuildersToolkit.Client.Helpers;
using BuildersToolkit.Client.Hud;
using BuildersToolkit.Client.Networking;
using BuildersToolkit.Client.ViewModel.Editor.Environment;
using BuildersToolkit.Common;
using BuildersToolkit.Common.Networking;
using Generated;
using Sandbox.Definitions;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>
    /// Feeds the editor's Environment window (<see cref="EnvironmentViewModel"/>): the sun's place and movement,
    /// and the weather at the context grid. Changes go to the server (<c>EnvironmentServer</c>), which sends the new
    /// settings to every client.
    /// </summary>
    sealed class EditorEnvironment
    {
        // A dragged sun goes to the server this often, not every frame: each move shifts the game time.
        const int SEND_FRAMES = 6;
        // After a drag the slider keeps its place this long, while the server's answer comes back.
        static readonly TimeSpan Hold = TimeSpan.FromSeconds(1);
        // The weather at the grid is read again this often.
        const int WEATHER_FRAMES = 30;

        readonly EnvironmentViewModel _model;
        readonly Func<Vector3D> _place;
        readonly IReadOnlyList<string> _weatherIds;
        float _shownAngle = -1f;
        float? _pendingAngle;
        int _sendWait;
        DateTime _holdUntil;
        int _weatherWait;
        SkyboxDesign _shownSkybox;
        bool _shownReplaced;
        bool _shownSunOff;

        /// <param name="place">Where the weather is read and set: the context grid, or the camera without one.</param>
        public EditorEnvironment(EnvironmentViewModel model, Func<Vector3D> place, IReadOnlyList<string> weatherIds)
        {
            _model = model;
            _place = place;
            _weatherIds = weatherIds;
            ShowSkybox();
            ShowSun();
            Refresh();
        }

        /// <summary>
        /// The weathers a player may set, as the game's /weather command takes them: ids and display names. Planets'
        /// variants of one weather share its name (two Thunderstorms), so a shared name carries the id.
        /// </summary>
        public static void Weathers(List<string> ids, List<string> names)
        {
            var counts = new Dictionary<string, int>();
            foreach (MyWeatherEffectDefinition definition in MyDefinitionManager.Static.GetWeatherDefinitions())
            {
                if (!definition.Public)
                    continue;
                string name = string.IsNullOrEmpty(definition.DisplayNameText)
                    ? definition.Id.SubtypeName
                    : definition.DisplayNameText;
                ids.Add(definition.Id.SubtypeName);
                names.Add(name);
                int count;
                counts.TryGetValue(name, out count);
                counts[name] = count + 1;
            }
            for (int i = 0; i < names.Count; i++)
                if (counts[names[i]] > 1)
                    names[i] += " (" + ids[i] + ")";
        }

        [NetworkCallback(typeof(EnvironmentStatePacket), NetworkCallbackFilter.FromServer | NetworkCallbackFilter.IsClient)]
        internal static void OnState(ReceivedPacketEventArgs args)
        {
            var state = args.UnWrap<EnvironmentStatePacket>();
            if (state == null)
                return;
            if (state.Notice != null)
            {
                FailureToast.Show(state.Notice);
                return;
            }
            WorldEnvironment.Apply(state);
        }

        /// <summary>Each frame, before the tree is arranged.</summary>
        public void Refresh()
        {
            RefreshSkybox();
            if (_model.IsSunOff != _shownSunOff)
                EditorSun.SetOff(_model.IsSunOff);
            ShowSun();
            // The slider moved since the last frame: the sun goes there; otherwise the slider shows the sun's place.
            if (_shownAngle >= 0f && _model.SunAngle != _shownAngle)
            {
                _shownAngle = _model.SunAngle;
                _pendingAngle = _shownAngle;
                _holdUntil = DateTime.UtcNow + Hold;
            }
            if (_sendWait > 0)
                _sendWait--;
            if (_pendingAngle.HasValue && _sendWait == 0)
            {
                JobClient.Notify(new EnvironmentPacket
                    { Change = EnvironmentPacket.SUN_ANGLE, SunAngle = _pendingAngle.Value });
                _pendingAngle = null;
                _sendWait = SEND_FRAMES;
            }
            if (!_pendingAngle.HasValue && DateTime.UtcNow >= _holdUntil)
            {
                float angle = (float)Math.Round(WorldEnvironment.SunAngle, 1);
                if (angle != _shownAngle)
                {
                    _shownAngle = angle;
                    _model.SunAngle = angle;
                }
            }
            _model.SunAngleText = Math.Round(_model.SunAngle) + "°";
            _model.SunMovesText = "Sun Movement: " + (WorldEnvironment.SunMoves ? "On" : "Off");
            _model.WeatherFrozenText = "Freeze Weather: " + (WorldEnvironment.WeatherSystem ? "Off" : "On");

            if (_weatherWait-- > 0)
                return;
            _weatherWait = WEATHER_FRAMES;
            Vector3D center = _place();
            float gravity;
            _model.HasPlanet = MyAPIGateway.Physics.CalculateNaturalGravityAt(center, out gravity).LengthSquared() > 0.0;
            var effects = MyAPIGateway.Session.WeatherEffects;
            string weather = effects != null && _model.HasPlanet ? effects.GetWeather(center) : null;
            int index = weather != null ? IndexOf(weather) : -1;
            _model.WeatherText = !_model.HasPlanet ? "No planet here"
                : string.IsNullOrEmpty(weather) || weather == "Clear" ? "Here: clear"
                : "Here: " + (index >= 0 ? _model.Weathers[index] : weather);
        }

        // What changed in the window goes to the skybox; otherwise the window shows it as it is (the saved one arrives
        // after the world has loaded, and a failure turns it off).
        void RefreshSkybox()
        {
            var picked = new SkyboxDesign
            {
                Background = _model.SkyboxColor,
                PatternColor = _model.SkyboxPatternColor,
                Pattern = (SkyboxPattern)_model.SkyboxPatternIndex,
                Axis = (SkyboxAxis)_model.SkyboxAxisIndex,
                HasAmbient = _model.HasAmbient,
                AmbientColor = _model.AmbientColor
            };
            if (!picked.Equals(_shownSkybox))
                EditorSkybox.SetDesign(picked);
            if (_model.IsSkyboxReplaced != _shownReplaced)
            {
                if (_model.IsSkyboxReplaced)
                    EditorSkybox.Enable();
                else
                    EditorSkybox.Disable();
            }
            ShowSkybox();
        }

        void ShowSkybox()
        {
            _shownSkybox = EditorSkybox.Design;
            _shownReplaced = EditorSkybox.IsEnabled;
            _model.SkyboxColor = _shownSkybox.Background;
            _model.SkyboxPatternColor = _shownSkybox.PatternColor;
            _model.SkyboxPatternIndex = (int)_shownSkybox.Pattern;
            _model.SkyboxAxisIndex = (int)_shownSkybox.Axis;
            _model.HasAmbient = _shownSkybox.HasAmbient;
            _model.AmbientColor = _shownSkybox.AmbientColor;
            _model.IsSkyboxReplaced = _shownReplaced;
        }

        void ShowSun()
        {
            _shownSunOff = EditorSun.IsOff;
            _model.IsSunOff = _shownSunOff;
        }

        int IndexOf(string id)
        {
            for (int i = 0; i < _weatherIds.Count; i++)
                if (string.Equals(_weatherIds[i], id, StringComparison.OrdinalIgnoreCase))
                    return i;
            return -1;
        }

        public void ToggleSunMoves()
        {
            JobClient.Notify(new EnvironmentPacket
                { Change = EnvironmentPacket.SUN_MOVES, Enabled = !WorldEnvironment.SunMoves });
            AudioHelper.Play(AudioHelper.HudClick);
        }

        public void ToggleWeatherFrozen()
        {
            JobClient.Notify(new EnvironmentPacket
                { Change = EnvironmentPacket.WEATHER_FROZEN, Enabled = WorldEnvironment.WeatherSystem });
            AudioHelper.Play(AudioHelper.HudClick);
        }

        public void SetWeather()
        {
            int index = _model.WeatherIndex;
            if (index < 0 || index >= _weatherIds.Count)
                return;
            SendWeather(_weatherIds[index]);
        }

        public void ClearWeather()
        {
            SendWeather("");
        }

        void SendWeather(string weather)
        {
            JobClient.Notify(new EnvironmentPacket
                { Change = EnvironmentPacket.WEATHER, Weather = weather, Position = _place() });
            _weatherWait = WEATHER_FRAMES;
            AudioHelper.Play(AudioHelper.HudClick);
        }
    }
}
