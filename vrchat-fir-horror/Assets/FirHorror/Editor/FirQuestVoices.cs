#if UNITY_EDITOR
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Quest (Android) only: VRChat refuses Android worlds over 100 MB, and Rattlebone Manor's ~5,800 voice lines alone
/// come close to that even at telephone quality. So while the world is being built for Android, the extra skeletons'
/// lines (the two beside each host, "x0" and "x1") and the gags' lines ("g0" and "g1") are taken off their sound
/// sources in the copy of the scene that goes into the upload. Those clips are then left out of the Android download.
/// Every host still talks, every gag still moves and shows its text, and the saved scene and the PC upload are
/// untouched. Set QuestKeeps to choose what Quest keeps.
/// </summary>
public class FirQuestVoices : IProcessSceneWithReport
{
    /// <summary>Which voice lines Quest keeps, by the clip name's ending (h: hosts, x0/x1: the extra skeletons, g0/g1: gags).</summary>
    public static readonly string[] QuestKeeps = { "h" };

    const string VoiceFolder = "Assets/FirHorror/Audio/Mansion/";

    public int callbackOrder { get { return 0; } }

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android) return;
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;   // play mode in the editor: keep every line
        int dropped = 0, kept = 0;
        foreach (var root in scene.GetRootGameObjects())
            foreach (var a in root.GetComponentsInChildren<AudioSource>(true))
            {
                if (a.clip == null) continue;
                string path = AssetDatabase.GetAssetPath(a.clip);
                if (!path.StartsWith(VoiceFolder)) continue;
                string name = a.clip.name;
                if (QuestKeeps.Any(k => name.EndsWith(k))) { kept++; continue; }
                a.clip = null;
                dropped++;
            }
        if (dropped + kept > 0)
            Debug.Log("Rattlebone Manor (Android): kept " + kept + " voice lines (the hosts') and left " + dropped +
                      " out of the Quest download to stay under VRChat's 100 MB limit");
    }
}
#endif
