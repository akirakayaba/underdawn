# Makes the placeholder sound effects in assets/audio/sfx/ (all small mono .wav files)
# Every sound is synthesised here, so there is nothing to license. To use real sounds,
# replace a .wav with one that has the same name (SfxManager.cs loads them by name).
# Needs numpy.
#   python tools/make_sfx.py
import wave
from pathlib import Path
import numpy as np

RATE = 32000
OUT = Path(__file__).resolve().parent.parent / "assets" / "audio" / "sfx"
rng = np.random.default_rng(3)


def t(seconds):
    return np.arange(int(seconds * RATE)) / RATE


def env(n, attack=0.005, decay=8.0):
    x = np.arange(n) / RATE
    e = np.exp(-x * decay)
    a = max(1, int(attack * RATE))
    e[:a] *= np.linspace(0, 1, a)
    return e


def noise(seconds):
    return rng.standard_normal(int(seconds * RATE))


def lowpass(x, k):
    return np.convolve(x, np.ones(k) / k, mode="same")


def highpass(x, k):
    return x - lowpass(x, k)


def sweep(f0, f1, seconds, kind="sine"):
    tt = t(seconds)
    f = np.geomspace(f0, f1, len(tt))
    phase = 2 * np.pi * np.cumsum(f) / RATE
    if kind == "square":
        return np.sign(np.sin(phase)) * 0.6
    if kind == "saw":
        return 2 * ((phase / (2 * np.pi)) % 1) - 1
    return np.sin(phase)


def tone(f, seconds, kind="sine"):
    return sweep(f, f, seconds, kind)


def mix(*parts):
    n = max(len(p) for p in parts)
    out = np.zeros(n)
    for p in parts:
        out[: len(p)] += p
    return out


def at(x, seconds):
    return np.concatenate([np.zeros(int(seconds * RATE)), x])


def save(name, x, gain=0.9):
    x = np.asarray(x, dtype=float)
    peak = np.max(np.abs(x)) or 1
    x = x / peak * gain
    fade = min(len(x), int(0.01 * RATE))
    x[-fade:] *= np.linspace(1, 0, fade)
    OUT.mkdir(parents=True, exist_ok=True)
    with wave.open(str(OUT / f"{name}.wav"), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes((x * 32767).astype(np.int16).tobytes())


# --- combat ---
n = noise(0.18)
save("swing", highpass(lowpass(n, 3), 40) * env(len(n), 0.02, 22) * np.linspace(0.3, 1, len(n)) ** 2, 0.6)

n = noise(0.12)
save("hit", mix(lowpass(n, 4) * env(len(n), 0.001, 35), sweep(220, 70, 0.12) * env(int(0.12 * RATE), 0.001, 25) * 0.9))

n = noise(0.22)
save("hit_strong", mix(lowpass(n, 3) * env(len(n), 0.001, 20), sweep(330, 60, 0.22) * env(int(0.22 * RATE), 0.001, 14),
                       tone(880, 0.15) * env(int(0.15 * RATE), 0.001, 30) * 0.3))

n = noise(0.3)
save("charged", mix(highpass(n, 30) * env(len(n), 0.01, 10) * 0.7, sweep(500, 90, 0.3, "saw") * env(int(0.3 * RATE), 0.001, 9) * 0.5))

save("player_hurt", mix(sweep(420, 160, 0.2, "square") * env(int(0.2 * RATE), 0.001, 14), lowpass(noise(0.1), 5) * env(int(0.1 * RATE), 0.001, 40) * 0.6), 0.75)

d = sweep(300, 40, 1.0, "saw")
save("player_death", lowpass(d, 10) * env(len(d), 0.01, 2.5), 0.8)

n = noise(0.35)
save("enemy_death", mix(lowpass(n, 12) * env(len(n), 0.002, 9), sweep(180, 45, 0.35) * env(int(0.35 * RATE), 0.002, 8)), 0.8)

n = noise(1.4)
save("boss_death", mix(lowpass(n, 25) * env(len(n), 0.005, 2.2), sweep(120, 30, 1.4, "saw") * env(int(1.4 * RATE), 0.005, 2) * 0.6,
                       at(lowpass(noise(0.6), 8) * env(int(0.6 * RATE), 0.002, 5), 0.25) * 0.7))

r = sweep(90, 60, 1.2, "saw") * (1 + 0.5 * np.sin(2 * np.pi * 18 * t(1.2)))
save("boss_roar", lowpass(mix(r, lowpass(noise(1.2), 6) * 0.5), 6) * env(len(r), 0.15, 1.8), 0.85)

# --- movement ---
n = noise(0.22)
save("dash", lowpass(highpass(n, 20), 2) * env(len(n), 0.01, 12) * np.sin(np.linspace(0, np.pi, len(n))), 0.6)
save("jump", sweep(200, 520, 0.12) * env(int(0.12 * RATE), 0.002, 14), 0.5)
n = noise(0.3)
save("slam", mix(lowpass(n, 18) * env(len(n), 0.001, 11), sweep(110, 35, 0.3) * env(int(0.3 * RATE), 0.001, 10)))

# --- elements / skills ---
save("absorb", mix(*[at(tone(f, 0.25) * env(int(0.25 * RATE), 0.005, 10), i * 0.06) for i, f in enumerate([523, 659, 784, 1047])]), 0.6)
save("skill", mix(sweep(300, 900, 0.18, "saw") * env(int(0.18 * RATE), 0.005, 12) * 0.5, highpass(noise(0.18), 10) * env(int(0.18 * RATE), 0.005, 14) * 0.4), 0.6)
n = noise(0.7)
save("burst", mix(lowpass(n, 6) * env(len(n), 0.002, 5), sweep(700, 80, 0.7, "saw") * env(int(0.7 * RATE), 0.002, 4) * 0.5))
save("heal", mix(*[at(tone(f, 0.3) * env(int(0.3 * RATE), 0.01, 9), i * 0.07) for i, f in enumerate([660, 880, 1320])]), 0.5)

# --- level ---
p = sweep(150, 900, 1.3) * (0.6 + 0.4 * np.sin(2 * np.pi * 9 * t(1.3)))
save("portal", mix(p * env(len(p), 0.2, 1.6), highpass(noise(1.3), 15) * env(int(1.3 * RATE), 0.3, 2) * 0.3), 0.7)
h = mix(tone(110, 1.5) * 0.6, tone(165, 1.5) * 0.3, tone(220.5, 1.5) * 0.2)
save("portal_hum", h * (0.7 + 0.3 * np.sin(2 * np.pi * 0.66 * t(1.5))), 0.25)

horn = mix(tone(196, 0.9, "saw") * 0.5, tone(294, 0.9, "saw") * 0.35)
save("wave_start", lowpass(horn, 14) * env(len(horn), 0.08, 2.5), 0.7)
save("wave_clear", mix(*[at(tone(f, 0.45, "square") * env(int(0.45 * RATE), 0.005, 6) * 0.5, i * 0.12) for i, f in enumerate([523, 659, 784, 1047])]), 0.55)
save("victory", mix(*[at(lowpass(tone(f, 1.2, "saw"), 8) * env(int(1.2 * RATE), 0.01, 2.2) * 0.5, i * 0.18) for i, f in enumerate([392, 523, 659, 784, 1047])]), 0.6)

save("hazard_warn", tone(1200, 0.08) * env(int(0.08 * RATE), 0.002, 20), 0.35)
z = mix(highpass(noise(0.5), 4) * env(int(0.5 * RATE), 0.001, 6), at(lowpass(noise(0.4), 10) * env(int(0.4 * RATE), 0.001, 7), 0.02))
save("lightning", z, 0.85)
n = noise(0.45)
save("rock_fall", mix(lowpass(n, 20) * env(len(n), 0.001, 8), sweep(90, 40, 0.45) * env(int(0.45 * RATE), 0.001, 7)), 0.85)
f = lowpass(noise(0.8), 6) * (0.7 + 0.3 * np.sin(2 * np.pi * 7 * t(0.8)))
save("fire_whoosh", f * env(len(f), 0.1, 3), 0.6)
b = mix(*[at(tone(f0, 0.12) * env(int(0.12 * RATE), 0.002, 25), d) for f0, d in [(300, 0), (420, 0.1), (260, 0.22), (380, 0.35)]])
save("poison_bubble", b, 0.5)
i = mix(*[at(tone(f0, 0.3) * env(int(0.3 * RATE), 0.001, 14), d) for f0, d in [(2093, 0), (2637, 0.05), (3136, 0.1)]])
save("ice_crack", mix(i * 0.5, highpass(noise(0.2), 3) * env(int(0.2 * RATE), 0.001, 20) * 0.6), 0.6)

# --- ui ---
save("ui_click", tone(900, 0.04, "square") * env(int(0.04 * RATE), 0.001, 60), 0.4)
print("wrote", len(list(OUT.glob("*.wav"))), "sounds to", OUT)
