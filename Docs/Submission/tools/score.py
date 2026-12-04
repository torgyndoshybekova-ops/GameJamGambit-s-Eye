# Procedural trailer score for Gambit's Eye: no samples, no third-party audio, nothing to license.
# usage: python score.py out.wav length_seconds "cue;cue;..."   (cues: "time word" from the capture log)
import math, random, struct, sys, wave

SR = 22050
out, length = sys.argv[1], float(sys.argv[2])
cues = []
for item in sys.argv[3].split(';'):
    if item.strip():
        t, word = item.strip().split(' ', 1)
        cues.append((float(t.replace(',', '.')), word))
cue = {w: t for t, w in cues}
N = int(length * SR)
buf = [0.0] * N
rnd = random.Random(7)

def add(start, samples):
    i0 = int(start * SR)
    for k, v in enumerate(samples):
        i = i0 + k
        if 0 <= i < N: buf[i] += v

def boom(t, gain=.9, f0=58., f1=34., decay=1.4):
    n = int(decay * 2.2 * SR); ph = 0.; s = []
    for k in range(n):
        x = k / SR; f = f1 + (f0 - f1) * math.exp(-x * 6)
        ph += 2 * math.pi * f / SR
        env = math.exp(-x / decay * 2.2) * min(1, x * 400)
        s.append(gain * env * math.sin(ph) + gain * .35 * math.exp(-x * 22) * (rnd.random() * 2 - 1))
    add(t, s)

def thump(t, gain=.55):
    boom(t, gain, 70, 42, .22)

def heart(t, gain=.5):
    thump(t, gain); thump(t + .19, gain * .65)

def bell(t, freq=587.3, gain=.32, decay=3.2):
    partials = [(1, 1), (2.76, .5), (5.4, .28), (8.93, .16), (.5, .35)]
    n = int(decay * 2 * SR); s = []
    for k in range(n):
        x = k / SR
        v = sum(a * math.sin(2 * math.pi * freq * p * x) * math.exp(-x * (1 + p * .6) / decay * 2.4) for p, a in partials)
        s.append(gain * v * min(1, x * 800))
    add(t, s)

def pluck(t, freq, gain=.12, decay=.9):
    n = int(decay * 2 * SR); s = []
    for k in range(n):
        x = k / SR
        v = math.sin(2 * math.pi * freq * x) + .4 * math.sin(4 * math.pi * freq * x) + .15 * math.sin(6 * math.pi * freq * x)
        s.append(gain * v * math.exp(-x / decay * 3) * min(1, x * 600))
    add(t, s)

def hit(t, gain=.5):
    n = int(.35 * SR); s = []; lp = 0.
    for k in range(n):
        x = k / SR; lp += (rnd.random() * 2 - 1 - lp) * .35
        s.append(gain * lp * math.exp(-x * 14) + gain * .8 * math.sin(2 * math.pi * (90 - 40 * x) * x) * math.exp(-x * 18))
    add(t, s)

def rush(t0, t1, gain=.35, rise=True):
    n = int((t1 - t0) * SR); s = []; lp = 0.
    for k in range(n):
        u = k / max(1, n - 1)
        a = .02 + .5 * (u if rise else 1 - u) ** 2
        lp += (rnd.random() * 2 - 1 - lp) * a
        env = (u ** 1.6 if rise else (1 - u)) * min(1, (1 - u) * 30 if rise else 1)
        s.append(gain * lp * env)
    add(t0, s)

# 1. Drone bed in D minor: D2, A2, D3 with slow beating; swells in the descent and the bestiary.
def bed_level(x):
    level = .10
    if x < 3: level = .06 + .04 * x / 3
    if 30 < x < 42: level = .14
    if x > 55.5: level = .12 + .1 * min(1, (x - 55.5) / 8)
    if x > length - 2.5: level *= max(0, (length - x) / 2.5)
    return level

for k in range(N):
    x = k / SR
    lfo = .6 + .4 * math.sin(x * .7)
    v = (math.sin(2 * math.pi * 73.42 * x) + .7 * math.sin(2 * math.pi * 73.9 * x) +
         .55 * math.sin(2 * math.pi * 110.0 * x) * lfo + .35 * math.sin(2 * math.pi * 146.83 * x + math.sin(x * .3)))
    buf[k] += bed_level(x) * v * .55

# 2. Intro: the Eye's heartbeat, the fall, the title boom and the bell.
for t in (0.6, 1.7, 2.8): heart(t, .45)
rush(3.0, 7.2, .4)
boom(7.2, 1.0)
bell(8.1, 587.3, .3)
bell(8.1, 880.0, .12)

# 3. Captions: a hit on every secret word, a softer one on the others.
words = {'АЛГОРИТМ', 'АУКЦИОН', 'СВИДЕТЕЛЬ', 'АЛИБИ'}
for t, w in cues:
    if w.startswith('GAMBIT'): continue
    if w in words:
        boom(t, .7, 64, 38, .9); bell(t + .05, 440.0 if w != 'АЛИБИ' else 392.0, .14, 2.2)
    else:
        hit(t, .35)

# 4. The run: a pulse on every move and a minor arpeggio above it.
run0 = cue.get('АЛГОРИТМ', 14.3) + 3.2
arp = [293.66, 349.23, 440.0, 554.37, 440.0, 349.23]
t = run0; i = 0
while t < cue.get('ДОСЬЕ АЛГОРИТМА', 27.6):
    thump(t, .32); pluck(t + .02, arp[i % len(arp)], .09)
    t += .62; i += 1

# 5. Bestiary: seven strikes, seven deaths.
b0 = cue.get('7 ГЕРОЕВ ПРОТИВ 7 ВРАГОВ', 30.2)
heart(b0 + .1, .5)
for c in range(7): hit(b0 + 1.35 + c * .315, .42); pluck(b0 + 1.35 + c * .315, 146.83 * (1 + c * .12), .05, .5)
d0 = cue.get('У КАЖДОГО — СВОЯ СМЕРТЬ', 37.9)
for c in range(7): boom(d0 + c * .323, .4, 90, 40, .35); hit(d0 + c * .323 + .02, .3)

# 6. Auction coins, a heartbeat under the Witness and the Alibi.
a0 = cue.get('АУКЦИОН', 42.1)
for c in range(5): bell(a0 + 2.0 + c * .11, 1318.5 + c * 90, .06, .6)
for w in ('СВИДЕТЕЛЬ', 'АЛИБИ'):
    if w in cue:
        for k in range(3): heart(cue[w] + .6 + k * 1.15, .35)

# 7. The descent: three falls toward −666 m, then the title.
s0 = cue.get('СПУСК К ГЛАЗУ', 55.6)
for k in range(3): rush(s0 + k * 2.7, s0 + k * 2.7 + 2.6, .3 + .06 * k); boom(s0 + k * 2.7 + 2.55, .45 + .1 * k, 60, 34, .8)
t0 = cue.get('GAMBIT’S EYE', 63.8)
boom(t0, 1.0, 55, 30, 1.8)
bell(t0 + .9, 587.3, .32, 3.5); bell(t0 + .9, 293.66, .2, 3.5)

# Fade out and normalise.
for k in range(max(0, N - int(1.5 * SR)), N): buf[k] *= (N - k) / (1.5 * SR)
peak = max(abs(v) for v in buf) or 1
with wave.open(out, 'wb') as w:
    w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR)
    w.writeframes(b''.join(struct.pack('<h', int(32000 * v / peak * .9)) for v in buf))
print(out, length, 's, cues', len(cues))
