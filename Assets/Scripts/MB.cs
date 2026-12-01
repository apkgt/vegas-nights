using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Small mesh builder. Quads are given as BL, TL, TR, BR seen from the visible side (Unity clockwise winding).
public class MB
{
    public readonly List<Vector3> v = new List<Vector3>();
    public readonly List<Vector3> n = new List<Vector3>();
    public readonly List<Vector2> uv = new List<Vector2>();
    public readonly List<int> t = new List<int>();
    public int Count => v.Count;
    // A quad whose two corners meet (the pointed end of a ramp's side) has no normal at that corner: a zero normal shades to
    // NaN, which showed up as black blocks in every reflection of it.
    static Vector3 N(Vector3 x) => x.sqrMagnitude > 1e-12f ? x.normalized : Vector3.zero;

    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
    {
        int i = v.Count; Vector3 nn = N(Vector3.Cross(b - a, d - a)); if (nn == Vector3.zero) nn = N(Vector3.Cross(c - b, a - b)); if (nn == Vector3.zero) nn = N(Vector3.Cross(d - c, b - c)); if (nn == Vector3.zero) nn = N(Vector3.Cross(a - d, c - d)); if (nn == Vector3.zero) return;
        v.Add(a); v.Add(b); v.Add(c); v.Add(d); n.Add(nn); n.Add(nn); n.Add(nn); n.Add(nn);
        uv.Add(ua); uv.Add(ub); uv.Add(uc); uv.Add(ud);
        t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3);
    }
    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d) => Quad(a, b, c, d, new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0));
    public void TriUV(Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc)
    {
        int i = v.Count; Vector3 nn = N(Vector3.Cross(b - a, c - a)); if (nn == Vector3.zero) return;
        v.Add(a); v.Add(b); v.Add(c); n.Add(nn); n.Add(nn); n.Add(nn); uv.Add(ua); uv.Add(ub); uv.Add(uc);
        t.Add(i); t.Add(i + 1); t.Add(i + 2);
    }
    public void Tri(Vector3 a, Vector3 b, Vector3 c)
    {
        int i = v.Count; Vector3 nn = N(Vector3.Cross(b - a, c - a)); if (nn == Vector3.zero) return;
        v.Add(a); v.Add(b); v.Add(c); n.Add(nn); n.Add(nn); n.Add(nn);
        uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(.5f, 1)); uv.Add(new Vector2(1, 0));
        t.Add(i); t.Add(i + 1); t.Add(i + 2);
    }

    public void Flat(float cx, float cz, float sx, float sz, float y, float uvs = 1f)
    {
        float x0 = cx - sx / 2, x1 = cx + sx / 2, z0 = cz - sz / 2, z1 = cz + sz / 2;
        Quad(new Vector3(x0, y, z0), new Vector3(x0, y, z1), new Vector3(x1, y, z1), new Vector3(x1, y, z0),
            new Vector2(x0 * uvs, z0 * uvs), new Vector2(x0 * uvs, z1 * uvs), new Vector2(x1 * uvs, z1 * uvs), new Vector2(x1 * uvs, z0 * uvs));
    }

    public void Box(Vector3 mn, Vector3 mx, float uvs = .25f, bool top = true, bool bottom = false)
    {
        float x0 = mn.x, y0 = mn.y, z0 = mn.z, x1 = mx.x, y1 = mx.y, z1 = mx.z;
        Quad(new Vector3(x1, y0, z0), new Vector3(x1, y1, z0), new Vector3(x1, y1, z1), new Vector3(x1, y0, z1), new Vector2(z0 * uvs, y0 * uvs), new Vector2(z0 * uvs, y1 * uvs), new Vector2(z1 * uvs, y1 * uvs), new Vector2(z1 * uvs, y0 * uvs));
        Quad(new Vector3(x0, y0, z1), new Vector3(x0, y1, z1), new Vector3(x0, y1, z0), new Vector3(x0, y0, z0), new Vector2(-z1 * uvs, y0 * uvs), new Vector2(-z1 * uvs, y1 * uvs), new Vector2(-z0 * uvs, y1 * uvs), new Vector2(-z0 * uvs, y0 * uvs));
        Quad(new Vector3(x1, y0, z1), new Vector3(x1, y1, z1), new Vector3(x0, y1, z1), new Vector3(x0, y0, z1), new Vector2(-x1 * uvs, y0 * uvs), new Vector2(-x1 * uvs, y1 * uvs), new Vector2(-x0 * uvs, y1 * uvs), new Vector2(-x0 * uvs, y0 * uvs));
        Quad(new Vector3(x0, y0, z0), new Vector3(x0, y1, z0), new Vector3(x1, y1, z0), new Vector3(x1, y0, z0), new Vector2(x0 * uvs, y0 * uvs), new Vector2(x0 * uvs, y1 * uvs), new Vector2(x1 * uvs, y1 * uvs), new Vector2(x1 * uvs, y0 * uvs));
        if (top) Quad(new Vector3(x0, y1, z0), new Vector3(x0, y1, z1), new Vector3(x1, y1, z1), new Vector3(x1, y1, z0), new Vector2(x0 * uvs, z0 * uvs), new Vector2(x0 * uvs, z1 * uvs), new Vector2(x1 * uvs, z1 * uvs), new Vector2(x1 * uvs, z0 * uvs));
        if (bottom) Quad(new Vector3(x1, y0, z0), new Vector3(x1, y0, z1), new Vector3(x0, y0, z1), new Vector3(x0, y0, z0));
    }
    public void BoxC(Vector3 c, Vector3 size, float uvs = .25f, bool top = true, bool bottom = false) => Box(c - size / 2, c + size / 2, uvs, top, bottom);

    // Oriented box (for rotated details)
    public void BoxR(Vector3 c, Vector3 size, Quaternion q)
    {
        Vector3 h = size / 2;
        Vector3 P(float x, float y, float z) => c + q * new Vector3(x * h.x, y * h.y, z * h.z);
        Quad(P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1)); Quad(P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), P(-1, -1, -1));
        Quad(P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), P(-1, -1, 1)); Quad(P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), P(1, -1, -1));
        Quad(P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1)); Quad(P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), P(-1, -1, -1));
    }

    // Building box whose side UVs map to the 8x8-bay facade atlas (32 m x 28.8 m per tile)
    public void FacadeBox(float cx, float y0, float cz, float w, float h, float d, float ou, float ov)
    {
        float x0 = cx - w / 2, x1 = cx + w / 2, z0 = cz - d / 2, z1 = cz + d / 2, y1 = y0 + h;
        Vector2 U(float lu, float lv, float fw) => new Vector2(ou + lu * fw / 32f, ov + lv * h / 28.8f);
        Quad(new Vector3(x1, y0, z0), new Vector3(x1, y1, z0), new Vector3(x1, y1, z1), new Vector3(x1, y0, z1), U(0, 0, d), U(0, 1, d), U(1, 1, d), U(1, 0, d));
        Quad(new Vector3(x0, y0, z1), new Vector3(x0, y1, z1), new Vector3(x0, y1, z0), new Vector3(x0, y0, z0), U(0, 0, d), U(0, 1, d), U(1, 1, d), U(1, 0, d));
        Quad(new Vector3(x1, y0, z1), new Vector3(x1, y1, z1), new Vector3(x0, y1, z1), new Vector3(x0, y0, z1), U(0, 0, w), U(0, 1, w), U(1, 1, w), U(1, 0, w));
        Quad(new Vector3(x0, y0, z0), new Vector3(x0, y1, z0), new Vector3(x1, y1, z0), new Vector3(x1, y0, z0), U(0, 0, w), U(0, 1, w), U(1, 1, w), U(1, 0, w));
        var r = new Vector2(.002f, .002f);
        Quad(new Vector3(x0, y1, z0), new Vector3(x0, y1, z1), new Vector3(x1, y1, z1), new Vector3(x1, y1, z0), r, r, r, r);
    }

    // Cylinder / frustum along +Y from base centre c
    public void Cyl(Vector3 c, float r0, float r1, float h, int seg, bool capTop = true, bool outside = true)
    {
        int s0 = v.Count; float slope = (r0 - r1) / Mathf.Max(h, .001f);
        for (int i = 0; i <= seg; i++)
        {
            float a = i * Mathf.PI * 2 / seg; var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            var nn = (dir + Vector3.up * slope).normalized; if (!outside) nn = -nn;
            v.Add(c + dir * r0); v.Add(c + dir * r1 + Vector3.up * h); n.Add(nn); n.Add(nn);
            uv.Add(new Vector2(i / (float)seg, 0)); uv.Add(new Vector2(i / (float)seg, h));
        }
        for (int i = 0; i < seg; i++)
        {
            int a = s0 + i * 2;
            if (outside) { t.Add(a); t.Add(a + 1); t.Add(a + 3); t.Add(a); t.Add(a + 3); t.Add(a + 2); }
            else { t.Add(a); t.Add(a + 3); t.Add(a + 1); t.Add(a); t.Add(a + 2); t.Add(a + 3); }
        }
        if (capTop && r1 > 0)
        {
            int ci = v.Count; v.Add(c + Vector3.up * h); n.Add(Vector3.up); uv.Add(Vector2.zero);
            int r0i = v.Count;
            for (int i = 0; i <= seg; i++) { float a = i * Mathf.PI * 2 / seg; v.Add(c + new Vector3(Mathf.Cos(a) * r1, h, Mathf.Sin(a) * r1)); n.Add(Vector3.up); uv.Add(Vector2.zero); }
            for (int i = 0; i < seg; i++) { t.Add(ci); t.Add(r0i + i + 1); t.Add(r0i + i); }
        }
    }

    // Ring of oriented boxes approximating a torus in the plane spanned by axes u,w around centre
    public void Ring(Vector3 c, Vector3 u, Vector3 w, float R, float thick, int seg)
    {
        for (int i = 0; i < seg; i++)
        {
            float a0 = i * Mathf.PI * 2 / seg, a1 = (i + 1) * Mathf.PI * 2 / seg, am = (a0 + a1) / 2;
            Vector3 p = c + (u * Mathf.Cos(am) + w * Mathf.Sin(am)) * R;
            Vector3 tan = (-u * Mathf.Sin(am) + w * Mathf.Cos(am));
            float len = 2 * R * Mathf.Sin((a1 - a0) / 2) + thick * .5f;
            BoxR(p, new Vector3(thick, thick, len), Quaternion.LookRotation(tan, Vector3.Cross(u, w)));
        }
    }

    public Mesh ToMesh(string name, bool recalcNormals = false)
    {
        var m = new Mesh { name = name, indexFormat = v.Count > 60000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
        if (recalcNormals) m.RecalculateNormals();
        m.RecalculateBounds(); m.RecalculateTangents();
        return m;
    }
    public GameObject Build(string name, Material mat, Transform parent, bool shadows = true, bool recalcNormals = false)
    {
        var go = new GameObject(name); go.transform.SetParent(parent, false);
        if (v.Count == 0) return go;
        go.AddComponent<MeshFilter>().sharedMesh = ToMesh(name, recalcNormals);
        var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
        r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        return go;
    }
}
