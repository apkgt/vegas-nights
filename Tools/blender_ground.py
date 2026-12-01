# Ground and wall textures for Vegas Nights, packed from five Poly Haven photo scans (CC0, polyhaven.com):
# asphalt_pit_lane, concrete_pavement_02, sandy_gravel, white_stucco, gravel_floor_02 (2K JPG: diff, nor_gl, rough, ao).
# Run: Blender -b --factory-startup --disable-autoexec --python blender_ground.py -- <polyhaven_dir> <out_dir>
# Expects <polyhaven_dir>/<id>/<map>/<id>_<map>_2k.jpg and writes, per set:
#   <id>_a.jpg colour   <id>_n.jpg normal (OpenGL)   <id>_o.jpg ambient occlusion   <id>_ms.png metal 0 / smoothness in alpha
# plus white_stucco_d.png (neutral-grey detail layer for painted walls) and three large, tileable variation layers
# (macro_road, macro_concrete, macro_sand) that multiply the 2 m photo tiles so their repeat does not show.
import bpy, sys, os, shutil
import numpy as np

argv = sys.argv[sys.argv.index('--') + 1:]
SRC, OUT = os.path.abspath(argv[0]), os.path.abspath(argv[1])
os.makedirs(OUT, exist_ok=True)
SETS = ['asphalt_pit_lane', 'concrete_pavement_02', 'sandy_gravel', 'white_stucco', 'gravel_floor_02']

def src(i, m): return os.path.join(SRC, i, m, f'{i}_{m}_2k.jpg')

def load(path):
    im = bpy.data.images.load(path); im.colorspace_settings.name = 'Non-Color'
    w, h = im.size; a = np.empty(w * h * 4, np.float32); im.pixels.foreach_get(a); bpy.data.images.remove(im)
    return a.reshape(h, w, 4)

def save(rgba, path):
    h, w = rgba.shape[:2]
    im = bpy.data.images.new(os.path.basename(path), w, h, alpha=True, float_buffer=False); im.colorspace_settings.name = 'Non-Color'
    im.pixels.foreach_set(np.clip(rgba, 0, 1).astype(np.float32).ravel())
    im.filepath_raw = path; im.file_format = 'PNG'; im.save(); bpy.data.images.remove(im)

def grey(v, alpha=1.0):
    out = np.ones(v.shape + (4,), np.float32); out[..., :3] = v[..., None]; out[..., 3] = alpha; return out

for i in SETS:
    shutil.copyfile(src(i, 'diff'), os.path.join(OUT, i + '_a.jpg'))
    shutil.copyfile(src(i, 'nor_gl'), os.path.join(OUT, i + '_n.jpg'))
    shutil.copyfile(src(i, 'ao'), os.path.join(OUT, i + '_o.jpg'))
    rough = load(src(i, 'rough'))[..., 0]
    ms = np.zeros(rough.shape + (4,), np.float32); ms[..., 3] = 1 - rough
    save(ms, os.path.join(OUT, i + '_ms.png'))
    d = load(src(i, 'diff'))[..., :3]
    print('[GROUND] %-22s mean colour (sRGB) %.2f %.2f %.2f   mean roughness %.2f' % (i, *d.reshape(-1, 3).mean(0), rough.mean()), flush=True)

# painted stucco as a detail layer: photo luminance x AO around neutral .5 (the shader doubles it)
d = load(src('white_stucco', 'diff'))[..., :3].mean(-1) * load(src('white_stucco', 'ao'))[..., 0]
d = d / d.mean()
save(grey(.5 * np.clip(1 + (d - 1) * 1.6, 0, 2)), os.path.join(OUT, 'white_stucco_d.png'))

# ---- large variation layers: tileable because the noise is built in the frequency domain
N = 1024
fx = np.fft.fftfreq(N)[None, :] * N; fy = np.fft.fftfreq(N)[:, None] * N
def fbm(rng, lo, hi, slope=1.6, aniso=1.0):
    """tileable noise, zero mean and unit variance, with energy between lo and hi cycles per tile"""
    f = np.sqrt((fx * aniso) ** 2 + fy ** 2)
    amp = np.where((f >= lo) & (f <= hi), 1 / np.maximum(f, 1) ** slope, 0)
    n = np.real(np.fft.ifft2(np.fft.fft2(rng.standard_normal((N, N))) * amp))
    return (n - n.mean()) / n.std()
def stamp(a, cx, cy, r, v):
    """soft round stain, wrapping around the tile"""
    R = int(np.ceil(r * 1.5)); ys, xs = np.mgrid[-R:R + 1, -R:R + 1]
    k = np.clip(1.4 - np.sqrt(xs ** 2 + ys ** 2) / r, 0, 1)
    a[np.ix_((np.arange(-R, R + 1) + cy) % N, (np.arange(-R, R + 1) + cx) % N)] += v * k
def walk(a, rng, length, width, v, wander=.09):
    """a wandering sealed crack"""
    x, y, t = rng.random() * N, rng.random() * N, rng.random() * 6.283
    for _ in range(length):
        t += rng.normal(0, wander); x += np.cos(t); y += np.sin(t)
        for ox in range(width):
            for oy in range(width): a[int(y + oy) % N, int(x + ox) % N] = v

# roads: sun-bleached and darker areas, repair patches, tar-sealed cracks, oil drips (36 m tile, 3.5 cm per pixel)
r = np.random.default_rng(11)
m = 1 + .07 * fbm(r, 1, 8) + .035 * fbm(r, 8, 90, 1.0)
for _ in range(16):
    w, h = r.integers(30, 130), r.integers(30, 110); x, y = r.integers(0, N, 2); v = r.choice([-.13, -.09, .07])
    m[np.ix_((np.arange(h) + y) % N, (np.arange(w) + x) % N)] += v
for _ in range(26): stamp(m, *r.integers(0, N, 2), r.uniform(6, 22), -r.uniform(.04, .14))
for _ in range(20): walk(m, r, int(r.integers(90, 420)), int(r.integers(1, 3)), .62)
save(grey(.5 * m), os.path.join(OUT, 'macro_road.png'))
# pavements: water marks, gum spots, worn paths (24 m tile)
r = np.random.default_rng(12)
m = 1 + .055 * fbm(r, 1, 10) + .03 * fbm(r, 10, 120, 1.0)
for _ in range(420): stamp(m, *r.integers(0, N, 2), r.uniform(1.0, 2.2), -r.uniform(.12, .3))
for _ in range(22): stamp(m, *r.integers(0, N, 2), r.uniform(14, 46), -r.uniform(.03, .09))
save(grey(.5 * m), os.path.join(OUT, 'macro_concrete.png'))
# desert and dirt: wind-sorted light and dark sand, faint streaks (70 m tile)
r = np.random.default_rng(13)
m = 1 + .06 * fbm(r, 1, 8) + .045 * fbm(r, 8, 90, 1.1) + .012 * fbm(r, 6, 60, 1.2, aniso=.45) + .03 * fbm(r, 60, 260, .8)
save(grey(.5 * m), os.path.join(OUT, 'macro_sand.png'))
print('[GROUND] ALL DONE', flush=True)
