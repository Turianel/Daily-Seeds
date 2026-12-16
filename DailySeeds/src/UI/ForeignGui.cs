using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DailySeeds.UI
{
    /// <summary>
    /// IMGUI windows of other mods (Casualties Together's menus, CUCoreLib screens, config managers...) are drawn over
    /// every uGUI canvas but are invisible to uGUI's raycasts, so clicks went through them to the seeded-run screen.
    /// Every visible IMGUI element passes through GUIStyle.Draw (with a background) or GUI.DrawTexture: their screen
    /// rects are recorded each repaint, and while the pointer is over one, Daily Seeds' UI ignores it. No list of mods:
    /// whatever any mod draws counts. Recording only runs on the main menu, and costs a rect test per draw call.
    /// </summary>
    internal static class ForeignGui
    {
        private static readonly List<Rect> Drawn = new List<Rect>(), Previous = new List<Rect>();
        private static int _frame = -1, _previousFrame = -1;

        private static bool Tracking => PreRunScript.instance != null && Plugin.RespectOtherModWindows.Value;

        /// <summary>
        /// Draws covering this share of the screen or more are not windows: a fader, a tint, a backdrop another mod keeps
        /// drawing (even almost transparent). Counting them made the whole Daily Seeds menu dead.
        /// </summary>
        private const float FullScreenShare = 0.9f;

        private static bool _dumpArmed;
        private static int _dumpFrame = -1;
        private static readonly List<string> DumpLines = new List<string>();

        /// <summary>Screen point (pixels, y up, as Input.mousePosition) is under an IMGUI element drawn last frame.</summary>
        public static bool Covers(Vector2 screen)
        {
            if (!Tracking) return false;
            var gui = new Vector2(screen.x, Screen.height - screen.y);
            List<Rect> rects = LastFrame();
            foreach (Rect r in rects)
                if (r.Contains(gui))
                    return true;
            return false;
        }

        public static bool CoversMouse => Covers(Input.mousePosition);

        /// <summary>An IMGUI element covering half the screen or more: another mod's modal window is open.</summary>
        public static bool ModalOpen
        {
            get
            {
                if (!Tracking) return false;
                float half = Screen.width * Screen.height * 0.5f;
                List<Rect> rects = LastFrame();
                return rects.Any(r => r.width * r.height >= half);
            }
        }

        /// <summary>
        /// What was drawn in the frame before this one. Rects are only replaced when something draws: once a mod closes
        /// its window and nothing draws any more, the old rects are stale and must not block anything.
        /// </summary>
        private static List<Rect> LastFrame()
        {
            int last = Time.frameCount - 1;
            if (_frame == Time.frameCount) return _previousFrame == last ? Previous : Empty; // this frame's OnGUI already ran
            return _frame == last ? Drawn : Empty;
        }

        private static readonly List<Rect> Empty = new List<Rect>();

        private static void Record(Rect rect)
        {
            if (!Tracking || Event.current == null || Event.current.type != EventType.Repaint) return;
            if (_frame != Time.frameCount)
            {
                FlushDump();
                Previous.Clear();
                Previous.AddRange(Drawn);
                Drawn.Clear();
                _previousFrame = _frame;
                _frame = Time.frameCount;
            }
            if (rect.width < 4f || rect.height < 4f) return;
            Rect screen = GUIUtility.GUIToScreenRect(rect);
            bool fullScreen = screen.width * screen.height >= Screen.width * Screen.height * FullScreenShare;
            if (_dumpFrame == Time.frameCount)
                DumpLines.Add($"  {(fullScreen ? "ignored (full screen)" : "blocks")} x={screen.x:0} y={screen.y:0} {screen.width:0}x{screen.height:0} from {Caller()}");
            if (fullScreen) return;
            if (Drawn.Count < 256) Drawn.Add(screen);
        }

        /// <summary>dr gui: list what the next repaint draws and who draws it.</summary>
        public static void DumpNextFrame()
        {
            if (!Plugin.RespectOtherModWindows.Value)
            {
                Core.DebugLog.Reply("UI.RespectOtherModWindows is off: other mods' windows block nothing.");
                return;
            }
            if (PreRunScript.instance == null)
            {
                Core.DebugLog.Reply("Only on the main menu.");
                return;
            }
            _dumpArmed = true;
            Core.DebugLog.Reply("Listing IMGUI elements of the next frame...");
        }

        private static void FlushDump()
        {
            if (_dumpFrame >= 0 && _dumpFrame != Time.frameCount)
            {
                Core.DebugLog.Reply($"IMGUI elements with a background: {DumpLines.Count}");
                foreach (string line in DumpLines) Core.DebugLog.Reply(line);
                DumpLines.Clear();
                _dumpFrame = -1;
            }
            if (_dumpArmed)
            {
                _dumpArmed = false;
                _dumpFrame = Time.frameCount;
            }
        }

        /// <summary>The first method on the stack outside Unity, the runtime, Harmony and this class (diagnostics only).</summary>
        private static string Caller()
        {
            foreach (var frame in new System.Diagnostics.StackTrace(2, false).GetFrames() ?? new System.Diagnostics.StackFrame[0])
            {
                MethodBase m = frame.GetMethod();
                System.Type t = m?.DeclaringType;
                if (t == null || t == typeof(ForeignGui)) continue;
                string asm = t.Assembly.GetName().Name;
                if (asm.StartsWith("UnityEngine") || asm == "mscorlib" || asm == "System" || asm.StartsWith("0Harmony") || asm.StartsWith("HarmonyX")
                    || asm.StartsWith("MonoMod")) continue;
                return $"{asm}: {t.FullName}.{m.Name}";
            }
            return "unknown";
        }

        /// <summary>
        /// Hooks the IMGUI draw calls. Applied apart from the other patches and per method, so an IMGUI method that cannot
        /// be patched on some Unity version only turns this check off.
        /// </summary>
        public static void Patch(Harmony harmony)
        {
            var targets = new List<(MethodBase method, string prefix)>();
            targets.AddRange(typeof(GUIStyle).GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Where(m => m.Name == "Draw" && m.GetParameters().Length > 0 && m.GetParameters()[0].ParameterType == typeof(Rect))
                .Select(m => ((MethodBase)m, nameof(StyleDrawPrefix))));
            targets.AddRange(typeof(GUI).GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Where(m => m.Name == "DrawTexture" && m.GetParameters().Length >= 2 && m.GetParameters()[0].ParameterType == typeof(Rect)
                            && m.GetParameters()[1].ParameterType == typeof(Texture))
                .Select(m => ((MethodBase)m, nameof(DrawTexturePrefix))));
            int ok = 0;
            foreach (var (method, prefix) in targets)
            {
                try
                {
                    harmony.Patch(method, new HarmonyMethod(typeof(ForeignGui), prefix));
                    ok++;
                }
                catch (System.Exception e)
                {
                    Core.DebugLog.Verbose($"IMGUI hook {method.DeclaringType?.Name}.{method.Name} not applied: {e.Message}");
                }
            }
            Core.DebugLog.Verbose($"IMGUI hooks: {ok} of {targets.Count}.");
        }

        private static void StyleDrawPrefix(GUIStyle __instance, Rect __0)
        {
            // Labels and plain text have no background: only boxes, buttons, windows hide what is under them.
            if (__instance?.normal?.background != null) Record(__0);
        }

        private static void DrawTexturePrefix(Rect __0, Texture __1)
        {
            if (__1 != null && GUI.color.a > 0.05f) Record(__0);
        }

        /// <summary>
        /// uGUI raycasts (clicks, hover, tooltips) find nothing under an IMGUI element while the seeded-run screen is
        /// open: nothing on uGUI is clickable through another mod's window.
        /// </summary>
        [HarmonyPatch(typeof(EventSystem), nameof(EventSystem.RaycastAll))]
        private static class RaycastPatch
        {
            private static void Postfix(PointerEventData eventData, List<RaycastResult> raycastResults)
            {
                if (raycastResults.Count == 0 || !SeedMenuScreen.IsOpen || eventData == null) return;
                if (Covers(eventData.position)) raycastResults.Clear();
            }
        }
    }
}
