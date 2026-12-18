using System;
using BuildersToolkit.Common.Networking;
using Sandbox.Game;
using Sandbox.ModAPI;

namespace BuildersToolkit.Common
{
    /// <summary>
    /// The sun and weather settings the editor's Environment panel changes. The sun's place follows the game time: it
    /// turns about its axis once a day (MySectorWeatherComponent.CalculateSunDirection), so a place is set by moving
    /// the game time, as the admin menu's time of day does. Every machine works out its own sun, so every one applies a
    /// change.
    /// </summary>
    public static class WorldEnvironment
    {
        // MySession.GameDateTime is this date plus the elapsed game time.
        static readonly DateTime GameEpoch = new DateTime(2081, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        // With the sun's rotation off, the game keeps the direction it last worked out: rotation is on for this many
        // frames after the time moves, so the sun goes to its new place, then set back.
        const int RESAMPLE_FRAMES = 2;

        static int _resample;
        static bool _sunMoves;

        /// <summary>The world's sun turns with the game time.</summary>
        public static bool SunMoves =>
            _resample > 0 ? _sunMoves : MyAPIGateway.Session.SessionSettings.EnableSunRotation;

        /// <summary>
        /// The world's weather comes and goes; off, the weather stays as it is (the world's Weather System).
        /// </summary>
        public static bool WeatherSystem => MyAPIGateway.Session.SessionSettings.WeatherSystem;

        /// <summary>Degrees along the sun's daily turn, 0 to 360.</summary>
        public static float SunAngle
        {
            get
            {
                double day = DayLength;
                if (day <= 0.0)
                    return 0f;
                double turns = (MyAPIGateway.Session.GameDateTime - GameEpoch).TotalSeconds / day;
                return (float)((turns - Math.Floor(turns)) * 360.0);
            }
        }

        // In seconds (MySectorWeatherComponent.RotationInterval).
        static double DayLength => MyVisualScriptLogicProvider.SunRotationGetDayLength();

        /// <summary>
        /// The game time nearest the present that puts the sun at <paramref name="angle"/>, in ticks.
        /// </summary>
        public static long GameTimeFor(float angle)
        {
            DateTime now = MyAPIGateway.Session.GameDateTime;
            double day = DayLength;
            if (day <= 0.0)
                return (now - GameEpoch).Ticks;
            double turn = (angle - SunAngle) / 360.0;
            turn -= Math.Floor(turn + 0.5);
            return (now - GameEpoch).Ticks + TimeSpan.FromSeconds(turn * day).Ticks;
        }

        /// <summary>The settings as they are, for clients to take.</summary>
        public static EnvironmentStatePacket Current()
        {
            return new EnvironmentStatePacket
            {
                GameTimeTicks = (MyAPIGateway.Session.GameDateTime - GameEpoch).Ticks,
                SunMoves = SunMoves,
                WeatherSystem = WeatherSystem
            };
        }

        public static void Apply(EnvironmentStatePacket state)
        {
            var settings = MyAPIGateway.Session.SessionSettings;
            settings.WeatherSystem = state.WeatherSystem;
            _sunMoves = state.SunMoves;
            if (state.GameTimeTicks > 0)
                MyAPIGateway.Session.GameDateTime = GameEpoch + new TimeSpan(state.GameTimeTicks);
            // A sun that stops stays where the present time puts it, too.
            _resample = RESAMPLE_FRAMES;
            settings.EnableSunRotation = true;
        }

        /// <summary>Each simulation frame, on every machine.</summary>
        public static void Update()
        {
            if (_resample == 0 || --_resample > 0)
                return;
            MyAPIGateway.Session.SessionSettings.EnableSunRotation = _sunMoves;
        }

        public static void Unload()
        {
            _resample = 0;
        }
    }
}
