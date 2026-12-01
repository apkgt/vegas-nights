using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

// Runs the city ray tracer once the depth and normals of the frame are known.
public class CityRaysFeature : ScriptableRendererFeature
{
    CityRaysPass pass;
    public override void Create() { pass = new CityRaysPass { renderPassEvent = RenderPassEvent.AfterRenderingPrePasses + 3 }; }
    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData rd) { if (!CityRays.On || rd.cameraData.cameraType != CameraType.Game || rd.cameraData.camera.orthographic || !Game.I || rd.cameraData.camera != Game.I.cam) return; pass.ConfigureInput(ScriptableRenderPassInput.Depth | ScriptableRenderPassInput.Normal); renderer.EnqueuePass(pass); }
}
public class CityRaysPass : ScriptableRenderPass
{
    class Data { public TextureHandle depth, normals, ssao, refl, ao, outAo; public ComputeShader cs; public Vector4 zb, c0, cx, cy, cam, sun, sunC, sky, full, half, quarter; public float night, fog; public bool hasSsao; }
    static readonly int RT = Shader.PropertyToID("_CityRayTex"), AO = Shader.PropertyToID("_ScreenSpaceOcclusionTexture");
    public override void RecordRenderGraph(RenderGraph rg, ContextContainer fd)
    {
        var G = Game.I; var res = fd.Get<UniversalResourceData>(); var cd = fd.Get<UniversalCameraData>(); if (!res.cameraDepthTexture.IsValid() || !res.cameraNormalsTexture.IsValid()) return; int w = cd.cameraTargetDescriptor.width, h = cd.cameraTargetDescriptor.height, hw = Mathf.Max(1, w / 2), hh = Mathf.Max(1, h / 2), qw = Mathf.Max(1, w / 4), qh = Mathf.Max(1, h / 4); var cam = cd.camera; CityRays.Cars(cam.transform.position);
        using (var b = rg.AddUnsafePass<Data>("City rays", out var d))
        {
            d.cs = G.rays; d.depth = res.cameraDepthTexture; d.normals = res.cameraNormalsTexture; d.hasSsao = res.ssaoTexture.IsValid(); d.ssao = d.hasSsao ? res.ssaoTexture : rg.defaultResources.whiteTexture;
            d.refl = rg.CreateTexture(new TextureDesc(hw, hh) { format = GraphicsFormat.R16G16B16A16_SFloat, enableRandomWrite = true, useMipMap = true, autoGenerateMips = false, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, name = "City rays" }); d.ao = rg.CreateTexture(new TextureDesc(qw, qh) { format = GraphicsFormat.R16_SFloat, enableRandomWrite = true, name = "City ray sky" }); d.outAo = rg.CreateTexture(new TextureDesc(w, h) { format = GraphicsFormat.R16_SFloat, enableRandomWrite = true, filterMode = FilterMode.Bilinear, name = "City ray occlusion" });
            b.UseTexture(d.depth); b.UseTexture(d.normals); if (d.hasSsao) b.UseTexture(d.ssao); b.UseTexture(d.refl, AccessFlags.ReadWrite); b.UseTexture(d.ao, AccessFlags.ReadWrite); b.UseTexture(d.outAo, AccessFlags.Write); b.SetGlobalTextureAfterPass(d.refl, RT); if (d.hasSsao) b.SetGlobalTextureAfterPass(d.outAo, AO); b.AllowPassCulling(false);
            float ty = Mathf.Tan(cam.fieldOfView * .5f * Mathf.Deg2Rad), tx = ty * cam.aspect; var t = cam.transform; Vector3 r = t.right * tx, u = t.up * ty; d.c0 = t.forward - r - u; d.cx = r * 2; d.cy = u * 2; d.cam = t.position; d.sun = -G.sun.transform.forward; float si = G.sun.enabled ? G.sun.intensity : 0; var sc = G.sun.color.linear * si * .95f; d.sunC = new Vector4(sc.r, sc.g, sc.b, si > .05f ? 1 : 0); var sk = RenderSettings.ambientSkyColor.linear * .55f + RenderSettings.ambientEquatorColor.linear * .45f; d.sky = new Vector4(sk.r, sk.g, sk.b, 1); d.full = new Vector4(w, h, 1f / w, 1f / h); d.half = new Vector4(hw, hh, 1f / hw, 1f / hh); d.quarter = new Vector4(qw, qh, 1f / qw, 1f / qh); { float n = cam.nearClipPlane, f = cam.farClipPlane; bool rev = SystemInfo.usesReversedZBuffer; float x = rev ? -1 + f / n : 1 - f / n, y = rev ? 1 : f / n; d.zb = new Vector4(x, y, x / f, y / f); } d.night = G.night; d.fog = RenderSettings.fogDensity;
            b.SetRenderFunc((Data q, UnsafeGraphContext ctx) => Run(q, CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd)));
        }
    }
    static void Run(Data d, CommandBuffer cmd)
    {
        var cs = d.cs; int kr = cs.FindKernel("Reflect"), ko = cs.FindKernel("Occlude"), ks = cs.FindKernel("Resolve"); cmd.SetComputeVectorParam(cs, "_Corner0", d.c0); cmd.SetComputeVectorParam(cs, "_CornerX", d.cx); cmd.SetComputeVectorParam(cs, "_CornerY", d.cy); cmd.SetComputeVectorParam(cs, "_Cam", d.cam); cmd.SetComputeVectorParam(cs, "_SunDir", d.sun); cmd.SetComputeVectorParam(cs, "_SunCol", d.sunC); cmd.SetComputeVectorParam(cs, "_SkyCol", d.sky); cmd.SetComputeVectorParam(cs, "_Grid", CityRays.grid); cmd.SetComputeVectorParam(cs, "_Full", d.full); cmd.SetComputeIntParams(cs, "_Size", CityRays.size.x, CityRays.size.y, 0, 0); cmd.SetComputeVectorParam(cs, "_ZB", d.zb); cmd.SetComputeFloatParam(cs, "_Night", d.night); cmd.SetComputeFloatParam(cs, "_MaxH", CityRays.maxH); cmd.SetComputeIntParam(cs, "_CarCount", CityRays.carCount); cmd.SetComputeVectorParam(cs, "_Params", new Vector4(d.fog, d.hasSsao ? 1 : 0, .85f, 0));
        foreach (var k in new[] { kr, ko, ks }) { cmd.SetComputeTextureParam(cs, k, "_Depth", d.depth); cmd.SetComputeTextureParam(cs, k, "_Normals", d.normals); cmd.SetComputeBufferParam(cs, k, "_Cells", CityRays.cells); cmd.SetComputeBufferParam(cs, k, "_Refs", CityRays.refs); cmd.SetComputeBufferParam(cs, k, "_SegA", CityRays.segA); cmd.SetComputeBufferParam(cs, k, "_SegB", CityRays.segB); cmd.SetComputeBufferParam(cs, k, "_SegC", CityRays.segC); cmd.SetComputeBufferParam(cs, k, "_Cars", CityRays.cars); }
        cmd.SetComputeVectorParam(cs, "_Out", d.half); cmd.SetComputeTextureParam(cs, kr, "_Refl", d.refl); cmd.DispatchCompute(cs, kr, (int)(d.half.x + 7) / 8, (int)(d.half.y + 7) / 8, 1); cmd.GenerateMips(d.refl);
        cmd.SetComputeVectorParam(cs, "_Out", d.quarter); cmd.SetComputeTextureParam(cs, ko, "_Ao", d.ao); cmd.DispatchCompute(cs, ko, (int)(d.quarter.x + 7) / 8, (int)(d.quarter.y + 7) / 8, 1); cmd.SetComputeTextureParam(cs, ks, "_AoIn", d.ao); cmd.SetComputeTextureParam(cs, ks, "_Ssao", d.ssao); cmd.SetComputeTextureParam(cs, ks, "_AoOut", d.outAo); cmd.DispatchCompute(cs, ks, (int)(d.full.x + 7) / 8, (int)(d.full.y + 7) / 8, 1);
    }
}
