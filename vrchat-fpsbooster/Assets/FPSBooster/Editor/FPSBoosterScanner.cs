#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace FPSBooster
{
    public enum Severity { Info, Warning, Critical }

    /// <summary>One thing in the scene or project that costs frame time, with an optional fix.</summary>
    public class Issue
    {
        public Severity severity;
        public string category;
        public string message;
        public Object target;
        /// <summary>Applies the fix. Null when there is no automatic fix.</summary>
        public Action fix;
        public string fixLabel = "Fix";
        /// <summary>True when the fix is safe to apply in bulk ("Apply safe fixes").</summary>
        public bool safe;
        /// <summary>True when the fix edits an asset's import settings (not covered by Undo).</summary>
        public bool touchesImporter;
    }

    [Serializable]
    public class BoosterSettings
    {
        public bool quest;
        public int maxTextureSizePC = 2048;
        public int maxTextureSizeQuest = 1024;
        public int highPolyTriangles = 15000;
        public int meshColliderTriangles = 4000;
        public float smallShadowCasterSize = 0.6f;
        public float minOccluderSize = 2f;
        public int instancingMinUses = 8;
        public int maxParticles = 1000;
        public float lodCullScreenHeight = 0.015f;

        public int MaxTextureSize => quest ? maxTextureSizeQuest : maxTextureSizePC;
    }

    public class SceneStats
    {
        public int renderers, activeRenderers, staticRenderers, triangles, estimatedDrawCalls,
            materials, textures, realtimeLights, shadowedRealtimeLights, mirrors, cameras,
            audioSources, particleSystems, meshColliders;
        public long textureBytes;
    }

    /// <summary>
    /// Scans every loaded scene for the usual VRChat world performance problems and builds a list of
    /// issues, most with a one-click fix. Works without a hard dependency on the VRChat SDK: SDK
    /// components (mirrors, pickups, Udon) are recognised by type name.
    /// </summary>
    public static class FPSBoosterScanner
    {
        // Components that mean "this object moves at runtime", so it must not be batching/occludee static.
        static readonly HashSet<string> MovingTypes = new HashSet<string>
        {
            "Rigidbody", "Animator", "Animation", "Cloth", "PlayableDirector",
            "HingeJoint", "FixedJoint", "SpringJoint", "ConfigurableJoint", "CharacterJoint",
            "VRCPickup", "VRC_Pickup", "VRCObjectSync", "VRC_ObjectSync", "VRCObjectPool", "VRCStation",
        };

        const string Cat_Static = "Static flags";
        const string Cat_Lights = "Lights & shadows";
        const string Cat_Lighting = "Lighting & occlusion bake";
        const string Cat_Mirrors = "Mirrors & cameras";
        const string Cat_Meshes = "Meshes & LODs";
        const string Cat_Colliders = "Colliders";
        const string Cat_Materials = "Materials & shaders";
        const string Cat_Textures = "Textures";
        const string Cat_Audio = "Audio";
        const string Cat_Animation = "Animators";
        const string Cat_Particles = "Particles";

        public static List<Issue> Scan(BoosterSettings s, out SceneStats stats)
        {
            var issues = new List<Issue>();
            stats = new SceneStats();

            var gos = AllSceneObjects().ToList();
            var renderers = gos.SelectMany(g => g.GetComponents<Renderer>()).ToList();
            var lights = gos.SelectMany(g => g.GetComponents<Light>()).ToList();

            bool hasRealtimeShadows = lights.Any(l => l.enabled && l.shadows != LightShadows.None &&
                                                      l.lightmapBakeType != LightmapBakeType.Baked);

            CheckRenderers(s, renderers, hasRealtimeShadows, issues, stats);
            CheckLights(s, lights, issues, stats);
            CheckLightingAndOcclusion(issues);
            CheckMirrorsAndCameras(gos, issues, stats);
            CheckReflectionProbes(gos, issues);
            CheckColliders(s, gos, issues, stats);
            CheckMaterialsAndTextures(s, renderers, issues, stats);
            CheckMeshImport(gos, issues);
            CheckAudio(gos, issues, stats);
            CheckAnimators(gos, issues);
            CheckParticles(s, gos, issues, stats);

            return issues.OrderByDescending(i => i.severity).ThenBy(i => i.category).ToList();
        }

        // ------------------------------------------------------------------ scene walking

        public static IEnumerable<GameObject> AllSceneObjects()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (IsEditorOnly(t)) continue;
                    yield return t.gameObject;
                }
            }
        }

        static bool IsEditorOnly(Transform t)
        {
            for (var p = t; p != null; p = p.parent)
                if (p.CompareTag("EditorOnly")) return true;
            return false;
        }

        static bool HasComponentNamed(GameObject go, HashSet<string> names)
        {
            foreach (var c in go.GetComponents<Component>())
                if (c != null && names.Contains(c.GetType().Name)) return true;
            return false;
        }

        static bool HasComponentNamed(GameObject go, string name)
        {
            foreach (var c in go.GetComponents<Component>())
                if (c != null && c.GetType().Name == name) return true;
            return false;
        }

        /// <summary>True if this object or one of its parents has a component that moves it.</summary>
        public static bool LooksDynamic(Transform t)
        {
            for (var p = t; p != null; p = p.parent)
                if (HasComponentNamed(p.gameObject, MovingTypes)) return true;
            return false;
        }

        /// <summary>True if an Udon script sits on this object or its parent (it might move it).</summary>
        static bool HasNearbyUdon(Transform t)
        {
            if (HasComponentNamed(t.gameObject, "UdonBehaviour")) return true;
            return t.parent != null && HasComponentNamed(t.parent.gameObject, "UdonBehaviour");
        }

        static float MaxSize(Bounds b) => Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));

        static Mesh MeshOf(Renderer r)
        {
            if (r is SkinnedMeshRenderer smr) return smr.sharedMesh;
            var mf = r.GetComponent<MeshFilter>();
            return mf != null ? mf.sharedMesh : null;
        }

        static int Triangles(Mesh m)
        {
            if (m == null) return 0;
            long tris = 0;
            for (int i = 0; i < m.subMeshCount; i++) tris += m.GetIndexCount(i) / 3;
            return (int)tris;
        }

        static bool IsTransparent(Renderer r) =>
            r.sharedMaterials.Any(m => m != null && m.renderQueue >= (int)RenderQueue.AlphaTest + 50);

        static void Rec(Object o, string what) => Undo.RecordObject(o, "FPS Booster: " + what);

        // ------------------------------------------------------------------ renderers

        static void CheckRenderers(BoosterSettings s, List<Renderer> renderers, bool hasRealtimeShadows,
            List<Issue> issues, SceneStats stats)
        {
            foreach (var r in renderers)
            {
                stats.renderers++;
                var go = r.gameObject;
                if (!go.activeInHierarchy || !r.enabled) continue;
                stats.activeRenderers++;

                var mesh = MeshOf(r);
                int tris = Triangles(mesh);
                stats.triangles += tris;
                var flags = GameObjectUtility.GetStaticEditorFlags(go);
                bool batched = (flags & StaticEditorFlags.BatchingStatic) != 0;
                if (batched) stats.staticRenderers++;
                stats.estimatedDrawCalls += batched ? 0 : Mathf.Max(1, r.sharedMaterials.Length);

                bool isMeshRenderer = r is MeshRenderer;

                // Static flags: static batching + occlusion culling are the biggest free wins.
                if (isMeshRenderer && mesh != null && !LooksDynamic(r.transform))
                {
                    var want = StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic |
                               StaticEditorFlags.ContributeGI | StaticEditorFlags.ReflectionProbeStatic;
                    if (MaxSize(r.bounds) >= s.minOccluderSize && !IsTransparent(r))
                        want |= StaticEditorFlags.OccluderStatic;

                    if ((flags & want) != want)
                    {
                        bool udon = HasNearbyUdon(r.transform);
                        var target = go;
                        var newFlags = flags | want;
                        issues.Add(new Issue
                        {
                            severity = Severity.Warning,
                            category = Cat_Static,
                            message = udon
                                ? $"'{go.name}' never seems to move but isn't static. It has an Udon script nearby, so check that the script doesn't move it before you fix it."
                                : $"'{go.name}' never moves but isn't static, so it misses static batching and occlusion culling.",
                            target = go,
                            safe = !udon,
                            fixLabel = "Make static",
                            fix = () =>
                            {
                                Undo.RegisterCompleteObjectUndo(target, "FPS Booster: static flags");
                                GameObjectUtility.SetStaticEditorFlags(target, newFlags);
                            },
                        });
                    }
                }

                // Shadows from tiny props are nearly invisible but cost a shadow-map draw each.
                if (hasRealtimeShadows && r.shadowCastingMode != ShadowCastingMode.Off &&
                    MaxSize(r.bounds) < s.smallShadowCasterSize)
                {
                    var rr = r;
                    issues.Add(new Issue
                    {
                        severity = Severity.Info,
                        category = Cat_Lights,
                        message = $"Small object '{go.name}' casts realtime shadows (an extra draw per shadow-casting light).",
                        target = go,
                        safe = true,
                        fixLabel = "Shadows off",
                        fix = () => { Rec(rr, "shadows"); rr.shadowCastingMode = ShadowCastingMode.Off; },
                    });
                }

                // High-poly meshes with no LOD group are drawn at full detail at any distance.
                if (tris >= s.highPolyTriangles && r.GetComponentInParent<LODGroup>() == null)
                {
                    var rr = r;
                    issues.Add(new Issue
                    {
                        severity = s.quest ? Severity.Critical : Severity.Warning,
                        category = Cat_Meshes,
                        message = $"'{go.name}' has {tris:N0} triangles and no LOD Group. It's drawn at full detail even when it's a few pixels tall.",
                        target = go,
                        safe = false,
                        fixLabel = "Add LOD cull",
                        fix = () => AddCullingLOD(rr.gameObject, s.lodCullScreenHeight),
                    });
                }

                if (r is SkinnedMeshRenderer smr && smr.updateWhenOffscreen)
                {
                    issues.Add(new Issue
                    {
                        severity = Severity.Info,
                        category = Cat_Meshes,
                        message = $"Skinned mesh '{go.name}' keeps animating while off screen.",
                        target = go,
                        safe = true,
                        fixLabel = "Turn off",
                        fix = () => { Rec(smr, "update offscreen"); smr.updateWhenOffscreen = false; },
                    });
                }
            }
        }

        /// <summary>Adds a single-level LOD Group that hides the object once it's below a screen height.</summary>
        public static void AddCullingLOD(GameObject go, float cullScreenHeight)
        {
            if (go.GetComponent<LODGroup>() != null) return;
            var group = Undo.AddComponent<LODGroup>(go);
            var rends = go.GetComponentsInChildren<Renderer>(true)
                .Where(r => r.GetComponentInParent<LODGroup>() == group).ToArray();
            group.SetLODs(new[] { new LOD(cullScreenHeight, rends) });
            group.RecalculateBounds();
        }

        // ------------------------------------------------------------------ lights

        static void CheckLights(BoosterSettings s, List<Light> lights, List<Issue> issues, SceneStats stats)
        {
            foreach (var l in lights)
            {
                if (!l.enabled || !l.gameObject.activeInHierarchy) continue;
                var light = l;
                bool realtime = l.lightmapBakeType == LightmapBakeType.Realtime;
                if (realtime) stats.realtimeLights++;
                if (l.lightmapBakeType != LightmapBakeType.Baked && l.shadows != LightShadows.None)
                    stats.shadowedRealtimeLights++;

                if (realtime && l.type != LightType.Directional)
                {
                    issues.Add(new Issue
                    {
                        severity = s.quest ? Severity.Critical : Severity.Warning,
                        category = Cat_Lights,
                        message = $"{l.type} light '{l.name}' is realtime. Each realtime point or spot light redraws every object it touches. Bake it, then rebake the lighting.",
                        target = l.gameObject,
                        safe = false,
                        fixLabel = "Set Baked",
                        fix = () => { Rec(light, "bake type"); light.lightmapBakeType = LightmapBakeType.Baked; },
                    });
                }
                else if (realtime && s.quest)
                {
                    issues.Add(new Issue
                    {
                        severity = Severity.Warning,
                        category = Cat_Lights,
                        message = $"Directional light '{l.name}' is realtime. On Quest, baked lighting is much cheaper.",
                        target = l.gameObject,
                        safe = false,
                        fixLabel = "Set Baked",
                        fix = () => { Rec(light, "bake type"); light.lightmapBakeType = LightmapBakeType.Baked; },
                    });
                }

                if (l.lightmapBakeType != LightmapBakeType.Baked && l.shadows != LightShadows.None &&
                    l.type == LightType.Point)
                {
                    issues.Add(new Issue
                    {
                        severity = Severity.Critical,
                        category = Cat_Lights,
                        message = $"Point light '{l.name}' casts realtime shadows, which renders the scene 6 extra times each frame.",
                        target = l.gameObject,
                        safe = true,
                        fixLabel = "Shadows off",
                        fix = () => { Rec(light, "shadows"); light.shadows = LightShadows.None; },
                    });
                }
                else if (l.lightmapBakeType != LightmapBakeType.Baked && l.shadows == LightShadows.Soft && s.quest)
                {
                    issues.Add(new Issue
                    {
                        severity = Severity.Warning,
                        category = Cat_Lights,
                        message = $"Light '{l.name}' uses soft realtime shadows on Quest.",
                        target = l.gameObject,
                        safe = true,
                        fixLabel = "Hard shadows",
                        fix = () => { Rec(light, "shadows"); light.shadows = LightShadows.Hard; },
                    });
                }

                if (l.renderMode == LightRenderMode.ForcePixel && l.lightmapBakeType != LightmapBakeType.Baked)
                {
                    issues.Add(new Issue
                    {
                        severity = Severity.Info,
                        category = Cat_Lights,
                        message = $"Light '{l.name}' is forced to per-pixel (Important) rendering.",
                        target = l.gameObject,
                        safe = true,
                        fixLabel = "Set Auto",
                        fix = () => { Rec(light, "render mode"); light.renderMode = LightRenderMode.Auto; },
                    });
                }
            }
        }

        static void CheckLightingAndOcclusion(List<Issue> issues)
        {
            if (Lightmapping.lightingDataAsset == null)
            {
                issues.Add(new Issue
                {
                    severity = Severity.Warning,
                    category = Cat_Lighting,
                    message = "Lighting has never been baked for this scene. Baked lighting is nearly free at runtime.",
                    safe = false,
                    fixLabel = "Bake lighting",
                    fix = () => Lightmapping.BakeAsync(),
                });
            }

            if (Lightmapping.TryGetLightingSettings(out var ls) && ls != null && ls.realtimeGI)
            {
                issues.Add(new Issue
                {
                    severity = Severity.Warning,
                    category = Cat_Lighting,
                    message = "Realtime Global Illumination (Enlighten) is on. It costs CPU every frame and is rarely needed in VRChat.",
                    target = ls,
                    safe = true,
                    fixLabel = "Turn off",
                    fix = () => { Rec(ls, "realtime GI"); ls.realtimeGI = false; EditorUtility.SetDirty(ls); },
                });
            }

            if (StaticOcclusionCulling.umbraDataSize == 0)
            {
                issues.Add(new Issue
                {
                    severity = Severity.Critical,
                    category = Cat_Lighting,
                    message = "Occlusion culling isn't baked, so everything behind walls is still drawn. Mark objects static first, then bake.",
                    safe = false,
                    fixLabel = "Bake occlusion",
                    fix = BakeOcclusion,
                });
            }
        }

        public static void BakeOcclusion()
        {
            // Sensible defaults for VR-scale worlds. The smaller the values, the bigger and slower the bake.
            StaticOcclusionCulling.smallestOccluder = 1.5f;
            StaticOcclusionCulling.smallestHole = 0.25f;
            StaticOcclusionCulling.backfaceThreshold = 100f;
            StaticOcclusionCulling.GenerateInBackground();
        }

        // ------------------------------------------------------------------ mirrors, cameras, probes

        static void CheckMirrorsAndCameras(List<GameObject> gos, List<Issue> issues, SceneStats stats)
        {
            foreach (var go in gos)
            {
                foreach (var c in go.GetComponents<Component>())
                {
                    if (c == null) continue;
                    string type = c.GetType().Name;
                    if (type != "VRCMirrorReflection" && type != "VRC_MirrorReflection") continue;
                    stats.mirrors++;
                    var mirrorGo = go;

                    if (go.activeInHierarchy && ((Behaviour)c).enabled)
                    {
                        issues.Add(new Issue
                        {
                            severity = Severity.Critical,
                            category = Cat_Mirrors,
                            message = $"Mirror '{go.name}' is on when people join. A mirror renders the scene again for each eye. Make it opt-in with a toggle (see the FPS Booster Quality Menu).",
                            target = go,
                            safe = false,
                            fixLabel = "Off by default",
                            fix = () => { Undo.RecordObject(mirrorGo, "FPS Booster: mirror"); mirrorGo.SetActive(false); },
                        });
                    }

                    var so = new SerializedObject(c);
                    var layers = so.FindProperty("m_ReflectLayers");
                    if (layers != null)
                    {
                        int playersOnly = LayerMask.GetMask("Player", "PlayerLocal", "MirrorReflection");
                        if ((layers.intValue & ~playersOnly) != 0)
                        {
                            var comp = c;
                            issues.Add(new Issue
                            {
                                severity = Severity.Info,
                                category = Cat_Mirrors,
                                message = $"Mirror '{go.name}' reflects the whole world. A players-only (low-quality) mirror is far cheaper.",
                                target = go,
                                safe = false,
                                fixLabel = "Players only",
                                fix = () =>
                                {
                                    var so2 = new SerializedObject(comp);
                                    so2.FindProperty("m_ReflectLayers").intValue = playersOnly;
                                    so2.ApplyModifiedProperties();
                                },
                            });
                        }
                    }
                }

                var cam = go.GetComponent<Camera>();
                if (cam != null && cam.enabled && go.activeInHierarchy)
                {
                    stats.cameras++;
                    issues.Add(new Issue
                    {
                        severity = cam.targetTexture != null ? Severity.Warning : Severity.Info,
                        category = Cat_Mirrors,
                        message = cam.targetTexture != null
                            ? $"Camera '{go.name}' renders to a texture every frame. Turn it on only when someone is looking at its screen."
                            : $"Camera '{go.name}' is enabled in the scene. VRChat ignores scene cameras for the player view, so it only costs time if it renders somewhere. Disable it unless you need it.",
                        target = go,
                        safe = false,
                        fixLabel = "Disable",
                        fix = () => { Rec(cam, "camera"); cam.enabled = false; },
                    });
                }
            }
        }

        static void CheckReflectionProbes(List<GameObject> gos, List<Issue> issues)
        {
            foreach (var go in gos)
            {
                var p = go.GetComponent<ReflectionProbe>();
                if (p == null || !p.enabled || p.mode != ReflectionProbeMode.Realtime) continue;
                issues.Add(new Issue
                {
                    severity = Severity.Critical,
                    category = Cat_Mirrors,
                    message = $"Reflection probe '{go.name}' is realtime. It renders the scene six times when it updates. Bake it instead.",
                    target = go,
                    safe = true,
                    fixLabel = "Set Baked",
                    fix = () => { Rec(p, "probe"); p.mode = ReflectionProbeMode.Baked; },
                });
            }
        }

        // ------------------------------------------------------------------ colliders

        static void CheckColliders(BoosterSettings s, List<GameObject> gos, List<Issue> issues, SceneStats stats)
        {
            foreach (var go in gos)
            foreach (var mc in go.GetComponents<MeshCollider>())
            {
                stats.meshColliders++;
                int tris = Triangles(mc.sharedMesh);
                if (tris < s.meshColliderTriangles) continue;
                issues.Add(new Issue
                {
                    severity = Severity.Warning,
                    category = Cat_Colliders,
                    message = $"Mesh collider on '{go.name}' uses {tris:N0} triangles. Players and pickups test against all of them. Use a few box colliders or a simplified collision mesh.",
                    target = go,
                });
            }
        }

        // ------------------------------------------------------------------ materials & textures

        static void CheckMaterialsAndTextures(BoosterSettings s, List<Renderer> renderers, List<Issue> issues,
            SceneStats stats)
        {
            var matUses = new Dictionary<Material, int>();
            var matDynamicUses = new Dictionary<Material, int>();
            foreach (var r in renderers)
            {
                bool dynamicUse = (GameObjectUtility.GetStaticEditorFlags(r.gameObject) &
                                   StaticEditorFlags.BatchingStatic) == 0;
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null) continue;
                    matUses.TryGetValue(m, out int n); matUses[m] = n + 1;
                    if (dynamicUse) { matDynamicUses.TryGetValue(m, out int d); matDynamicUses[m] = d + 1; }
                }
            }
            stats.materials = matUses.Count;

            var textures = new HashSet<Texture2D>();
            foreach (var kv in matUses)
            {
                var mat = kv.Key;
                foreach (var prop in mat.GetTexturePropertyNames())
                    if (mat.HasProperty(prop) && mat.GetTexture(prop) is Texture2D t) textures.Add(t);

                matDynamicUses.TryGetValue(mat, out int dyn);
                if (!mat.enableInstancing && dyn >= s.instancingMinUses && AssetDatabase.Contains(mat))
                {
                    issues.Add(new Issue
                    {
                        severity = Severity.Info,
                        category = Cat_Materials,
                        message = $"Material '{mat.name}' is used by {dyn} non-static objects. GPU instancing can draw them together.",
                        target = mat,
                        safe = true,
                        fixLabel = "Enable instancing",
                        fix = () => { Rec(mat, "instancing"); mat.enableInstancing = true; EditorUtility.SetDirty(mat); },
                    });
                }

                if (s.quest && mat.shader != null && !mat.shader.name.StartsWith("VRChat/Mobile") &&
                    !mat.shader.name.StartsWith("Unlit/") && !mat.shader.name.StartsWith("Mobile/"))
                {
                    var lite = Shader.Find("VRChat/Mobile/Standard Lite");
                    bool swappable = lite != null && mat.shader.name == "Standard";
                    issues.Add(new Issue
                    {
                        severity = Severity.Warning,
                        category = Cat_Materials,
                        message = $"Material '{mat.name}' uses '{mat.shader.name}'. On Quest, use VRChat/Mobile shaders or simple unlit shaders.",
                        target = mat,
                        safe = false,
                        fixLabel = swappable ? "Use Standard Lite" : null,
                        fix = swappable
                            ? () => { Rec(mat, "shader"); mat.shader = lite; EditorUtility.SetDirty(mat); }
                            : (Action)null,
                    });
                }
            }

            stats.textures = textures.Count;
            int limit = s.MaxTextureSize;
            foreach (var tex in textures)
            {
                stats.textureBytes += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(tex);
                string path = AssetDatabase.GetAssetPath(tex);
                if (!(AssetImporter.GetAtPath(path) is TextureImporter imp)) continue;
                var texture = tex;
                imp.GetSourceTextureWidthAndHeight(out int w, out int h);
                int effective = Mathf.Min(Mathf.Max(w, h), imp.maxTextureSize);

                if (effective > limit)
                {
                    issues.Add(new Issue
                    {
                        severity = effective >= limit * 4 ? Severity.Critical : Severity.Warning,
                        category = Cat_Textures,
                        message = $"Texture '{tex.name}' imports at {effective}px. The {(s.quest ? "Quest" : "PC")} budget is {limit}px.",
                        target = texture,
                        safe = true,
                        touchesImporter = true,
                        fixLabel = $"Limit to {limit}",
                        fix = () => EditImporter<TextureImporter>(path, ti =>
                        {
                            ti.maxTextureSize = Mathf.Min(ti.maxTextureSize, limit);
                            var android = ti.GetPlatformTextureSettings("Android");
                            if (android.overridden) { android.maxTextureSize = Mathf.Min(android.maxTextureSize, limit); ti.SetPlatformTextureSettings(android); }
                        }),
                    });
                }

                if (imp.textureCompression == TextureImporterCompression.Uncompressed)
                {
                    issues.Add(new Issue
                    {
                        severity = Severity.Warning,
                        category = Cat_Textures,
                        message = $"Texture '{tex.name}' is uncompressed, which uses 4–8× the GPU memory and bandwidth.",
                        target = texture,
                        safe = true,
                        touchesImporter = true,
                        fixLabel = "Compress",
                        fix = () => EditImporter<TextureImporter>(path, ti => ti.textureCompression = TextureImporterCompression.Compressed),
                    });
                }

                if (!imp.mipmapEnabled && imp.textureType == TextureImporterType.Default)
                {
                    issues.Add(new Issue
                    {
                        severity = Severity.Warning,
                        category = Cat_Textures,
                        message = $"Texture '{tex.name}' has no mipmaps. Distant surfaces read the full-size texture, which thrashes the GPU cache and shimmers in VR.",
                        target = texture,
                        safe = true,
                        touchesImporter = true,
                        fixLabel = "Enable mipmaps",
                        fix = () => EditImporter<TextureImporter>(path, ti => ti.mipmapEnabled = true),
                    });
                }

                if (imp.isReadable)
                {
                    issues.Add(new Issue
                    {
                        severity = Severity.Info,
                        category = Cat_Textures,
                        message = $"Texture '{tex.name}' has Read/Write on, which keeps a second copy in memory.",
                        target = texture,
                        safe = true,
                        touchesImporter = true,
                        fixLabel = "Read/Write off",
                        fix = () => EditImporter<TextureImporter>(path, ti => ti.isReadable = false),
                    });
                }

                if (s.quest && !imp.GetPlatformTextureSettings("Android").overridden)
                {
                    issues.Add(new Issue
                    {
                        severity = Severity.Info,
                        category = Cat_Textures,
                        message = $"Texture '{tex.name}' has no Android override. Set ASTC with a {limit}px cap for Quest.",
                        target = texture,
                        safe = true,
                        touchesImporter = true,
                        fixLabel = "Add ASTC override",
                        fix = () => EditImporter<TextureImporter>(path, ti =>
                        {
                            var a = ti.GetPlatformTextureSettings("Android");
                            a.overridden = true;
                            a.maxTextureSize = Mathf.Min(ti.maxTextureSize, limit);
                            a.format = ti.textureType == TextureImporterType.NormalMap
                                ? TextureImporterFormat.ASTC_5x5
                                : TextureImporterFormat.ASTC_6x6;
                            ti.SetPlatformTextureSettings(a);
                        }),
                    });
                }
            }
        }

        // ------------------------------------------------------------------ mesh import settings

        static void CheckMeshImport(List<GameObject> gos, List<Issue> issues)
        {
            // Meshes that physics or particles read at runtime must stay readable.
            var needsReadable = new HashSet<Mesh>();
            foreach (var go in gos)
            {
                foreach (var mc in go.GetComponents<MeshCollider>()) if (mc.sharedMesh) needsReadable.Add(mc.sharedMesh);
                foreach (var ps in go.GetComponents<ParticleSystem>())
                {
                    if (ps.shape.mesh) needsReadable.Add(ps.shape.mesh);
                    var pr = go.GetComponent<ParticleSystemRenderer>();
                    if (pr != null && pr.mesh) needsReadable.Add(pr.mesh);
                }
            }

            var seen = new HashSet<string>();
            foreach (var go in gos)
            {
                var mf = go.GetComponent<MeshFilter>();
                var mesh = mf != null ? mf.sharedMesh : null;
                if (mesh == null || needsReadable.Contains(mesh)) continue;
                string path = AssetDatabase.GetAssetPath(mesh);
                if (string.IsNullOrEmpty(path) || !seen.Add(path)) continue;
                if (!(AssetImporter.GetAtPath(path) is ModelImporter mi) || !mi.isReadable) continue;
                issues.Add(new Issue
                {
                    severity = Severity.Info,
                    category = Cat_Meshes,
                    message = $"Model '{System.IO.Path.GetFileName(path)}' has Read/Write on, which keeps a CPU copy of every mesh in it.",
                    target = AssetDatabase.LoadMainAssetAtPath(path),
                    safe = true,
                    touchesImporter = true,
                    fixLabel = "Read/Write off",
                    fix = () => EditImporter<ModelImporter>(path, ti => ti.isReadable = false),
                });
            }
        }

        // ------------------------------------------------------------------ audio

        static void CheckAudio(List<GameObject> gos, List<Issue> issues, SceneStats stats)
        {
            var clips = new Dictionary<AudioClip, bool>(); // clip -> every user is fully 3D
            foreach (var go in gos)
            foreach (var src in go.GetComponents<AudioSource>())
            {
                stats.audioSources++;
                if (src.clip == null) continue;
                bool spatial = src.spatialBlend >= 0.99f;
                clips[src.clip] = clips.TryGetValue(src.clip, out bool all) ? all && spatial : spatial;
            }

            foreach (var kv in clips)
            {
                var clip = kv.Key;
                string path = AssetDatabase.GetAssetPath(clip);
                if (!(AssetImporter.GetAtPath(path) is AudioImporter ai)) continue;
                var ss = ai.defaultSampleSettings;

                if (clip.length > 20f && ss.loadType != AudioClipLoadType.Streaming)
                {
                    issues.Add(new Issue
                    {
                        severity = Severity.Warning,
                        category = Cat_Audio,
                        message = $"'{clip.name}' ({clip.length:0}s) is loaded fully into memory. Long music and ambience should stream.",
                        target = clip, safe = true, touchesImporter = true, fixLabel = "Stream",
                        fix = () => EditAudio(path, x => { x.loadType = AudioClipLoadType.Streaming; return x; }),
                    });
                }
                else if (clip.length > 3f && ss.loadType == AudioClipLoadType.DecompressOnLoad)
                {
                    issues.Add(new Issue
                    {
                        severity = Severity.Info,
                        category = Cat_Audio,
                        message = $"'{clip.name}' ({clip.length:0.0}s) is decompressed on load, which uses about 10× its file size in RAM.",
                        target = clip, safe = true, touchesImporter = true, fixLabel = "Compressed in memory",
                        fix = () => EditAudio(path, x => { x.loadType = AudioClipLoadType.CompressedInMemory; return x; }),
                    });
                }

                if (ss.compressionFormat == AudioCompressionFormat.PCM && clip.length > 1f)
                {
                    issues.Add(new Issue
                    {
                        severity = Severity.Info,
                        category = Cat_Audio,
                        message = $"'{clip.name}' is stored as uncompressed PCM.",
                        target = clip, safe = true, touchesImporter = true, fixLabel = "Use Vorbis",
                        fix = () => EditAudio(path, x => { x.compressionFormat = AudioCompressionFormat.Vorbis; x.quality = 0.7f; return x; }),
                    });
                }

                if (kv.Value && clip.channels > 1 && !ai.forceToMono)
                {
                    issues.Add(new Issue
                    {
                        severity = Severity.Info,
                        category = Cat_Audio,
                        message = $"'{clip.name}' is stereo but only plays as 3D sound, where stereo is wasted.",
                        target = clip, safe = true, touchesImporter = true, fixLabel = "Force mono",
                        fix = () =>
                        {
                            var imp = (AudioImporter)AssetImporter.GetAtPath(path);
                            imp.forceToMono = true;
                            imp.SaveAndReimport();
                        },
                    });
                }
            }
        }

        // ------------------------------------------------------------------ animators & particles

        static void CheckAnimators(List<GameObject> gos, List<Issue> issues)
        {
            foreach (var go in gos)
            {
                var anim = go.GetComponent<Animator>();
                if (anim == null || anim.cullingMode != AnimatorCullingMode.AlwaysAnimate) continue;
                // Animators with no renderer underneath count as "never visible", so culling them would freeze them.
                if (go.GetComponentsInChildren<Renderer>(true).Length == 0) continue;
                issues.Add(new Issue
                {
                    severity = Severity.Info,
                    category = Cat_Animation,
                    message = $"Animator on '{go.name}' animates even when nobody can see it.",
                    target = go,
                    safe = true,
                    fixLabel = "Cull when unseen",
                    fix = () => { Rec(anim, "culling"); anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms; },
                });
            }
        }

        static void CheckParticles(BoosterSettings s, List<GameObject> gos, List<Issue> issues, SceneStats stats)
        {
            foreach (var go in gos)
            {
                var ps = go.GetComponent<ParticleSystem>();
                if (ps == null) continue;
                stats.particleSystems++;
                var main = ps.main;
                if (main.maxParticles > s.maxParticles)
                {
                    int max = s.maxParticles;
                    issues.Add(new Issue
                    {
                        severity = Severity.Warning,
                        category = Cat_Particles,
                        message = $"'{go.name}' allows {main.maxParticles:N0} particles.",
                        target = go, safe = false, fixLabel = $"Cap at {max}",
                        fix = () => { Rec(ps, "max particles"); var m = ps.main; m.maxParticles = max; },
                    });
                }

                var col = ps.collision;
                if (col.enabled && col.type == ParticleSystemCollisionType.World &&
                    col.quality == ParticleSystemCollisionQuality.High)
                {
                    issues.Add(new Issue
                    {
                        severity = Severity.Warning,
                        category = Cat_Particles,
                        message = $"'{go.name}' uses high-quality world collision, which raycasts every particle every frame.",
                        target = go, safe = true, fixLabel = "Medium quality",
                        fix = () => { Rec(ps, "collision"); var c = ps.collision; c.quality = ParticleSystemCollisionQuality.Medium; },
                    });
                }
            }
        }

        // ------------------------------------------------------------------ importer helpers

        static void EditImporter<T>(string path, Action<T> edit) where T : AssetImporter
        {
            if (!(AssetImporter.GetAtPath(path) is T imp)) return;
            edit(imp);
            imp.SaveAndReimport();
        }


        static void EditAudio(string path, Func<AudioImporterSampleSettings, AudioImporterSampleSettings> edit)
        {
            if (!(AssetImporter.GetAtPath(path) is AudioImporter ai)) return;
            ai.defaultSampleSettings = edit(ai.defaultSampleSettings);
            ai.SaveAndReimport();
        }

        /// <summary>Applies a batch of fixes as one Undo step, deferring asset reimports until the end.</summary>
        public static int ApplyFixes(IEnumerable<Issue> fixes)
        {
            int applied = 0;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var issue in fixes)
                {
                    if (issue.fix == null) continue;
                    try { issue.fix(); applied++; }
                    catch (Exception e) { Debug.LogWarning($"[FPS Booster] Couldn't fix '{issue.message}': {e.Message}", issue.target); }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
                AssetDatabase.SaveAssets();
            }
            Undo.SetCurrentGroupName("FPS Booster fixes");
            Undo.CollapseUndoOperations(group);
            for (int i = 0; i < SceneManager.sceneCount; i++)
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(SceneManager.GetSceneAt(i));
            return applied;
        }
    }
}
#endif
