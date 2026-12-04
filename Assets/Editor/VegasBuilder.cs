using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Batch entry points:
//   Unity -batchmode -projectPath . -executeMethod VegasBuilder.Inspect -quit
//   Unity -batchmode -projectPath . -executeMethod VegasBuilder.BuildMac -quit
public static class VegasBuilder
{
    const string GEN = "Assets/Generated", SCENE = "Assets/Scenes/Vegas.unity";

    static Material Tpl(string name, string shader, System.Action<Material> setup, params string[] keywords)
    {
        Directory.CreateDirectory(GEN);
        string path = $"{GEN}/{name}.mat";
        var sh = Shader.Find(shader); if (!sh) throw new System.Exception("Shader not found: " + shader);
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); } else m.shader = sh;
        setup?.Invoke(m);
        try { BaseShaderGUI.SetMaterialKeywords(m); } catch (System.Exception e) { Debug.LogWarning("SetMaterialKeywords " + name + ": " + e.Message); }
        foreach (var k in keywords) m.EnableKeyword(k);
        EditorUtility.SetDirty(m); return m;
    }

    static GameObject Model(string n)
    {
        var go = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Models/{n}.fbx");
        if (!go) Debug.LogError("VEGAS missing model " + n); return go;
    }

    static GameObject Opt(string n) { var g = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Models/{n}.fbx"); if (!g) Debug.LogWarning("VEGAS optional model not there yet: " + n); return g; }
    static GameObject[] Folder(string f) => Directory.Exists("Assets/Models/" + f) ? Directory.GetFiles("Assets/Models/" + f, "*.fbx").OrderBy(x => x).Select(x => AssetDatabase.LoadAssetAtPath<GameObject>(x.Replace('\\', '/'))).Where(x => x).ToArray() : new GameObject[0];
    static T Fx<T>(VolumeProfile p) where T : VolumeComponent { var c = p.Add<T>(true); AssetDatabase.AddObjectToAsset(c, p); return c; }

    // Mask textures are data (linear); normal maps are imported as normal maps.
    static void PeopleTextures()
    {
        foreach (var path in Directory.GetFiles("Assets/Resources/People", "*.png"))
        {
            var p = path.Replace('\\', '/');
            var ti = AssetImporter.GetAtPath(p) as TextureImporter; if (!ti) continue;
            bool nrm = p.EndsWith("_n.png"), strands = p.EndsWith("hair_strands.png"), alien = p.Contains("human_alien");
            bool dirty = false;
            void Set<T>(T cur, T want, System.Action<T> apply) { if (!Equals(cur, want)) { apply(want); dirty = true; } }
            Set(ti.textureType, nrm ? TextureImporterType.NormalMap : TextureImporterType.Default, v => ti.textureType = v);
            Set(ti.sRGBTexture, strands || p.EndsWith("alien_d.png"), v => ti.sRGBTexture = v);
            Set(ti.alphaIsTransparency, false, v => ti.alphaIsTransparency = v);
            Set(ti.mipmapEnabled, true, v => ti.mipmapEnabled = v);
            Set(ti.textureCompression, TextureImporterCompression.CompressedHQ, v => ti.textureCompression = v);
            Set(ti.maxTextureSize, p.EndsWith("human_m_photo.png") ? 4096 : nrm || alien || p.EndsWith("_photo.png") || p.EndsWith("_m3.png") ? 2048 : 1024, v => ti.maxTextureSize = v);
            if (strands)
            {
                Set(ti.mipMapsPreserveCoverage, true, v => ti.mipMapsPreserveCoverage = v);
                Set(ti.alphaTestReferenceValue, .42f, v => ti.alphaTestReferenceValue = v);
                Set(ti.wrapMode, TextureWrapMode.Clamp, v => ti.wrapMode = v);
            }
            Set(ti.anisoLevel, 4, v => ti.anisoLevel = v);
            if (!nrm) Set(ti.alphaSource, TextureImporterAlphaSource.FromInput, v => ti.alphaSource = v);
            if (dirty) ti.SaveAndReimport();
        }
    }

    // Facade maps: albedo + emission are colour (sRGB); metal/smooth and height are data; normals are normal maps.
    // Licence plate atlas (Tools/blender_plates.py): colour, mipmapped, clamped so cells don't bleed at the border.
    static void PlateTexture()
    {
        var ti = AssetImporter.GetAtPath("Assets/Resources/Cars/plates.png") as TextureImporter; if (!ti) return;
        if (ti.sRGBTexture && ti.wrapMode == TextureWrapMode.Clamp && ti.anisoLevel == 8 && ti.textureCompression == TextureImporterCompression.CompressedHQ) return;
        ti.textureType = TextureImporterType.Default; ti.sRGBTexture = true; ti.mipmapEnabled = true; ti.wrapMode = TextureWrapMode.Clamp;
        ti.anisoLevel = 8; ti.textureCompression = TextureImporterCompression.CompressedHQ; ti.SaveAndReimport();
    }

    // Photo-scanned ground and stucco (Poly Haven CC0, packed by Tools/blender_ground.py).
    static void GroundTextures()
    {
        foreach (var path in Directory.GetFiles("Assets/Resources/Ground"))
        {
            var p = path.Replace('\\', '/'); if (!p.EndsWith(".jpg") && !p.EndsWith(".png")) continue;
            var ti = AssetImporter.GetAtPath(p) as TextureImporter; if (!ti) continue;
            bool nrm = p.EndsWith("_n.jpg"), colour = p.EndsWith("_a.jpg"), dirty = false;
            void Set<T>(T cur, T want, System.Action<T> apply) { if (!Equals(cur, want)) { apply(want); dirty = true; } }
            Set(ti.textureType, nrm ? TextureImporterType.NormalMap : TextureImporterType.Default, v => ti.textureType = v);
            Set(ti.sRGBTexture, colour, v => ti.sRGBTexture = v);
            Set(ti.alphaIsTransparency, false, v => ti.alphaIsTransparency = v);
            Set(ti.mipmapEnabled, true, v => ti.mipmapEnabled = v);
            Set(ti.mipmapFilter, TextureImporterMipFilter.KaiserFilter, v => ti.mipmapFilter = v);
            Set(ti.wrapMode, TextureWrapMode.Repeat, v => ti.wrapMode = v);
            Set(ti.anisoLevel, 12, v => ti.anisoLevel = v);
            Set(ti.maxTextureSize, 2048, v => ti.maxTextureSize = v);
            Set(ti.textureCompression, TextureImporterCompression.CompressedHQ, v => ti.textureCompression = v);
            if (dirty) ti.SaveAndReimport();
        }
    }

    static void FacadeTextures()
    {
        foreach (var path in Directory.GetFiles("Assets/Resources/Facades", "*.png"))
        {
            var p = path.Replace('\\', '/');
            var ti = AssetImporter.GetAtPath(p) as TextureImporter; if (!ti) continue;
            bool nrm = p.EndsWith("_n.png"), colour = p.EndsWith("_a.png") || p.EndsWith("_e.png") || p.Contains("interiors_") || p.EndsWith("curtains.png");
            bool dirty = false;
            void Set<T>(T cur, T want, System.Action<T> apply) { if (!Equals(cur, want)) { apply(want); dirty = true; } }
            Set(ti.textureType, nrm ? TextureImporterType.NormalMap : TextureImporterType.Default, v => ti.textureType = v);
            Set(ti.sRGBTexture, colour, v => ti.sRGBTexture = v);
            Set(ti.alphaIsTransparency, false, v => ti.alphaIsTransparency = v);
            Set(ti.mipmapEnabled, true, v => ti.mipmapEnabled = v);
            Set(ti.wrapMode, TextureWrapMode.Repeat, v => ti.wrapMode = v);
            Set(ti.anisoLevel, 8, v => ti.anisoLevel = v);
            Set(ti.textureCompression, TextureImporterCompression.CompressedHQ, v => ti.textureCompression = v);
            if (dirty) ti.SaveAndReimport();
        }
    }

    // Leaves and bark (Tools/blender_props.py): leaf cards keep their coverage in the distance.
    static void PropTextures()
    {
        if (!Directory.Exists("Assets/Resources/Props")) return;
        foreach (var path in Directory.GetFiles("Assets/Resources/Props", "*.png"))
        {
            var p = path.Replace('\\', '/'); var ti = AssetImporter.GetAtPath(p) as TextureImporter; if (!ti) continue; bool nrm = p.EndsWith("_n.png"), bark = p.Contains("bark"), dirty = false;
            void Set<T>(T cur, T want, System.Action<T> apply) { if (!Equals(cur, want)) { apply(want); dirty = true; } }
            Set(ti.textureType, nrm ? TextureImporterType.NormalMap : TextureImporterType.Default, v => ti.textureType = v); Set(ti.sRGBTexture, !nrm, v => ti.sRGBTexture = v); Set(ti.mipmapEnabled, true, v => ti.mipmapEnabled = v); Set(ti.anisoLevel, 6, v => ti.anisoLevel = v); Set(ti.textureCompression, TextureImporterCompression.CompressedHQ, v => ti.textureCompression = v); Set(ti.maxTextureSize, 1024, v => ti.maxTextureSize = v); Set(ti.wrapMode, bark ? TextureWrapMode.Repeat : TextureWrapMode.Clamp, v => ti.wrapMode = v);
            if (!bark) { Set(ti.alphaIsTransparency, true, v => ti.alphaIsTransparency = v); Set(ti.mipMapsPreserveCoverage, true, v => ti.mipMapsPreserveCoverage = v); Set(ti.alphaTestReferenceValue, .4f, v => ti.alphaTestReferenceValue = v); }
            if (dirty) ti.SaveAndReimport();
        }
    }

    // Blood, smoke, fire, bullet holes (Tools/blender_fx.py).
    static void FxTextures()
    {
        foreach (var path in Directory.GetFiles("Assets/Resources/Fx", "*.png"))
        {
            var p = path.Replace('\\', '/'); var ti = AssetImporter.GetAtPath(p) as TextureImporter; if (!ti) continue; bool nrm = p.EndsWith("_n.png"), dirty = false;
            void Set<T>(T cur, T want, System.Action<T> apply) { if (!Equals(cur, want)) { apply(want); dirty = true; } }
            Set(ti.textureType, nrm ? TextureImporterType.NormalMap : TextureImporterType.Default, v => ti.textureType = v); Set(ti.sRGBTexture, !nrm, v => ti.sRGBTexture = v); if (!nrm) Set(ti.alphaIsTransparency, true, v => ti.alphaIsTransparency = v);
            Set(ti.mipmapEnabled, true, v => ti.mipmapEnabled = v); Set(ti.wrapMode, TextureWrapMode.Clamp, v => ti.wrapMode = v); Set(ti.anisoLevel, 4, v => ti.anisoLevel = v); Set(ti.textureCompression, TextureImporterCompression.CompressedHQ, v => ti.textureCompression = v);
            if (dirty) ti.SaveAndReimport();
        }
    }
    // Transparent particle material: alpha blended or additive, fading softly where it meets a surface.
    static Material PartTpl(string name, string shader, bool additive)
    {
        return Tpl(name, shader, null).With(m =>
        {
            m.SetFloat("_Surface", 1); m.SetFloat("_Blend", additive ? 2 : 0); m.SetFloat("_ZWrite", 0); m.SetFloat("_Cull", 0); m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); m.SetFloat("_DstBlendAlpha", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha)); m.SetFloat("_Smoothness", 0); m.SetFloat("_Metallic", 0); m.SetFloat("_SpecularHighlights", 0); m.SetFloat("_EnvironmentReflections", 0); m.SetFloat("_ReceiveShadows", 1);
            m.SetFloat("_SoftParticlesEnabled", 1); m.SetFloat("_SoftParticlesNearFadeDistance", 0); m.SetFloat("_SoftParticlesFarFadeDistance", .6f); m.SetVector("_SoftParticleFadeParams", new Vector4(0, 1 / .6f, 0, 0));
            m.SetOverrideTag("RenderType", "Transparent"); m.renderQueue = (int)RenderQueue.Transparent;
            foreach (var k in new[] { "_SURFACE_TYPE_TRANSPARENT", "_SOFTPARTICLES_ON", "_SPECULARHIGHLIGHTS_OFF", "_ENVIRONMENTREFLECTIONS_OFF" }) m.EnableKeyword(k); m.DisableKeyword("_ALPHAPREMULTIPLY_ON"); m.DisableKeyword("_ALPHAMODULATE_ON"); EditorUtility.SetDirty(m);
        });
    }
    // the city ray tracer
    static void RaysFeature(UniversalRendererData rd)
    {
        foreach (var f in rd.rendererFeatures) if (f is CityRaysFeature) return; var d = ScriptableObject.CreateInstance<CityRaysFeature>(); d.name = "City rays"; AssetDatabase.AddObjectToAsset(d, rd); AssetDatabase.SaveAssets(); AssetDatabase.TryGetGUIDAndLocalFileIdentifier(d, out string _, out long id);
        var so = new SerializedObject(rd); var list = so.FindProperty("m_RendererFeatures"); var map = so.FindProperty("m_RendererFeatureMap"); list.arraySize++; list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = d; map.arraySize++; map.GetArrayElementAtIndex(map.arraySize - 1).longValue = id; so.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(rd); AssetDatabase.SaveAssets(); Debug.Log("VEGAS city rays feature added");
    }
    static Material With(this Material m, System.Action<Material> f) { f(m); return m; }
    // Decals (blood, bullet holes, scorch marks) need the renderer feature in the pipeline's renderer.
    static void DecalFeature(UniversalRendererData rd)
    {
        foreach (var f in rd.rendererFeatures) if (f is DecalRendererFeature) return;
        var d = ScriptableObject.CreateInstance<DecalRendererFeature>(); d.name = "Decals"; AssetDatabase.AddObjectToAsset(d, rd); AssetDatabase.SaveAssets();
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(d, out string _, out long id);
        var so = new SerializedObject(rd); var list = so.FindProperty("m_RendererFeatures"); var map = so.FindProperty("m_RendererFeatureMap");
        list.arraySize++; list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = d; map.arraySize++; map.GetArrayElementAtIndex(map.arraySize - 1).longValue = id; so.ApplyModifiedPropertiesWithoutUndo();
        var ds = new SerializedObject(d); var tech = ds.FindProperty("m_Settings.technique"); if (tech != null) { for (int i = 0; i < tech.enumNames.Length; i++) if (tech.enumNames[i] == "ScreenSpace") tech.enumValueIndex = i; } var dist = ds.FindProperty("m_Settings.maxDrawDistance"); if (dist != null) dist.floatValue = 120; ds.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(rd); EditorUtility.SetDirty(d); AssetDatabase.SaveAssets(); Debug.Log("VEGAS decal feature added, technique " + (tech != null ? tech.enumNames[tech.enumValueIndex] : "?"));
    }

    [MenuItem("Vegas/Build Scene")]
    public static void BuildScene()
    {
        AssetDatabase.Refresh();
        PeopleTextures();
        FacadeTextures();
        PlateTexture();
        GroundTextures();
        FxTextures(); PropTextures();
        Directory.CreateDirectory("Assets/Scenes"); Directory.CreateDirectory(GEN);
        const string LIT = "Universal Render Pipeline/Lit";
        var tLit = Tpl("T_Lit", LIT, m => m.SetFloat("_Smoothness", .3f));
        var tLitN = Tpl("T_LitNormal", LIT, m => m.SetFloat("_Smoothness", .2f), "_NORMALMAP");
        var tEm = Tpl("T_LitEmissive", LIT, m => { m.SetColor("_EmissionColor", Color.white); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; }, "_EMISSION");
        var tFac = Tpl("T_Facade", LIT, m => { m.SetColor("_EmissionColor", Color.white); m.SetFloat("_Metallic", 1); m.SetFloat("_Smoothness", 1); }, "_EMISSION", "_METALLICSPECGLOSSMAP");
        var tFac2 = Tpl("T_Facade2", "Vegas/Facade", m => { m.SetColor("_EmissionColor", Color.white); m.SetFloat("_Metallic", 1); m.SetFloat("_Smoothness", 1); m.SetFloat("_Parallax", .03f); },
                        "_EMISSION", "_METALLICSPECGLOSSMAP", "_NORMALMAP", "_PARALLAXMAP", "_DETAIL_MULX2");
        var tGround = Tpl("T_Ground", LIT, m => { m.SetFloat("_Metallic", 1); m.SetFloat("_Smoothness", 1); m.SetFloat("_OcclusionStrength", 1); m.SetColor("_EmissionColor", Color.white); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; },
                          "_NORMALMAP", "_METALLICSPECGLOSSMAP", "_OCCLUSIONMAP", "_DETAIL_MULX2", "_EMISSION");
        var tGlass = Tpl("T_Glass", LIT, m => { m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0); m.SetColor("_BaseColor", new Color(.1f, .12f, .14f, .5f)); m.SetFloat("_Smoothness", .96f); m.SetFloat("_Metallic", .1f); });
        var tDouble = Tpl("T_LitDouble", LIT, m => { m.SetFloat("_Cull", 0); m.SetFloat("_Smoothness", .25f); });
        var tKit = Tpl("T_Kit", "Vegas/Kit", m => { m.SetColor("_EmissionColor", Color.white); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; m.enableInstancing = true; });
        var tLeaf = Tpl("T_Leaf", "Vegas/Leaf", m => { m.SetFloat("_AlphaToMask", 1); m.SetFloat("_AlphaClip", 1); m.SetFloat("_Cutoff", .4f); m.SetFloat("_Cull", 0); m.SetFloat("_Smoothness", .32f); m.enableInstancing = true; }, "_ALPHATEST_ON");
        var tBark = Tpl("T_Bark", "Vegas/Leaf", m => { m.SetFloat("_AlphaClip", 0); m.SetFloat("_Cull", 2); m.SetFloat("_Smoothness", .2f); m.enableInstancing = true; }); tBark.DisableKeyword("_ALPHATEST_ON");
        tLit.enableInstancing = false; tEm.enableInstancing = false; tGlass.enableInstancing = false;
        // clear glass of the shop fronts: the kit shader in premultiplied blending, so reflections stay at full strength
        var tKitGlass = Tpl("T_KitGlass", "Vegas/Kit", m => { m.SetFloat("_Surface", 1); m.SetFloat("_SrcBlend", 1); m.SetFloat("_DstBlend", 10); m.SetFloat("_SrcBlendAlpha", 1); m.SetFloat("_DstBlendAlpha", 10); m.SetFloat("_ZWrite", 0); m.SetColor("_EmissionColor", Color.black); m.SetOverrideTag("RenderType", "Transparent"); m.enableInstancing = true; }); tKitGlass.SetFloat("_SrcBlend", 1); tKitGlass.SetFloat("_DstBlend", 10); tKitGlass.SetFloat("_ZWrite", 0); tKitGlass.renderQueue = 3000; tKitGlass.SetVector("_SpecColor", new Vector4(0, 0, 0, 1)); EditorUtility.SetDirty(tKitGlass);
        var tPaint = Tpl("T_Paint", "Vegas/CarPaint", m => { m.SetFloat("_ClearCoat", 1); m.SetFloat("_ClearCoatMask", 1); m.SetFloat("_ClearCoatSmoothness", .96f); m.SetFloat("_Smoothness", .6f); m.SetFloat("_Metallic", .55f); m.SetVector("_SpecColor", new Vector4(.9f, .35f, .25f, 0)); }, "_CLEARCOAT");
        var tUnlit = Tpl("T_Unlit", "Universal Render Pipeline/Unlit", null);
        var tPerson = Tpl("T_Person", "Vegas/Person", m => { m.SetFloat("_Smoothness", 1f); m.SetFloat("_SmoothnessTextureChannel", 1); m.SetFloat("_Metallic", 0); m.SetFloat("_OcclusionStrength", 1); },
                          "_NORMALMAP", "_OCCLUSIONMAP", "_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
        var csh = Shader.Find("Hidden/Vegas/PeopleCompose"); if (!csh) throw new System.Exception("PeopleCompose shader missing");
        var mComp = AssetDatabase.LoadAssetAtPath<Material>($"{GEN}/M_PeopleCompose.mat");
        if (!mComp) { mComp = new Material(csh); AssetDatabase.CreateAsset(mComp, $"{GEN}/M_PeopleCompose.mat"); } else mComp.shader = csh;
        EditorUtility.SetDirty(mComp);
        var wsh = Shader.Find("Vegas/Water"); if (!wsh) throw new System.Exception("Water shader missing");
        var mWater = AssetDatabase.LoadAssetAtPath<Material>($"{GEN}/M_Water.mat");
        if (!mWater) { mWater = new Material(wsh); AssetDatabase.CreateAsset(mWater, $"{GEN}/M_Water.mat"); } else mWater.shader = wsh;
        EditorUtility.SetDirty(mWater);
        Material Own(string name, string shader)
        {
            var sh = Shader.Find(shader); if (!sh) throw new System.Exception("Shader missing: " + shader);
            var m = AssetDatabase.LoadAssetAtPath<Material>($"{GEN}/{name}.mat"); if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, $"{GEN}/{name}.mat"); } else m.shader = sh;
            EditorUtility.SetDirty(m); return m;
        }
        Material mIsland = Own("M_Island", "Vegas/Island"), mLiquid = Own("M_Liquid", "Vegas/Liquid"), mScreen = Own("M_Screen", "Vegas/PrivacyScreen"), mJet = Own("M_Jet", "Vegas/Jet"), mSky = Own("M_Sky", "Vegas/Sky"), mSkyLut = Own("M_SkyLut", "Hidden/Vegas/SkyLut"), mKitBake = Own("M_KitBake", "Hidden/Vegas/KitBake");
        var tHair = Tpl("T_Hair", "Vegas/Hair", m => { m.SetFloat("_AlphaToMask", 1); m.SetVector("_SpecColor", new Vector4(1, .22f, .5f, 0)); m.SetFloat("_AlphaClip", 1); m.SetFloat("_Cutoff", .42f); m.SetFloat("_Cull", 0); m.SetFloat("_Smoothness", .42f); m.SetFloat("_Metallic", 0); },
                        "_ALPHATEST_ON");
        var tAdd = Tpl("T_Additive", "Universal Render Pipeline/Unlit", m => { m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 2); m.SetColor("_BaseColor", new Color(1, 1, 1, .3f)); });
        Material tPL = PartTpl("T_PartLit", "Universal Render Pipeline/Particles/Lit", false), tPA = PartTpl("T_PartAdd", "Universal Render Pipeline/Particles/Unlit", true), tPU = PartTpl("T_PartAlpha", "Universal Render Pipeline/Particles/Unlit", false);
        var dsh = AssetDatabase.LoadAssetAtPath<Shader>("Packages/com.unity.render-pipelines.universal/Shaders/Decal.shadergraph"); if (!dsh) throw new System.Exception("Decal shader missing");
        var mDecal = AssetDatabase.LoadAssetAtPath<Material>($"{GEN}/M_Decal.mat"); if (!mDecal) { mDecal = new Material(dsh); AssetDatabase.CreateAsset(mDecal, $"{GEN}/M_Decal.mat"); } else mDecal.shader = dsh; mDecal.enableInstancing = true; EditorUtility.SetDirty(mDecal);
        var skyPath = $"{GEN}/Sky.mat"; var sky = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
        if (!sky) { sky = new Material(Shader.Find("Skybox/Procedural")); AssetDatabase.CreateAsset(sky, skyPath); }
        sky.SetFloat("_SunDisk", 2); sky.SetFloat("_SunSize", .035f); sky.SetFloat("_SunSizeConvergence", 6); sky.SetFloat("_AtmosphereThickness", .9f);
        sky.SetColor("_SkyTint", new Color(.42f, .47f, .6f)); sky.SetColor("_GroundColor", new Color(.42f, .36f, .3f)); sky.SetFloat("_Exposure", 1.2f); EditorUtility.SetDirty(sky);

        var profPath = $"{GEN}/PostFX.asset";
        AssetDatabase.DeleteAsset(profPath);
        var prof = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(prof, profPath);
        var tone = Fx<Tonemapping>(prof); tone.mode.Override(TonemappingMode.ACES);
        var bloom = Fx<Bloom>(prof); bloom.intensity.Override(.5f); bloom.threshold.Override(1f); bloom.scatter.Override(.68f); bloom.highQualityFiltering.Override(true);
        var ca = Fx<ColorAdjustments>(prof); ca.postExposure.Override(0); ca.contrast.Override(14); ca.saturation.Override(10);
        var wb = Fx<WhiteBalance>(prof); wb.temperature.Override(6);
        var vig = Fx<Vignette>(prof); vig.intensity.Override(.24f); vig.smoothness.Override(.5f);
        var grain = Fx<FilmGrain>(prof); grain.type.Override(FilmGrainLookup.Thin1); grain.intensity.Override(.12f);
        var mb = Fx<MotionBlur>(prof); mb.intensity.Override(.16f); mb.quality.Override(MotionBlurQuality.Medium);
        var chroma = Fx<ChromaticAberration>(prof); chroma.intensity.Override(.06f);
        EditorUtility.SetDirty(prof);

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var sunGo = new GameObject("Sun"); var sun = sunGo.AddComponent<Light>(); sun.type = LightType.Directional; sun.shadows = LightShadows.Soft; sun.intensity = 2.2f;
        sun.shadowNormalBias = .4f; sun.shadowBias = .05f; sunGo.transform.rotation = Quaternion.Euler(25, -60, 0);
        RenderSettings.sun = sun; RenderSettings.skybox = sky; RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogDensity = .00009f;
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
        var camGo = new GameObject("Main Camera"); camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>(); cam.nearClipPlane = .15f; cam.farClipPlane = 30000; cam.fieldOfView = 60; cam.clearFlags = CameraClearFlags.Skybox; cam.allowHDR = true;
        camGo.AddComponent<AudioListener>();
        var cd = camGo.AddComponent<UniversalAdditionalCameraData>(); cd.renderPostProcessing = true; cd.renderShadows = true; cd.antialiasing = AntialiasingMode.None;
        camGo.AddComponent<CameraRig>();
        var vol = new GameObject("Post FX").AddComponent<Volume>(); vol.isGlobal = true; vol.sharedProfile = prof;
        var g = new GameObject("Game").AddComponent<Game>();
        g.carSedan = Model("car_sedan"); g.carSport = Model("car_sport"); g.carSuv = Model("car_suv"); g.carPolice = Model("car_police"); g.carTaxi = Model("car_taxi");
        g.humans = new[] { Model("human_m"), Model("human_m2"), Model("human_f"), Model("human_f2") }; g.palm = Model("palm"); g.lamp = Model("lamp"); g.cactus = Model("cactus");
        g.tKit = tKit; g.tKitGlass = tKitGlass; g.mKitBake = mKitBake; g.tLeaf = tLeaf; g.tBark = tBark; g.kitModels = Folder("kit"); g.propModels = Folder("props"); g.tPerson = tPerson; g.mCompose = mComp; g.tFacade2 = tFac2; g.tGround = tGround; g.mSky = mSky; g.mSkyLut = mSkyLut; g.mJet = mJet; g.mIsland = mIsland; g.mLiquid = mLiquid; g.mScreen = mScreen; g.mWater = mWater; g.tHair = tHair;
        g.tLit = tLit; g.tLitNormal = tLitN; g.tLitEmissive = tEm; g.tFacade = tFac; g.tGlass = tGlass; g.tLitDouble = tDouble; g.tPaint = tPaint; g.tUnlit = tUnlit; g.tAdditive = tAdd;
        g.sun = sun; g.volume = vol; g.cam = cam;
        g.tPartLit = tPL; g.tPartAdd = tPA; g.tPartAlpha = tPU; g.mDecal = mDecal;
        g.weaponModels = new[] { "wpn_pistol", "wpn_smg", "wpn_shotgun", "wpn_rifle", "wpn_launcher", "wpn_grenade", "prop_shell", "prop_rocket", "wpn_plasma" }.Concat(Directory.GetFiles("Assets/Models", "wpn_*.fbx").Select(x => Path.GetFileNameWithoutExtension(x)).Where(x => !new[] { "wpn_pistol", "wpn_smg", "wpn_shotgun", "wpn_rifle", "wpn_launcher", "wpn_grenade", "wpn_plasma" }.Contains(x)).OrderBy(x => x)).Select(Model).Where(x => x).ToArray();
        g.carRoadster = Model("car_roadster"); g.carAmbulance = Opt("car_ambulance"); g.carFireTruck = Opt("car_firetruck"); g.alienModel = Opt("human_alien"); g.ufoScout = Opt("ufo_scout"); g.ufoMother = Opt("ufo_mother"); g.carPickup = Model("car_pickup"); g.heliPolice = Model("heli_police"); g.heliMilitary = Model("heli_military"); g.tankModel = Model("tank"); g.truckMilitary = Model("truck_military");
        var rd = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/PC_Renderer.asset");
        if (rd) { DecalFeature(rd); RaysFeature(rd); } g.rays = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Shaders/CityRays.compute"); if (!g.rays) throw new System.Exception("CityRays.compute missing");
        if (rd) foreach (var f in rd.rendererFeatures) if (f is ScreenSpaceAmbientOcclusion) g.ssao = f;
        if (!g.ssao) Debug.LogWarning("VEGAS no SSAO feature found");
        EditorSceneManager.SaveScene(scene, SCENE);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(SCENE, true) };
        PlayerSettings.productName = "Vegas Nights"; PlayerSettings.companyName = "Vegas Nights Studio";
        PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Standalone, "com.vegasnights.game");
        PlayerSettings.defaultScreenWidth = 1600; PlayerSettings.defaultScreenHeight = 900; PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.resizableWindow = true; PlayerSettings.runInBackground = true; PlayerSettings.colorSpace = ColorSpace.Linear;
        QualitySettings.vSyncCount = 1;
        AssetDatabase.SaveAssets();
        Debug.Log("VEGAS_SCENE_OK");
    }

    [MenuItem("Vegas/Build Mac App")]
    public static void BuildMac()
    {
        BuildScene();
        // -buildOut <path>: build somewhere else (a test build, so a copy that is being played is never touched). Test builds
        // get their own identifier, which keeps their saved window size and settings apart from the player's.
        string outPath = "Builds/Vegas Nights.app"; var av = System.Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < av.Length; i++) if (av[i] == "-buildOut") outPath = av[i + 1];
        bool test = outPath != "Builds/Vegas Nights.app";
        PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Standalone, test ? "com.vegasnights.game.test" : "com.vegasnights.game");
        var opts = new BuildPlayerOptions { scenes = new[] { SCENE }, locationPathName = Path.GetFullPath(outPath), target = BuildTarget.StandaloneOSX, options = BuildOptions.None };
        var r = BuildPipeline.BuildPlayer(opts);
        Debug.Log($"VEGAS_BUILD {r.summary.result} size={r.summary.totalSize} errors={r.summary.totalErrors} time={r.summary.totalTime}");
        if (Application.isBatchMode) EditorApplication.Exit(r.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1);
    }

    [MenuItem("Vegas/Build Windows")]
    public static void BuildWindows()
    {
        BuildScene(); PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Standalone, "com.vegasnights.game"); PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
        var opts = new BuildPlayerOptions { scenes = new[] { SCENE }, locationPathName = Path.GetFullPath("Builds/Windows/Vegas Nights/Vegas Nights.exe"), target = BuildTarget.StandaloneWindows64, targetGroup = BuildTargetGroup.Standalone, options = BuildOptions.None };
        var r = BuildPipeline.BuildPlayer(opts); Debug.Log($"VEGAS_WIN {r.summary.result} size={r.summary.totalSize} errors={r.summary.totalErrors} time={r.summary.totalTime}");
        if (Application.isBatchMode) EditorApplication.Exit(r.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1);
    }

    [MenuItem("Vegas/Inspect Car Roofs")]
    public static void InspectRoofs()
    {
        AssetDatabase.Refresh();
        foreach (var n in new[] { "car_sedan", "car_sport" })
        {
            var go = Model(n); if (!go) continue;
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.name != "Body") continue;
                var m = mf.sharedMesh; var v = m.vertices; var r = mf.GetComponent<MeshRenderer>();
                var sb = new System.Text.StringBuilder($"VEGAS_ROOF {n} verts={v.Length} subs={m.subMeshCount} idx={m.indexFormat} bounds={m.bounds} rot={mf.transform.localRotation.eulerAngles}\n");
                for (int s = 0; s < m.subMeshCount; s++)
                {
                    var t = m.GetTriangles(s); int high = 0; float maxY = float.MinValue, maxZ = float.MinValue;
                    for (int i = 0; i < t.Length; i += 3) { var c = (v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3; var w = mf.transform.localRotation * c; if (w.y > 1.3f) high++; maxY = Mathf.Max(maxY, w.y); maxZ = Mathf.Max(maxZ, c.z); }
                    sb.Append($"  sub{s} {(r && s < r.sharedMaterials.Length && r.sharedMaterials[s] ? r.sharedMaterials[s].name : "?")} tris={t.Length / 3} above1.3m={high} maxY={maxY:0.00} maxLocalZ={maxZ:0.00}\n");
                }
                Debug.Log(sb.ToString());
            }
        }
    }

    [MenuItem("Vegas/Inspect Models")]
    public static void Inspect()
    {
        AssetDatabase.Refresh();
        foreach (var n in new[] { "car_sedan", "car_sport", "human_m", "human_f2", "palm", "lamp" })
        {
            var go = Model(n); if (!go) continue;
            var sb = new System.Text.StringBuilder($"VEGAS_MODEL {n}: root rot={go.transform.rotation.eulerAngles} scale={go.transform.localScale}\n");
            foreach (var t in go.GetComponentsInChildren<Transform>())
            {
                sb.Append($"  {t.name} pos={t.localPosition} rot={t.localRotation.eulerAngles} scale={t.localScale}");
                var mf = t.GetComponent<MeshFilter>(); if (mf && mf.sharedMesh) sb.Append($" bounds={mf.sharedMesh.bounds} subs={mf.sharedMesh.subMeshCount}");
                var r = t.GetComponent<Renderer>(); if (r) sb.Append(" mats=" + string.Join(",", r.sharedMaterials.Select(m => m ? m.name : "null")));
                var smr = t.GetComponent<SkinnedMeshRenderer>(); if (smr) sb.Append($" skinned bones={smr.bones.Length} bounds={smr.sharedMesh.bounds}");
                sb.Append("\n");
            }
            var anim = go.GetComponent<Animation>();
            if (anim) foreach (AnimationState st in anim) sb.Append($"  clip {st.name} len={st.length} legacy={st.clip.legacy}\n");
            Debug.Log(sb.ToString());
        }
    }
}
