using UnityEngine;

// The Sphere next to the Venetian: a 157 m LED globe. Its skin is an equirectangular texture redrawn ~12 times a
// second (only while it is on screen) with a rotating programme: a giant eyeball that looks around and blinks, an emoji
// face, the moon, plasma and the turning Earth. Bright at night, softer by day.
public class SphereLED : MonoBehaviour
{
    public static SphereLED I;
    public void Show(int mode) { t = mode * 14f + 3f; lastMode = -1; Draw(); }     // jump to a programme (used by the screenshot test)
    const int W = 256, H = 128;
    Texture2D tex; Color32[] px; Vector3[] dir; Material mat; MeshRenderer rend; float t, frameT; Vector3 front; int lastMode = -1;

    public static SphereLED Build(Vector3 centre, float radius, Transform parent, Vector3 facing)
    {
        var go = new GameObject("Sphere LED"); go.transform.SetParent(parent, false); go.transform.position = centre;
        var mesh = new Mesh { name = "sphere", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        int nu = 128, nv = 64; var v = new Vector3[(nu + 1) * (nv + 1)]; var n = new Vector3[v.Length]; var uv = new Vector2[v.Length];
        for (int j = 0; j <= nv; j++)
            for (int i = 0; i <= nu; i++)
            {
                float u = i / (float)nu, w = j / (float)nv; var d = Dir(u, w);
                int k = j * (nu + 1) + i; v[k] = d * radius; n[k] = d; uv[k] = new Vector2(u, w);
            }
        var tri = new int[nu * nv * 6]; int c = 0;
        for (int j = 0; j < nv; j++)
            for (int i = 0; i < nu; i++)
            {
                int a = j * (nu + 1) + i, b = a + 1, d2 = a + nu + 1, e = d2 + 1;
                tri[c++] = a; tri[c++] = d2; tri[c++] = b; tri[c++] = b; tri[c++] = d2; tri[c++] = e;
            }
        mesh.vertices = v; mesh.normals = n; mesh.uv = uv; mesh.triangles = tri; mesh.RecalculateBounds();
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var led = I = go.AddComponent<SphereLED>(); led.front = facing.normalized;
        led.tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "SphereLED" };
        led.px = new Color32[W * H]; led.dir = new Vector3[W * H];
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) led.dir[y * W + x] = Dir((x + .5f) / W, (y + .5f) / H);
        led.mat = Mats.Emissive(new Color(.16f, .17f, .18f), Color.white, .55f);
        led.mat.SetTexture("_EmissionMap", led.tex); led.mat.SetTexture("_BaseMap", led.tex);
        led.rend = go.AddComponent<MeshRenderer>(); led.rend.sharedMaterial = led.mat;
        go.AddComponent<SphereCollider>().radius = radius;
        led.Draw();
        return led;
    }

    static Vector3 Dir(float u, float w)
    {
        float lon = u * Mathf.PI * 2, lat = (w - .5f) * Mathf.PI;
        return new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon));
    }

    void Update()
    {
        frameT -= Time.deltaTime; if (frameT > 0) return;
        frameT = .08f; t += .08f;
        if (rend && !rend.isVisible) return;
        Draw();
    }

    // Soft step and colour blend: the sphere's texture is ~2 m per pixel, so hard thresholds would look blocky up close.
    static float Sm(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }
    static Color32 Mix(Color32 x, Color32 y, float t) => new Color32((byte)(x.r + (y.r - x.r) * t), (byte)(x.g + (y.g - x.g) * t), (byte)(x.b + (y.b - x.b) * t), 255);
    // isotropic noise on the sphere: Perlin in three planes (one plane smears into streaks), and a 3-octave sum of it
    static float N3(Vector3 p) => (Mathf.PerlinNoise(p.x + 31.7f, p.y + 11.3f) + Mathf.PerlinNoise(p.y + 73.1f, p.z + 47.9f) + Mathf.PerlinNoise(p.z + 19.4f, p.x + 87.6f)) / 3f;
    static float F3(Vector3 d, float s) => N3(d * s) * .6f + N3(d * (s * 2.3f)) * .28f + N3(d * (s * 5.1f)) * .12f;
    Color32[] moon, earth; float[] cloud;
    void BuildMoon()
    {
        moon = new Color32[W * H]; var rng = new System.Random(5); const int K = 110; var cd = new Vector3[K]; var cr = new float[K];
        for (int i = 0; i < K; i++)
        {
            float z = (float)rng.NextDouble() * 2 - 1, a = (float)rng.NextDouble() * 6.2832f, q = Mathf.Sqrt(1 - z * z);
            cd[i] = new Vector3(q * Mathf.Cos(a), z, q * Mathf.Sin(a)); cr[i] = .035f + .15f * Mathf.Pow((float)rng.NextDouble(), 4);
        }
        for (int i = 0; i < moon.Length; i++)
        {
            var d = dir[i]; float l = .74f - .30f * Sm(.49f, .55f, F3(d, 1.5f)) + (F3(d, 8f) - .5f) * .35f;       // highlands, dark maria, regolith
            for (int c = 0; c < K; c++)
            {
                float q = (d - cd[c]).magnitude / cr[c]; if (q > 1.3f) continue;
                l += q < .85f ? -.12f * (1 - q * .5f) : .14f * Mathf.Clamp01(1 - Mathf.Abs(q - 1f) / .28f);       // crater floor and bright rim
            }
            moon[i] = C(l, l * .99f, l * .97f);
        }
    }
    void BuildEarth()
    {
        earth = new Color32[W * H]; cloud = new float[W * H];
        for (int i = 0; i < earth.Length; i++)
        {
            var d = dir[i]; float land = F3(d, 1.6f), dry = F3(d + Vector3.one * 5, 3f), lat = Mathf.Abs(d.y);
            var sea = C(.03f, .16f + land * .12f, .42f + land * .3f);
            var gr = Mix(C(.16f, .38f, .13f), C(.62f, .52f, .32f), Sm(.47f, .56f, dry) * Sm(.75f, .35f, lat));
            var e = Mix(sea, gr, Sm(.505f, .53f, land));
            earth[i] = Mix(e, C(.94f, .96f, 1f), Sm(.82f, .93f, lat + (F3(d, 6f) - .5f) * .25f));
            cloud[i] = Sm(.52f, .61f, F3(d + Vector3.one * 9, 2.6f)) * .85f;
        }
    }
    static Color32 C(float r, float g, float b) => new Color32((byte)(Mathf.Clamp01(r) * 255), (byte)(Mathf.Clamp01(g) * 255), (byte)(Mathf.Clamp01(b) * 255), 255);

    void Draw()
    {
        float night = Game.I ? Game.I.night : 1f;
        mat.SetColor("_EmissionColor", Color.white * Mathf.Lerp(.9f, 1.3f, night));
        int mode = (int)(t / 14f) % 5; float tt = t;
        if (mode == 2 && lastMode == 2) return;          // the moon does not change
        lastMode = mode;
        if (mode == 2 && moon == null) BuildMoon();
        if (mode == 4 && earth == null) BuildEarth();
        int spin = (int)(tt * 5f) % W, drift = (int)(tt * 6.5f) % W;
        var right = Vector3.Cross(Vector3.up, front).normalized; var up = Vector3.Cross(front, right);
        // the eye's gaze wanders; it blinks every few seconds (lids close from top and bottom in ~0.2 s)
        var look = (front + right * Mathf.Sin(tt * .5f) * .45f + up * Mathf.Sin(tt * .31f) * .2f).normalized;
        var rL = Vector3.Cross(Vector3.up, look).normalized; var uL = Vector3.Cross(look, rL);
        float blink = Mathf.Clamp01((Mathf.Sin(tt * 1.7f) - .985f) * 66f), open = Mathf.Lerp(1.05f, 0f, blink);
        for (int i = 0; i < px.Length; i++)
        {
            var d = dir[i];
            switch (mode)
            {
                case 0: // the whole globe is an eyeball
                    {
                        if (Mathf.Abs(Vector3.Dot(d, up)) > open) { px[i] = C(.62f, .44f, .36f); break; }
                        float g = Mathf.Acos(Mathf.Clamp(Vector3.Dot(d, look), -1, 1));
                        float ang = Mathf.Atan2(Vector3.Dot(d, uL), Vector3.Dot(d, rL)), rr = Mathf.Clamp01((g - .16f) / .26f);
                        float s = .72f + .28f * Mathf.Sin(ang * 37f) * Mathf.Sin(ang * 13f + g * 20f);
                        float vein = Mathf.Max(0, Mathf.Sin(d.x * 60 + d.y * 40) * Mathf.Sin(d.z * 50) - .6f) * .9f * Mathf.Clamp01((g - 1.2f) * 2f);
                        var sclera = C(.96f, .93f - vein, .91f - vein);
                        var iris = C(Mathf.Lerp(.55f, .12f, rr) * s, .42f * s, Mathf.Lerp(.18f, .7f, rr) * s);
                        var col = Mix(sclera, iris, 1 - Sm(.40f, .44f, g));
                        col = Mix(col, C(.05f, .1f, .16f), Sm(.36f, .40f, g) * (1 - Sm(.40f, .44f, g)));     // dark limbal ring
                        px[i] = Mix(col, C(.01f, .01f, .012f), 1 - Sm(.14f, .18f, g));
                        break;
                    }
                case 1: // emoji face
                    {
                        float fx = Vector3.Dot(d, right), fy = Vector3.Dot(d, up), fz = Vector3.Dot(d, front);
                        Color32 col = C(1f, .82f, .12f);
                        if (fz > 0)
                        {
                            float ex = Mathf.Abs(fx) - .28f, ey = fy - .22f;
                            bool wink = Mathf.Sin(tt * 1.3f) > .9f && fx > 0;
                            if (!wink && ex * ex + ey * ey * .5f < .012f) col = C(.15f, .1f, .05f);
                            if (wink && Mathf.Abs(fy - .22f) < .03f && Mathf.Abs(fx - .28f) < .14f) col = C(.15f, .1f, .05f);
                            float r = Mathf.Sqrt(fx * fx + (fy + .05f) * (fy + .05f));
                            if (fy < -.05f && Mathf.Abs(r - .45f) < .045f) col = C(.15f, .1f, .05f);
                        }
                        px[i] = col; break;
                    }
                case 2: px[i] = moon[i]; break; // moon
                case 3: // plasma
                    {
                        float p = Mathf.Sin(d.x * 7 + tt * 1.4f) + Mathf.Sin(d.y * 9 - tt * 1.1f) + Mathf.Sin((d.z + d.x) * 6 + tt * .9f);
                        px[i] = C(.5f + .5f * Mathf.Sin(p * 1.5f), .5f + .5f * Mathf.Sin(p * 1.5f + 2.1f), .5f + .5f * Mathf.Sin(p * 1.5f + 4.2f)); break;
                    }
                default: // the turning Earth with drifting clouds
                    {
                        int row = i - i % W, x = i % W;
                        px[i] = Mix(earth[row + (x + spin) % W], C(1f, 1f, 1f), cloud[row + (x + drift) % W]); break;
                    }
            }
        }
        tex.SetPixels32(px); tex.Apply(false);
    }
}
