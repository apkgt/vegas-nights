# make_ad.py: cuts the filmed frames (Trailer.cs, -trailer) into the advert, with titles and a soundtrack made only from the game's
# own sound recordings (drums are gun shots and explosions, the deep notes are a truck horn slowed down).
#   Blender -b --factory-startup --disable-autoexec --python make_ad.py -- <frames dir> <Resources/Sfx dir> <out.mp4> <work dir>
import bpy, sys, os, re, math, wave, numpy as np, aud
A_ = sys.argv[sys.argv.index('--') + 1:]; FR, SFX, OUT, WORK = A_[:4]; SKIP = A_[4].split(',') if len(A_) > 4 else []; FPS = 30; SR = 48000; BEAT = 18; W, H = 1920, 1080; os.makedirs(WORK, exist_ok=True)
FONT = '/System/Library/Fonts/Supplemental/Impact.ttf'; names = sorted(os.listdir(FR)); have = {}
for n in names:
    m = re.match(r'([a-z]+\d?)_(\d{4})\.jpg$', n)
    if m: have.setdefault(m.group(1), []).append(n)
# shot, frames, title (text, frame in, frames shown, size)
CUT = [('city', 90, ('THE REAL LAS VEGAS', 12, 66, 120)), ('hero', 72, ('YOUR STORY', 8, 54, 120)), ('drive1', 54, None), ('drive2', 54, ('YOUR STREETS', 4, 44, 120)), ('taxi', 72, ('CALL A CAB. ROB A BANK.', 6, 58, 104)), ('war1', 36, None), ('war2', 72, ('MAKE FRIENDS. MAKE ENEMIES.', 4, 62, 100)), ('road1', 54, ('ONE BILLION PSI', 4, 46, 120)), ('road2', 72, None), ('cops', 72, ('SIX STARS', 6, 60, 150)), ('heli', 36, None), ('black', 36, ('THEN THEY COME', 2, 32, 130)), ('ufo1', 90, None), ('ufo2', 54, None), ('ufo3', 54, None), ('ufo4', 72, None), ('logo', 120, None)]
CUT = [c for c in CUT if (c[0] in ('black', 'logo') or c[0] in have) and c[0] not in SKIP]
if 'war2' in SKIP: CUT = [(n, 54, ('ROB BANKS. MAKE ENEMIES.', 4, 46, 108)) if n == 'war1' else (n, k, ('SIX STARS. THEN THEY COME.', 2, 32, 116)) if n == 'black' and 'cops' in SKIP else (n, k, ti) for n, k, ti in CUT]
start = {}; t = 0; cut = []
for n, k, ti in CUT:
    k = min(k, len(have[n])) if n in have else k; k = max(BEAT // 2, k // (BEAT // 2) * (BEAT // 2)) if n not in ('logo',) else k; cut.append((n, k, ti)); start[n] = t; t += k
TOTAL = t; print('AD', TOTAL, 'frames', [(n, k) for n, k, _ in cut], flush=True)
# ------------------------------------------------------------------ sound
cache = {}
def load(n):
    if n in cache: return cache[n]
    p = next((os.path.join(SFX, f) for f in sorted(os.listdir(SFX)) if os.path.splitext(f)[0] == n and not f.endswith('.meta')), None)
    if not p: print('no sound', n); cache[n] = np.zeros(10); return cache[n]
    s = aud.Sound(p).resample(SR, 1); d = np.array(s.data(), np.float64); d = d.mean(1) if d.ndim > 1 else d; cache[n] = d / max(1e-6, np.abs(d).max()); return cache[n]
def pitch(x, k): n = int(len(x) / k); return np.interp(np.arange(n) * k, np.arange(len(x)), x)
def low(x, fc): X = np.fft.rfft(x); f = np.fft.rfftfreq(len(x), 1 / SR); return np.fft.irfft(X / (1 + (f / fc) ** 4), len(x))
def high(x, fc): return x - low(x, fc)
def fade(x, a=.005, b=.05): x = x.copy(); na = min(len(x), int(a * SR)); nb = min(len(x), int(b * SR)); x[:na] *= np.linspace(0, 1, na); x[len(x) - nb:] *= np.linspace(1, 0, nb); return x
N = int(TOTAL / FPS * SR) + SR; mix = np.zeros((N, 2)); music = np.zeros((N, 2))
def add(x, sec, vol=1, pan=0, bus=None):
    b = mix if bus is None else bus; i = int(sec * SR); j = min(N, i + len(x))
    if j <= i or i < 0: return
    b[i:j, 0] += x[:j - i] * vol * min(1, 1 - pan); b[i:j, 1] += x[:j - i] * vol * min(1, 1 + pan)
def loop(n, sec, a=.2, b=.3):
    x = load(n); k = int(sec * SR); x = np.tile(x, k // max(1, len(x)) + 1)[:k]; return fade(x, a, b)
def T(n, off=0): return start[n] / FPS + off if n in start else -1
def braam(sec): x = load('horn') if len(load('horn')) > 100 else load('truck'); y = pitch(x, .28); y = np.tile(y, 4)[:int(sec * SR)]; e = np.exp(-np.arange(len(y)) / SR * 1.5); return fade(low(y, 420) * e, .01, .4)
kick = low(load('boom_1')[:int(.5 * SR)], 110); kick = kick / max(1e-6, np.abs(kick).max()) * np.exp(-np.arange(len(kick)) / SR * 9); snare = high(load('shotgun_0')[:int(.35 * SR)], 500) * np.exp(-np.arange(len(load('shotgun_0')[:int(.35 * SR)])) / SR * 11); hat = high(load('dry')[:int(.12 * SR)], 2500)
bt = BEAT / FPS; b0 = T('hero'); b1 = T('black') if 'black' in start else TOTAL / FPS; b2 = T('ufo1') if 'ufo1' in start else 1e9; end = T('logo')
for i in range(400):
    s = b0 + i * bt / 2
    if s >= end: break
    if b1 <= s < b2: continue
    hard = s >= T('drive1') if 'drive1' in start else True; k = i % 8
    if k in (0, 3, 4): add(kick, s, .95, 0, music)
    if hard and k in (2, 6): add(snare, s, .34, 0, music)
    if hard: add(hat, s, .10, .35 if i % 2 else -.35, music)
    if k == 0 and (i // 8) % 2 == 0: add(braam(bt * 3.4), s, .42, 0, music)
add(braam(3), 0, .6, 0, music); add(loop('rumble', max(1, b0), .5, .4), 0, .30, 0, music); add(loop('city_far', T('hero') + .4, .4, .4), 0, .5)
if 'hero' in start:
    for i in range(5): add(load('step_%d' % (i % 8)), T('hero', .1 + i * .52), .5, (-.2, .2)[i % 2])
    add(loop('city_near', cut[[c[0] for c in cut].index('hero')][1] / FPS, .1, .2), T('hero'), .3)
if 'drive1' in start: add(loop('eng_sport', 3.6, .05, .25), T('drive1'), .62); add(pitch(load('eng_high')[:int(4 * SR)], 1.12)[:int(3.6 * SR)], T('drive1'), .30); add(load('wind_gust')[:int(1.6 * SR)], T('drive1'), .4, .6); add(fade(load('skid')[:int(1.1 * SR)]), T('drive2', -.25), .22)
if 'taxi' in start: add(load('honk_0'), T('taxi', .3), .4, -.4); add(loop('eng_low', 2.3, .1, .4), T('taxi'), .3); add(load('door_close_0'), T('taxi', 1.9), .5, -.3)
if 'war1' in start:
    for i in range(9): add(load('rifle_%d' % (i % 2)), T('war1', .25 + i * .1), .5, .1)
    for i in range(6): add(load('shell_%d' % (i % 3)), T('war1', .4 + i * .13), .14, .5)
if 'war2' in start: add(load('boom_0'), T('war2', .35), .95); add(load('glass_big_0'), T('war2', .42), .3, .3); add(load('boom_2'), T('war2', 1.05), 1.0, -.2); add(load('crash_l_0'), T('war2', 1.2), .4); add(load('fire_big')[:int(1.6 * SR)], T('war2', .9), .25)
if 'road1' in start: add(load('charge')[:int(1.2 * SR)], T('road1', -.5), .35); add(fade(load('air')[:int(3 * SR)], .02, .5), T('road1', .4), .75); add(loop('ev', 4, .2, .4), T('road1'), .35); add(load('air_pop_0'), T('road1', .4), .7)
if 'road2' in start: add(loop('air', 2.3, .05, .5), T('road2'), .5); add(load('wind')[:int(2.4 * SR)], T('road2'), .3)
if 'cops' in start: add(loop('siren', (cut[[c[0] for c in cut].index('cops')][1]) / FPS + 1, .1, .6), T('cops', -.2), .34, -.3); add(loop('rotor', 2.6, .4, .3), T('cops'), .26, .3)
if 'heli' in start: add(loop('rotor_big', 1.6, .05, .25), T('heli'), .7); add(load('smg_0'), T('heli', .4), .3, .5)
if 'black' in start: add(load('throb')[:int(1.1 * SR)], T('black', .05), .55); add(pitch(load('boom_3'), .5)[:int(2.4 * SR)], T('black'), .55)
if 'ufo1' in start: add(load('arrive')[:int(4 * SR)], T('ufo1', -.35), .85); add(loop('mother', (T('logo') - T('ufo1')) + .2, .3, .5), T('ufo1'), .42); add(braam(3), T('ufo1'), .8)
if 'ufo2' in start: add(loop('ufo', 1.9, .05, .3), T('ufo2'), .55, .3); add(load('plasma_0'), T('ufo2', .5), .5, -.4); add(load('plasma_1'), T('ufo2', .95), .5, .4)
if 'ufo3' in start: add(load('alien_call_1'), T('ufo3', .15), .85); add(load('alien_call_3'), T('ufo3', .95), .6, .3)
if 'ufo4' in start: add(loop('beam', 2.3, .2, .3), T('ufo4'), .4); add(load('crowd_panic')[:int(2.3 * SR)] if len(load('crowd_panic')) > 100 else load('crowd_horror'), T('ufo4'), .3)
add(load('boom_3'), T('logo'), 1.0); add(braam(4), T('logo'), .9); add(load('jackpot_coins')[:int(2.4 * SR)], T('logo', 1.0), .30); add(loop('city_far', 3.6, .2, 1.2), T('logo'), .35)
for x in range(1, len(cut)): add(high(load('wind_gust'), 300)[:int(.5 * SR)][::-1], max(0, start[cut[x][0]] / FPS - .42), .20)
m = mix + music * .9; m = np.tanh(m * 1.05); m *= .97 / max(1e-6, np.abs(m).max()); tail = int(.8 * SR); e = int(TOTAL / FPS * SR); m = m[:e]; m[-tail:] *= np.linspace(1, 0, tail)[:, None]; wp = os.path.join(WORK, 'ad.wav')
with wave.open(wp, 'wb') as w: w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR); w.writeframes((m * 32767).astype('<i2').tobytes())
print('AD sound', wp, 'rms %.1f dB' % (20 * math.log10(np.sqrt((m ** 2).mean()))), flush=True)
# ------------------------------------------------------------------ picture
sc = bpy.context.scene; sc.render.resolution_x = W; sc.render.resolution_y = H; sc.render.resolution_percentage = 100; sc.render.fps = FPS; sc.frame_start = 1; sc.frame_end = TOTAL; sc.view_settings.view_transform = 'Standard'; se = sc.sequence_editor_create(); S = se.strips; font = bpy.data.fonts.load(FONT)
def color(name, ch, a, n, rgb, alpha=1, y=None, h=None):
    c = S.new_effect(name, 'COLOR', ch, a, length=n); c.color = rgb; c.blend_type = 'ALPHA_OVER'; c.blend_alpha = alpha
    if y is not None: c.transform.scale_y = h / H; c.transform.offset_y = y
    return c
def text(s, ch, a, n, size, y=.5, rgb=(1, 1, 1, 1), fin=5, fout=6, x=.5):
    tx = S.new_effect('t' + str(a) + str(ch), 'TEXT', ch, a, length=n); tx.text = s; tx.font = font; tx.font_size = size; tx.color = rgb; tx.location = (x, y); tx.anchor_x = 'CENTER'; tx.anchor_y = 'CENTER'; tx.use_shadow = True; tx.shadow_color = (0, 0, 0, .9); tx.blend_type = 'ALPHA_OVER'
    for f, v in ((a, 0), (a + fin, 1), (a + n - fout, 1), (a + n, 0)): tx.blend_alpha = v; tx.keyframe_insert('blend_alpha', frame=f)
    for f, v in ((a, 1.10), (a + fin + 2, 1.0), (a + n, .965)): tx.transform.scale_x = tx.transform.scale_y = v; tx.transform.keyframe_insert('scale_x', frame=f); tx.transform.keyframe_insert('scale_y', frame=f)
    return tx
for n, k, ti in cut:
    a = start[n] + 1
    if n in have:
        fs = have[n]; skip = max(0, (len(fs) - k) // 2 if n in ('cops',) else 0); st = S.new_image(n, os.path.join(FR, fs[skip]), 1, a, fit_method='FIT')
        for f in fs[skip + 1:skip + k]: st.elements.append(f)
        st.frame_final_duration = k; st.colorspace_settings.name = 'sRGB'
    if n == 'logo':
        src = 'city' if 'city' in have else None
        if src: fs = have[src]; st = S.new_image('logo', os.path.join(FR, fs[0]), 1, a, fit_method='FIT'); [st.elements.append(f) for f in fs[1:k]]; st.frame_final_duration = k; color('dim', 2, a, k, (0.01, 0, .03), .62)
        text('VEGAS', 5, a + 4, k - 4, 300, .60, (1, .82, .36, 1), 4, 14); text('N  I  G  H  T  S', 6, a + 12, k - 12, 120, .40, (1, .22, .55, 1), 5, 14); text('STORY MODE   ·   FREE ROAM   ·   MAC AND WINDOWS', 7, a + 30, k - 30, 44, .25, (1, 1, 1, 1), 8, 14)
    if ti: text(ti[0], 5, a + ti[1], min(ti[2], k - ti[1]), ti[3], .20 if n != 'black' else .5)
for n in ('war2', 'ufo1', 'logo'):
    if n in start: c = color('flash' + n, 8, start[n] + 1, 7, (1, 1, 1), 1); [(setattr(c, 'blend_alpha', v), c.keyframe_insert('blend_alpha', frame=start[n] + 1 + f)) for f, v in ((0, .85), (7, 0))]
color('top', 9, 1, TOTAL, (0, 0, 0), 1, H / 2 - 66, 132); color('bot', 10, 1, TOTAL, (0, 0, 0), 1, -H / 2 + 66, 132); f0 = color('in', 11, 1, 14, (0, 0, 0), 1); [(setattr(f0, 'blend_alpha', v), f0.keyframe_insert('blend_alpha', frame=1 + f)) for f, v in ((0, 1), (13, 0))]; f1 = color('out', 12, TOTAL - 16, 17, (0, 0, 0), 1); [(setattr(f1, 'blend_alpha', v), f1.keyframe_insert('blend_alpha', frame=TOTAL - 16 + f)) for f, v in ((0, 0), (15, 1))]
S.new_sound('ad', wp, 13, 1)
im = sc.render.image_settings; im.media_type = 'VIDEO'; im.file_format = 'FFMPEG'; ff = sc.render.ffmpeg; ff.format = 'MPEG4'; ff.codec = 'H264'; ff.constant_rate_factor = 'HIGH'; ff.ffmpeg_preset = 'GOOD'; ff.gopsize = 30; ff.audio_codec = 'AAC'; ff.audio_bitrate = 256; ff.audio_mixrate = SR; sc.render.filepath = OUT; sc.render.use_sequencer = True; bpy.ops.render.render(animation=True); print('AD WROTE', OUT)
