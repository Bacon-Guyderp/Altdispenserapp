#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace FPSBooster
{
    /// <summary>
    /// Tools > FPS Booster > Open. Scans the open scenes, shows a performance summary and a list of
    /// issues grouped by category, each with a fix button, plus "Apply safe fixes" for the whole lot.
    /// </summary>
    public class FPSBoosterWindow : EditorWindow
    {
        const string PrefsKey = "FPSBooster.settings";

        BoosterSettings _settings;
        List<Issue> _issues;
        SceneStats _stats;
        Vector2 _scroll;
        bool _showSettings;
        bool _showInfo = true;
        readonly Dictionary<string, bool> _foldouts = new Dictionary<string, bool>();

        [MenuItem("Tools/FPS Booster/Open", priority = 0)]
        public static void Open()
        {
            var w = GetWindow<FPSBoosterWindow>("FPS Booster");
            w.minSize = new Vector2(460, 360);
            w.Rescan();
        }

        [MenuItem("Tools/FPS Booster/Add LOD culling to selection", priority = 20)]
        static void AddLodToSelection()
        {
            var s = LoadSettings();
            foreach (var go in Selection.gameObjects) FPSBoosterScanner.AddCullingLOD(go, s.lodCullScreenHeight);
        }

        [MenuItem("Tools/FPS Booster/Bake occlusion culling", priority = 40)]
        static void BakeOcclusionMenu() => FPSBoosterScanner.BakeOcclusion();

        public static BoosterSettings LoadSettings()
        {
            var s = new BoosterSettings();
            string json = EditorPrefs.GetString(PrefsKey, "");
            if (!string.IsNullOrEmpty(json)) EditorJsonUtility.FromJsonOverwrite(json, s);
            s.quest = EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android;
            return s;
        }

        void OnEnable() => _settings = LoadSettings();

        void SaveSettings() => EditorPrefs.SetString(PrefsKey, EditorJsonUtility.ToJson(_settings));

        void Rescan()
        {
            if (_settings == null) _settings = LoadSettings();
            _issues = FPSBoosterScanner.Scan(_settings, out _stats);
            Repaint();
        }

        void OnGUI()
        {
            if (_settings == null) _settings = LoadSettings();

            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("Scan", EditorStyles.toolbarButton, GUILayout.Width(60))) Rescan();
                GUILayout.Space(6);
                bool quest = GUILayout.Toggle(_settings.quest, "Quest / Android budget", EditorStyles.toolbarButton);
                if (quest != _settings.quest) { _settings.quest = quest; Rescan(); }
                GUILayout.FlexibleSpace();
                _showInfo = GUILayout.Toggle(_showInfo, "Show tips", EditorStyles.toolbarButton);
                _showSettings = GUILayout.Toggle(_showSettings, "Thresholds", EditorStyles.toolbarButton);
            }

            if (_showSettings) DrawSettings();
            if (_issues == null) { EditorGUILayout.HelpBox("Press Scan.", MessageType.Info); return; }

            DrawStats();
            DrawActions();

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            foreach (var group in _issues.Where(i => _showInfo || i.severity != Severity.Info).GroupBy(i => i.category))
                DrawCategory(group.Key, group.ToList());
            if (_issues.Count == 0)
                EditorGUILayout.HelpBox("Nothing to fix. Nice and fast!", MessageType.Info);
            EditorGUILayout.EndScrollView();
        }

        void DrawSettings()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUI.BeginChangeCheck();
                _settings.maxTextureSizePC = EditorGUILayout.IntPopup("Max texture (PC)", _settings.maxTextureSizePC, Sizes, SizeValues);
                _settings.maxTextureSizeQuest = EditorGUILayout.IntPopup("Max texture (Quest)", _settings.maxTextureSizeQuest, Sizes, SizeValues);
                _settings.highPolyTriangles = EditorGUILayout.IntField("High-poly mesh (tris)", _settings.highPolyTriangles);
                _settings.meshColliderTriangles = EditorGUILayout.IntField("Heavy mesh collider (tris)", _settings.meshColliderTriangles);
                _settings.smallShadowCasterSize = EditorGUILayout.FloatField("Small shadow caster (m)", _settings.smallShadowCasterSize);
                _settings.minOccluderSize = EditorGUILayout.FloatField("Min occluder size (m)", _settings.minOccluderSize);
                _settings.instancingMinUses = EditorGUILayout.IntField("Instancing min. uses", _settings.instancingMinUses);
                _settings.maxParticles = EditorGUILayout.IntField("Max particles", _settings.maxParticles);
                _settings.lodCullScreenHeight = EditorGUILayout.Slider("LOD cull screen height", _settings.lodCullScreenHeight, 0.001f, 0.1f);
                if (EditorGUI.EndChangeCheck()) SaveSettings();
            }
        }

        static readonly string[] Sizes = { "512", "1024", "2048", "4096" };
        static readonly int[] SizeValues = { 512, 1024, 2048, 4096 };

        void DrawStats()
        {
            var s = _stats;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                int crit = _issues.Count(i => i.severity == Severity.Critical);
                int warn = _issues.Count(i => i.severity == Severity.Warning);
                EditorGUILayout.LabelField($"Score: {Score(crit, warn)}/100   ·   {crit} critical, {warn} warnings",
                    EditorStyles.boldLabel);
                EditorGUILayout.LabelField(
                    $"Triangles {s.triangles:N0}   ·   Renderers {s.activeRenderers}/{s.renderers} ({s.staticRenderers} static)   ·   ~Draw calls {s.estimatedDrawCalls}");
                EditorGUILayout.LabelField(
                    $"Materials {s.materials}   ·   Textures {s.textures} ({s.textureBytes / (1024f * 1024f):0} MB in editor)   ·   Realtime lights {s.realtimeLights} ({s.shadowedRealtimeLights} with shadows)");
                EditorGUILayout.LabelField(
                    $"Mirrors {s.mirrors}   ·   Cameras {s.cameras}   ·   Mesh colliders {s.meshColliders}   ·   Particle systems {s.particleSystems}   ·   Audio sources {s.audioSources}");
            }
        }

        static int Score(int crit, int warn) => Mathf.Clamp(100 - crit * 8 - warn * 2, 0, 100);

        void DrawActions()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var safe = _issues.Where(i => i.safe && i.fix != null).ToList();
                using (new EditorGUI.DisabledScope(safe.Count == 0))
                {
                    if (GUILayout.Button($"Apply {safe.Count} safe fixes", GUILayout.Height(26)))
                        ApplyWithConfirm(safe, "Apply all safe fixes?");
                }
                if (GUILayout.Button("Bake occlusion", GUILayout.Height(26), GUILayout.Width(120)))
                    FPSBoosterScanner.BakeOcclusion();
                if (GUILayout.Button("Bake lighting", GUILayout.Height(26), GUILayout.Width(110)))
                    Lightmapping.BakeAsync();
            }
            EditorGUILayout.HelpBox(
                "Order that works best: apply safe fixes, make static, then bake lighting and bake occlusion. Scene changes can be undone (Ctrl+Z). " +
                "Texture, model and audio import changes can't, so commit to version control first.",
                MessageType.None);
        }

        void DrawCategory(string category, List<Issue> list)
        {
            if (!_foldouts.TryGetValue(category, out bool open)) open = list.Any(i => i.severity == Severity.Critical);
            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                int crit = list.Count(i => i.severity == Severity.Critical);
                string label = $"{category}  ({list.Count}{(crit > 0 ? $", {crit} critical" : "")})";
                open = EditorGUILayout.Foldout(open, label, true, EditorStyles.foldoutHeader);
                var fixable = list.Where(i => i.fix != null).ToList();
                if (fixable.Count > 1 && GUILayout.Button($"Fix all {fixable.Count}", GUILayout.Width(90)))
                    ApplyWithConfirm(fixable, $"Apply {fixable.Count} fixes in '{category}'?");
            }
            _foldouts[category] = open;
            if (!open) return;

            foreach (var issue in list) DrawIssue(issue);
            GUILayout.Space(4);
        }

        void DrawIssue(Issue issue)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(Icon(issue.severity), GUILayout.Width(20), GUILayout.Height(20));
                EditorGUILayout.LabelField(issue.message, EditorStyles.wordWrappedLabel);
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(120)))
                {
                    if (issue.target != null && GUILayout.Button("Select", EditorStyles.miniButton))
                    {
                        Selection.activeObject = issue.target;
                        EditorGUIUtility.PingObject(issue.target);
                    }
                    if (issue.fix != null && GUILayout.Button(issue.fixLabel ?? "Fix", EditorStyles.miniButton))
                    {
                        FPSBoosterScanner.ApplyFixes(new[] { issue });
                        EditorApplication.delayCall += Rescan;
                    }
                }
            }
        }

        void ApplyWithConfirm(List<Issue> fixes, string title)
        {
            int importer = fixes.Count(f => f.touchesImporter);
            string body = $"{fixes.Count} fixes will be applied." +
                          (importer > 0 ? $"\n\n{importer} of them change texture, model or audio import settings, which Undo can't reverse." : "");
            if (!EditorUtility.DisplayDialog("FPS Booster", title + "\n\n" + body, "Apply", "Cancel")) return;
            int n = FPSBoosterScanner.ApplyFixes(fixes);
            Debug.Log($"[FPS Booster] Applied {n} fixes.");
            EditorApplication.delayCall += Rescan;
        }

        static Texture Icon(Severity s)
        {
            switch (s)
            {
                case Severity.Critical: return EditorGUIUtility.IconContent("console.erroricon.sml").image;
                case Severity.Warning: return EditorGUIUtility.IconContent("console.warnicon.sml").image;
                default: return EditorGUIUtility.IconContent("console.infoicon.sml").image;
            }
        }
    }
}
#endif
