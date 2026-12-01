# voice_make.py: speaks every line of voices/lines.tsv with Kokoro-82M (open-source voice engine, Apache 2.0) on this computer, no account,
# no internet. The voices are clean: where a subtitle has a bad word, the recording says a harmless one instead.
#   Blender -b --factory-startup --disable-autoexec --python voice_make.py -- <kokoro folder> <lines.tsv> <out folder> [only group] [max lines]
import sys, os, re, ctypes, time, numpy as np
a = sys.argv[sys.argv.index('--') + 1:]; FORCE = '--force' in a; NEWER = next((float(x[8:]) for x in a if x.startswith('--newer=')), 1e18);      # --force --newer=<time>: keep what was made after that time
b_ = [x for x in a if not x.startswith('--')]; K, TSV, OUT = b_[:3]; ONLY = b_[3] if len(b_) > 3 and b_[3] != '-' else None; MAX = int(b_[4]) if len(b_) > 4 else 10 ** 9
sys.path.insert(0, K + '/ort'); import onnxruntime as ort; import aud
VOICE = {'you': {'am_michael': .62, 'am_fenrir': .38}, 'm': {'am_puck': .65, 'am_adam': .35}, 'f': {'af_heart': .72, 'af_bella': .28}, 'm2': {'am_michael': .4, 'am_onyx': .6}, 'f2': {'af_kore': .5, 'af_nova': .5}, 'mari': {'af_bella': .8, 'af_sarah': .2}, 'vivian': {'bf_emma': .7, 'af_nicole': .3}, 'ines': {'af_sarah': .6, 'af_kore': .4}, 'theo': {'am_eric': .6, 'am_puck': .4}, 'boyd': {'am_onyx': .7, 'am_fenrir': .3}, 'gil': {'am_liam': .6, 'am_echo': .4}}
CLEANUP = '--clean' in a      # with it, bad words are replaced in the recordings (the subtitles keep them)
# what the voice says instead (the subtitle keeps the original)
CLEAN = [(r"\bgod ?damn(ed|it)?\b", 'darn'), (r"\bdamn(ed)? ?it\b", 'darn it'), (r"\bdamn(ed)?\b", 'darn'), (r"\bwhat the (hell|fuck|f)\b", 'what on earth'), (r"\b(the|the f\w+) hell\b", ''), (r"\bhell of a\b", 'heck of a'), (r"\bgo to hell\b", 'get lost'), (r"\bhell\b", 'heck'), (r"\bholy (shit|crap)\b", 'oh wow'), (r"\bbullshit\b", 'nonsense'), (r"\bshit(ty)?\b", 'shoot'), (r"\bcrap(py)?\b", 'junk'), (r"\bmother ?f\w+\b", 'jerk'), (r"\bfuck(ing|in)?\b ?", ''), (r"\bfucked\b", 'messed'), (r"\bson of a bitch\b", 'you jerk'), (r"\bbitch(es)?\b", 'jerk'), (r"\bbastard(s)?\b", r'jerk\1'), (r"\b(dumb|jack|smart)ass\b", 'genius'), (r"\basshole(s)?\b", r'jerk\1'), (r"\b(my|your|his|her|their) ass\b", r'\1 butt'), (r"\bass\b", 'butt'), (r"\bdick(head)?\b", 'jerk'), (r"\bpiss(ed)? off\b", 'go away'), (r"\bpissed\b", 'angry'), (r"\bslut|whore\b", 'liar'), (r"\bjesus( christ)?\b", 'oh my gosh'), (r"\bchrist\b", 'gosh'), (r"\boh my god\b", 'oh my gosh'), (r"\bswear to god\b", 'promise'), (r"\bfor god'?s sake\b", "for goodness' sake"), (r"\bmy god\b", 'my goodness')]
BAD = re.compile(r"\b(fuck\w*|shit\w*|damn\w*|hell|bitch\w*|bastard\w*|ass(hole\w*)?|dumbass|jackass|crap|dick\w*|piss\w*|slut|whore)\b", re.I); changed = 0
def clean(t):
    global changed; o = t
    for p, r in CLEAN: t = re.sub(p, lambda m: (lambda s: s[:1].upper() + s[1:] if m.group(0)[:1].isupper() else s)(m.expand(r)), t, flags=re.I)
    t = re.sub(r'\s+', ' ', t).strip(); t = re.sub(r'\s+([,.!?])', r'\1', t); t = t[:1].upper() + t[1:]; changed += t != o; return t
VOCAB = {c: i for i, c in zip([1, 2, 3, 4, 5, 6, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 31, 33, 35, 36, 39, 41, 42, 43, 44, 45, 46, 47, 48, 50, 51, 52, 53, 54, 55, 56, 57, 58, 59, 60, 61, 62, 63, 64, 65, 66, 67, 68, 69, 70, 71, 72, 75, 76, 77, 78, 80, 81, 82, 83, 85, 86, 87, 90, 92, 99, 101, 102, 103, 110, 111, 112, 113, 114, 115, 116, 118, 119, 120, 123, 125, 126, 128, 129, 130, 131, 132, 133, 135, 136, 138, 139, 140, 142, 143, 147, 148, 156, 157, 158, 162, 164, 169, 171, 172, 173, 177], list(';:,.!?—…"()“” ') + ['\u0303'] + list('ʣʥʦʨᵝ') + ['\uab67'] + list('AIOQSTWYᵊabcdefhijklmnopqrstuvwxyzɑɐɒæβɔɕçɖðʤəɚɛɜɟɡɥɨɪʝɯɰŋɳɲɴøɸθœɹɾɻʁɽʂʃʈʧʊʋʌɣɤχʎʒʔˈˌːʰʲ↓→↗↘ᵻ'))}
E = ctypes.CDLL(K + '/espeak/espeakng_loader/libespeak-ng.dylib'); cwd = os.getcwd(); os.chdir(K + '/espeak/espeakng_loader'); E.espeak_Initialize(2, 0, b'.', 0); E.espeak_SetVoiceByName(b'en-us');      # (it cannot handle long paths, so it starts from inside its folder)
E.espeak_TextToPhonemes.restype = ctypes.c_char_p; E.espeak_TextToPhonemes.argtypes = [ctypes.POINTER(ctypes.c_char_p), ctypes.c_int, ctypes.c_int]
_q = ctypes.c_char_p(b'hello there'); E.espeak_TextToPhonemes(ctypes.byref(_q), 1, 2); os.chdir(cwd)
def ipa(t):
    p = ctypes.c_char_p(t.encode('utf-8')); out = []
    while p.value: out.append((E.espeak_TextToPhonemes(ctypes.byref(p), 1, 0x02 | 0x80 | (ord('^') << 8)) or b'').decode('utf-8'))
    return ' '.join(x.strip() for x in out if x)
E2M = sorted({'ʔˌn\u0329': 'tn', 'ʔn\u0329': 'tn', 'ʔn': 'tn', 'ʔ': 't', 'a^ɪ': 'I', 'a^ʊ': 'W', 'd^ʒ': 'ʤ', 'e^ɪ': 'A', 't^ʃ': 'ʧ', 'ɔ^ɪ': 'Y', 'ə^l': 'ᵊl', 'ʲo': 'jo', 'ʲə': 'jə', 'ʲ': '', 'ɚ': 'əɹ', 'r': 'ɹ', 'x': 'k', 'ç': 'k', 'ɐ': 'ə', 'ɬ': 'l', '\u0303': '', 'o^ʊ': 'O', 'ɜːɹ': 'ɜɹ', 'ɜː': 'ɜɹ', 'ɪə': 'iə', 'ː': '', '\u0329': 'ᵊ', '^': ''}.items(), key=lambda kv: -len(kv[0]))
def phon(t):
    t = t.replace('’', "'").replace('‘', "'").replace('-', ' ').replace('$', ' dollars '); out = ''
    for part in re.findall(r'[^.,!?;:—…"()“”]+|[.,!?;:—…"()“”]+', t):
        if re.match(r'[.,!?;:—…"()“”]', part): q = part.replace('"', ''); out = out.rstrip() + ('…' if q.startswith('...') else q[:1] if q else '') + ' '
        elif part.strip():
            s = ipa(part.strip())
            for k, v in E2M: s = s.replace(k, v)
            out += s + (' ' if part.endswith(' ') else '')
    return ''.join(c for c in re.sub(r'\s+', ' ', out).strip() if c in VOCAB)
so = ort.SessionOptions(); so.intra_op_num_threads = 6; MODEL = K + '/model16/kokoro-v1.0.fp16.onnx'; MODEL = MODEL if os.path.exists(MODEL) else K + '/model/kokoro-v1.0.int8.onnx'; S = ort.InferenceSession(MODEL, so, providers=['CPUExecutionProvider']); V = np.load(K + '/voices/voices-v1.0.bin'); STYLE = {g: sum(V[n] * w for n, w in mix.items()) for g, mix in VOICE.items()}; print('engine', os.path.basename(MODEL), flush=True)
def speak(t, g, speed):
    tk = [VOCAB[c] for c in phon(t)][:500]
    return np.zeros(2400, np.float32) if not tk else S.run(None, {'tokens': np.array([[0, *tk, 0]], np.int64), 'style': STYLE[g][len(tk)].astype(np.float32), 'speed': np.array([speed], np.float32)})[0].astype(np.float32).ravel()
def trim(x):
    e = np.abs(x); th = max(.012, e.max() * .02); i = np.nonzero(e > th)[0]
    if len(i) == 0: return x
    x = x[max(0, i[0] - 600):min(len(x), i[-1] + 1900)].copy(); x[:240] *= np.linspace(0, 1, min(240, len(x)))[:len(x[:240])]; x[-900:] *= np.linspace(1, 0, len(x[-900:])); return x
# mood: speed, pitch, loudness, drive (a voice that is pushed), tone: gain below 250 Hz and between 2 and 5 kHz
MOOD = {'normal': (1.03, 1.0, .115, 1.0, 1.0, 1.12), 'shout': (1.05, 1.055, .17, 2.1, .7, 1.5), 'scared': (1.12, 1.06, .14, 1.3, .8, 1.25), 'soft': (.95, .985, .095, 1.0, 1.15, 1.0)}
def colour(x, mood, seed):
    sp, pk, lev, drive, lo, hi = MOOD.get(mood, MOOD['normal']); r = np.random.default_rng(seed); pk *= 1 + r.uniform(-.012, .012)
    n = int(len(x) / pk); x = np.interp(np.arange(n) * pk, np.arange(len(x)), x); X = np.fft.rfft(x); f = np.fft.rfftfreq(len(x), 1 / 24000); g = 1 + (lo - 1) / (1 + (f / 250) ** 2) + (hi - 1) * np.exp(-((np.log2(np.maximum(f, 1) / 3200)) / .75) ** 2); g *= 1 / (1 + (70 / np.maximum(f, 1)) ** 4); x = np.fft.irfft(X * g, len(x))
    # even out the level inside the line, like a close microphone does
    win = np.ones(1200) / 1200; env = np.sqrt(np.convolve(x ** 2, win, 'same') + 1e-7); ref = np.sqrt((x ** 2).mean()) + 1e-6; x = x * (ref / np.maximum(env, ref * .35)) ** .28; x = x / (np.sqrt((x ** 2).mean()) + 1e-6) * lev; return (np.tanh(x * drive * 1.15) / drive * (1.0 if drive == 1 else 1.35) * .97).astype(np.float32)
rows = [l.rstrip('\n').split('\t') for l in open(TSV, encoding='utf-8')]; rows = [r + ['normal'] * (4 - len(r)) for r in rows if len(r) >= 3 and (not ONLY or r[0] in ONLY.split(','))][:MAX]; t0 = time.time(); total = 0; done = 0; odd = []
for g, k, t, mood in rows:
    p = os.path.join(OUT, g, k + '.ogg')
    if os.path.exists(p) and (not FORCE or os.path.getmtime(p) > NEWER): done += 1; continue
    c = clean(t) if CLEANUP else t; src = g
    if g not in STYLE: src = 'm'
    x = trim(speak(c, src, MOOD.get(mood, MOOD['normal'])[0])); x = colour(x, mood, int(k, 16) if re.match(r'^[0-9a-f]+$', k) else 1); sec = len(x) / 24000; total += sec
    if sec < .18 or sec > 2.2 + len(c) * .13 or sec < len(c) * .026: odd.append((round(sec, 2), c))
    os.makedirs(os.path.dirname(p), exist_ok=True); aud.Sound.buffer(x.reshape(-1, 1), 24000).write(p, 24000, 1, aud.FORMAT_S16, aud.CONTAINER_OGG, aud.CODEC_VORBIS, 64000); done += 1
    if done % 100 == 0: print('%d of %d, %.0f s of speech in %.0f s' % (done, len(rows), total, time.time() - t0), flush=True)
print('DONE', done, 'lines, %.0f s of speech in %.0f s, odd %d' % (total, time.time() - t0, len(odd)), odd[:20])
