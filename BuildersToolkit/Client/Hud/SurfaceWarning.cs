using System;
using BuildersToolkit.Client.Editor;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;

namespace BuildersToolkit.Client.Hud
{
    /// <summary>
    /// The question before an edit leaves out blocks with no surface to attach to: in the editor's own box, or the
    /// game's mission screen for the tools used outside it, the one question the game lets a mod ask.
    /// </summary>
    static class SurfaceWarning
    {
        const string TITLE = "NO SURFACE";

        public static void Ask(string text, Action onContinue, Action onCancel)
        {
            if (EditorConfirm.IsAvailable)
            {
                EditorConfirm.Ask(TITLE, text, onContinue, onCancel);
                return;
            }
            // The game runs the callback each time the screen is told to close.
            bool answered = false;
            MyAPIGateway.Utilities.ShowMissionScreen("Effatum", "", TITLE, text, result =>
            {
                if (answered)
                    return;
                answered = true;
                if (result == ResultEnum.OK)
                    onContinue();
                else
                    onCancel();
            }, "Continue");
        }
    }
}
