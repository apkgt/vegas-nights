# Licence plate atlas for Vegas Nights: eight Nevada-style 12 x 6 in plates (sky-blue band, mountain silhouette, red
# NEVADA, serial number, SILVER STATE, bolt holes) laid out 2 x 4 in one 1024 x 1024 texture.
# Run: Blender -b --factory-startup --disable-autoexec --python blender_plates.py -- <out.png> [font.ttf]
import bpy, bmesh, sys, random, math

argv = sys.argv[sys.argv.index('--') + 1:]
OUT = argv[0]
FONT = argv[1] if len(argv) > 1 else '/System/Library/Fonts/Supplemental/DIN Condensed Bold.ttf'
COLS, ROWS = 2, 4                    # each plate is 2 x 1 units = 512 x 256 px

bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
font = bpy.data.fonts.load(FONT)
rng = random.Random(4417)

def lin(h):
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple(x / 12.92 if x <= .04045 else ((x + .055) / 1.055) ** 2.4 for x in c) + (1.0,)

def poly(pts, z, col, name='p'):
    bm = bmesh.new(); vs = [bm.verts.new((x, y, z)) for x, y in pts]; bm.faces.new(vs)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); sc.collection.objects.link(ob); ob.color = lin(col); return ob

def rect(x0, y0, x1, y1, z, col): return poly([(x0, y0), (x1, y0), (x1, y1), (x0, y1)], z, col, 'r')

def disc(cx, cy, r, z, col, n=20): return poly([(cx + r * math.cos(2 * math.pi * i / n), cy + r * math.sin(2 * math.pi * i / n)) for i in range(n)], z, col, 'd')

def text(s, x, y, size, z, col, spacing=1.0):
    cu = bpy.data.curves.new('t', 'FONT'); cu.body = s; cu.font = font; cu.size = size
    cu.align_x = 'CENTER'; cu.align_y = 'CENTER'; cu.space_character = spacing
    ob = bpy.data.objects.new('t', cu); sc.collection.objects.link(ob); ob.location = (x, y, z); ob.color = lin(col); return ob

def serial():
    L = 'ABCDEFGHJKLMNPRSTUVWXYZ'
    if rng.random() < .5: return f'{rng.randint(1, 9)}{rng.choice(L)}{rng.choice(L)} {rng.randint(0, 9)}{rng.randint(0, 9)}{rng.randint(0, 9)}'
    return f'{rng.randint(100, 999)} {rng.choice(L)}{rng.randint(0, 9)}{rng.randint(0, 9)}'

for i in range(COLS * ROWS):
    ox, oy = (i % COLS) * 2.0, (i // COLS) * 1.0
    rect(ox, oy, ox + 2, oy + 1, 0, '1c2230')                                  # frame / bleed
    rect(ox + .02, oy + .02, ox + 1.98, oy + .98, .001, 'f4f5f2')              # plate
    for k in range(6):                                                         # sky band fading to white
        f = k / 6
        top = oy + .98 - f * .46; bot = top - .46 / 6 - .001
        rect(ox + .02, bot, ox + 1.98, top, .002 + k * 1e-4, ['8fc0e8', 'a3cbec', 'b8d7f0', 'cde3f4', 'e0eef8', 'eef5fa'][k])
    ridge = [(ox + .02, oy + .40)]
    x = ox + .02
    while x < ox + 1.98:
        x = min(ox + 1.98, x + rng.uniform(.08, .2)); ridge.append((x, oy + rng.uniform(.38, .60)))
    poly(ridge + [(ox + 1.98, oy + .30), (ox + .02, oy + .30)], .003, 'b9c3cf', 'm')   # mountains
    rect(ox + .02, oy + .02, ox + 1.98, oy + .30, .0031, 'f4f5f2')
    text('NEVADA', ox + 1.0, oy + .83, .23, .01, 'b01e2a', 1.12)
    text(serial(), ox + 1.0, oy + .47, .56, .011, '15245c', 1.05)
    text('THE SILVER STATE', ox + 1.0, oy + .11, .11, .012, '15245c', 1.1)
    for hx in (ox + .42, ox + 1.58):                                            # holes 7 in apart
        for hy in (oy + .9, oy + .1): disc(hx, hy, .028, .013, '6b6f76')

cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
cam.data.type = 'ORTHO'; cam.data.ortho_scale = 4.0; cam.location = (2.0, 2.0, 5.0)
sc.render.engine = 'BLENDER_WORKBENCH'
sc.display.shading.light = 'FLAT'; sc.display.shading.color_type = 'OBJECT'
sc.display.shading.show_object_outline = False; sc.display.shading.show_cavity = False; sc.display.shading.show_shadows = False
sc.display.render_aa = '16'
sc.view_settings.view_transform = 'Standard'; sc.view_settings.look = 'None'
sc.render.resolution_x = sc.render.resolution_y = 1024; sc.render.film_transparent = False
sc.render.image_settings.file_format = 'PNG'; sc.render.filepath = OUT
bpy.ops.render.render(write_still=True)
print('[PLATES] wrote', OUT)
