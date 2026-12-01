# voice_lines.py: collects every spoken line of the game (those without blanks to fill in) into a table: group, key, text.
#   python3 -I voice_lines.py <Scripts folder> <out.tsv>
# group: m / f (people in the street, both are made), you (the player), or the id of somebody from the story. The key is the FNV hash of
# the text, the same one Voice.cs uses.
import sys, re, os
S, OUT = sys.argv[1:3]; rows = {}; dyn = 0
CAST = {'You': 'you', 'Rafe': 'you', 'Mari Quintero': 'mari', 'Theo Lang': 'theo', 'Vivian Cross': 'vivian', 'Detective Boyd': 'boyd', 'Dr. Ines Okafor': 'ines', 'Gil Marsh': 'gil'}; IDS = {'Rafe': 'you', 'rafe': 'you', 'you': 'you', 'mari': 'mari', 'theo': 'theo', 'vivian': 'vivian', 'boyd': 'boyd', 'ines': 'ines', 'gil': 'gil'}
def key(t):
    h = 2166136261
    for b in t.encode('utf-8'): h = ((h ^ b) * 16777619) & 0xffffffff
    return '%08x' % h
SCARED = ('bark.gun', 'bark.hands', 'bark.callstop', 'threat.scared', 'rob.give', 'rob.poor', 'rob.flee', 'greet.gun', 'date.danger', 'foe.flee', 'me.hurt'); SOFT = ('flirt', 'kiss', 'date.hello', 'date.lake', 'date.q', 'date.a.great', 'date.good', 'steady', 'bye.partner', 'greet.partner', 'bark.love', 'gift', 'number', 'break.sad', 'call.partner', 'greet.shy'); SHOUT = ('me.steal', 'me.fly', 'me.alien', 'me.crash', 'insult.fight', 'foe.taunt', 'hang.fight', 'hang.hurt', 'hang.crash', 'bark.car', 'bark.bump', 'bark.alien', 'rob.fight')
def add(g, t, k=''):
    t = t.strip()
    if len(t) < 2 or '{' in t: return False
    mood = 'scared' if k.startswith(SCARED) else 'soft' if k.startswith(SOFT) and not t.endswith('!') else 'shout' if t.endswith('!') and (k.startswith(SHOUT) or k in ('SHOUT', 'HURRY') or t.count('!') > 1) else 'scared' if k in ('SCARED', 'GIVE') else 'normal'
    rows[(g, key(t))] = (t, mood); return True
src = open(os.path.join(S, 'Lines.cs'), encoding='utf-8').read()
for m in re.finditer(r'const string (TALK|FRIENDS|LOVE|STREET) = @?"(.*?)";', src, re.S):
    for raw in m.group(2).replace('""', '"').split('\n'):
        r = raw.strip(); c = r.find(':')
        if c <= 0 or r[0] == '#': continue
        kk = r[:c].strip()
        for t in r[c + 1:].split('|'):
            if kk.startswith('me.'): add('you', t, kk)
            elif not (add('m', t, kk) and add('f', t, kk)): dyn += 1
def lit(s): return s.replace('\\"', '"').replace('\\n', ' ').replace('\\\\', '\\')
for f in sorted(os.listdir(S)):
    if not f.endswith('.cs') or f.startswith('Test') or f in ('GameTest.cs', 'Trailer.cs', 'Lines.cs'): continue
    t = open(os.path.join(S, f), encoding='utf-8').read()
    for m in re.finditer(r'Say\("([^"$]+)",\s*"((?:[^"\\]|\\.)*)"', t): who, l = m.group(1), lit(m.group(2)); g = CAST.get(who); (add(g, l) if g else (add('m', l), add('f', l)))
    for m in re.finditer(r'\("([A-Za-z]+)",\s*"((?:[^"\\]|\\.)*)"\)', t):
        if f == 'Story.cs' and m.group(1) in IDS: add(IDS[m.group(1)], lit(m.group(2)))
    for m in re.finditer(r'Talk\("([^"$]+)",\s*"((?:[^"\\]|\\.)*)"', t): g = CAST.get(m.group(1)); l = lit(m.group(2)); (add(g, l) if g else (add('m', l), add('f', l)))
    for m in re.finditer(r'Ring\("([a-z]+)",\s*"((?:[^"\\]|\\.)*)"', t): add(m.group(1), lit(m.group(2)))
    for m in re.finditer(r'(?:static readonly string\[\] |, )([A-Z]+) = \{ ("(?:[^"\\]|\\.)*"(?:, "(?:[^"\\]|\\.)*")*) \}', t):
        if f.startswith(('Job', 'Robbery', 'GunStore', 'Service', 'Market', 'Oddities')):
            for q in re.finditer(r'"((?:[^"\\]|\\.)*)"', m.group(2)): l = lit(q.group(1)); (add('you', l, m.group(1)) if m.group(1) in ('SHOUT', 'HURRY') else (add('m', l, m.group(1)), add('f', l, m.group(1))))
    if f.startswith('Job'):      # interview questions and what guests say
        for m in re.finditer(r'\b(?:Q|Say)\("((?:[^"\\$]|\\.)*)"', t): l = lit(m.group(1)); add('m', l); add('f', l)
    for m in re.finditer(r'\.Say\([A-Za-z.]+,\s*"((?:[^"\\]|\\.)*)"', t): l = lit(m.group(1)); add('m', l); add('f', l)
for g, n in (('m', 'male.txt'), ('f', 'female.txt')):
    p = os.path.join(os.path.dirname(OUT), n)
    if os.path.exists(p):
        for l in open(p, encoding='utf-8'): add(g, l); (add('you', l) if g == 'm' else None)
with open(OUT, 'w', encoding='utf-8') as o:
    for (g, k), (t, mood) in sorted(rows.items()): o.write('%s\t%s\t%s\t%s\n' % (g, k, t, mood))
from collections import Counter
print('lines', len(rows), dict(Counter(g for g, k in rows)), 'with blanks (not voiced)', dyn, 'characters', sum(len(t) for t, mm in rows.values()), dict(Counter(mm for t, mm in rows.values())))
