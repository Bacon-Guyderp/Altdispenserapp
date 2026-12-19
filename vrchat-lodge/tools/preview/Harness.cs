using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using UnityEngine;
using TMPro;

public static partial class LodgeWorldBuilder
{
    public static void Preview(string dir)
    {
        TMP_Settings.defaultFontAsset = new TMP_FontAsset { material = new Material((Shader)null) };
        root = new GameObject(RootName).transform;
        S = new LodgeMesh(); D = new LodgeMesh(); G = new LodgeMesh(); Tb = new LodgeMesh();
        groups.Clear(); sharedMeshes.Clear();
        slideCount = venueCount = suiteCount = 0;
        lateObjects = new List<GameObject>();
        MakeMaterials();
        mLit.name = "Lit"; mTube.name = "Tube"; mGlow.name = "Glow"; mWater.name = "Water"; mRiver.name = "River"; mWave.name = "WavePool"; mCurtain.name = "Curtain"; mSky.name = "Sky";
        BuildGrounds(); BuildLodge(); BuildVenues(); BuildSuites(); BuildWaterPark(); BuildSlides(); BuildQuest(); BuildDirectories(); BuildDetails();
        Emit("Structure", S, mLit, true); Emit("Decor", D, mLit, false); Emit("Glow", G, mGlow, false); Emit("SlideTubes", Tb, mTube, false);
        Console.WriteLine("slides " + slideCount + ", venues " + venueCount + ", suites " + suiteCount);

        // one binary per material: positions (float32 xyz), normals (float32 xyz), colours (uint8 rgba), indices (uint32)
        var cats = new Dictionary<string, Cat>();
        foreach (var go in GameObject.All)
        {
            if (!go.activeInHierarchy) continue;
            var mf = go.GetComponent<MeshFilter>(); var mr = go.GetComponent<MeshRenderer>();
            if (mf == null || mr == null || mf.sharedMesh == null) continue;
            string mat = mr.sharedMaterial?.name ?? "Lit";
            if (mat == "Sky") continue;
            if (!cats.TryGetValue(mat, out var cat)) cats[mat] = cat = new Cat();
            var m = mf.sharedMesh; var tr = go.transform; var rot = tr.rotation;
            uint baseIdx = (uint)(cat.p.Count / 3);
            for (int i = 0; i < m.V.Count; i++)
            {
                var w = tr.TransformPoint(m.V[i]);
                cat.p.Add(w.x); cat.p.Add(w.y); cat.p.Add(w.z);
                var nn = i < m.N.Count ? rot * m.N[i] : Vector3.up;
                cat.n.Add(nn.x); cat.n.Add(nn.y); cat.n.Add(nn.z);
                var cc = i < m.C.Count ? m.C[i] : Color.white;
                cat.c.Add(B(cc.r)); cat.c.Add(B(cc.g)); cat.c.Add(B(cc.b)); cat.c.Add(B(cc.a));
            }
            foreach (var t in m.T) cat.t.Add(baseIdx + (uint)t);
        }
        var index = new StringBuilder("{");
        bool first = true;
        foreach (var kv in cats)
        {
            using (var bw = new BinaryWriter(File.Create(Path.Combine(dir, kv.Key + ".bin"))))
            {
                foreach (var f in kv.Value.p) bw.Write(f);
                foreach (var f in kv.Value.n) bw.Write(f);
                bw.Write(kv.Value.c.ToArray());
                foreach (var t in kv.Value.t) bw.Write(t);
            }
            index.Append((first ? "" : ",") + "\"" + kv.Key + "\":{\"v\":" + kv.Value.p.Count / 3 + ",\"t\":" + kv.Value.t.Count + "}");
            first = false;
            Console.WriteLine(kv.Key + ": " + kv.Value.p.Count / 3 + " verts, " + kv.Value.t.Count / 3 + " tris");
        }
        File.WriteAllText(Path.Combine(dir, "index.json"), index + "}");

        // signs and labels
        var sb = new StringBuilder("[");
        first = true;
        foreach (var go in GameObject.All)
        {
            if (!go.activeInHierarchy) continue;
            var t = go.GetComponent<TextMeshPro>();
            if (t == null || string.IsNullOrEmpty(t.text)) continue;
            var p = go.transform.position; var r = go.transform.rotation; var sz = t.rectTransform.sizeDelta;
            sb.Append((first ? "" : ",") + string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{{\"p\":[{0},{1},{2}],\"r\":[{3},{4},{5},{6}],\"s\":[{7},{8}],\"f\":{9},\"c\":[{10},{11},{12}],\"a\":\"{13}\",\"t\":{14}}}",
                p.x, p.y, p.z, r.x, r.y, r.z, r.w, sz.x, sz.y, t.fontSizeMax, t.color.r, t.color.g, t.color.b, t.alignment, Json(t.text)));
            first = false;
        }
        File.WriteAllText(Path.Combine(dir, "texts.json"), sb + "]");
    }
    static byte B(float f) => (byte)Mathf.Clamp(Mathf.RoundToInt(f * 255f), 0, 255);
    static string Json(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n") + "\"";
}
public class Cat { public List<float> p = new List<float>(), n = new List<float>(); public List<byte> c = new List<byte>(); public List<uint> t = new List<uint>(); }
public static class PreviewMain { public static void Main(string[] a) => LodgeWorldBuilder.Preview(a[0]); }
