#if UNITY_EDITOR
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace FPSBooster
{
    /// <summary>
    /// Menu items that set up the runtime (Udon) side:
    ///  * Create Quality Menu: a wall panel with preset, auto-adjust and mirror buttons and a status
    ///    readout. It's wired to every Distance Culler, shadowed realtime light and mirror in the scene.
    ///  * Add Distance Culler for selection: one culler that hides the selected objects when far away.
    ///  * Add Room Zone around selection: a trigger box that only shows the selected objects inside it.
    /// </summary>
    public static class FPSBoosterMenuBuilder
    {
        [MenuItem("Tools/FPS Booster/Create Quality Menu", priority = 100)]
        static void CreateQualityMenu()
        {
            if (TMP_Settings.defaultFontAsset == null)
            {
                EditorUtility.DisplayDialog("FPS Booster",
                    "Import TextMeshPro first:\nWindow > TextMeshPro > Import TMP Essential Resources", "OK");
                return;
            }

            var root = new GameObject("FPS Booster Menu");
            Undo.RegisterCreatedObjectUndo(root, "FPS Booster: create menu");
            PlaceInFrontOfSceneView(root.transform);

            var board = GameObject.CreatePrimitive(PrimitiveType.Quad);
            board.name = "Board";
            Object.DestroyImmediate(board.GetComponent<Collider>());
            board.transform.SetParent(root.transform, false);
            board.transform.localScale = new Vector3(1.2f, 1.1f, 1f);
            board.transform.localPosition = new Vector3(0f, 0f, 0.02f);
            var boardMat = new Material(Shader.Find("Unlit/Color")) { color = new Color(0.08f, 0.09f, 0.12f) };
            AssetDatabase.CreateAsset(boardMat, AssetDatabase.GenerateUniqueAssetPath("Assets/FPSBooster/MenuBoard.mat"));
            board.GetComponent<MeshRenderer>().sharedMaterial = boardMat;

            var menu = root.AddComponent<FPSBoosterQualityMenu>();

            var status = MakeText(root.transform, "Status", "Quality: High\nAuto-adjust: On\nMirror: Off\n-- FPS",
                new Vector3(0f, 0.3f, 0f), 0.8f);
            menu.statusText = status;

            string[] labels = { "Low", "Medium", "High", "Auto-adjust", "Mirror", "Mirror off" };
            string[] events = { "SetLow", "SetMedium", "SetHigh", "ToggleAdaptive", "CycleMirror", "MirrorOff" };
            var buttonMat = new Material(Shader.Find("Unlit/Color")) { color = new Color(0.22f, 0.45f, 0.85f) };
            AssetDatabase.CreateAsset(buttonMat, AssetDatabase.GenerateUniqueAssetPath("Assets/FPSBooster/MenuButton.mat"));
            for (int i = 0; i < labels.Length; i++)
            {
                int col = i % 3, row = i / 3;
                var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
                b.name = "Button " + labels[i];
                b.transform.SetParent(root.transform, false);
                b.transform.localPosition = new Vector3(-0.36f + col * 0.36f, -0.12f - row * 0.2f, 0f);
                b.transform.localScale = new Vector3(0.32f, 0.15f, 0.03f);
                b.GetComponent<MeshRenderer>().sharedMaterial = buttonMat;
                var btn = b.AddComponent<FPSBoosterButton>();
                btn.target = menu;
                btn.eventName = events[i];
                var label = MakeText(b.transform.parent, "Label " + labels[i], labels[i],
                    b.transform.localPosition + new Vector3(0f, 0f, -0.02f), 0.45f);
                label.rectTransform.sizeDelta = new Vector2(0.32f, 0.15f);
            }

            WireUp(menu);
            Selection.activeGameObject = root;
            EditorUtility.DisplayDialog("FPS Booster",
                "Quality menu created and wired to:\n" +
                $"• {menu.cullers.Length} distance culler(s)\n" +
                $"• {menu.shadowLights.Length} realtime shadow light(s)\n" +
                $"• mirror: {(menu.mirrorHigh != null ? menu.mirrorHigh.name : "none found")}\n\n" +
                "Fill in 'Medium And High Only', 'High Only' and 'Low Only' on the menu with the objects you want each preset to toggle. " +
                "For a players-only mirror, duplicate your mirror, set its Reflect Layers to Player + MirrorReflection, and assign it to 'Mirror Low'.",
                "OK");
        }

        /// <summary>Points the menu at every culler, shadowed realtime light and mirror in the scene.</summary>
        static void WireUp(FPSBoosterQualityMenu menu)
        {
            var gos = FPSBoosterScanner.AllSceneObjects().ToList();
            menu.cullers = gos.SelectMany(g => g.GetComponents<FPSBoosterDistanceCuller>()).ToArray();
            menu.shadowLights = gos.SelectMany(g => g.GetComponents<Light>())
                .Where(l => l.shadows != LightShadows.None && l.lightmapBakeType != LightmapBakeType.Baked).ToArray();
            var mirrors = gos.Where(g => g.GetComponents<Component>()
                .Any(c => c != null && (c.GetType().Name == "VRCMirrorReflection" || c.GetType().Name == "VRC_MirrorReflection"))).ToList();
            if (mirrors.Count > 0) menu.mirrorHigh = mirrors[0];
            if (mirrors.Count > 1) menu.mirrorLow = mirrors[1];
            EditorUtility.SetDirty(menu);
        }

        [MenuItem("Tools/FPS Booster/Add Distance Culler for selection", priority = 101)]
        static void AddCuller()
        {
            var sel = Selection.gameObjects.Where(g => g.scene.IsValid()).ToArray();
            if (sel.Length == 0) { EditorUtility.DisplayDialog("FPS Booster", "Select the scene objects to cull first.", "OK"); return; }
            var go = new GameObject("FPS Booster Distance Culler");
            Undo.RegisterCreatedObjectUndo(go, "FPS Booster: culler");
            var culler = go.AddComponent<FPSBoosterDistanceCuller>();
            culler.targets = sel;
            EditorUtility.SetDirty(culler);
            Selection.activeGameObject = go;
        }

        [MenuItem("Tools/FPS Booster/Add Room Zone around selection", priority = 102)]
        static void AddZone()
        {
            var sel = Selection.gameObjects.Where(g => g.scene.IsValid()).ToArray();
            var rends = sel.SelectMany(g => g.GetComponentsInChildren<Renderer>(true)).ToArray();
            if (rends.Length == 0) { EditorUtility.DisplayDialog("FPS Booster", "Select the room's objects first.", "OK"); return; }
            var bounds = rends[0].bounds;
            foreach (var r in rends) bounds.Encapsulate(r.bounds);

            var go = new GameObject("FPS Booster Room Zone");
            Undo.RegisterCreatedObjectUndo(go, "FPS Booster: zone");
            go.transform.position = bounds.center;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = bounds.size + Vector3.one * 0.5f;
            var zone = go.AddComponent<FPSBoosterZone>();
            zone.showWhileInside = sel;
            EditorUtility.SetDirty(zone);
            Selection.activeGameObject = go;
        }

        static TextMeshPro MakeText(Transform parent, string name, string text, Vector3 pos, float size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var tmp = go.AddComponent<TextMeshPro>();
            tmp.text = text;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 0.1f;
            tmp.fontSizeMax = size;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            tmp.rectTransform.sizeDelta = new Vector2(1.1f, 0.4f);
            return tmp;
        }

        static void PlaceInFrontOfSceneView(Transform t)
        {
            var sv = SceneView.lastActiveSceneView;
            if (sv == null) { t.position = new Vector3(0f, 1.4f, 0f); return; }
            var cam = sv.camera.transform;
            var flat = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
            if (flat.sqrMagnitude < 0.01f) flat = Vector3.forward;
            t.position = new Vector3(cam.position.x, 0f, cam.position.z) + flat * 2f + Vector3.up * 1.4f;
            t.rotation = Quaternion.LookRotation(flat);
        }
    }
}
#endif
