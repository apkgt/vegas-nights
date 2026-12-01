# Effect textures for Vegas Nights, drawn with numpy (run inside Blender for PNG output):
#   blood.png    4 x 2 atlas of splats, drips and pools (dark red, alpha)      blood_n.png  matching normals (wet, raised)
#   holes.png    2 x 2 atlas of bullet holes (alpha)                           smoke.png    4 x 4 flipbook of a billowing puff
#   fire.png     4 x 4 flipbook of a fireball                                  spark.png, flash.png, scorch.png, drop.png
# Run: Blender -b --factory-startup --disable-autoexec --python blender_fx.py -- <out_dir> [preview_dir]
import bpy, sys, os
import numpy as np

argv = sys.argv[sys.argv.index('--') + 1:]
OUT = os.path.abspath(argv[0]); os.makedirs(OUT, exist_ok=True)
rng = np.random.default_rng(77)

def save(a, name):
    h, w = a.shape[:2]; im = bpy.data.images.new(name, w, h, alpha=True, float_buffer=False); im.colorspace_settings.name = 'Non-Color'
    b = np.ones((h, w, 4), np.float32); b[..., :a.shape[2]] = a; im.alpha_mode = 'STRAIGHT'
    im.pixels.foreach_set(np.clip(b, 0, 1).ravel()); im.filepath_raw = os.path.join(OUT, name); im.file_format = 'PNG'; im.save(); bpy.data.images.remove(im)
    print('[FX]', name, a.shape, flush=True)

def vnoise(n, cells, rg):
    g = rg.random((cells + 1, cells + 1)); g[-1] = g[0]; g[:, -1] = g[:, 0]; t = np.linspace(0, cells, n, endpoint=False); i = t.astype(int); f = t - i; f = f * f * (3 - 2 * f)
    a = g[i][:, i] * (1 - f)[None] + g[i][:, i + 1] * f[None]; b = g[i + 1][:, i] * (1 - f)[None] + g[i + 1][:, i + 1] * f[None]
    return a * (1 - f)[:, None] + b * f[:, None]
def fbm(n, cells, rg, octs=5):
    s = np.zeros((n, n)); a = .5; tot = 0
    for _ in range(octs):
        s += a * vnoise(n, cells, rg); tot += a; a *= .5; cells *= 2
        if cells > n: break
    return s / tot
def blur(a, r):
    for ax in (0, 1):
        acc = np.zeros_like(a)
        for k in range(-r, r + 1): acc += np.roll(a, k, ax)
        a = acc / (2 * r + 1)
    return a
ss = lambda a, b, x: (lambda t: t * t * (3 - 2 * t))(np.clip((x - a) / (b - a), 0, 1))

# ---- blood: thickness fields
N = 512; yy, xx = np.mgrid[0:N, 0:N]; X = (xx + .5) / N * 2 - 1; Y = (yy + .5) / N * 2 - 1
def blob(h, cx, cy, r, rg, rough=.25, lobes=7):
    th = np.arctan2(Y - cy, X - cx); d = np.hypot(X - cx, Y - cy); e = np.zeros_like(th)
    for k in range(1, lobes): e += rg.normal(0, rough / k ** .8) * np.cos(k * th + rg.uniform(0, 6.28))
    rr = r * (1 + e); return np.maximum(h, np.clip((rr - d) / (r * .5), 0, 1))
def splat(kind, rg):
    h = np.zeros((N, N))
    if kind == 'pool':
        h = blob(h, 0, 0, .62, rg, .10, 9)
        for _ in range(5): a = rg.uniform(0, 6.28); h = blob(h, np.cos(a) * .42, np.sin(a) * .42, rg.uniform(.16, .28), rg, .12)
        return np.clip(blur(h, 4) * 1.15, 0, 1)
    if kind == 'drops':
        for _ in range(60): a = rg.uniform(0, 6.28); q = rg.uniform(0, .9) ** .7; h = blob(h, np.cos(a) * q, np.sin(a) * q, rg.uniform(.006, .045) * (1.2 - q * .6), rg, .15, 5)
        return h
    if kind == 'spray':                          # directional: cast along +x
        for _ in range(170):
            q = rg.random() ** .8; sp = .06 + .30 * q; y = rg.normal(0, sp * .45); x = -.9 + 1.75 * q; r = rg.uniform(.006, .05) * (1.15 - .75 * q)
            h = blob(h, x, y, r, rg, .12, 4)
            if rg.random() < .5:
                for t in np.linspace(0, 1, 5): h = blob(h, x + t * r * 5, y * (1 + t * .06), r * (1 - t * .8), rg, .05, 3)
        return blob(h, -.72, 0, .15, rg, .3)
    if kind == 'drip':                           # wall: splat at the top, runs going down (-y)
        h = blob(h, 0, .45, .22, rg, .35)
        for _ in range(26): a = rg.uniform(0, 6.28); q = rg.uniform(.15, .5); h = blob(h, np.cos(a) * q, .45 + np.sin(a) * q * .8, rg.uniform(.008, .05), rg, .15, 5)
        for _ in range(7):
            x = rg.uniform(-.2, .2); L = rg.uniform(.35, 1.25); w = rg.uniform(.010, .022)
            for t in np.linspace(0, 1, 60): h = blob(h, x + .012 * np.sin(t * 9 + x * 30), .42 - t * L, w * (1 - .35 * t + (.7 if t > .97 else 0)), rg, 0, 2)
        return h
    h = blob(h, 0, 0, rg.uniform(.24, .32), rg, .42, 11)        # burst
    for _ in range(95):
        a = rg.uniform(0, 6.28); q = .22 + rg.random() ** 1.5 * .72; r = rg.uniform(.008, .05) * (1.25 - q)
        h = blob(h, np.cos(a) * q, np.sin(a) * q, r, rg, .15, 4)
        if rg.random() < .45:
            for t in np.linspace(0, 1, 6): h = blob(h, np.cos(a) * (q - t * .12), np.sin(a) * (q - t * .12), r * (1 - t * .75), rg, 0, 2)
    return h
kinds = ['burst', 'burst', 'spray', 'spray', 'drip', 'drops', 'pool', 'pool']
A = np.zeros((2 * N, 4 * N, 4), np.float32); Nn = np.zeros((2 * N, 4 * N, 3), np.float32)
for i, kd in enumerate(kinds):
    rg = np.random.default_rng(100 + i); h = splat(kd, rg); edge = ss(.02, .30, h); thick = blur(ss(.0, 1.0, h), 3); n = fbm(N, 8, rg)
    col = np.array([.34, .012, .010]) * (1.05 - .62 * thick)[..., None] * (.82 + .36 * n)[..., None]      # thin edges brighter, thick centre nearly black-red
    a = np.clip(edge * (.72 + .5 * thick), 0, 1) * np.clip((1.0 - np.maximum(np.abs(X), np.abs(Y))) * 14, 0, 1)
    r0, c0 = (i // 4) * N, (i % 4) * N; A[r0:r0 + N, c0:c0 + N, :3] = col; A[r0:r0 + N, c0:c0 + N, 3] = a
    hh = blur(thick, 2) * 14; dx = np.roll(hh, -1, 1) - np.roll(hh, 1, 1); dy = np.roll(hh, -1, 0) - np.roll(hh, 1, 0)
    nn = np.stack([-dx, -dy, np.ones_like(dx)], -1); nn /= np.linalg.norm(nn, axis=-1, keepdims=True); Nn[r0:r0 + N, c0:c0 + N] = nn * .5 + .5
save(A, 'blood.png'); save(Nn, 'blood_n.png')

# ---- bullet holes: dark bore, chipped rim, radial cracks
M = 256; yy, xx = np.mgrid[0:M, 0:M]; X2 = (xx + .5) / M * 2 - 1; Y2 = (yy + .5) / M * 2 - 1; d = np.hypot(X2, Y2); th = np.arctan2(Y2, X2)
H = np.zeros((2 * M, 2 * M, 4), np.float32)
for i in range(4):
    rg = np.random.default_rng(300 + i); e = sum(rg.normal(0, .13 / k ** .6) * np.cos(k * th + rg.uniform(0, 6.28)) for k in range(2, 12))
    bore = 1 - ss(.10, .15, d); chip = 1 - ss(.30, .42, d * (1 + e)); crack = np.zeros_like(d)
    for _ in range(6):
        a0 = rg.uniform(0, 6.28); w = .014 + .02 * rg.random(); L = rg.uniform(.45, .9); dl = np.abs(np.angle(np.exp(1j * (th - a0 - .2 * np.sin(d * 9 + a0)))))
        crack = np.maximum(crack, (dl * d < w * (1 - d / L)) * (d < L) * .8)
    halo = np.exp(-(d / .45) ** 2) * .35
    v = np.clip(.46 + .25 * fbm(M, 12, rg) - .1, 0, 1); col = np.where(bore[..., None] > .5, .015, v[..., None] * np.array([.62, .60, .57]))
    col = np.where((crack > .3)[..., None] & (chip < .5)[..., None], .05, col)
    al = np.clip(np.maximum.reduce([bore, chip * .95, crack, halo * .6]), 0, 1); col = np.where((np.maximum(bore, np.maximum(chip, crack)) < .2)[..., None], .04, col)
    r0, c0 = (i // 2) * M, (i % 2) * M; H[r0:r0 + M, c0:c0 + M, :3] = col; H[r0:r0 + M, c0:c0 + M, 3] = al
save(H, 'holes.png')

# ---- smoke and fire flipbooks: domain-warped noise that grows and thins
F = 128; yy, xx = np.mgrid[0:F, 0:F]; X3 = (xx + .5) / F * 2 - 1; Y3 = (yy + .5) / F * 2 - 1
def book(fire):
    out = np.zeros((4 * F, 4 * F, 4), np.float32); rg = np.random.default_rng(500 + fire)
    base = [fbm(F, 4, rg) for _ in range(3)]
    for k in range(16):
        t = k / 15; sh = int(k * 3.2)
        n = np.roll(base[0], sh, 0) * .55 + np.roll(base[1], -sh, 1) * .45; w = np.roll(base[2], sh, 1) - .5
        r = np.hypot(X3 + w * .55, Y3 + np.roll(w, 31, 0) * .55); R_ = (.46 + .34 * t) if not fire else (.52 + .30 * t)
        den = ss(0, .55, (R_ - r) / R_ + (n - .5) * 1.5) * np.clip((1 - np.hypot(X3, Y3)) * 5, 0, 1)
        sx = np.roll(den, 3, 1) - np.roll(den, -3, 1); sy = np.roll(den, 3, 0) - np.roll(den, -3, 0)
        if fire:
            heat = np.clip(den * 1.35 * (1 - .85 * t) + (n - .5) * .6, 0, 1.2); c = np.stack([np.clip(heat * 2.3, 0, 1), np.clip(heat * 1.55 - .28, 0, 1), np.clip(heat * 1.3 - .75, 0, 1)], -1)
            soot = ss(.25, .95, t) * .8; c = c * (1 - soot * .6)[..., None] if np.ndim(soot) else c * (1 - soot * .6) + .05 * soot
            a = np.clip(den * 1.4, 0, 1) * (1 - ss(.75, 1.0, t) * .9)
        else:
            lit = np.clip(.74 + (sy * 1.3 - sx * .5) * .38 + (n - .5) * .4, .35, 1); c = np.repeat(lit[..., None], 3, -1); a = np.clip(den ** 1.35 * (1.1 - .5 * t), 0, 1) * (1 - ss(.6, 1.0, t))
        r0, c0 = (3 - k // 4) * F, (k % 4) * F; out[r0:r0 + F, c0:c0 + F, :3] = c; out[r0:r0 + F, c0:c0 + F, 3] = a
    return out
save(book(0), 'smoke.png'); save(book(1), 'fire.png')

# ---- small ones
d3 = np.hypot(X3, Y3); sp = np.ones((F, F, 4), np.float32); sp[..., 3] = np.clip(np.exp(-(d3 / .16) ** 2) + .35 * np.exp(-(d3 / .42) ** 2), 0, 1) * np.clip((1 - d3) * 4, 0, 1); save(sp, 'spark.png')
t3 = np.arctan2(Y3, X3); rays = np.clip(np.abs(np.cos(t3 * 2.5 + .4)) ** 5 * .9 + np.abs(np.cos(t3 * 4 + 1)) ** 9 * .5, 0, 1); fl = np.ones((F, F, 4), np.float32)
core = np.exp(-(d3 / .22) ** 2); st = np.clip((.2 + .8 * rays) * (1 - d3 / (.35 + .6 * rays)), 0, 1) ** 1.4; fl[..., :3] = np.stack([np.ones_like(d3), .72 + .28 * core, .35 + .65 * core], -1); fl[..., 3] = np.clip(core + st, 0, 1); save(fl, 'flash.png')
rg = np.random.default_rng(9); n = fbm(N, 10, rg); ds = np.hypot(X, Y); sc = np.zeros((N, N, 4), np.float32); sc[..., :3] = (.012 + .05 * n)[..., None]
sc[..., 3] = np.clip(ss(1.0, .15, ds + (n - .5) * .55) * (.75 + .5 * n), 0, 1) * np.clip((1 - ds) * 6, 0, 1); save(sc, 'scorch.png')
dr = np.ones((64, 64, 4), np.float32); y4, x4 = np.mgrid[0:64, 0:64]; q = np.hypot((x4 - 31.5) / 32, (y4 - 31.5) / 32); dr[..., :3] = np.array([.30, .010, .008]); dr[..., 3] = ss(.9, .55, q); save(dr, 'drop.png')
print('[FX] ALL DONE', flush=True)
