# photo_lips.py: takes the purple out of the lips of a photo texture made by photo_project.py (men look like they wear lipstick otherwise).
# Blender -b --python photo_lips.py -- <in photo.png> <model_m2.png> <out photo.png> [strength]
import bpy, sys, numpy as np
a = sys.argv[sys.argv.index('--') + 1:]; src, mask, dst = a[:3]; k = float(a[3]) if len(a) > 3 else 1
def load(p):
    im = bpy.data.images.load(p); im.colorspace_settings.name = 'Non-Color'; w, h = im.size; px = np.empty(w * h * 4, np.float32); im.pixels.foreach_get(px); return px.reshape(h, w, 4)
p = load(src); m2 = load(mask); H, W = p.shape[:2]; h, w = m2.shape[:2]; m = m2[(np.arange(H) * h // H)][:, (np.arange(W) * w // W), 0] * (p[..., 3] > .02) * k; d = p[..., :3] ** 2 * 4; sel = m > .5; print('lip texels', int(sel.sum()), 'ratio before', d[sel].mean(0))
L = d @ np.array([.2126, .7152, .0722], np.float32); want = np.stack([L * 1.30, L * .92, L * .88], -1) * 1.12; d = d + (want - d) * (m * .97)[..., None]; print('ratio after', d[sel].mean(0)); p[..., :3] = np.sqrt(np.clip(d, 0, 4) / 4)
o = bpy.data.images.new('o', W, H, alpha=True); o.colorspace_settings.name = 'Non-Color'; o.alpha_mode = 'CHANNEL_PACKED'; o.pixels.foreach_set(p.astype(np.float32).ravel()); o.filepath_raw = dst; o.file_format = 'PNG'; o.save()
