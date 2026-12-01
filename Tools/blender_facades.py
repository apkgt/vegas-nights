# Vegas Nights - building facade textures (run inside Blender for numpy + PNG output)
#   Blender -b --factory-startup --python blender_facades.py -- <out_dir> [preview_dir]
# Every facade is drawn as real geometry in a height field (metres in front of / behind the wall plane):
# recessed windows, frames, mullions, sills, floor bands, pilasters, fins, spandrels, ribbed siding,
# roller doors. From it come the normal map, the parallax height map, cavity AO, albedo, metallic/smoothness
# and the night emission (lit rooms, blinds, shop windows, sign panels).
# Tiles match World.cs: a facade tile is 32 m wide x 28.8 m tall (8 bays of 4 m x 8 floors of 3.6 m);
# a shop band tile is 32 m x 4.5 m; the roof tile is 8 m x 8 m.
import bpy, sys, os, math
import numpy as np

argv = sys.argv[sys.argv.index('--') + 1:]
OUT = os.path.abspath(argv[0]); PREV = os.path.abspath(argv[1]) if len(argv) > 1 else None
os.makedirs(OUT, exist_ok=True)
if PREV: os.makedirs(PREV, exist_ok=True)

def hexc(h): h = h.lstrip('#'); return np.array([int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)], np.float32)

class Canvas:
    def __init__(s, w_m, h_m, W, Hp, seed):
        s.w_m, s.h_m, s.W, s.Hp = w_m, h_m, W, Hp
        s.ppm_x, s.ppm_y = W / w_m, Hp / h_m
        s.H = np.zeros((Hp, W), np.float32)            # height (m), + = out of the wall
        s.A = np.zeros((Hp, W, 3), np.float32)         # albedo (linear-ish sRGB values, saved as sRGB)
        s.M = np.zeros((Hp, W), np.float32); s.S = np.full((Hp, W), .2, np.float32)
        s.E = np.zeros((Hp, W, 3), np.float32)
        s.rng = np.random.default_rng(seed)
        ys, xs = np.mgrid[0:Hp, 0:W]
        s.X = (xs + .5) / s.ppm_x; s.Y = (ys + .5) / s.ppm_y   # metres; row 0 = bottom of the image
        s.litmap = s.noise(9.0, 1.0, seed + 99)                # low-frequency "how busy is this floor" map for room lights
        s._last = None                                          # last lit window, so adjacent panes can be one room
    def box(s, x0, y0, x1, y1):
        """pixel slices for a rectangle in metres (wraps horizontally)."""
        c0 = int(round(x0 * s.ppm_x)); c1 = int(round(x1 * s.ppm_x)); r0 = int(round(y0 * s.ppm_y)); r1 = int(round(y1 * s.ppm_y))
        r0, r1 = max(0, r0), min(s.Hp, r1)
        return slice(r0, r1), slice(max(0, c0), min(s.W, c1))
    def rect(s, x0, y0, x1, y1, h=None, col=None, metal=None, smooth=None, emit=None, mode='set'):
        rs, cs = s.box(x0, y0, x1, y1)
        if rs.start >= rs.stop or cs.start >= cs.stop: return
        if h is not None:
            if mode == 'max': s.H[rs, cs] = np.maximum(s.H[rs, cs], h)
            else: s.H[rs, cs] = h
        if col is not None: s.A[rs, cs] = col
        if metal is not None: s.M[rs, cs] = metal
        if smooth is not None: s.S[rs, cs] = smooth
        if emit is not None: s.E[rs, cs] = emit
    def noise(s, scale_m, amp, seed=0):
        """cheap value noise in metres"""
        r = np.random.default_rng(seed)
        gw, gh = int(s.w_m / scale_m) + 2, int(s.h_m / scale_m) + 2
        g = r.random((gh, gw)).astype(np.float32)
        gx = s.X / scale_m; gy = s.Y / scale_m
        x0 = np.floor(gx).astype(int); y0 = np.floor(gy).astype(int); fx = gx - x0; fy = gy - y0
        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy)
        x0 %= gw - 1; y0 %= gh - 1
        v = (g[y0, x0] * (1 - fx) + g[y0, x0 + 1] * fx) * (1 - fy) + (g[y0 + 1, x0] * (1 - fx) + g[y0 + 1, x0 + 1] * fx) * fy
        return (v - .5) * 2 * amp

def blur(a, r):
    if r <= 0: return a
    out = a.copy()
    for ax in (0, 1):
        acc = np.zeros_like(out)
        for k in range(-r, r + 1): acc += np.roll(out, k, axis=ax)
        out = acc / (2 * r + 1)
    return out

# Resort walls that are floodlit at night: share of the wall's own colour given off, in linear light, so the glow is
# still visible once the texture is decoded from sRGB. Walls only, never the window panes.
FLOOD = {'fac8': .04, 'fac16': .10, 'fac17': .10, 'fac18': .11, 'fac19': .09, 'fac22': .13, 'fac23': .04, 'fac26': .09}
FLOOD_PINK = np.array([1.0, .42, .62], np.float32)
FLOOD_TINT = np.array([1.0, .84, .62], np.float32)            # warm white floodlights
def to_lin(v): return np.where(v <= .04045, v / 12.92, ((np.maximum(v, 0) + .055) / 1.055) ** 2.4)
def to_srgb(v): return np.where(v <= .0031308, v * 12.92, 1.055 * np.maximum(v, 0) ** (1 / 2.4) - .055)

def finish(c, name, wrap_v=True):
    """Derive normal, parallax height and cavity AO from the height field and write all maps."""
    Hs = blur(c.H, 1)
    dx = (np.roll(Hs, -1, 1) - np.roll(Hs, 1, 1)) * c.ppm_x / 2
    dy = (np.roll(Hs, -1, 0) - np.roll(Hs, 1, 0)) * c.ppm_y / 2
    if not wrap_v: dy[0] = dy[1]; dy[-1] = dy[-2]
    n = np.stack([-dx, -dy, np.ones_like(dx)], -1); n /= np.linalg.norm(n, axis=-1, keepdims=True)
    cav = np.clip(blur(c.H, 6) - c.H, 0, .25) / .25          # recesses get darker towards their walls
    ao = 1 - .55 * cav
    alb = np.clip(c.A * ao[..., None], 0, 1)
    height = np.clip(.5 + c.H, 0, 1)
    save(alb, os.path.join(OUT, name + '_a.png'), srgb=True)
    save(np.stack([c.M, c.M, c.M, c.S], -1), os.path.join(OUT, name + '_ms.png'))
    save(n * .5 + .5, os.path.join(OUT, name + '_n.png'))
    save(np.stack([height] * 3, -1), os.path.join(OUT, name + '_h.png'))
    wall = (c.M < .1) & (c.S < .42)                              # painted / rendered wall and stone trim, not glass or metal
    if name in FLOOD: c.E = np.where(wall[..., None], to_srgb(np.clip(to_lin(c.E) + to_lin(alb) * FLOOD[name] * (FLOOD_PINK if name == 'fac22' else FLOOD_TINT), 0, 1)), c.E)
    c.E = np.clip(c.E, 0, 1)
    save(c.E, os.path.join(OUT, name + '_e.png'), srgb=True)
    m4 = np.ones(wall.shape + (4,), np.float32); m4[..., 3] = blur(wall.astype(np.float32), 1)
    save(m4, os.path.join(OUT, name + '_d.png'))                 # where the stucco detail layer shows (alpha)
    if PREV:
        lit = np.clip((n @ np.array([-.45, .35, .82], np.float32)) * .8 + .25, 0, 1.2)
        save(np.clip(alb * lit[..., None], 0, 1), os.path.join(PREV, name + '_shade.png'), srgb=True)
        save(np.clip(alb * .08 + c.E, 0, 1), os.path.join(PREV, name + '_night.png'), srgb=True)
    print('[FACADE]', name, 'done', flush=True)

def save(arr, path, srgb=False):
    h, w = arr.shape[:2]
    im = bpy.data.images.new(os.path.basename(path), w, h, alpha=True, float_buffer=False)
    im.colorspace_settings.name = 'sRGB' if srgb else 'Non-Color'
    a = np.ones((h, w, 4), np.float32); a[..., :arr.shape[2]] = arr
    im.pixels.foreach_set(np.clip(a, 0, 1).ravel())
    im.filepath_raw = path; im.file_format = 'PNG'; im.save(); bpy.data.images.remove(im)

# Room lights: mostly warm white (2700-3500 K); bright neutral and cool TV glow are rare.
WARM2 = np.array([1.0, .80, .52], np.float32); NEUT = np.array([1.0, .88, .70], np.float32)
BRIGHT = np.array([1.0, .95, .86], np.float32); TV = np.array([.55, .70, 1.0], np.float32)

def window_pane(c, x0, y0, x1, y1, glass, depth, tower=False, lit_p=.35, bright=1.0, metal=None):
    """Glass with per-window life. By day: a clean pane with a sky gradient and, behind it, faint blinds or curtains.
    By night: rooms lit in warm white at uneven brightness, clustered by floor and by suite, seldom a TV's cool glow."""
    r = c.rng
    k = .94 + .12 * r.random()
    if metal is None:
        # clear double glazing in a wall: about 11 % reflection, a dark room behind it, often a sheer curtain
        lum = float(glass.mean()); tint = glass / max(lum, 1e-3)
        curtain = r.random()
        base = np.clip(tint * .30 + .70, .75, 1.15) * (.40 if curtain < .42 else r.uniform(.50, .66)) * k
        c.rect(x0, y0, x1, y1, h=-depth, col=base.astype(np.float32), metal=.5 if curtain < .42 else .30, smooth=.94)
    else:
        c.rect(x0, y0, x1, y1, h=-depth, col=glass * k, metal=metal, smooth=.95)
    rs, cs = c.box(x0, y0, x1, y1)
    if rs.stop <= rs.start or cs.stop <= cs.start: return
    c.A[rs, cs] *= np.linspace(.90, 1.12, rs.stop - rs.start, dtype=np.float32)[:, None, None]   # sky reflection towards the top
    hgt = y1 - y0
    blind = r.random() < (.12 if tower else .38)
    bl = hgt * r.uniform(.2, 1.0) if blind else 0.0
    rs2, cs2 = c.box(x0, y1 - bl, x1, y1)
    if blind and rs2.stop > rs2.start:
        bc = np.array([.80, .78, .74], np.float32) * r.uniform(.85, 1.08)
        al = .16 if tower else .5                                # behind tinted glass a blind only tints the pane
        slat = 1 - .12 * ((np.arange(rs2.stop - rs2.start) % 4 == 0).astype(np.float32))[:, None, None]
        c.A[rs2, cs2] = c.A[rs2, cs2] * (1 - al) + bc * slat * al
    # night
    px, py = min(c.W - 1, int((x0 + x1) * .5 * c.ppm_x)), min(c.Hp - 1, int((y0 + y1) * .5 * c.ppm_y))
    p = lit_p * float(np.clip(1 + .9 * c.litmap[py, px], .1, 1.9))
    last = c._last
    same = last is not None and abs(x0 - last[0]) < .3 and r.random() < (.45 if tower else .15)
    if same or r.random() < p:
        if same: col, b = last[1], last[2] * r.uniform(.85, 1.1)
        else:
            u = r.random()
            col = WARM2 if u < .62 else NEUT if u < .86 else BRIGHT if u < .95 else TV
            b = float(np.clip(np.exp(r.normal(-1.05, .55)), .1, 1.0)) * (.55 if u >= .95 else 1.0)
        b = min(1.0, b)
        rows = rs.stop - rs.start
        grad = np.linspace(r.uniform(.5, 1), r.uniform(.5, 1), rows, dtype=np.float32)
        if blind: grad[np.arange(rows) >= rows - int(bl * rows / max(hgt, 1e-3))] *= .4   # light behind blinds is dim (top rows)
        c.E[rs, cs] = np.clip(col[None, None, :] * (b * bright) * grad[:, None, None], 0, 1)
        c._last = (x1, col, b)
    else:
        c._last = None

def frame(c, x0, y0, x1, y1, w, col, depth_out, metal=.3, smooth=.45):
    for (a0, b0, a1, b1) in ((x0 - w, y0 - w, x1 + w, y0), (x0 - w, y1, x1 + w, y1 + w), (x0 - w, y0, x0, y1), (x1, y0, x1 + w, y1)):
        c.rect(a0, b0, a1, b1, h=depth_out, col=col, metal=metal, smooth=smooth)

def wall_base(c, col, smooth=.18, grain=.035, seed=1):
    n1 = c.noise(.35, grain, seed); n2 = c.noise(2.5, grain * .8, seed + 1); n3 = c.noise(.05, grain * .5, seed + 2)
    k = 1 + n1 + n2 + n3
    c.A[:] = col[None, None, :] * k[..., None]
    c.H[:] = (n3 * .004)
    c.S[:] = smooth; c.M[:] = 0
    # weathering streaks below sills etc. come later; slight darkening towards the bottom of each floor
    stain = np.clip(c.noise(1.2, .06, seed + 3), -.06, .06)
    c.A *= (1 + stain)[..., None]

BAY, FLOOR = 4.0, 3.6
FW, FH, PX = 32.0, 28.8, 1024

def facade_punched(name, wall, glass, trim, seed, paired=False):
    c = Canvas(FW, FH, PX, PX, seed); wall_base(c, hexc(wall), seed=seed)
    trimc = hexc(trim)
    for fl in range(8):
        y = fl * FLOOR
        c.rect(0, y + 3.35, FW, y + 3.6, h=.03, col=trimc * .97, smooth=.22)            # floor band
        c.rect(0, y + 3.33, FW, y + 3.35, h=.015, col=trimc * .8)
        for bx in range(8):
            x = bx * BAY
            wins = [(x + .5, x + 1.7), (x + 2.3, x + 3.5)] if paired else [(x + 1.1, x + 2.9)]
            for (a, b) in wins:
                y0, y1 = y + .95, y + 2.75
                c.rect(a - .07, y0 - .02, b + .07, y1 + .07, h=-.12, col=hexc(wall) * .78)  # reveal
                frame(c, a, y0, b, y1, .06, trimc, -.08)
                window_pane(c, a, y0, b, y1, hexc(glass), .16)
                mid = (a + b) / 2
                c.rect(mid - .03, y0, mid + .03, y1, h=-.10, col=trimc * .95, metal=.2, smooth=.4)   # mullion
                c.rect(a, y0 + (y1 - y0) * .68, b, y0 + (y1 - y0) * .68 + .05, h=-.10, col=trimc * .95, metal=.2, smooth=.4)
                c.rect(a - .14, y0 - .12, b + .14, y0 - .02, h=.06, col=trimc * 1.02, smooth=.3)   # sill
                # rain stain under the sill
                rs, cs = c.box(a - .1, y0 - 1.0, b + .1, y0 - .12)
                if rs.stop > rs.start:
                    g = np.linspace(.93, 1.0, rs.stop - rs.start, dtype=np.float32)[::-1][:, None, None]
                    c.A[rs, cs] *= g
    finish(c, name)

def facade_ribbon(name, wall, glass, trim, seed):
    c = Canvas(FW, FH, PX, PX, seed); wall_base(c, hexc(wall), smooth=.22, seed=seed)
    trimc = hexc(trim)
    for fl in range(8):
        y = fl * FLOOR
        y0, y1 = y + 1.0, y + 2.6
        c.rect(0, y0 - .05, FW, y1 + .05, h=-.1, col=hexc(wall) * .75)
        for bx in range(16):
            a, b = bx * 2.0 + .05, bx * 2.0 + 1.95
            window_pane(c, a, y0, b, y1, hexc(glass), .14)
        for bx in range(17):
            xm = bx * 2.0
            c.rect(xm - .05, y0, xm + .05, y1, h=-.06, col=trimc, metal=.6, smooth=.55)
        c.rect(0, y0 - .06, FW, y0, h=-.06, col=trimc, metal=.6, smooth=.55)
        c.rect(0, y1, FW, y1 + .06, h=-.06, col=trimc, metal=.6, smooth=.55)
        c.rect(0, y + 3.3, FW, y + 3.6, h=.05, col=hexc(wall) * 1.05)
    finish(c, name)

def facade_curtain(name, glass, mull, spandrel, seed, fins=0.0, fin_every=2.0, mod=1.333, stripes=None, neon=None, hfins=None, lit=.24, pane_metal=None):
    c = Canvas(FW, FH, PX, PX, seed)
    c.A[:] = hexc(spandrel); c.M[:] = .7; c.S[:] = .8
    for fl in range(8):
        y = fl * FLOOR
        y0, y1 = y + .95, y + 3.45
        n = int(round(FW / mod))
        for k in range(n):
            a, b = k * mod + .03, (k + 1) * mod - .03
            window_pane(c, a, y0, b, y1, hexc(glass), .05, tower=True, lit_p=lit, metal=.92 if pane_metal is None else pane_metal)
        # spandrel (opaque glass) with a subtle different tint + horizontal transoms
        c.rect(0, y + .0, FW, y + .95, h=-.03, col=hexc(spandrel), metal=.8, smooth=.9)
        c.rect(0, y + .92, FW, y + 1.0, h=.03, col=hexc(mull), metal=.85, smooth=.6)
        c.rect(0, y + 3.42, FW, y + 3.5, h=.03, col=hexc(mull), metal=.85, smooth=.6)
        for k in range(n + 1):
            xm = k * mod
            c.rect(xm - .045, y, xm + .045, y + FLOOR, h=.05, col=hexc(mull), metal=.85, smooth=.6)
    if stripes:
        for fl in range(0, 8, 2):
            y = fl * FLOOR
            c.rect(0, y + .05, FW, y + .65, h=.06, col=hexc(stripes), metal=.1, smooth=.5, emit=hexc(stripes) * .55)
    if neon:
        k = 0
        while k * mod < FW + .01:
            xm = k * mod
            c.rect(xm - .03, 0, xm + .03, FH, h=.07, col=hexc(neon), metal=.6, smooth=.7, emit=hexc(neon) * .9)
            k += 1
    if hfins:
        for fl in range(8):
            y = fl * FLOOR + 3.3
            c.rect(0, y, FW, y + .14, h=.3, col=hexc(hfins), metal=.85, smooth=.55)
            c.rect(0, y - .5, FW, y - .44, h=.18, col=hexc(hfins) * .9, metal=.85, smooth=.55)
    if fins:
        k = 0
        while k * fin_every < FW + .01:
            xm = k * fin_every
            c.rect(xm - .09, 0, xm + .09, FH, h=fins, col=hexc(mull) * 1.1, metal=.8, smooth=.55)
            k += 1
    finish(c, name)

def facade_hotel(name, wall, glass, band, seed):
    """cream hotel tower: tall paired windows, vertical piers, strong horizontal bands"""
    c = Canvas(FW, FH, PX, PX, seed); wall_base(c, hexc(wall), smooth=.25, seed=seed)
    for fl in range(8):
        y = fl * FLOOR
        for bx in range(8):
            x = bx * BAY
            for (a, b) in ((x + .35, x + 1.85), (x + 2.15, x + 3.65)):
                y0, y1 = y + .55, y + 3.05
                c.rect(a - .05, y0 - .05, b + .05, y1 + .05, h=-.08, col=hexc(wall) * .8)
                window_pane(c, a, y0, b, y1, hexc(glass), .12, tower=True, lit_p=.28)
                c.rect((a + b) / 2 - .025, y0, (a + b) / 2 + .025, y1, h=-.08, col=hexc(band) * .6, metal=.5, smooth=.5)
            c.rect(x - .12, y, x + .12, y + FLOOR, h=.08, col=hexc(wall) * 1.04)        # pier
        c.rect(FW - .12, y, FW + .12, y + FLOOR, h=.08, col=hexc(wall) * 1.04)
        c.rect(0, y + 3.2, FW, y + 3.6, h=.06, col=hexc(band), smooth=.3)
    finish(c, name)

def facade_bays(name, wall, glass, trim, seed, bay=4.0, pilaster=.0, cornice_every=4):
    c = Canvas(FW, FH, PX, PX, seed); wall_base(c, hexc(wall), smooth=.25, seed=seed)
    n = int(round(FW / bay))
    for bx in range(n):
        x = bx * bay
        for fl in range(0, 8, 2):
            y = fl * FLOOR
            a, b = x + bay * .22, x + bay * .78
            c.rect(a - .06, y + .5, b + .06, y + 2 * FLOOR - .35, h=-.1, col=hexc(wall) * .82)
            for f2 in range(2):
                yy = y + f2 * FLOOR
                window_pane(c, a, yy + .55, b, yy + FLOOR - .3, hexc(glass), .14, tower=True, lit_p=.3)
                c.rect(a, yy + FLOOR - .32, b, yy + FLOOR - .1, h=-.09, col=hexc(trim) * .7, metal=.3, smooth=.4)
            c.rect((a + b) / 2 - .03, y + .5, (a + b) / 2 + .03, y + 2 * FLOOR - .35, h=-.08, col=hexc(trim), metal=.3, smooth=.4)
        if pilaster: c.rect(x - pilaster / 2, 0, x + pilaster / 2, FH, h=.1, col=hexc(wall) * 1.05)
    if pilaster: c.rect(FW - pilaster / 2, 0, FW + pilaster / 2, FH, h=.1, col=hexc(wall) * 1.05)
    for fl in range(0, 8, cornice_every):
        y = fl * FLOOR
        c.rect(0, y, FW, y + .45, h=.12, col=hexc(trim), smooth=.3)
        c.rect(0, y + .45, FW, y + .55, h=.07, col=hexc(trim) * .85)
    finish(c, name)

def facade_industrial(name, metal_col, seed):
    c = Canvas(FW, FH, PX, PX, seed)
    base = hexc(metal_col)
    rib = (np.sin(c.X / .2 * 2 * np.pi) > .55).astype(np.float32)
    c.H[:] = rib * .025
    c.A[:] = base[None, None, :] * (1 + c.noise(3, .06, seed) + c.noise(.4, .03, seed + 1))[..., None] * (1 - .06 * rib)[..., None]
    c.M[:] = .55; c.S[:] = .35
    for fl in range(8):
        y = fl * FLOOR
        if fl == 0:
            for bx in range(8):
                x = bx * BAY
                if bx % 2 == 0:   # roller door
                    c.rect(x + .4, 0, x + 3.6, 3.2, h=-.08, col=base * .7, metal=.6, smooth=.3)
                    rs, cs = c.box(x + .4, 0, x + 3.6, 3.2)
                    lines = (np.arange(rs.stop - rs.start) % 5 == 0).astype(np.float32)[:, None]
                    c.H[rs, cs] = -.08 - .01 * lines; c.A[rs, cs] *= (1 - .2 * lines)[..., None]
                    frame(c, x + .4, 0, x + 3.6, 3.2, .1, base * .5, .02)
                else:
                    c.rect(x + 1.4, 0, x + 2.5, 2.2, h=-.06, col=hexc('3a3d42'), metal=.4, smooth=.4)
                    window_pane(c, x + 1.6, 1.4, x + 2.3, 2.0, hexc('2b3036'), .07)
        else:
            for bx in range(0, 8, 2):
                x = bx * BAY
                y0, y1 = y + 2.0, y + 2.9
                window_pane(c, x + .6, y0, x + 3.4, y1, hexc('3a4650'), .06, lit_p=.15)
                frame(c, x + .6, y0, x + 3.4, y1, .05, base * .6, .01)
    finish(c, name)

def shopfront(name, seed, lobby=False):
    W, Hm = 32.0, 4.5
    c = Canvas(W, Hm, 1024, 256, seed)
    stone = hexc('d8cfc0') if not lobby else hexc('cbbfa9')
    wall_base(c, stone, smooth=.35, grain=.03, seed=seed)
    r = c.rng
    if lobby:
        for k in range(8):
            x = k * 4.0
            c.rect(x + .35, .15, x + 3.65, 4.1, h=-.15, col=hexc('2a3238'))
            window_pane(c, x + .35, .15, x + 3.65, 4.1, hexc('33414a'), .15, tower=True, lit_p=.9, bright=2.4)
            for m in (1.45, 2.55):
                c.rect(x + m - .03, .15, x + m + .03, 4.1, h=-.1, col=hexc('b08d57'), metal=.9, smooth=.7)
            c.rect(x + .35, 2.8, x + 3.65, 2.86, h=-.1, col=hexc('b08d57'), metal=.9, smooth=.7)
            c.rect(x - .3, 0, x + .3, 4.5, h=.15, col=stone * 1.03)
        c.rect(W - .3, 0, W + .3, 4.5, h=.15, col=stone * 1.03)
        c.rect(0, 4.1, W, 4.5, h=.12, col=stone * .95)
        finish(c, name, wrap_v=False); return
    for u in range(4):
        x = u * 8.0
        c.rect(x - .25, 0, x + .25, 4.5, h=.07, col=stone * 1.02, smooth=.3)             # pilasters
        sign_col = np.array(r.choice([[.85, .15, .2], [.1, .45, .85], [.95, .7, .1], [.15, .65, .35], [.8, .2, .7], [.95, .95, .95]]), np.float32)
        c.rect(x + .25, 3.35, x + 7.75, 4.3, h=.02, col=hexc('1f2124'), metal=.3, smooth=.5)   # sign band
        c.rect(x + 1.2, 3.5, x + 6.8, 4.15, h=.05, col=sign_col * .8, smooth=.6, emit=sign_col * 1.0)
        c.rect(x + .25, .0, x + 7.75, .45, h=.0, col=hexc('3b3a39'), smooth=.5)             # bulkhead
        door_x = x + r.choice([1.0, 3.4, 5.6])
        panes = [(x + .35, door_x - .05), (door_x + 1.35, x + 7.65)]
        for (a, b) in panes:
            if b - a < .5: continue
            n = max(1, int((b - a) / 1.6))
            for k in range(n):
                pa, pb = a + (b - a) * k / n + .03, a + (b - a) * (k + 1) / n - .03
                window_pane(c, pa, .5, pb, 3.2, hexc('2e3a42'), .12, lit_p=.85, bright=2.4)
            frame(c, a, .5, b, 3.2, .05, hexc('222326'), -.04, metal=.6, smooth=.5)
        c.rect(door_x, 0, door_x + 1.3, 2.5, h=-.16, col=hexc('25292d'))
        window_pane(c, door_x + .08, .05, door_x + 1.22, 2.42, hexc('313b42'), .14, lit_p=.9, bright=2.4)
        frame(c, door_x + .08, .05, door_x + 1.22, 2.42, .06, hexc('8a8f94'), -.1, metal=.9, smooth=.6)
        c.rect(door_x + .55, 1.0, door_x + .6, 1.4, h=-.05, col=hexc('c9ced3'), metal=1, smooth=.8)
        window_pane(c, door_x + .08, 2.5, door_x + 1.22, 3.2, hexc('2e3a42'), .12, lit_p=.6, bright=2.4)
    c.rect(W - .25, 0, W + .25, 4.5, h=.07, col=stone * 1.02, smooth=.3)
    c.rect(0, 4.3, W, 4.5, h=.1, col=stone * .92)
    finish(c, name, wrap_v=False)

def roof_tex():
    c = Canvas(8.0, 8.0, 512, 512, 77)
    base = hexc('9b9890')
    g = c.noise(.06, .08, 1) + c.noise(.5, .05, 2) + c.noise(2.0, .06, 3)
    c.A[:] = base[None, None, :] * (1 + g)[..., None]
    c.H[:] = c.noise(.05, .006, 4)
    for k in range(5):  # membrane seams
        y = k * 1.6
        c.rect(0, y, 8, y + .04, h=.006, col=base * .82)
    c.S[:] = .12
    finish(c, 'roof')

STYLE_WALLS = ['e9d6b2', 'd9a47a', 'f2e8d8', 'c99773', 'e8cfa6', 'bfa58a']
facade_punched('fac0', STYLE_WALLS[0], '2c3f4a', 'fff7ea', 11)
facade_ribbon('fac1', STYLE_WALLS[1], '2a3a44', 'efe6d8', 12)
facade_punched('fac2', STYLE_WALLS[2], '263c4a', 'c98f5a', 13, paired=True)
facade_punched('fac3', STYLE_WALLS[3], '2b3940', 'efe2c9', 14)
facade_ribbon('fac4', STYLE_WALLS[4], '24404c', '6b6f75', 15)
facade_punched('fac5', STYLE_WALLS[5], '283844', 'f4ead8', 16, paired=True)
facade_curtain('fac6', '5a4230', '3a2a1c', '4a3626', 21)                       # bronze glass tower
facade_curtain('fac7', '2f5560', 'b8c2c8', '35505a', 22, fins=.28, fin_every=2.667)   # blue-green glass with fins
facade_hotel('fac8', 'ece2cf', '2a3842', 'd8c9ad', 23)                        # cream hotel tower
facade_curtain('fac9', '8a6a2a', '6e5420', '7a5c26', 24, mod=1.6, neon='e0b04a')  # gold glass tower (Mandalay Bay neon)
facade_industrial('fac10', 'a9a69c', 25)
# Strip resorts (colours from the resort research; daylight estimates)
facade_curtain('fac11', '6e4b2f', '4a3220', '5a3d27', 41, mod=1.6, stripes='ece8e1')          # Wynn / Encore: bronze glass, white stripe every 2 floors
facade_curtain('fac12', '1d7a58', 'cfe3d8', '176448', 42, mod=1.5, lit=.22)                     # MGM Grand: emerald glass
facade_curtain('fac13', 'c8a24f', 'f2f0ea', 'f2f0ea', 43, mod=2.0, stripes='f2f0ea')            # Mirage / Golden Nugget: gold glass rows, white bands
facade_curtain('fac14', 'a5adb4', 'b7bec4', '7d8e9c', 44, mod=1.5, hfins='b7bec4')              # Aria / Vdara: silver-blue glass, sunshade fins
facade_curtain('fac15', '70808f', 'a9b4be', '4b5a68', 45, fins=.18, fin_every=1.6, mod=1.6)    # Cosmopolitan: blue glass, vertical mullions
facade_bays('fac16', 'eadcc2', '6a7278', 'f3e9d6', 46, bay=4.0, cornice_every=4)               # Bellagio: cream render, grey windows in tall bays
facade_punched('fac17', 'e9d6b9', '5f574d', 'f3e8d6', 47, paired=True)                         # Venetian / Palazzo: sand cream, bronze-grey glass
facade_bays('fac18', 'edeae2', '66747f', 'f6f3ea', 48, bay=4.0, pilaster=.5, cornice_every=8)  # Caesars: ivory, grey-blue windows, pilasters
facade_hotel('fac19', 'd99474', '4a4f52', 'f4e8da', 49)                                        # Treasure Island: coral walls, white trim
facade_curtain('fac20', '2f66a6', 'c9d8e8', '2b5c94', 50, mod=1.4, lit=.24)                     # Fontainebleau: cobalt glass
facade_curtain('fac21', '6a747e', '5c636b', '343940', 51, mod=1.6, lit=.2, pane_metal=.6)                      # Luxor towers: black glass
facade_hotel('fac22', 'efe8e2', '56595c', 'f1dcd8', 52)                                        # Flamingo: off-white grid, pink floodlights
facade_hotel('fac23', 'f0ede6', '4f565b', 'e7e2d8', 53)                                        # white hotel grid: Harrah's, Park MGM, Westgate, Excalibur, Circus Circus
facade_hotel('fac24', 'd2bd9a', '545a5c', 'e2d3b7', 54)                                        # tan hotel grid: Horseshoe, Sahara, Signature
facade_curtain('fac25', '8a3a28', '4c2018', '642a1e', 55, mod=1.6, lit=.2)                      # Resorts World: red-bronze glass
facade_hotel('fac26', 'efe4cb', 'a8853c', 'd9bd78', 56)                                        # Golden Nugget: cream with gold glass
shopfront('shop0', 31)
shopfront('shop1', 32, lobby=True)
roof_tex()
print('[FACADE] ALL DONE', flush=True)
