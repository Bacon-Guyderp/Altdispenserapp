#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Collects coloured shapes into one mesh, so the whole lodge is a handful of draw calls.
/// Every face is built from its outward normal, so winding is always right.</summary>
public class LodgeMesh
{
    readonly List<Vector3> v = new List<Vector3>();
    readonly List<Vector3> n = new List<Vector3>();
    readonly List<Color> c = new List<Color>();
    readonly List<int> t = new List<int>();

    public int VertexCount => v.Count;

    /// <summary>Quad a-b-c-d (in order round the edge), turned to face <paramref name="facing"/>.</summary>
    public void Quad(Vector3 a, Vector3 b, Vector3 cc, Vector3 d, Color col, Vector3 facing)
    {
        Vector3 nn = Vector3.Cross(b - a, cc - a);
        if (Vector3.Dot(nn, facing) < 0f) { var tmp = b; b = d; d = tmp; }
        Vector3 norm = facing.sqrMagnitude > 0f ? facing.normalized : Vector3.up;
        int i = v.Count;
        v.Add(a); v.Add(b); v.Add(cc); v.Add(d);
        for (int k = 0; k < 4; k++) { n.Add(norm); c.Add(col); }
        t.Add(i); t.Add(i + 1); t.Add(i + 2);
        t.Add(i); t.Add(i + 2); t.Add(i + 3);
    }

    public void Tri(Vector3 a, Vector3 b, Vector3 cc, Color col, Vector3 facing)
    {
        Vector3 nn = Vector3.Cross(b - a, cc - a);
        if (Vector3.Dot(nn, facing) < 0f) { var tmp = b; b = cc; cc = tmp; }
        int i = v.Count;
        v.Add(a); v.Add(b); v.Add(cc);
        Vector3 norm = facing.normalized;
        for (int k = 0; k < 3; k++) { n.Add(norm); c.Add(col); }
        t.Add(i); t.Add(i + 1); t.Add(i + 2);
    }

    /// <summary>Axis-aligned box from corner to corner.</summary>
    public void Box(Vector3 min, Vector3 max, Color col) => Box((min + max) * 0.5f, max - min, col, Quaternion.identity);

    public void Box(Vector3 center, Vector3 size, Color col, Quaternion rot, bool top = true, bool bottom = false)
    {
        Vector3 h = size * 0.5f;
        Vector3 X = rot * Vector3.right, Y = rot * Vector3.up, Z = rot * Vector3.forward;
        Face(center + X * h.x, X, Z * h.z, Y * h.y, col);
        Face(center - X * h.x, -X, Z * h.z, Y * h.y, col);
        Face(center + Z * h.z, Z, X * h.x, Y * h.y, col);
        Face(center - Z * h.z, -Z, X * h.x, Y * h.y, col);
        if (top) Face(center + Y * h.y, Y, X * h.x, Z * h.z, col);
        if (bottom) Face(center - Y * h.y, -Y, X * h.x, Z * h.z, col);
    }

    void Face(Vector3 center, Vector3 normal, Vector3 u, Vector3 w, Color col)
        => Quad(center - u - w, center - u + w, center + u + w, center + u - w, col, normal);

    /// <summary>A flat rectangle on the ground (or at height y) facing up.</summary>
    public void Floor(float x0, float z0, float x1, float z1, float y, Color col)
        => Quad(new Vector3(x0, y, z0), new Vector3(x0, y, z1), new Vector3(x1, y, z1), new Vector3(x1, y, z0), col, Vector3.up);

    /// <summary>A wall from (x0,z0) to (x1,z1), between heights y0 and y1, as a thin box.</summary>
    public void Wall(float x0, float z0, float x1, float z1, float y0, float y1, Color col, float thick = 0.2f)
    {
        Vector3 a = new Vector3(x0, 0, z0), b = new Vector3(x1, 0, z1);
        Vector3 dir = b - a;
        float len = dir.magnitude;
        if (len < 0.01f) return;
        Box((a + b) * 0.5f + Vector3.up * ((y0 + y1) * 0.5f), new Vector3(thick, y1 - y0, len), col,
            Quaternion.LookRotation(dir.normalized, Vector3.up), true, false);
    }

    public void Cylinder(Vector3 bottom, float r, float h, Color col, int sides = 10, bool cap = true)
    {
        for (int i = 0; i < sides; i++)
        {
            float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
            Vector3 p0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)) * r, p1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)) * r;
            Vector3 mid = (p0 + p1) * 0.5f;
            Quad(bottom + p0, bottom + p0 + Vector3.up * h, bottom + p1 + Vector3.up * h, bottom + p1, col, mid);
            if (cap) Tri(bottom + Vector3.up * h, bottom + p0 + Vector3.up * h, bottom + p1 + Vector3.up * h, col, Vector3.up);
        }
    }

    /// <summary>Post between two points (supports, rails, ropes).</summary>
    public void Beam(Vector3 a, Vector3 b, float thick, Color col)
    {
        Vector3 d = b - a;
        if (d.sqrMagnitude < 0.0001f) return;
        Vector3 up = Mathf.Abs(Vector3.Dot(d.normalized, Vector3.up)) > 0.95f ? Vector3.forward : Vector3.up;
        Box((a + b) * 0.5f, new Vector3(thick, thick, d.magnitude), col, Quaternion.LookRotation(d, up));
    }

    public void Cone(Vector3 bottom, float r, float h, Color col, int sides = 8)
    {
        Vector3 tip = bottom + Vector3.up * h;
        for (int i = 0; i < sides; i++)
        {
            float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
            Vector3 p0 = bottom + new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)) * r, p1 = bottom + new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)) * r;
            Vector3 outN = ((p0 + p1) * 0.5f - bottom).normalized * h + Vector3.up * r;
            Tri(tip, p0, p1, col, outN);
            Tri(bottom, p0, p1, col, Vector3.down);
        }
    }

    /// <summary>Four-sided roof (hip roof / tower cap) on a w x d base.</summary>
    public void Pyramid(Vector3 baseCenter, float w, float d, float h, Color col, float overhang = 0.4f)
    {
        float x = w * 0.5f + overhang, z = d * 0.5f + overhang;
        Vector3 tip = baseCenter + Vector3.up * h;
        Vector3[] p = { baseCenter + new Vector3(-x, 0, -z), baseCenter + new Vector3(x, 0, -z), baseCenter + new Vector3(x, 0, z), baseCenter + new Vector3(-x, 0, z) };
        for (int i = 0; i < 4; i++)
        {
            Vector3 a = p[i], b = p[(i + 1) % 4];
            Vector3 outN = ((a + b) * 0.5f - baseCenter);
            outN.y = 0;
            Tri(tip, a, b, col, outN.normalized + Vector3.up * 0.6f);
        }
        Quad(p[0], p[1], p[2], p[3], col, Vector3.down);
    }

    /// <summary>Gable roof over x0..x1, z0..z1, ridge running along X, eaves at y, ridge at y+rise.</summary>
    public void Gable(float x0, float z0, float x1, float z1, float y, float rise, Color roof, Color gableEnd)
    {
        float zm = (z0 + z1) * 0.5f;
        Vector3 a = new Vector3(x0, y, z0), b = new Vector3(x1, y, z0), r0 = new Vector3(x0, y + rise, zm), r1 = new Vector3(x1, y + rise, zm);
        Vector3 c0 = new Vector3(x0, y, z1), c1 = new Vector3(x1, y, z1);
        Quad(a, b, r1, r0, roof, new Vector3(0, z1 - z0, -2 * rise));
        Quad(c0, c1, r1, r0, roof, new Vector3(0, z1 - z0, 2 * rise));
        Tri(a, c0, r0, gableEnd, Vector3.left);
        Tri(b, c1, r1, gableEnd, Vector3.right);
        // underside, so the roof reads from inside too
        Quad(a, r0, r1, b, roof * 0.8f, new Vector3(0, -(z1 - z0), 2 * rise));
        Quad(c0, r0, r1, c1, roof * 0.8f, new Vector3(0, -(z1 - z0), -2 * rise));
    }

    /// <summary>Flat disc facing up (or down).</summary>
    public void Disc(Vector3 center, float r, Color col, int sides = 16, bool up = true)
    {
        for (int i = 0; i < sides; i++)
        {
            float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
            Tri(center, center + new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)) * r, center + new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)) * r,
                col, up ? Vector3.up : Vector3.down);
        }
    }

    /// <summary>Surface of revolution round a vertical axis: a funnel bowl, a tub, a cupola.</summary>
    public void Lathe(Vector3 center, float[] radius, float[] height, Color col, int sides = 24, bool inward = true)
    {
        for (int k = 0; k < radius.Length - 1; k++)
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                Vector3 p00 = center + d0 * radius[k] + Vector3.up * height[k], p01 = center + d1 * radius[k] + Vector3.up * height[k];
                Vector3 p10 = center + d0 * radius[k + 1] + Vector3.up * height[k + 1], p11 = center + d1 * radius[k + 1] + Vector3.up * height[k + 1];
                Vector3 outN = (d0 + d1) * 0.5f;
                Quad(p00, p10, p11, p01, col, inward ? -outN + Vector3.up * 0.3f : outN);
            }
    }

    /// <summary>A tube (or an open trough when arc &lt; 1) round a path. sides faces, arc = fraction of the
    /// circle kept, centred on the bottom. Uses parallel transport so the tube never twists.</summary>
    /// <summary>A round pipe from a to b, faced outward (ducts, poles at an angle).</summary>
    public void Pipe(Vector3 a, Vector3 b, float r, Color col, int sides = 12)
    {
        Vector3 ax = (b - a).normalized;
        Vector3 s = Vector3.Cross(ax, Mathf.Abs(ax.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
        Vector3 u = Vector3.Cross(s, ax);
        for (int k = 0; k < sides; k++)
        {
            float a0 = k * Mathf.PI * 2f / sides, a1 = (k + 1) * Mathf.PI * 2f / sides;
            Vector3 d0 = s * Mathf.Cos(a0) + u * Mathf.Sin(a0), d1 = s * Mathf.Cos(a1) + u * Mathf.Sin(a1);
            Quad(a + d0 * r, b + d0 * r, b + d1 * r, a + d1 * r, col, d0 + d1);
        }
    }

    public void Tube(Vector3[] path, float r, Color col, int sides = 12, float arc = 1f, Color? stripe = null)
    {
        if (path.Length < 2) return;
        int ringN = sides + 1;
        var rings = new Vector3[path.Length * ringN];
        var norms = new Vector3[path.Length * ringN];
        Vector3 side = Vector3.zero;
        for (int i = 0; i < path.Length; i++)
        {
            Vector3 tan = (path[Mathf.Min(i + 1, path.Length - 1)] - path[Mathf.Max(i - 1, 0)]).normalized;
            Vector3 s = Vector3.Cross(Vector3.up, tan);
            if (s.sqrMagnitude < 0.0001f) s = side; else s.Normalize();
            if (i > 0 && Vector3.Dot(s, side) < 0f) s = -s;
            side = s;
            Vector3 upv = Vector3.Cross(tan, s).normalized;
            for (int k = 0; k < ringN; k++)
            {
                // angle 0 = bottom of the tube; arc spreads round both sides from there
                float a = (k / (float)sides - 0.5f) * arc * Mathf.PI * 2f;
                Vector3 dir = s * Mathf.Sin(a) - upv * Mathf.Cos(a);
                rings[i * ringN + k] = path[i] + dir * r;
                norms[i * ringN + k] = -dir;   // the inside is what riders see
            }
        }
        for (int i = 0; i < path.Length - 1; i++)
            for (int k = 0; k < sides; k++)
            {
                int a = i * ringN + k, b = a + 1, d = a + ringN, e = d + 1;
                Color cl = stripe.HasValue && ((i / 6) % 2 == 1) ? stripe.Value : col;
                int vi = v.Count;
                v.Add(rings[a]); v.Add(rings[b]); v.Add(rings[e]); v.Add(rings[d]);
                n.Add(norms[a]); n.Add(norms[b]); n.Add(norms[e]); n.Add(norms[d]);
                for (int q = 0; q < 4; q++) c.Add(cl);
                t.Add(vi); t.Add(vi + 1); t.Add(vi + 2);
                t.Add(vi); t.Add(vi + 2); t.Add(vi + 3);
            }
    }

    /// <param name="flatSurface">For a horizontal surface such as water: adds world-space UVs and tangents
    /// pointing east, which normal-mapped water shaders need.</param>
    public Mesh ToMesh(string name, bool flatSurface = false)
    {
        var m = new Mesh { name = name };
        if (v.Count > 65000) m.indexFormat = IndexFormat.UInt32;
        m.SetVertices(v);
        m.SetNormals(n);
        m.SetColors(c);
        if (flatSurface)
        {
            var uv = new List<Vector2>(v.Count);
            var tan = new List<Vector4>(v.Count);
            foreach (var p in v) { uv.Add(new Vector2(p.x, p.z)); tan.Add(new Vector4(1f, 0f, 0f, -1f)); }
            m.SetUVs(0, uv);
            m.SetTangents(tan);
        }
        m.SetTriangles(t, 0);
        m.RecalculateBounds();
        return m;
    }
}
#endif
