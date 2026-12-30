using System;
using System.Globalization;
using Sandbox.ModAPI;
using VRage.Game.Components;

namespace SunIntensitySTR
{
    // Reproduces a game bug: with a sun intensity of 0 the screen goes black inside the bounds of a planet whose
    // atmosphere has its own sun color. MyGuiScreenGamePlay divides SunColorRaw by SunIntensity, blends in the
    // planet's color and multiplies by SunIntensity again: 0 / 0 is NaN, and it stays NaN. "/sun 0.00001" is fine.
    [MySessionComponentDescriptor(MyUpdateOrder.NoUpdate)]
    public sealed class SunIntensityReport : MySessionComponentBase
    {
        const string COMMAND = "/sun";
        const string AUTHOR = "Sun Intensity";

        bool _registered;

        public override void BeforeStart()
        {
            if (MyAPIGateway.Utilities.IsDedicated)
                return;
            MyAPIGateway.Utilities.MessageEnteredSender += OnMessage;
            _registered = true;
        }

        protected override void UnloadData()
        {
            if (_registered)
                MyAPIGateway.Utilities.MessageEnteredSender -= OnMessage;
        }

        static void OnMessage(ulong sender, string text, ref bool sendToOthers)
        {
            string[] words = (text ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0 || !words[0].Equals(COMMAND, StringComparison.OrdinalIgnoreCase))
                return;
            sendToOthers = false;

            float intensity;
            if (words.Length == 1)
            {
                MyAPIGateway.Session.WeatherEffects.SunIntensityOverride = null;
                MyAPIGateway.Utilities.ShowMessage(AUTHOR, "Back to the world's own intensity.");
            }
            else if (words.Length == 2
                && float.TryParse(words[1], NumberStyles.Float, CultureInfo.InvariantCulture, out intensity))
            {
                MyAPIGateway.Session.WeatherEffects.SunIntensityOverride = intensity;
                MyAPIGateway.Utilities.ShowMessage(AUTHOR, "Set to " + intensity.ToString(CultureInfo.InvariantCulture));
            }
            else
                MyAPIGateway.Utilities.ShowMessage(AUTHOR, "Usage: /sun <n>, or /sun to reset.");
        }
    }
}
