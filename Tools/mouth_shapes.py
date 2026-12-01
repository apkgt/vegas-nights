# mouth_shapes.py: works out how the face moves when a person talks (jaw open, lips wide, lips round) for one people model and writes the
# moving vertices: Assets/Resources/People/<name>_mouth.bytes (MouthRig.cs turns them into blend shapes when the game starts).
#   Blender -b --factory-startup --disable-autoexec --python mouth_shapes.py -- <model.fbx> <texture folder> <out.bytes> [preview.png]
import bpy, sys, os, math, numpy as np
from mathutils import Vector
a = sys.argv[sys.argv.index('--') + 1:]; FBX, TEX, OUT = a[:3]; PREV = a[3] if len(a) > 3 else None; name = os.path.basename(FBX)[:-4]
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=FBX)
for o in bpy.data.objects:
    if o.type == 'ARMATURE': o.data.pose_position = 'REST'; o.animation_data_clear()
bpy.context.view_layer.update(); ob = bpy.data.objects['Human']; me = ob.data; n = len(me.vertices); M = ob.matrix_world
P = np.array([M @ v.co for v in me.vertices]); R3 = M.to_3x3(); N = np.array([(R3 @ v.normal).normalized() for v in me.vertices])
uv = np.zeros((n, 2)); ul = me.uv_layers[0].data
for l in me.loops: uv[l.vertex_index] = ul[l.index].uv
im = bpy.data.images.load(os.path.join(TEX, name + '_m2.png')); im.colorspace_settings.name = 'Non-Color'; w, h = im.size; px = np.empty(w * h * 4, np.float32); im.pixels.foreach_get(px); px = px.reshape(h, w, 4)
lip = px[np.clip((uv[:, 1] * h).astype(int), 0, h - 1), np.clip((uv[:, 0] * w).astype(int), 0, w - 1), 0]
# connected parts: the little plate that closes the mouth is a part of its own
par = list(range(n))
def find(x):
    while par[x] != x: par[x] = par[par[x]]; x = par[x]
    return x
for e in me.edges: par[find(e.vertices[0])] = find(e.vertices[1])
comp = np.array([find(i) for i in range(n)]); L = lip > .5; c = P[L].mean(0); plug = np.zeros(n, bool)
for k in np.unique(comp[L]):
    s = comp == k
    if s.sum() < 400 and np.abs(P[s] - c).max() < .05: plug |= s
skin = L & ~plug; c = P[skin].mean(0); hw = np.abs(P[skin][:, 0] - c[0]).max()
def ss(e0, e1, x): t = np.clip((x - e0) / (e1 - e0), 0, 1); return t * t * (3 - 2 * t)
# the line between the lips: the inner faces of both lips meet there
inner = skin & (np.abs(N[:, 2]) > .6); xs = P[inner][:, 0] - c[0]; zs = P[inner][:, 2]; A = np.stack([np.ones(len(xs)), xs ** 2], 1); (z0, kz), *_ = np.linalg.lstsq(A, zs, rcond=None)
x = P[:, 0] - c[0]; seam = z0 + kz * x ** 2; front = P[skin][:, 1].min(); print(name, 'lips', int(skin.sum()), 'plate', int(plug.sum()), 'mouth', c.round(4), 'half width %.4f' % hw, 'line %.4f' % z0)
below = P[:, 2] - seam; ahead = ss(c[1] + .080, c[1] + .030, P[:, 1])
low = np.where(lip > .3, np.where(N[:, 2] > .25, np.where(below < .0025, 1., 0.), ss(.0006, -.0014, below)), ss(.001, -.005, below)); low = np.where((lip > .3) & (N[:, 2] < -.35) & (below > -.0025), 0., low)
depth = ss(0, -.022, below); corner = 1 - .72 * ss(.55 * hw, 1.12 * hw, np.abs(x)) * (1 - depth); chin = c[2] - .048; keep = ss(chin - .045, chin - .004, P[:, 2]); side = ss(.078, .045, np.abs(x)); W = low * ahead * corner * keep * side * ~plug
H = np.array((c[0], c[1] + .088, c[2] + .030)); th = math.radians(10.5); q = P - H
rot = np.stack([q[:, 0], q[:, 1] * math.cos(th) - q[:, 2] * math.sin(th), q[:, 1] * math.sin(th) + q[:, 2] * math.cos(th)], 1); dopen = (rot - q) * W[:, None]
# let the movement run out smoothly along the skin towards the corners of the mouth
E = np.array([(e.vertices[0], e.vertices[1]) for e in me.edges]); E = E[~plug[E].any(1)]; deg = np.zeros(n); np.add.at(deg, E[:, 0], 1); np.add.at(deg, E[:, 1], 1); cornerish = ss(.38 * hw, .85 * hw, np.abs(x)) * ss(.03, .012, np.abs(below)) * ss(1.9 * hw, 1.2 * hw, np.abs(x))
for _ in range(14):
    acc = np.zeros((n, 3)); np.add.at(acc, E[:, 0], dopen[E[:, 1]]); np.add.at(acc, E[:, 1], dopen[E[:, 0]]); av = acc / np.maximum(deg, 1)[:, None]; kk = (.55 * np.maximum(cornerish, .12) * (deg > 0))[:, None]; dopen = dopen * (1 - kk) + av * kk
up = ss(.010, .0, np.abs(below)) * (low < .5) * (lip > .15) * ~plug * (1 - ss(.6 * hw, hw, np.abs(x))); dopen[:, 2] += up * .0016; dopen[plug] = (0, .034, -.004)
g = np.exp(-((np.abs(x) - hw) / .013) ** 2 - ((P[:, 2] - z0) / .014) ** 2) * ahead * ~plug; lipw = np.exp(-(x / (hw * 1.5)) ** 4 - ((P[:, 2] - z0) / .013) ** 2) * ahead * ~plug * (P[:, 1] < c[1] + .03)
dwide = np.zeros((n, 3)); dwide[:, 0] = np.sign(x) * g * .0046 + x * lipw * .05; dwide[:, 1] = g * .0022; dwide[:, 2] = g * .0016
dround = np.zeros((n, 3)); dround[:, 0] = -x * lipw * .26; dround[:, 1] = -lipw * .0048; dround[:, 2] = np.where(low > .5, -1, 1) * lipw * (lip > .15) * .0011
for dd in (dwide, dround): dd[plug] = (0, .012, 0)
use = (np.abs(dopen).max(1) > 5e-5) | (np.abs(dwide).max(1) > 5e-5) | (np.abs(dround).max(1) > 5e-5); idx = np.nonzero(use)[0]; print('moving vertices', len(idx), 'jaw drop at the lower lip %.4f' % -dopen[skin][:, 2].min())
hdr = np.array([len(idx), *P.min(0), *P.max(0), c[0], front, z0, hw], np.float32); body = np.concatenate([P[idx], dopen[idx], dwide[idx], dround[idx]], 1).astype(np.float32)
open(OUT, 'wb').write(hdr.astype('<f4').tobytes() + body.astype('<f4').tobytes())
if PREV:
    for o in list(bpy.data.objects):
        if o.type == 'MESH' and o.name != 'Human': bpy.data.objects.remove(o)
    ob.shape_key_add(name='Basis'); inv = M.inverted().to_3x3()
    for nm, dd in (('open', dopen), ('wide', dwide), ('round', dround)):
        kb = ob.shape_key_add(name=nm)
        for i in idx: kb.data[i].co = me.vertices[i].co + inv @ Vector(dd[i])
    m = bpy.data.materials.new('s'); m.use_nodes = True; nt = m.node_tree; b = nt.nodes['Principled BSDF']; b.inputs['Roughness'].default_value = .55; t = nt.nodes.new('ShaderNodeTexImage'); t.image = im; sep = nt.nodes.new('ShaderNodeSeparateColor'); mix = nt.nodes.new('ShaderNodeMix'); mix.data_type = 'RGBA'; nt.links.new(t.outputs[0], sep.inputs[0]); nt.links.new(sep.outputs[0], mix.inputs['Factor'])
    cols = [s for s in mix.inputs if s.type == 'RGBA']; cols[0].default_value = (.62, .36, .25, 1); cols[1].default_value = (.5, .2, .18, 1); nt.links.new([s for s in mix.outputs if s.type == 'RGBA'][0], b.inputs['Base Color'])
    ob.data.materials.clear(); ob.data.materials.append(m); [setattr(pp, 'use_smooth', True) for pp in me.polygons]
    def mat(nm, col): d = bpy.data.materials.new(nm); d.use_nodes = True; d.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = col; return d
    bpy.ops.mesh.primitive_uv_sphere_add(radius=1, location=(c[0], front + .030, z0 - .004), segments=24, ring_count=12); sp = bpy.context.object; sp.scale = (hw * .9, .024, .017); sp.data.materials.append(mat('in', (.05, .01, .01, 1)))
    bpy.ops.mesh.primitive_cylinder_add(radius=1, depth=.0075, location=(c[0], front + .0235, z0 + .0012), vertices=40); tt = bpy.context.object; tt.scale = (hw * .72, .0135, 1); tt.data.materials.append(mat('t', (.75, .70, .60, 1)))
    sc = bpy.context.scene; sc.render.engine = 'CYCLES'; sc.cycles.samples = 24; sc.cycles.use_denoising = True; sc.view_settings.view_transform = 'Standard'; wd = bpy.data.worlds.new('w'); sc.world = wd; wd.use_nodes = True; wd.node_tree.nodes['Background'].inputs[0].default_value = (.7, .75, .8, 1)
    ld = bpy.data.lights.new('l', 'AREA'); ld.energy = 12; ld.size = .6; lo = bpy.data.objects.new('l', ld); sc.collection.objects.link(lo); lo.location = (-.5, -1, 2.1); lo.rotation_euler = (math.radians(55), 0, math.radians(-25)); cam = bpy.data.cameras.new('c'); co = bpy.data.objects.new('c', cam); sc.collection.objects.link(co); sc.camera = co; cam.lens = 85; sc.render.resolution_x = 420; sc.render.resolution_y = 420
    for i, (kk, v, ang) in enumerate((('open', 0, 0), ('open', .45, 0), ('open', 1, 0), ('open', 1, 50), ('wide', 1, 0), ('round', 1, 0))):
        for s in me.shape_keys.key_blocks[1:]: s.value = v if s.name == kk else 0
        p = Vector((math.sin(math.radians(ang)) * .55, -math.cos(math.radians(ang)) * .55, z0 + .03)); co.location = p; co.rotation_euler = (Vector((c[0], c[1] + .04, z0 + .015)) - p).to_track_quat('-Z', 'Y').to_euler(); sc.render.filepath = PREV[:-4] + '_%d.png' % i; bpy.ops.render.render(write_still=True)
