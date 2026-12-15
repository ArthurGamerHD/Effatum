using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using VRage.Utils;

namespace HighlightLeakFix;

// Second vanilla bug (renderer, separate from the handler leak; reproduced with /slivers in HighlightLeakSTR).
// MyHighlightPass.RecordCommands skips binding a draw's material textures when the material is the one it bound
// last (Locals.MatTexturesID). MyHighlightSpecialPass draws instanced models (blocks with their own model) on the
// same render context without telling the pass, binding their own alpha mask to the slot. A plain model highlighted
// after one, in a material the pass bound before it (armor), is then alpha-tested against the instanced model's mask
// and drawn as slivers. Which comes first follows MyHighlight.m_highlights' order, so turning highlights off and on
// again can flip the result. The pass forgets what it bound after each instanced draw.
[HarmonyPatch]
static class InstancedHighlightPatch
{
    const string SPECIAL_PASS = "VRage.Render11.GeometryStage2.SpecialPass.MyHighlightSpecialPass";
    const string HIGHLIGHT_PASS = "VRageRender.MyHighlightPass";

    static object s_pass;
    static FieldInfo s_locals;
    static MethodInfo s_clear;

    static bool Prepare()
    {
        var passType = AccessTools.TypeByName(HIGHLIGHT_PASS);
        s_pass = passType == null ? null : AccessTools.Field(passType, "Instance")?.GetValue(null);
        s_locals = passType == null ? null : AccessTools.Field(passType, "Locals");
        s_clear = s_locals == null ? null : AccessTools.Method(s_locals.FieldType, "Clear");
        if (s_pass != null && s_clear != null && AccessTools.TypeByName(SPECIAL_PASS) != null)
            return true;
        MyLog.Default.WriteLineAndConsole("HighlightLeakFix: the renderer's highlight code changed, not patching it.");
        return false;
    }

    static IEnumerable<MethodBase> TargetMethods()
    {
        var special = AccessTools.TypeByName(SPECIAL_PASS);
        yield return AccessTools.Method(special, "DrawInstanceComponent");
        yield return AccessTools.Method(special, "DrawOverlappingInstance");
    }

    static void Postfix()
    {
        // MyPassLocals is a struct: cleared on a boxed copy, then stored back.
        object locals = s_locals.GetValue(s_pass);
        s_clear.Invoke(locals, null);
        s_locals.SetValue(s_pass, locals);
    }
}
