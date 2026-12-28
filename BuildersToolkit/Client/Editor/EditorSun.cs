using System;
using Sandbox.Definitions;
using Sandbox.ModAPI;
using VRage.Game;

namespace BuildersToolkit.Client.Editor
{
    // Turns the sun off, for this player only: its light, and with it the shadows and the disc in the sky, and its
    // glare. The server keeps the choice with the player's options (OptionsSync).
    static class EditorSun
    {
        // Never 0: near a planet with its own sun color the game divides by the intensity, and the screen goes black.
        const float OFF_INTENSITY = 0.00001f;

        static float? _originalIntensity;
        // As plain arrays: mods may not name the glares' type.
        static Array _glares;
        static Array _originalGlares;

        public static bool IsOff { get; private set; }

        public static void SetOff(bool off)
        {
            var effects = MyAPIGateway.Session?.WeatherEffects;
            if (off == IsOff || effects == null)
                return;
            if (off)
                _originalIntensity = effects.SunIntensityOverride;
            effects.SunIntensityOverride = off ? OFF_INTENSITY : _originalIntensity;
            if (off)
                HideGlare();
            else
                ShowGlare();
            IsOff = off;
        }

        /// <summary>
        /// Each simulation step and each frame. Other mods write the same override (Water Mod clears it when it starts
        /// and when the camera leaves water), so it is set again, and theirs is kept for when the sun is back. The game
        /// reads it after the simulation; the frames cover a paused game.
        /// </summary>
        public static void Update()
        {
            if (!IsOff)
                return;
            var effects = MyAPIGateway.Session?.WeatherEffects;
            if (effects == null || effects.SunIntensityOverride == OFF_INTENSITY)
                return;
            _originalIntensity = effects.SunIntensityOverride;
            effects.SunIntensityOverride = OFF_INTENSITY;
        }

        public static void Unload()
        {
            SetOff(false);
            ShowGlare();
            IsOff = false;
            _originalIntensity = null;
        }

        static void HideGlare()
        {
            // The game's sun holds this same array (MySector.InitSunGlare), so clearing it clears the glare on screen.
            var flare = MyDefinitionManager.Static.GetDefinition(
                new MyDefinitionId(typeof(MyObjectBuilder_FlareDefinition), "Sun")) as MyFlareDefinition;
            _glares = flare?.SubGlares;
            if (_glares == null)
                return;
            _originalGlares = (Array)_glares.Clone();
            Array.Clear(_glares, 0, _glares.Length);
        }

        static void ShowGlare()
        {
            if (_glares == null)
                return;
            Array.Copy(_originalGlares, _glares, _glares.Length);
            _glares = null;
            _originalGlares = null;
        }
    }
}
