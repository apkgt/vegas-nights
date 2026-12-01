# make_ad2.py: cuts the two-minute advert. Frames come from Trailer.cs (-trailer and -film), the song is "Midnight Drive" by congusbongus
# (CC0, opengameart.org), every other sound is one of the game's own recordings. All cuts fall on the beat of the song.
#   Blender -b --factory-startup --disable-autoexec --python make_ad2.py -- <frames dir> <Resources/Sfx dir> <song> <out.mp4> <work dir> [crf]
import bpy, sys, os, re, math, wave, numpy as np, aud
FR, SFX, SONG, OUT, WORK = sys.argv[sys.argv.index('--') + 1:][:5]; FPS = 30; SR = 48000; W, H = 1920, 1080; os.makedirs(WORK, exist_ok=True); FONT = '/System/Library/Fonts/Supplemental/Impact.ttf'
BPM, B0 = 160.35, .183; BEAT = 60 / BPM; have = {}
for n in sorted(os.listdir(FR)):
    m = re.match(r'([a-z]+\d?)_(\d{4})\.jpg$', n)
    if m: have.setdefault(m.group(1), []).append(n)
# clip, beats, title, what to use when the clip is missing, first frame
EDIT = [('city', 8, 'LAS VEGAS'), ('street', 8, None), ('lakeb', 8, 'THE WHOLE CITY'), ('wheel', 6, None), ('desert', 6, None), ('sphere', 8, 'EVERY STREET'), ('hero', 8, 'YOUR STORY'), ('phonea', 6, 'ONE PHONE'), ('phonec', 6, None),
 ('drive1', 6, 'DRIVE ANYTHING'), ('drive2', 4, None), ('taxia', 6, 'CALL A CAB'), ('taxic', 6, None), ('talka', 6, None), ('frienda', 6, 'MAKE FRIENDS'), ('friendb', 4, None), ('datea', 4, None), ('dateb', 6, 'FALL IN LOVE'), ('datec', 6, None), ('amba', 4, None), ('ambb', 6, 'CALL FOR HELP'), ('firea', 4, None), ('fireb', 6, None), ('road1', 6, 'ONE BILLION PSI'), ('road2', 8, None),
 ('gunsa', 4, 'GEAR UP'), ('gunsb', 4, None), ('marta', 6, 'ROB ANYTHING'), ('casinoa', 4, None), ('jewela', 4, None), ('banka', 4, None), ('bankc', 6, 'CRACK THE BANK'), ('bankd', 6, None), ('banke', 4, None), ('bankf', 6, None), ('bankg', 4, None), ('vana', 6, None), ('war1', 4, None), ('war2', 6, 'MAKE ENEMIES'), ('copsb', 6, 'FIVE STARS'), ('helib', 4, None), ('army', 6, 'THE ARMY COMES'), ('friendc', 4, None),
 ('black', 4, 'SIX STARS'), ('ufo1', 8, 'THEY COME'), ('shipa', 4, None), ('ufo2', 4, None), ('ufo3', 4, None), ('aliena', 4, None), ('saucera', 4, None), ('beama', 8, None), ('ufo5', 6, None), ('shipb', 6, None), ('logo', 28, None)]
DROP = sys.argv[sys.argv.index('--') + 7].split(',') if len(sys.argv) > sys.argv.index('--') + 7 else []
SPARE = {'street': 'city', 'lakeb': 'city', 'wheel': 'city', 'desert': 'drive2', 'sphere': 'city', 'phonea': 'hero', 'phonec': 'hero', 'taxia': 'drive2', 'taxic': 'taxia', 'amba': 'street', 'ambb': 'amba', 'firea': 'amba', 'fireb': 'firea', 'frienda': 'talka', 'friendb': 'frienda', 'datea': 'talka', 'dateb': 'lake', 'datec': 'dateb', 'gunsa': 'war1', 'gunsb': 'gunsa', 'marta': 'bankc', 'casinoa': 'marta', 'jewela': 'casinoa', 'vana': 'war2', 'helib': 'copsb', 'army': 'war2', 'friendc': 'war1', 'shipa': 'ufo1', 'aliena': 'ufo3', 'saucera': 'ufo2', 'beama': 'ufo1', 'ufo5': 'ufo3', 'shipb': 'ufo1', 'shipc': 'shipb', 'copsb': 'cops', 'talka': 'hero', 'bankg': 'bankf', 'banke': 'bankd'}
GOOD = {'phonec': (0, 33), 'firea': (0, 33), 'datec': (18, 52)}      # only this part of the clip
used = {}; cut = []; beat = 0
def frame(b): return int(round((B0 + b * BEAT) * FPS)) if b > 0 else 0
for n, k, title in EDIT:
    src = n; guard = 0
    while src not in ('black', 'logo') and (src not in have or src in DROP) and guard < 4: src = SPARE.get(src, 'city'); guard += 1
    cut.append((n, src, frame(beat), frame(beat + k), title)); beat += k
TOTAL = cut[-1][3]; start = {c[0]: c[2] / FPS for c in cut}; dur = {c[0]: (c[3] - c[2]) / FPS for c in cut}; print('AD', beat, 'beats', TOTAL, 'frames %.1f s' % (TOTAL / FPS), 'missing:', [c[0] for c in cut if c[1] != c[0]], flush=True)
# ------------------------------------------------------------------ sound
cache = {}
def load(n):
    if n in cache: return cache[n]
    p = next((os.path.join(SFX, f) for f in sorted(os.listdir(SFX)) if os.path.splitext(f)[0] == n and not f.endswith('.meta')), None)
    if not p: print('no sound', n); cache[n] = np.zeros(4800); return cache[n]
    s = aud.Sound(p).resample(SR, 1); d = np.array(s.data(), np.float64); d = d.mean(1) if d.ndim > 1 else d; cache[n] = d / max(1e-6, np.abs(d).max()); return cache[n]
def pitch(x, k): n = int(len(x) / k); return np.interp(np.arange(n) * k, np.arange(len(x)), x)
def high(x, fc): X = np.fft.rfft(x); f = np.fft.rfftfreq(len(x), 1 / SR); return np.fft.irfft(X * (1 - 1 / (1 + (f / fc) ** 4)), len(x))
def fade(x, a=.005, b=.05): x = x.copy(); na = max(1, min(len(x), int(a * SR))); nb = max(1, min(len(x), int(b * SR))); x[:na] *= np.linspace(0, 1, na); x[len(x) - nb:] *= np.linspace(1, 0, nb); return x
N = int(TOTAL / FPS * SR) + SR * 2; fx = np.zeros((N, 2))
def add(x, sec, vol=1, pan=0):
    i = int(sec * SR); j = min(N, i + len(x))
    if i < 0 or j <= i: return
    fx[i:j, 0] += x[:j - i] * vol * min(1, 1 - pan); fx[i:j, 1] += x[:j - i] * vol * min(1, 1 + pan)
def loop(n, sec, a=.12, b=.25): x = load(n); k = max(1, int(sec * SR)); return fade(np.tile(x, k // max(1, len(x)) + 1)[:k], a, b)
def bed(clip, n, vol, pan=0, pre=0, post=0, pk=1):
    if clip in start: x = loop(n, dur[clip] + pre + post); add(pitch(x, pk) if pk != 1 else x, max(0, start[clip] - pre), vol, pan)
def hit(clip, n, off, vol, pan=0, k=1):
    if clip in start: x = load(n); add(fade(pitch(x, k) if k != 1 else x, .002, .08), start[clip] + off, vol, pan)
bed('city', 'wind', .3); bed('street', 'city_near', .5); bed('lakeb', 'fountain', .55); bed('wheel', 'city_far', .5); bed('desert', 'wind', .45); bed('sphere', 'city_far', .5)
for i in range(6): hit('hero', 'step_%d' % (i % 8), .1 + i * .5, .5, (-.2, .2)[i % 2])
bed('hero', 'city_near', .3); hit('phonea', 'click', .3, .5); hit('phonea', 'click', .9, .5); hit('phonea', 'click', 1.4, .5); hit('phonec', 'click', 1.2, .7)
bed('drive1', 'eng_sport', .6, 0, .05, .1); bed('drive2', 'eng_high', .55, 0, 0, .1); hit('drive2', 'wind_gust', 0, .35, .5); hit('taxia', 'honk_0', .25, .45, -.3); bed('taxia', 'eng_low', .3); hit('taxic', 'door_close_0', 0, .55); bed('taxic', 'road', .35); bed('talka', 'murmur', .3); bed('frienda', 'city_near', .25); hit('friendb', 'door_close_1', .1, .5); bed('dateb', 'fountain', .4)
bed('amba', 'siren', .42, 0, 0, .2); bed('firea', 'siren', .4, .2, 0, .3, 1.08); bed('fireb', 'hydrant', .5); bed('fireb', 'fire_big', .35)
hit('road1', 'charge', -.3, .3); hit('road1', 'air_pop_0', .4, .6); bed('road1', 'air', .5); bed('road2', 'air', .4); bed('road2', 'ev', .3); hit('gunsa', 'reload_rifle', .2, .6); hit('gunsb', 'reload_shotgun', .1, .6); hit('gunsb', 'reload_pistol', .9, .5)
hit('marta', 'scream_w_1', .3, .30); hit('casinoa', 'coin_0', .2, .5); hit('casinoa', 'jackpot_coins', .4, .3); hit('jewela', 'glass_big_0', .15, .5); hit('jewela', 'glass_0', .7, .4); hit('bankc', 'scream_w_3', .2, .28); hit('bankc', 'crowd_panic', 0, .25); bed('bankd', 'spin', .4, 0, 0, 0, .7); bed('bankd', 'scrape', .35); hit('banke', 'clang_0', .1, .6, 0, .5); hit('bankf', 'coin_1', .4, .4); hit('bankf', 'shell_1', 1.0, .3); bed('bankg', 'bell', .30); hit('vana', 'boom_1', .25, .8); hit('vana', 'clang_2', .5, .5)
for i in range(9): hit('war1', 'rifle_%d' % (i % 2), .25 + i * .1, .42, .1)
hit('war2', 'boom_0', .35, .85); hit('war2', 'glass_big_1', .45, .35); hit('war2', 'boom_2', 1.05, .9, -.2); bed('copsb', 'siren', .5, -.2, 0, .3); bed('copsb', 'eng_sport', .4); bed('helib', 'rotor_big', .6); bed('army', 'tank', .5); hit('army', 'cannon', .9, .8)
for i in range(5): hit('friendc', 'pistol_%d' % (i % 2), .2 + i * .22, .4, .3)
hit('black', 'throb', 0, .6); hit('black', 'boom_3', 0, .6, 0, .5); hit('ufo1', 'arrive', -.3, .8); bed('ufo1', 'mother', .5, 0, .3, 1.2); bed('shipa', 'mother', .5); bed('ufo2', 'ufo', .6, .2); hit('ufo2', 'plasma_0', .4, .45, -.4); hit('ufo2', 'plasma_1', .9, .45, .4); hit('ufo3', 'alien_call_1', .1, .8); hit('aliena', 'alien_call_3', .05, .6); hit('aliena', 'rifle_0', .4, .45); hit('aliena', 'alien_die_0', .6, .6); hit('saucera', 'boom_1', .2, .7); bed('beama', 'beam', .6); hit('beama', 'beam_tone', 0, .5); hit('beama', 'crowd_horror', .5, .3); hit('ufo5', 'alien_call_2', .4, .6); hit('shipb', 'boom_3', .1, 1.0); hit('shipb', 'boom_2', 1.0, .8, .3); hit('shipc', 'boom_0', .2, .9, -.2); hit('shipc', 'rumble', 0, .6); hit('logo', 'boom_3', 0, .9)
for c in cut[1:]:
    if c[0] in ('lakeb', 'hero', 'drive1', 'road1', 'bankc', 'war2', 'ufo1'): add(high(load('wind_gust'), 300)[:int(.5 * SR)][::-1], max(0, c[2] / FPS - .45), .22)
s = aud.Sound(SONG).resample(SR, 1); sd = np.array(s.data(), np.float64); sd = np.stack([sd, sd], 1) if sd.ndim == 1 else sd[:, :2] if sd.shape[1] >= 2 else np.repeat(sd, 2, 1)
# the song: from its start to beat 280, then its own ending, joined on the bar
def bt(b): return int((B0 + b * BEAT) * SR)
j1 = bt(280); tailbeats = beat - 280; send = len(sd); e0 = send - int((tailbeats * BEAT + .25) * SR); k = round((e0 / SR - B0) / (BEAT * 4)); e0 = bt(k * 4); xf = int(.03 * SR); song = np.concatenate([sd[:j1 - xf], sd[j1 - xf:j1] * np.linspace(1, 0, xf)[:, None] + sd[e0 - xf:e0] * np.linspace(0, 1, xf)[:, None], sd[e0:]]); song = song[:N]; mus = np.zeros((N, 2)); mus[:len(song)] = song / max(1e-6, np.abs(song).max()); print('song', len(song) / SR, 'ending from', e0 / SR, flush=True)
duck = np.ones(N); env = np.convolve(np.abs(fx).max(1)[::480], np.ones(25) / 25, 'same'); duck = 1 - .28 * np.clip(np.interp(np.arange(N), np.arange(len(env)) * 480, env) * 2.2, 0, 1); m = mus * .82 * duck[:, None] + fx * .62; m = np.tanh(m * 1.02); e = int(TOTAL / FPS * SR); m = m[:e]; m *= .97 / max(1e-6, np.abs(m).max()); tl = int(1.2 * SR); m[-tl:] *= np.linspace(1, 0, tl)[:, None]; wp = os.path.join(WORK, 'ad2.wav')
with wave.open(wp, 'wb') as w: w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR); w.writeframes((m * 32767).astype('<i2').tobytes())
print('AD sound rms %.1f dB' % (20 * math.log10(np.sqrt((m ** 2).mean()))), flush=True)
# ------------------------------------------------------------------ picture
sc = bpy.context.scene; sc.render.resolution_x = W; sc.render.resolution_y = H; sc.render.resolution_percentage = 100; sc.render.fps = FPS; sc.frame_start = 1; sc.frame_end = TOTAL; sc.view_settings.view_transform = 'Standard'; se = sc.sequence_editor_create(); S = se.strips; font = bpy.data.fonts.load(FONT)
def key(c, ks):
    for f, v in ks: c.blend_alpha = v; c.keyframe_insert('blend_alpha', frame=f)
def color(name, ch, a, n, rgb, alpha=1, y=None, h=None):
    c = S.new_effect(name, 'COLOR', ch, a, length=n); c.color = rgb; c.blend_type = 'ALPHA_OVER'; c.blend_alpha = alpha
    if y is not None: c.transform.scale_y = h / H; c.transform.offset_y = y
    return c
def text(s, ch, a, n, size, y=.5, rgb=(1, 1, 1, 1), fin=4, fout=6):
    tx = S.new_effect('t%d_%d' % (a, ch), 'TEXT', ch, a, length=n); tx.text = s; tx.font = font; tx.font_size = size; tx.color = rgb; tx.location = (.5, y); tx.anchor_x = 'CENTER'; tx.anchor_y = 'CENTER'; tx.use_shadow = True; tx.shadow_color = (0, 0, 0, .9); tx.blend_type = 'ALPHA_OVER'; key(tx, ((a, 0), (a + fin, 1), (a + n - fout, 1), (a + n, 0)))
    for f, v in ((a, 1.12), (a + fin + 2, 1.0), (a + n, .96)): tx.transform.scale_x = tx.transform.scale_y = v; tx.transform.keyframe_insert('scale_x', frame=f); tx.transform.keyframe_insert('scale_y', frame=f)
for n, src, a0, a1, title in cut:
    a = a0 + 1; k = a1 - a0
    if src in have:
        fs = have[src]; idx = [int(j * len(fs) / k) for j in range(k)] if len(fs) < k else [j + used.get(src, 0) * 0 for j in range(k)]; idx = [min(len(fs) - 1, i) for i in idx]
        if n != src and len(fs) > k: idx = [len(fs) - k + j for j in range(k)]
        if src in GOOD and n == src: idx = [GOOD[src][0] + int(j * (GOOD[src][1] - GOOD[src][0]) / k) for j in range(k)]
        st = S.new_image(n, os.path.join(FR, fs[idx[0]]), 1, a, fit_method='FIT'); [st.elements.append(fs[i]) for i in idx[1:]]; st.frame_final_duration = k; st.colorspace_settings.name = 'sRGB'
    if n == 'logo':
        fs = have.get('sphere') or have.get('city')
        st = S.new_image('logo', os.path.join(FR, fs[0]), 1, a, fit_method='FIT'); [st.elements.append(fs[min(len(fs) - 1, int(j * len(fs) / k))]) for j in range(1, k)]; st.frame_final_duration = k; color('dim', 2, a, k, (0.01, 0, .03), .62)
        text('VEGAS', 5, a + 2, k - 2, 300, .60, (1, .82, .36, 1), 4, 20); text('N  I  G  H  T  S', 6, a + 12, k - 12, 120, .40, (1, .22, .55, 1), 5, 20); text('STORY MODE   ·   FREE ROAM   ·   MAC AND WINDOWS', 7, a + 34, k - 34, 44, .25, (1, 1, 1, 1), 8, 20); text('Music: "Midnight Drive" by congusbongus (CC0)', 8, a + 60, k - 60, 24, .17, (1, 1, 1, .7), 8, 20)
    elif title: text(title, 5, a + 3, k - 4, 150 if n == 'black' else 118, .5 if n == 'black' else .22)
for n in ('drive1', 'war2', 'ufo1', 'shipb', 'logo'):
    a = int(start[n] * FPS) + 1; key(color('flash' + n, 9, a, 7, (1, 1, 1), 1), ((a, .8), (a + 6, 0)))
color('top', 10, 1, TOTAL, (0, 0, 0), 1, H / 2 - 66, 132); color('bot', 11, 1, TOTAL, (0, 0, 0), 1, -H / 2 + 66, 132); key(color('in', 12, 1, 16, (0, 0, 0), 1), ((1, 1), (15, 0))); key(color('out', 13, TOTAL - 22, 23, (0, 0, 0), 1), ((TOTAL - 22, 0), (TOTAL - 2, 1)))
S.new_sound('ad', wp, 14, 1); im = sc.render.image_settings; im.media_type = 'VIDEO'; im.file_format = 'FFMPEG'; ff = sc.render.ffmpeg; ff.format = 'MPEG4'; ff.codec = 'H264'; ff.constant_rate_factor = 'MEDIUM'; ff.ffmpeg_preset = 'GOOD'; ff.gopsize = 30; ff.audio_codec = 'AAC'; ff.audio_bitrate = 224; ff.audio_mixrate = SR; sc.render.filepath = OUT; sc.render.use_sequencer = True; bpy.ops.render.render(animation=True); print('AD WROTE', OUT)
