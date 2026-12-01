# Vegas Nights - turns the downloaded recordings (sounds/raw) into game sounds (Assets/Resources/Sfx).
#   Blender -b --factory-startup --disable-autoexec --python sound_cut.py -- <raw dir> <out dir>
# Cuts, removes rumble, reduces tape hiss, evens out the level, and makes loops that join without a click.
import sys, os, wave, json, numpy as np, aud
a = sys.argv[sys.argv.index('--') + 1:]; RAW, OUT = a[:2]; os.makedirs(OUT, exist_ok=True); SR = 48000; cache = {}; made = []
def load(key):
    if key in cache: return cache[key]
    d = os.path.join(RAW, key); p = os.path.join(d, [f for f in os.listdir(d) if not f.startswith('.')][0]); s = aud.Sound(p); r, c = s.specs; x = np.asarray(s.data(), np.float32); x = x.reshape(-1, c) if x.ndim == 1 else x
    if int(r) != SR: n = len(x); m = int(round(n * SR / r)); F = np.fft.rfft(x, axis=0); k = m // 2 + 1; F = F[:k] if len(F) >= k else np.vstack([F, np.zeros((k - len(F), x.shape[1]), complex)]); x = (np.fft.irfft(F, m, axis=0) * (m / n)).astype(np.float32)
    cache.clear(); cache[key] = x; return x
def seg(key, t0, t1, stereo=False): x = load(key)[int(max(0, t0) * SR):int(t1 * SR)]; return x.copy() if stereo else x.mean(1, keepdims=True)
def band(x, lo=35, hi=None):
    n = len(x); P = 4096; y = np.pad(x, ((P, P), (0, 0)), mode='reflect') if n > P else np.pad(x, ((P, P), (0, 0))); F = np.fft.rfft(y, axis=0); f = np.fft.rfftfreq(len(y), 1 / SR); g = 1 / (1 + (lo / np.maximum(f, 1e-3)) ** 6)
    if hi: g *= 1 / (1 + (f / hi) ** 6)
    return np.fft.irfft(F * g[:, None], len(y), axis=0)[P:P + n].astype(np.float32)
def denoise(x, amount=1.0, pct=18, noise=None):
    N, H = 2048, 512; w = np.hanning(N)[:, None]; n = len(x); y = np.pad(x, ((N, N), (0, 0))); fr = range(0, len(y) - N, H); S = np.array([np.fft.rfft(y[i:i + N] * w, axis=0) for i in fr]); M = np.abs(S)
    nz = np.percentile(M if noise is None else np.abs(np.array([np.fft.rfft(noise[i:i + N] * w, axis=0) for i in range(0, len(noise) - N, H)])), pct if noise is None else 60, axis=0)[None]; g = np.clip(1 - amount * (1.9 * nz / np.maximum(M, 1e-9)) ** 2, .06, 1); g = (g + np.roll(g, 1, 0) + np.roll(g, -1, 0)) / 3; S *= g; o = np.zeros_like(y); ws = np.zeros((len(y), 1))
    for k, i in enumerate(fr): o[i:i + N] += np.fft.irfft(S[k], N, axis=0) * w; ws[i:i + N] += w * w
    return (o / np.maximum(ws, 1e-3))[N:N + n].astype(np.float32)
def fade(x, i=.003, o=.04):
    n = len(x); a, b = min(n, int(i * SR)), min(n, int(o * SR)); x = x.copy()
    if a: x[:a] *= np.linspace(0, 1, a)[:, None] ** .5
    if b: x[-b:] *= (np.linspace(1, 0, b)[:, None]) ** 1.5
    return x
def peak(x, p=.92): return x * (p / max(1e-5, np.abs(x).max()))
def rms(x, db=-19, lim=.93):
    x = x * (10 ** (db / 20) / max(1e-6, np.sqrt(np.mean(x ** 2)))); over = np.abs(x) > lim * .7; return np.where(over, np.sign(x) * (lim * .7 + (lim * .3) * np.tanh((np.abs(x) - lim * .7) / (lim * .3))), x)
def loop(x, xf=.4, align=False):
    f = int(xf * SR); n = len(x)
    if align:
        best, bn = -2, n; h = x[:f, 0]; hn = h / (np.linalg.norm(h) + 1e-9)
        for e in range(n, n - int(.13 * SR), -24): t = x[e - f:e, 0]; c = float(np.dot(hn, t / (np.linalg.norm(t) + 1e-9)))
        # (full search below keeps the best match, so tonal loops join in phase)
        for e in range(n, n - int(.13 * SR), -24):
            t = x[e - f:e, 0]; c = float(np.dot(hn, t / (np.linalg.norm(t) + 1e-9)))
            if c > best: best, bn = c, e
        n = bn; x = x[:n]; k = np.linspace(0, 1, f)[:, None]; mix = x[:f] * k + x[n - f:] * (1 - k) if best > .35 else x[:f] * np.sqrt(k) + x[n - f:] * np.sqrt(1 - k)
    else: k = np.linspace(0, 1, f)[:, None]; mix = x[:f] * np.sqrt(k) + x[n - f:] * np.sqrt(1 - k)
    return np.vstack([mix, x[f:n - f]])
def save(name, x):
    x = np.clip(x, -1, 1); d = (x * 32767).astype('<i2'); p = os.path.join(OUT, name + '.wav')
    with wave.open(p, 'wb') as w: w.setnchannels(x.shape[1]); w.setsampwidth(2); w.setframerate(SR); w.writeframes(d.tobytes())
    made.append((name, len(x) / SR, x.shape[1], float(np.abs(x).max()), float(20 * np.log10(np.sqrt(np.mean(x ** 2)) + 1e-9))))
def one(name, key, t0, t1, o=.06, lo=45, hi=None, p=.92, dn=0): x = seg(key, t0, t1); x = denoise(x, dn) if dn else x; save(name, peak(fade(band(x, lo, hi), .002, o), p))
def lp(name, key, t0, t1, xf=.4, db=-19, lo=35, hi=None, align=False, stereo=False, dn=0): x = seg(key, t0, t1, stereo); x = denoise(x, dn) if dn else x; save(name, rms(loop(band(x, lo, hi), xf, align), db))
def onsets(x, lo=250, gap=.16, thr=4.5):
    y = band(x, lo)[:, 0]; h = int(.004 * SR); e = np.sqrt(np.array([np.mean(y[i:i + h] ** 2) for i in range(0, len(y) - h, h)]) + 1e-12); fl = np.median(e); res = []; i = 2
    while i < len(e) - 3:
        pre = max(fl * .6, e[max(0, i - 8):max(1, i - 1)].mean() if i > 2 else fl)
        if e[i] > pre * thr and e[i] >= fl * 2.5: j = i + int(np.argmax(e[i:i + 8])); res.append((i * .004, float(e[j] / fl))); i += int(gap / .004)
        else: i += 1
    return res

# ------------------------------------------------------------------ engines, tyres, doors
lp('eng_idle', 'idle_v8', 6, 15, .6, -20, 28, align=True); lp('eng_low', 'eng_large', .62, 6.1, .35, -19, 28, align=True); lp('eng_mid', 'eng_fast2', 4, 14, .6, -19, 28, align=True); lp('eng_high', 'eng_fast1', .35, 5.4, .35, -19, 30, align=True); lp('eng_sport', 'idle_sport', 12, 24, .6, -20, 28, align=True); lp('road', 'eng_steady', 8, 22, .8, -20, 40)
one('eng_start', 'start2', 2.40, 6.4, 1.6, 40); lp('truck', 'truck', .7, 10, .6, -19, 28, align=True); lp('diesel', 'diesel', 23, 33, .7, -19, 28, align=True); lp('tank', 'tank1', 22, 36, .8, -18, 28)
lp('skid', 'skid1', 18.22, 19.42, .22, -17, 180, align=True); lp('skid2', 'skid2', 24.8, 27.5, .35, -18, 150); lp('skid_dirt', 'skid_dirt', .8, 4.4, .5, -18, 60)
one('door_open', 'door2', 1.06, 1.6, .12); one('door_close_0', 'door1', 2.26, 2.95, .25); one('door_close_1', 'door1', 8.27, 9.05, .25); one('door_close_2', 'door2', 3.42, 4.6, .4); one('gear_0', 'gear', .27, 1.0, .1); one('gear_1', 'gear', 7.72, 8.25, .1); one('gear_2', 'gear', 19.15, 19.9, .1); one('tire_0', 'tire', .0, 1.7, .5); one('tire_1', 'tire', 2.82, 4.4, .5)
lp('horn', 'horn2', 2.88, 4.42, .12, -16, 180, align=True, dn=.8); one('honk_0', 'horn1', .33, 1.2, .06, 200, dn=.7); one('honk_1', 'horn1', 1.30, 1.84, .06, 200, dn=.7); one('honk_2', 'horn2', .42, 1.95, .12, 180, dn=.7); one('honk_3', 'horn1', 2.8, 3.72, .06, 200, dn=.7)
lp('rotor', 'heli_hover', 3.2, 26.8, .9, -17, 28); lp('rotor_big', 'heli_steady', 20, 44, 1.0, -17, 28)
# the police siren was recorded in a street: keep the tone, drop the traffic, and cut whole wails
x = band(denoise(seg('siren', 0, 29), 1.0, 25), 420, 5200); N = 2048; H = 480; fr = [np.abs(np.fft.rfft(x[i:i + N, 0] * np.hanning(N))) for i in range(0, len(x) - N, H)]; fax = np.fft.rfftfreq(N, 1 / SR); lo, hi = np.searchsorted(fax, 520), np.searchsorted(fax, 1700); tr = np.array([fax[lo + int(np.argmax(f[lo:hi]))] for f in fr]); tr = np.convolve(tr, np.ones(21) / 21, 'same'); z = tr[40:-40] - tr[40:-40].mean(); ac = np.correlate(z, z, 'full')[len(z) - 1:]; k0 = int(2.5 * SR / H); k1 = int(8 * SR / H); T = (k0 + int(np.argmax(ac[k0:k1]))) * H / SR; print('siren wail period %.2f s, %.0f-%.0f Hz' % (T, np.percentile(tr, 5), np.percentile(tr, 95))); n = max(1, int(16 / T)); s0 = int(6.0 * SR); e0 = s0 + int(n * T * SR) + int(.35 * SR); save('siren', rms(loop(x[s0:e0], .35), -17)); one('siren_wind', 'siren_studio', 3.65, 16.2, 1.0, 250, dn=.9)
# ------------------------------------------------------------------ the electric car and its thrusters
lp('ev', 'ev_turbo', .25, 2.9, .4, -19, 90); lp('ev_pod', 'ev_pod', 2.4, 8.2, .6, -19, 70); lp('air', 'air_long', 1.55, 4.05, .5, -15, 60); one('air_pop_0', 'air_blasts', .1, .95, .3); one('air_pop_1', 'air_blasts', 8.02, 8.95, .3); one('air_off', 'air_blasts', 11.1, 12.2, .5); one('hiss', 'steam', .36, 4.2, 2.2); lp('steam', 'steam_hiss', 2, 22, 1, -20, 80)
# ------------------------------------------------------------------ guns
one('pistol_0', 'gun_pistol', 1.538, 3.0, .8, 35); one('pistol_1', 'gun_pistol', 6.645, 8.1, .8, 35); one('smg_0', 'gun_smg', 1.092, 1.85, .4, 40); one('shotgun_0', 'gun_shotgun', .684, 1.95, .7, 30); one('shotgun_1', 'gun_shotgun', 3.693, 4.95, .7, 30); one('rifle_0', 'gun_rifle', .572, 1.75, .7, 32); one('rifle_1', 'gun_rifle', 3.925, 5.05, .7, 32)
def mix(parts, length): o = np.zeros((int(length * SR), 1), np.float32); [o.__setitem__(slice(int(t * SR), int(t * SR) + min(len(p), len(o) - int(t * SR))), o[int(t * SR):int(t * SR) + len(p)][:len(o)] + g * p[:len(o) - int(t * SR)]) for t, p, g in parts]; return o
def bit(k, t0, t1, lo=120): return peak(fade(band(seg(k, t0, t1), lo), .002, .05), 1)
save('reload_pistol', peak(mix([(0, bit('clip', 1.30, 1.5), .5), (.42, bit('clip', 5.64, 6.02), .8), (.86, bit('slide', 5.2, 5.75), .9)], 1.45))); save('reload_rifle', peak(mix([(0, bit('clip', 1.3, 1.5), .6), (.5, bit('clip', 4.5, 5.0), .9), (1.12, bit('slide', 7.12, 7.7), 1)], 1.75))); save('reload_shotgun', peak(mix([(0, bit('shells_load', 1.94, 2.12), .7), (.5, bit('shells_load', 4.6, 4.74), .7), (1.0, bit('shells_load', 9.85, 10.02), .7), (1.55, bit('shells_load', 6.06, 6.34), 1)], 2.0)))
one('pump', 'shells_load', 6.06, 6.36, .08, 120); one('dry', 'dry', 1.53, 1.75, .06, 200); one('rocket', 'bazooka', 0, 2.9, 1.2, 30); one('cannon', 'cannon', .22, 2.7, 1.2, 25)
for i, (t0, t1) in enumerate([(.18, 1.4), (1.76, 2.95), (3.6, 4.75), (5.18, 6.35), (8.16, 9.0), (11.47, 12.7)]): one('rico_%d' % i, 'rico', t0, t1, .3, 200)
for i, (t0, t1) in enumerate([(1.585, 1.9), (1.93, 2.25), (4.04, 4.35)]): one('shell_%d' % i, 'casings', t0, t1, .1, 500, p=.8)
one('boom_0', 'expl1', .03, 7.4, 2.5, 22); one('boom_1', 'expl2', .25, 5.6, 2, 22); one('boom_2', 'expl4', .02, 4.6, 2, 22); one('boom_3', 'expl3', 0, 3.4, 1.4, 22); lp('fire', 'fire1', 1.6, 10.2, .7, -20, 50); lp('fire_big', 'fire2', 3, 30, 1, -18, 30)
# ------------------------------------------------------------------ crashes, metal, glass
for i, (k, t0, t1) in enumerate([('sideswipe', .01, .75), ('sideswipe', 1.14, 2.1), ('crash4', .03, 1.7)]): one('crash_s_%d' % i, k, t0, t1, .3, 40)
for i, (k, t0, t1) in enumerate([('crash3', .5, 3.1), ('crash3', 5.56, 8.2), ('crash3', 15.4, 16.6), ('crash4', .03, 3.0), ('crash3', 11.34, 14.2)]): one('crash_m_%d' % i, k, t0, t1, .7, 35)
for i, (k, t0, t1) in enumerate([('crash5', .3, 2.5), ('crash6', .31, 4.6), ('crash1', .06, 5.0), ('crash2', 3.2, 8.4)]): one('crash_l_%d' % i, k, t0, t1, 1.0, 28)
for i, (t0, t1) in enumerate([(.55, 1.1), (2.88, 3.5), (5.12, 5.6), (8.05, 8.6), (10.39, 10.9), (12.8, 13.2), (15.29, 15.7)]): one('clang_%d' % i, 'metal_hits', t0, t1, .2, 80)
lp('scrape', 'scrape2', 3.3, 7.6, .6, -18, 90); lp('rattle', 'rattle', 7.95, 9.5, .3, -20, 90)
for i, (t0, t1) in enumerate([(.35, 1.5), (3.24, 4.1), (6.38, 7.3), (8.93, 9.5), (11.2, 12.1), (34.62, 35.4)]): one('glass_%d' % i, 'glass1', t0, t1, .3, 250)
one('glass_big_0', 'glass2', 3.64, 4.95, .5, 150); one('glass_big_1', 'glass2', 1.47, 2.8, .5, 150); one('glass_big_2', 'glass3', .03, 4.5, 2, 80)
# ------------------------------------------------------------------ people
one('punch_0', 'punch1', .0, .48, .15, 45); one('punch_1', 'bodyhit', .03, .62, .2, 45); one('flesh_0', 'punch1', .02, .26, .1, 70); one('flesh_1', 'punch2', .0, .34, .12, 70)
for i, (k, t0, t1) in enumerate([('bodyfall1', 4.6, 5.7), ('bodyfall1', 7.97, 9.2), ('bodyfall1', 10.86, 12.1), ('punch2', .8, 1.7), ('bodyhit', .99, 1.6)]): one('fall_%d' % i, k, t0, t1, .25, 40, dn=.6)
for i, (k, t0, t1) in enumerate([('scream_w', .05, 2.6), ('scream_w', 2.94, 4.4), ('scream_w2', .2, 1.1), ('scream_w2', 1.45, 2.98), ('scream_w2', 3.14, 4.6), ('scream_w2', 10.0, 11.5)]): one('scream_w_%d' % i, k, t0, t1, .25, 150, dn=.5)
for i, (k, t0, t1) in enumerate([('scream_m', .18, 2.9), ('scream_m2', 1.1, 2.9), ('scream_m2', 5.2, 6.7), ('scream_m2', 7.35, 8.7)]): one('scream_m_%d' % i, k, t0, t1, .25, 110, dn=.6)
for i, (t0, t1) in enumerate([(1.51, 2.12), (5.79, 6.4), (14.02, 14.42)]): one('grunt_%d' % i, 'grunts', t0, t1, .12, 80)
one('crowd_panic', 'panic', 1.65, 13.9, 1.5, 90); one('crowd_horror', 'horror', 1.1, 12.7, 2, 90); lp('murmur', 'murmur', .6, 13.8, 1.0, -22, 100)
x = denoise(seg('steps_stone', 0, 34.5), .9); ons = sorted([o for o in onsets(x, 300)], key=lambda o: -o[1])[:26]; ons = sorted(ons, key=lambda o: -o[1]); picks = []
for t, s in ons:
    if all(abs(t - q) > .3 for q in picks) and len(picks) < 8 and .05 < t < 34: picks.append(t)
for i, t in enumerate(sorted(picks)): save('step_%d' % i, peak(fade(band(x[int((t - .012) * SR):int((t + .23) * SR)], 60, 9000), .004, .1), .85))
print('steps on stone at', ' '.join('%.2f' % t for t in sorted(picks)))
x = denoise(seg('steps_dirt', 0, 10.4), .7); ons = onsets(x, 120, .2, 3.2); picks = []
for t, s in sorted(ons, key=lambda o: -o[1]):
    if all(abs(t - q) > .22 for q in picks) and len(picks) < 5: picks.append(t)
for i, t in enumerate(sorted(picks)): save('dirt_%d' % i, peak(fade(band(x[int((t - .012) * SR):int((t + .2) * SR)], 60, 8000), .004, .09), .8))
print('steps on dirt at', ' '.join('%.2f' % t for t in sorted(picks)))
# ------------------------------------------------------------------ water, wind, places
lp('hydrant', 'hydrant', 2, 28, 1, -17, 60); lp('fountain', 'fountain', 2, 22, 1, -18, 60)
for i, (k, t0, t1) in enumerate([('splash2', .05, 2.4), ('splash1', 6.78, 8.9), ('swim', 2.0, 3.9)]): one('splash_%d' % i, k, t0, t1, .7, 70)
one('swim_0', 'swim', .7, 1.95, .3, 70); one('swim_1', 'swim', 5.45, 6.0, .2, 70); one('swim_2', 'swim', 6.8, 7.8, .3, 70); lp('wind', 'wind1', .8, 15.8, 1.2, -22, 50, dn=.3); lp('wind_gust', 'wind2', 4.8, 20.5, 1.2, -20, 40)
lp('city_far', 'city1', 1, 15.2, 1.2, -24, 45, stereo=True); lp('city_near', 'city2', 37, 72, 2, -23, 45, stereo=True); lp('city_busy', 'city3', 4, 44, 2, -23, 60, stereo=True); lp('cafe', 'cafe', 28, 64, 2, -22, 70, stereo=True); lp('lobby', 'lobby', .4, 15.2, 1.2, -23, 60, stereo=True); lp('casino', 'casino', 2, 33, 1.5, -21, 60, stereo=True); lp('roulette', 'roulette', 1.2, 37, 1.5, -21, 60, stereo=True)
# ------------------------------------------------------------------ money and menus
one('coin_0', 'coins1', 7.84, 9.1, .3, 200); one('coin_1', 'coins2', 1.24, 2.05, .2, 200); one('coin_2', 'coins2', 2.8, 3.6, .2, 200); one('jackpot_coins', 'coins1', 15.1, 16.3, .3, 150); one('bell', 'bell', 8.74, 11.9, 1.5, 200); one('click', 'latch', 0, .4, .12, 120, p=.7); one('wheel', 'wheel', 12.8, 14.7, .3, 200)
xc = seg('wheel', 13.5, 14.7); oc = sorted(onsets(xc, 400, .08, 3), key=lambda o: -o[1]); t = oc[0][0] if oc else .05; save('spin', peak(fade(band(xc[int(max(0, t - .004) * SR):int((t + .07) * SR)], 300), .001, .04), .8))
# ------------------------------------------------------------------ the visitors
lp('ufo', 'ufo_fly', 27, 54, 1.5, -18, 40); lp('mother', 'ufo_hum', 1.5, 21, 1.5, -15, 22); lp('throb', 'ufo_throb', .9, .9 + .7655 * 18 + .2, .2, -15, 20); lp('beam', 'ufo_field', 4, 18, 1.2, -16, 60); lp('beam_tone', 'ufo_tone', .2, 4.2, .6, -18, 60); lp('rumble', 'rumble', .25, 6.7, .8, -15, 18); one('arrive', 'ufo_land', .78, 7.5, 1.2, 30)
one('blink_0', 'sparks', .15, 1.35, .5, 150); one('blink_1', 'sparks', 2.83, 4.1, .5, 150); one('ufo_pulse', 'ufo_throb', 3.2, 3.85, .15, 20); one('charge', 'ray1', .35, 1.7, .05, 60)
def ray(t0, dec, g0, z0, z1, zd, g1, ln=.5):
    n = int(ln * SR); t = np.arange(n)[:, None] / SR; a1 = band(seg('ray1', t0, t0 + ln), 70)[:n]; b1 = band(seg('zap', z0, z0 + ln), 60)[:n]; o = np.zeros((n, 1), np.float32); o[:len(a1)] += peak(a1) * g0 * np.exp(-t[:len(a1)] * dec); o[:len(b1)] += peak(b1) * g1 * np.exp(-t[:len(b1)] * zd); return peak(fade(o, .002, .1))
save('plasma_0', ray(.40, 9, .8, 6.985, 7.5, 12, .9)); save('plasma_1', ray(.95, 10, .8, .06, .6, 13, .9)); save('plasma_2', ray(1.25, 9, .8, 6.985, 7.5, 16, .7)); one('plasma_hit_0', 'zap', 6.98, 8.3, .6, 50); one('plasma_hit_1', 'zap', .05, 1.5, .7, 50)
for i, (k, t0, t1) in enumerate([('alien1', .0, 1.95), ('alien4', 1.33, 2.9), ('alien4', 3.03, 4.65), ('alien4', .23, 1.1), ('alien5', 1.25, 3.4), ('alien3', 12.8, 14.4)]): one('alien_call_%d' % i, k, t0, t1, .2, 90)
for i, (k, t0, t1) in enumerate([('alien1', 2.25, 4.4), ('alien4', 5.07, 6.7), ('alien2', .8, 2.4)]): one('alien_die_%d' % i, k, t0, t1, .5, 90)
tot = sum(os.path.getsize(os.path.join(OUT, f)) for f in os.listdir(OUT) if f.endswith('.wav')); print(len(made), 'sounds,', tot // 1024, 'KB of wav')
bad = [m for m in made if m[3] < .2 or m[4] < -45 or m[1] < .05]; print('suspicious:', bad)
# base pitch of the engine loops (firing frequency), used by the game to match them to the revs
for n in ('eng_idle', 'eng_low', 'eng_mid', 'eng_high', 'eng_sport', 'truck', 'diesel', 'ev'):
    w = wave.open(os.path.join(OUT, n + '.wav')); d = np.frombuffer(w.readframes(w.getnframes()), '<i2').astype(np.float32) / 32768; d = d[:SR * 4]; y = band(d[:, None], 25, 420)[:, 0]; F = np.abs(np.fft.rfft(y * np.hanning(len(y)))); f = np.fft.rfftfreq(len(y), 1 / SR); ac = np.fft.irfft(np.abs(np.fft.rfft(y, 2 * len(y))) ** 2)[:SR // 20]; k0 = SR // 260; lag = k0 + int(np.argmax(ac[k0:SR // 24])); top = np.argsort(F[(f > 20) & (f < 420)])[::-1][:400]; ff = f[(f > 20) & (f < 420)][top]; pk = []
    for q in ff:
        if all(abs(q - p) > 6 for p in pk): pk.append(q)
        if len(pk) >= 5: break
    print('%-10s autocorr %.1f Hz  strongest %s' % (n, SR / lag, ' '.join('%.0f' % p for p in pk)))
