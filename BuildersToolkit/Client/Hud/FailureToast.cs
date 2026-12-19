using System;
using BuildersToolkit.Client.Helpers;
using BuildersToolkit.Client.ViewModel;

namespace BuildersToolkit.Client.Hud
{
    /// <summary>
    /// A failed action's red toast with the reason, and the game's "unable" sound. The HUD and the editor bind the one
    /// model, so it shows in whichever is up: the editor hides the vanilla HUD, and the game's notifications with it.
    /// </summary>
    public static class FailureToast
    {
        const double SHOW_SECONDS = 4.0;

        static DateTime _hideAt;

        public static FailureToastViewModel Model { get; } = new FailureToastViewModel();

        /// <param name="partly">The action was done in part: it says so rather than that it failed.</param>
        public static void Show(string reason, bool partly = false)
        {
            Model.Title = partly ? "Action incomplete" : "Action failed";
            Model.Reason = string.IsNullOrEmpty(reason) ? "No reason given" : reason;
            Model.IsShown = true;
            _hideAt = DateTime.UtcNow + TimeSpan.FromSeconds(SHOW_SECONDS);
            AudioHelper.Play(AudioHelper.HudUnable);
        }

        /// <summary>Each frame, from whichever view is up.</summary>
        public static void Update()
        {
            if (Model.IsShown && DateTime.UtcNow >= _hideAt)
                Model.IsShown = false;
        }

        public static void Unload()
        {
            Model.IsShown = false;
        }
    }
}
