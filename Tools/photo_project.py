# Vegas Nights - projects reference pictures of a person (made from renders of the model, see photo_views in this folder's README
# notes) back onto the model and writes one "photo detail" texture.
#   Blender -b --factory-startup --disable-autoexec --python photo_project.py -- <fbx> <tex dir> <render dir> <photo dir> <out png> [size]
# <render dir>/<view>.png are the orthographic renders, <photo dir>/<view>/<view>_photo.png the pictures. Each picture is registered
# to its render (block matching on edges), evened out, and blended by how squarely each spot faces the camera.
# Output RGB = sqrt(colour / average colour of its region / 4) in linear light, A = coverage, so any skin tone or garment colour can be
# put on it; the averages are printed and written to <out>.json.
import bpy, sys, os, math, json, numpy as np
from mathutils import Vector
a = sys.argv[sys.argv.index('--') + 1:]; FBX, TEX, REN, PHO, OUT = a[:5]; T = int(a[5]) if len(a) > 5 else 4096; name = os.path.basename(FBX)[:-4]
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=FBX)
for o in bpy.data.objects:
    if o.type == 'ARMATURE': o.data.pose_position = 'REST'; o.animation_data_clear()
bpy.context.view_layer.update(); ob = bpy.data.objects['Human']; me = ob.data; me.calc_loop_triangles(); nV = len(me.vertices); P = np.empty(nV * 3, np.float32); me.vertices.foreach_get('co', P); P = P.reshape(-1, 3); M = np.array(ob.matrix_world, np.float32); P = P @ M[:3, :3].T + M[:3, 3]; Nn = np.empty(nV * 3, np.float32); me.vertices.foreach_get('normal', Nn); Nn = Nn.reshape(-1, 3) @ M[:3, :3].T; Nn /= np.linalg.norm(Nn, axis=1, keepdims=True) + 1e-9
nT = len(me.loop_triangles); tv = np.empty(nT * 3, np.int32); me.loop_triangles.foreach_get('vertices', tv); tv = tv.reshape(-1, 3); tl = np.empty(nT * 3, np.int32); me.loop_triangles.foreach_get('loops', tl); tl = tl.reshape(-1, 3); uv = np.empty(len(me.loops) * 2, np.float32); me.uv_layers[0].data.foreach_get('uv', uv); uv = uv.reshape(-1, 2); print('mesh', nV, nT, flush=True)
hc = bpy.data.objects.get('HairCards'); HT = None
if hc:
    hm = hc.data; hm.calc_loop_triangles(); n = len(hm.vertices); HP = np.empty(n * 3, np.float32); hm.vertices.foreach_get('co', HP); Mh = np.array(hc.matrix_world, np.float32); HP = HP.reshape(-1, 3) @ Mh[:3, :3].T + Mh[:3, 3]; HT = np.empty(len(hm.loop_triangles) * 3, np.int32); hm.loop_triangles.foreach_get('vertices', HT); HT = HT.reshape(-1, 3); print('hair', n, len(HT), flush=True)
def raster(xy, vals, W, H, zbuf=None):      # xy: nT,3,2 pixels; vals: nT,3,k -> index map of triangles and barycentrics
    tri = np.full((H, W), -1, np.int32); bc = np.zeros((H, W, 2), np.float32); z = np.full((H, W), -1e9, np.float32) if zbuf is not None else None
    lo = np.floor(xy.min(1) - .5).astype(int); hi = np.ceil(xy.max(1) + .5).astype(int); lo = np.maximum(lo, 0); hi[:, 0] = np.minimum(hi[:, 0], W - 1); hi[:, 1] = np.minimum(hi[:, 1], H - 1); A = xy[:, 0]; B = xy[:, 1]; C = xy[:, 2]; den = (B[:, 1] - C[:, 1]) * (A[:, 0] - C[:, 0]) + (C[:, 0] - B[:, 0]) * (A[:, 1] - C[:, 1])
    for i in range(len(xy)):
        x0, y0 = lo[i]; x1, y1 = hi[i]
        if x1 < x0 or y1 < y0 or abs(den[i]) < 1e-9: continue
        xs = np.arange(x0, x1 + 1) + .5; ys = np.arange(y0, y1 + 1) + .5; X, Y = np.meshgrid(xs, ys); l0 = ((B[i, 1] - C[i, 1]) * (X - C[i, 0]) + (C[i, 0] - B[i, 0]) * (Y - C[i, 1])) / den[i]; l1 = ((C[i, 1] - A[i, 1]) * (X - C[i, 0]) + (A[i, 0] - C[i, 0]) * (Y - C[i, 1])) / den[i]; l2 = 1 - l0 - l1; e = -.02 if zbuf is None else -1e-4; ok = (l0 >= e) & (l1 >= e) & (l2 >= e)
        if not ok.any(): continue
        sl = (slice(y0, y1 + 1), slice(x0, x1 + 1))
        if zbuf is not None: zz = l0 * zbuf[i, 0] + l1 * zbuf[i, 1] + l2 * zbuf[i, 2]; ok &= zz > z[sl]; z[sl] = np.where(ok, zz, z[sl])
        tri[sl] = np.where(ok, i, tri[sl]); b = bc[sl]; b[ok, 0] = l0[ok]; b[ok, 1] = l1[ok]
    return tri, bc, z
tri, bc, _ = raster(uv[tl] * T, None, T, T); used = tri >= 0; ti = tri[used]; l0 = bc[used][:, 0:1]; l1 = bc[used][:, 1:2]; l2 = 1 - l0 - l1; pos = P[tv[ti, 0]] * l0 + P[tv[ti, 1]] * l1 + P[tv[ti, 2]] * l2; nor = Nn[tv[ti, 0]] * l0 + Nn[tv[ti, 1]] * l1 + Nn[tv[ti, 2]] * l2; nor /= np.linalg.norm(nor, axis=1, keepdims=True) + 1e-9; print('texels', len(pos), '%.0f %%' % (100 * used.mean()), flush=True)
zt = float(P[:, 2].max()); HZ = zt - .145 if abs(zt - 1.81) > .012 else 1.665; HEAD = np.array((0, -.005, HZ)); BODY = np.array((0, -.01, .905)); VIEWS = {}
for k, yaw in (('front', 0), ('l45', 45), ('r45', -45), ('l90', 90), ('r90', -90), ('back', 180)): VIEWS['head_' + k] = (HEAD, yaw, .36, 1, 1)
for k, yaw in (('front', 0), ('left', 90), ('right', -90), ('back', 180)): VIEWS['body_' + k] = (BODY, yaw, 1.92, .625, 1)
def load(p, size=None):
    im = bpy.data.images.load(p); im.colorspace_settings.name = 'Non-Color'
    if size: im.scale(size[0], size[1])
    w, h = im.size; x = np.empty(w * h * 4, np.float32); im.pixels.foreach_get(x); bpy.data.images.remove(im); return x.reshape(h, w, 4)[..., :3].copy()
def blur(x, s):
    r = int(s * 3) + 1; k = np.exp(-.5 * (np.arange(-r, r + 1) / s) ** 2); k /= k.sum(); 
    def ax(y, axis):
        n = y.shape[axis]; L = n + 2 * r; pad = [(0, 0)] * y.ndim; pad[axis] = (r, r); y = np.pad(y, pad, mode='edge'); F = np.fft.rfft(y, L + 2 * r, axis=axis); K = np.fft.rfft(k, L + 2 * r); sh = [1] * y.ndim; sh[axis] = -1; z = np.fft.irfft(F * K.reshape(sh), L + 2 * r, axis=axis); sl = [slice(None)] * y.ndim; sl[axis] = slice(2 * r, 2 * r + n); return z[tuple(sl)].astype(np.float32)
    return ax(ax(x, 0), 1)
def lin(c): return np.where(c <= .04045, c / 12.92, ((c + .055) / 1.055) ** 2.4)
def feat(x):      # edges, independent of brightness and colour
    g = x @ np.array([.3, .59, .11], np.float32); g = blur(g, 1.6); gy, gx = np.gradient(g); m = np.sqrt(gx * gx + gy * gy); return np.log1p(m * 60)
def register(ren, pho):
    H, W = ren.shape[:2]; f1, f2 = feat(ren), feat(pho); S = 2; f1 = f1[::S, ::S]; f2 = f2[::S, ::S]; h, w = f1.shape; step, half, rad = 24, 30, 14; gy = np.arange(half + rad, h - half - rad, step); gx = np.arange(half + rad, w - half - rad, step); D = np.zeros((len(gy), len(gx), 2), np.float32); Cw = np.zeros((len(gy), len(gx)), np.float32)
    for a, y in enumerate(gy):
        for b, x in enumerate(gx):
            p = f1[y - half:y + half, x - half:x + half]; sp = p.std()
            if sp < .03: continue
            q = f2[y - half - rad:y + half + rad, x - half - rad:x + half + rad]; n = q.shape[0]; p0 = (p - p.mean()) / sp; Fq = np.fft.rfft2(q); Fp = np.fft.rfft2(p0[::-1, ::-1], (n, n)); cc = np.fft.irfft2(Fq * Fp, (n, n))[2 * half - 1:, 2 * half - 1:][:2 * rad + 1, :2 * rad + 1]; N = 4 * half * half; c1 = np.cumsum(np.cumsum(np.pad(q, ((1, 0), (1, 0))), 0), 1); c2 = np.cumsum(np.cumsum(np.pad(q * q, ((1, 0), (1, 0))), 0), 1); k = 2 * half; s1 = c1[k:, k:] - c1[:-k, k:] - c1[k:, :-k] + c1[:-k, :-k]; s2 = c2[k:, k:] - c2[:-k, k:] - c2[k:, :-k] + c2[:-k, :-k]; sd = np.sqrt(np.maximum(s2 / N - (s1 / N) ** 2, 1e-6))[:cc.shape[0], :cc.shape[1]]; ncc = cc / N / sd; yy, xx = np.mgrid[-rad:rad + 1, -rad:rad + 1]; ncc = ncc - .0006 * (yy ** 2 + xx ** 2); i = np.unravel_index(np.argmax(ncc), ncc.shape); D[a, b] = ((i[0] - rad) * S, (i[1] - rad) * S); Cw[a, b] = max(0, ncc[i] - .25) * min(1, sp / .12)
    # confident blocks pull their neighbours; a robust second pass drops outliers
    def spread(D, Cw, s): w = blur(Cw, s) + 1e-5; return np.stack([blur(D[..., k] * Cw, s) / w for k in (0, 1)], -1)
    for s in (3.0, 2.2, 1.5): E = spread(D, Cw, s); r = np.linalg.norm(D - E, axis=-1); Cw = Cw * np.exp(-(r / 7) ** 2)
    E = spread(D, Cw, 1.4); yi = np.clip((np.arange(H) / S - gy[0]) / step, 0, len(gy) - 1); xi = np.clip((np.arange(W) / S - gx[0]) / step, 0, len(gx) - 1); y0 = np.minimum(yi.astype(int), len(gy) - 2); x0 = np.minimum(xi.astype(int), len(gx) - 2); fy = (yi - y0)[:, None, None]; fx = (xi - x0)[None, :, None]; F = (E[y0][:, x0] * (1 - fy) + E[y0 + 1][:, x0] * fy) * (1 - fx) + (E[y0][:, x0 + 1] * (1 - fy) + E[y0 + 1][:, x0 + 1] * fy) * fx; return F.astype(np.float32), float(np.linalg.norm(E, axis=-1)[Cw > .02].mean()) if (Cw > .02).any() else 0
def sample(img, x, y):
    H, W = img.shape[:2]; x = np.clip(x - .5, 0, W - 1.001); y = np.clip(y - .5, 0, H - 1.001); x0 = x.astype(int); y0 = y.astype(int); fx = (x - x0)[:, None]; fy = (y - y0)[:, None]; return (img[y0, x0] * (1 - fx) + img[y0, x0 + 1] * fx) * (1 - fy) + (img[y0 + 1, x0] * (1 - fx) + img[y0 + 1, x0 + 1] * fx) * fy
def tex(n, ch):
    im = bpy.data.images.load(os.path.join(TEX, n)); im.colorspace_settings.name = 'Non-Color'; w, h = im.size; x = np.empty(w * h * 4, np.float32); im.pixels.foreach_get(x); x = x.reshape(h, w, 4)[..., ch]; iy, ix = np.nonzero(used); return x[(iy * h // T), (ix * w // T)]
hairy = tex(name + '_m1.png', 3)
acc = np.zeros((len(pos), 3), np.float64); wsum = np.zeros(len(pos), np.float64); best = np.zeros(len(pos), np.float32)
for v, (t, yaw, osc, ax, ay) in VIEWS.items():
    rp = os.path.join(REN, v + '.png'); pp = os.path.join(PHO, v, v + '_photo.png')
    if not (os.path.exists(rp) and os.path.exists(pp)): print('SKIP', v); continue
    ren = load(rp); H, W = ren.shape[:2]; pho = load(pp, (W, H)); F, mv = register(ren, pho); d = np.array((math.sin(math.radians(yaw)), -math.cos(math.radians(yaw)), 0)); right = np.cross(-d, (0, 0, 1)); up = np.array((0, 0, 1.)); s = max(W, H) / osc; q = pos - t; px = W / 2 + (q @ right) * s; py = H / 2 + (q @ up) * s
    # what this camera sees
    zs = 2; Vq = P - t; vx = (W / 2 + (Vq @ right) * s) / zs; vy = (H / 2 + (Vq @ up) * s) / zs; vz = Vq @ d; tr, _, zb = raster(np.stack([vx, vy], -1)[tv], None, W // zs, H // zs, zbuf=vz[tv]); ix = np.clip((px / zs).astype(int), 0, W // zs - 1); iy = np.clip((py / zs).astype(int), 0, H // zs - 1); inside = (px > 4) & (px < W - 4) & (py > 4) & (py < H - 4); dep = q @ d; vis = inside & (dep > zb[iy, ix] - (.004 if v.startswith('head') else .010))
    if HT is not None:
        Hq = HP - t; hx = (W / 2 + (Hq @ right) * s) / zs; hy = (H / 2 + (Hq @ up) * s) / zs; hz2 = Hq @ d; _, _, zh = raster(np.stack([hx, hy], -1)[HT], None, W // zs, H // zs, zbuf=hz2[HT])
        for _ in range(3): zh = np.maximum.reduce([zh, np.roll(zh, 1, 0), np.roll(zh, -1, 0), np.roll(zh, 1, 1), np.roll(zh, -1, 1)])
        under = (zh[iy, ix] > dep + .003) & (hairy < .5); vis = vis & ~under
    # stay away from outlines, where a pixel of drift would smear background or the next surface
    bg = (tr < 0).astype(np.float32); jump = np.zeros_like(bg); dz = .02; jump[:, 1:] = np.maximum(jump[:, 1:], np.abs(np.diff(np.where(zb < -1e8, -1, zb), axis=1)) > dz); jump[1:] = np.maximum(jump[1:], np.abs(np.diff(np.where(zb < -1e8, -1, zb), axis=0)) > dz); ed = blur(np.maximum(jump, bg), 3.0 if v.startswith('head') else 2.0); safe = np.clip(1 - ed[iy, ix] * 2.6, 0, 1)
    fl = F[np.clip(py.astype(int), 0, H - 1), np.clip(px.astype(int), 0, W - 1)]; PL = lin(pho); Lm = PL @ np.array([.2126, .7152, .0722]); fgm = 1 - bg; fgm = np.repeat(np.repeat(fgm, zs, 0), zs, 1)[:H, :W]; fgm = np.pad(fgm, ((0, H - fgm.shape[0]), (0, W - fgm.shape[1])))
    sg = W * (.05 if v.startswith('head') else .06); lowm = blur(Lm * fgm, sg) / np.maximum(blur(fgm, sg), 1e-3); col = sample(PL, px + fl[:, 1], py + fl[:, 0]); face = np.clip((nor @ d), 0, 1); w = vis * safe * face ** 5
    if v.startswith('head'): hz = np.clip((pos[:, 2] - (HZ - .16)) / .05, 0, 1) * np.clip((.172 - np.abs(q @ right)) / .02, 0, 1); w = w * (.02 + 14 * hz)
    else: w = w * (1 - .0 * face)
    acc += col * w[:, None]; wsum += w; best = np.maximum(best, np.where(vis, face * safe, 0)); print('%-10s moved %.1f px on average, covers %.0f %%' % (v, mv, 100 * (w > .02).mean()), flush=True)
col = acc / np.maximum(wsum, 1e-9)[:, None]; cov = np.clip((best - .10) / .22, 0, 1)
def tex(n, ch):
    im = bpy.data.images.load(os.path.join(TEX, n)); im.colorspace_settings.name = 'Non-Color'; w, h = im.size; x = np.empty(w * h * 4, np.float32); im.pixels.foreach_get(x); x = x.reshape(h, w, 4)[..., ch]; iy, ix = np.nonzero(used); return x[(iy * h // T), (ix * w // T)]
m1 = [tex(name + '_m1.png', k) for k in range(4)]; sole = tex(name + '_m4.png', 0); R = {'shirt': m1[0], 'pants': m1[1], 'shoes': m1[2] * (1 - sole), 'sole': sole, 'hair': m1[3]}; R['skin'] = np.clip(1 - sum(R.values()), 0, 1); mean = {}; ref = np.zeros_like(col)
lips = tex(name + '_m2.png', 0); brow = tex(name + '_m2.png', 1); eye = np.clip(tex(name + '_m3.png', 3) + tex(name + '_m2.png', 3) + tex(name + '_m4.png', 2), 0, 1)
for k, m in R.items():
    sel = (m > .9) & (cov > .8) & ((lips + brow + eye < .05) if k == 'skin' else True); mean[k] = np.median(col[sel], 0) if sel.sum() > 500 else np.array([.4, .4, .4]); print('%-6s %7d texels, colour %s' % (k, sel.sum(), np.round(mean[k], 3)))
tot = sum(R.values()); ref = sum(R[k][:, None] * mean[k][None] for k in R) / np.maximum(tot, 1e-3)[:, None]; det = np.clip(col / np.maximum(ref, .004), 0, 4); enc = np.sqrt(det / 4); out = np.zeros((T, T, 4), np.float32); out[..., :3] = .5; o3 = out[used]; o3[:, :3] = enc * cov[:, None] + .5 * (1 - cov[:, None]); o3[:, 3] = cov; out[used] = o3
# bleed the islands outwards so mip maps stay clean
m = used.copy()
for _ in range(10):
    acc2 = np.zeros((T, T, 4), np.float32); n2 = np.zeros((T, T), np.float32)
    for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)): mm = np.roll(m, (dy, dx), (0, 1)); acc2 += np.roll(out, (dy, dx), (0, 1)) * mm[..., None]; n2 += mm
    g = (~m) & (n2 > 0); out[g] = acc2[g] / n2[g][:, None]; m |= g
im = bpy.data.images.new('out', T, T, alpha=True); im.colorspace_settings.name = 'Non-Color'; im.alpha_mode = 'CHANNEL_PACKED'; im.pixels.foreach_set(out.ravel()); im.filepath_raw = OUT; im.file_format = 'PNG'; im.save(); json.dump({k: [float(x) for x in v] for k, v in mean.items()}, open(OUT[:-4] + '.json', 'w')); print('WROTE', OUT)
