#if UNITY_EDITOR && VRC_SDK_VRCSDK3
using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.SDKBase.Editor.BuildPipeline;

namespace FPSBooster
{
    /// <summary>
    /// Runs a quick FPS Booster scan when you build or upload a world from the VRChat SDK panel. If it
    /// finds critical problems, it asks whether to go ahead. Turn it off under Tools > FPS Booster.
    /// </summary>
    public class FPSBoosterBuildCheck : IVRCSDKBuildRequestedCallback
    {
        const string EnabledKey = "FPSBooster.buildCheck";
        const string MenuPath = "Tools/FPS Booster/Check before upload";

        public int callbackOrder => 0;

        public bool OnBuildRequested(VRCSDKRequestedBuildType requestedBuildType)
        {
            if (requestedBuildType != VRCSDKRequestedBuildType.Scene) return true;
            if (!EditorPrefs.GetBool(EnabledKey, true)) return true;

            var issues = FPSBoosterScanner.Scan(FPSBoosterWindow.LoadSettings(), out _);
            var critical = issues.Where(i => i.severity == Severity.Critical).ToList();
            if (critical.Count == 0) return true;

            string list = string.Join("\n", critical.Take(6).Select(i => "• " + i.message));
            if (critical.Count > 6) list += $"\n…and {critical.Count - 6} more.";
            int choice = EditorUtility.DisplayDialogComplex("FPS Booster",
                $"This world has {critical.Count} critical performance issue(s):\n\n{list}",
                "Upload anyway", "Cancel", "Cancel and open FPS Booster");
            if (choice == 0) return true;
            if (choice == 2) EditorApplication.delayCall += FPSBoosterWindow.Open;
            Debug.Log("[FPS Booster] Upload cancelled so you can fix performance issues.");
            return false;
        }

        [MenuItem(MenuPath, priority = 60)]
        static void Toggle() => EditorPrefs.SetBool(EnabledKey, !EditorPrefs.GetBool(EnabledKey, true));

        [MenuItem(MenuPath, true)]
        static bool ToggleValidate()
        {
            Menu.SetChecked(MenuPath, EditorPrefs.GetBool(EnabledKey, true));
            return true;
        }
    }
}
#endif
