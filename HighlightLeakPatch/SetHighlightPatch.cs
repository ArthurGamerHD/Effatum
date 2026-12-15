using System;
using System.Reflection;
using HarmonyLib;
using Sandbox.Game;
using Sandbox.Game.SessionComponents;
using Sandbox.Game.World;
using VRage.Game.ObjectBuilders.Gui;
using VRage.Utils;

namespace HighlightLeakFix;

// MyVisualScriptLogicProvider.SetHighlight subscribes its two static handlers to MyHighlightSystem every time an
// entity it does not track is turned on, and nothing on the local path unsubscribes the Accepted one (only the
// multiplayer client path and a rejection, which never comes locally, do). Each turn-on adds a copy for good, and
// every later exclusive highlight call runs all of them. The handlers are idempotent per call, so one copy of
// each is all the provider needs: the extras are removed after every call.
[HarmonyPatch(typeof(MyVisualScriptLogicProvider), nameof(MyVisualScriptLogicProvider.SetHighlight),
    typeof(MyHighlightData), typeof(long))]
static class SetHighlightPatch
{
    static readonly FieldInfo AcceptedEvent = AccessTools.Field(typeof(MyHighlightSystem), "ExclusiveHighlightAccepted");
    static readonly FieldInfo RejectedEvent = AccessTools.Field(typeof(MyHighlightSystem), "ExclusiveHighlightRejected");
    static readonly MethodInfo OnAccepted = AccessTools.Method(typeof(MyVisualScriptLogicProvider), "OnExclusiveHighlightAccepted");
    static readonly MethodInfo OnRejected = AccessTools.Method(typeof(MyVisualScriptLogicProvider), "OnExclusiveHighlightRejected");

    static bool Prepare()
    {
        if (AcceptedEvent != null && RejectedEvent != null && OnAccepted != null && OnRejected != null)
            return true;
        MyLog.Default.WriteLineAndConsole("HighlightLeakFix: the game's highlight code changed, not patching.");
        return false;
    }

    static void Postfix()
    {
        MyHighlightSystem system = MySession.Static?.GetComponent<MyHighlightSystem>();
        if (system == null)
            return;
        KeepOne(system, AcceptedEvent, OnAccepted);
        KeepOne(system, RejectedEvent, OnRejected);
    }

    static void KeepOne(MyHighlightSystem system, FieldInfo eventField, MethodInfo handler)
    {
        var subscribers = (Delegate)eventField.GetValue(system);
        if (subscribers == null)
            return;
        Delegate kept = subscribers;
        bool seen = false;
        foreach (Delegate subscriber in subscribers.GetInvocationList())
        {
            if (subscriber.Method != handler)
                continue;
            if (seen)
                kept = Delegate.Remove(kept, subscriber);
            seen = true;
        }
        if (!ReferenceEquals(kept, subscribers))
            eventField.SetValue(system, kept);
    }
}
