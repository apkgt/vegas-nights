# gun_sounds.py <folder with wav files made by afconvert from sounds/raw> <out folder>: cuts the sounds of the new weapons from recordings
# that are already here (USC / Sunset Editorial libraries, Free Firearm Library; CC0). Nothing is synthesised except the 40 a second of the
# Cyclone, which is one recorded rifle shot laid on top of itself.
import wave, sys, array, math, random
IN, OUT = sys.argv[1:3]; SR = 44100; random.seed(4)
def load(n): w = wave.open(f'{IN}/{n}.wav'); a = array.array('h', w.readframes(w.getnframes())); return [x / 32768 for x in a]
def cut(a, t0, t1): return a[int(t0 * SR):int(t1 * SR)]
def fade(a, i, o):
    n = len(a); i = int(i * SR); o = int(o * SR); return [x * min(1, k / max(1, i)) * min(1, (n - k) / max(1, o)) for k, x in enumerate(a)]
def norm(a, pk=.92): m = max(abs(x) for x in a) or 1; return [x * pk / m for x in a]
def loop(a, x=.35):
    k = int(x * SR); n = len(a) - k; return [a[i] * (i / k) ** .5 + a[n + i] * (1 - i / k) ** .5 if i < k else a[i] for i in range(n)]
def speed(a, s): n = int(len(a) / s); return [(lambda p: a[int(p)] * (1 - p % 1) + a[min(len(a) - 1, int(p) + 1)] * (p % 1))(i * s) for i in range(n)]
def save(n, a): w = wave.open(f'{OUT}/{n}.wav', 'w'); w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes(array.array('h', [int(max(-1, min(1, x)) * 32000) for x in a]).tobytes()); print(n, f'{len(a) / SR:.2f} s')
z = load('zap'); save('zap_0', fade(norm(cut(z, 0, .95)), .002, .35)); save('zap_1', fade(norm(cut(z, .75, 1.75)), .004, .4)); save('zap_2', fade(norm(cut(z, 1.6, 2.5)), .004, .4))
r = load('ray1'); save('ray_0', fade(norm(cut(r, 1.75, 2.85)), .004, .35))
f = load('fire2'); save('flame', norm(loop([math.tanh(x * 2.2) for x in norm(speed(cut(f, 1.5, 8.5), 1.25))], .6), .8))
a = load('air_long'); save('cold', norm(loop(cut(a, 1.0, min(4.2, len(a) / SR - .3)), .5), .75))
c = load('coilhum'); save('coil', norm(loop(cut(c, 12, 15.2), .6), .8))
g = load('gun_rifle'); e = max(range(int(.3 * SR), int(1.5 * SR)), key=lambda i: abs(g[i])); shot = fade(g[e - 120:e + int(.19 * SR)], .001, .12); n = SR; m = [0.0] * n
for k in range(40):
    s = speed(shot, random.uniform(1.10, 1.26)); q = int(k * n / 40 + random.uniform(-40, 40)); v = random.uniform(.8, 1)
    for i, x in enumerate(s): m[(q + i) % n] += x * v
save('minigun', norm([math.tanh(x * 1.1) for x in m], .9))
