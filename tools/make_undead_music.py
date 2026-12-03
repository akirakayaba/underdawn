# Makes the placeholder music for the undead map (assets/audio/music/undead_theme.ogg)
# D minor, 72 bpm, 16 bars that loop: low drone, choir-like pad, tolling bell,
# slow toms, and a thin eerie melody in the second half. Needs numpy + ffmpeg.
#   python tools/make_undead_music.py
import subprocess, wave
from pathlib import Path
import numpy as np

RATE = 32000
BPM = 72
BEAT = 60 / BPM
BAR = BEAT * 4
OUT = Path(__file__).resolve().parent.parent / "assets" / "audio" / "music" / "undead_theme.ogg"

NOTES = {"C": 0, "C#": 1, "D": 2, "D#": 3, "E": 4, "F": 5, "F#": 6, "G": 7, "G#": 8, "A": 9, "A#": 10, "B": 11}
def freq(name, octave):
    return 440.0 * 2 ** ((NOTES[name] + 12 * (octave + 1) - 69) / 12)

CHORDS = [("D", ["D", "F", "A"]), ("A#", ["A#", "D", "F"]), ("G", ["G", "A#", "D"]), ("A", ["A", "C#", "E"])] * 4
MELODY = [[("A", 5, 0, 3), ("F", 5, 3, 1)], [("D", 6, 0, 2), ("A#", 5, 2, 2)], [("G", 5, 0, 3), ("A#", 5, 3, 1)], [("A", 5, 0, 4)],
          [("F", 5, 0, 2), ("E", 5, 2, 2)], [("D", 5, 0, 3), ("F", 5, 3, 1)], [("G", 5, 0, 2), ("D", 6, 2, 2)], [("C#", 6, 0, 4)]]

LENGTH = int(BAR * len(CHORDS) * RATE)
TAIL = int(3 * RATE)
song = np.zeros(LENGTH + TAIL)
rng = np.random.default_rng(13)

def add(start_sec, w):
    i = int(start_sec * RATE)
    song[i:i + len(w)] += w[:len(song) - i]

def envelope(n, attack, release):
    e = np.ones(n)
    a, r = min(int(attack * RATE), n), min(int(release * RATE), n)
    e[:a] = np.linspace(0, 1, a)
    if r:
        e[-r:] *= np.linspace(1, 0, r)
    return e

def osc(f, seconds, kind="sine"):
    tt = np.arange(int(seconds * RATE)) / RATE
    if kind == "saw":
        return 2 * ((f * tt) % 1) - 1
    if kind == "triangle":
        return 2 * np.abs(2 * ((f * tt) % 1) - 1) - 1
    return np.sin(2 * np.pi * f * tt)

def lowpass(x, k):
    return np.convolve(x, np.ones(k) / k, mode="same")

# drone under everything
drone_len = LENGTH / RATE
drone = (osc(freq("D", 2), drone_len) + 0.5 * osc(freq("A", 2), drone_len)) * (0.8 + 0.2 * np.sin(2 * np.pi * 0.08 * np.arange(LENGTH) / RATE))
add(0, drone * 0.07)

for bar, (root, chord) in enumerate(CHORDS):
    start = bar * BAR
    # choir pad: detuned saws through a soft low pass
    for i, note in enumerate(chord):
        f = freq(note, 3 if i == 0 else 4)
        n = int((BAR + 1.0) * RATE)
        voice = sum(osc(f * d, BAR + 1.0, "saw") for d in (0.995, 1.0, 1.006))
        voice = lowpass(lowpass(voice, 18), 18)
        add(start, voice * envelope(n, 0.9, 1.0) * 0.022)
    # bell on beat 1 (every other bar)
    if bar % 2 == 0:
        tt = np.arange(int(3 * RATE)) / RATE
        f = freq(root, 5)
        bell = sum(np.sin(2 * np.pi * f * m * tt) * a for m, a in ((1, 1), (2.76, 0.5), (5.4, 0.25), (8.9, 0.12)))
        add(start, bell * np.exp(-tt * 1.6) * 0.05)
    # slow toms on beats 1 and 3.5
    for beat in (0, 2.5):
        tt = np.arange(int(0.5 * RATE)) / RATE
        tom = np.sin(2 * np.pi * (70 + 40 * np.exp(-tt * 12)) * tt) * np.exp(-tt * 7)
        add(start + beat * BEAT, tom * (0.22 if bar >= 4 else 0.12))
    # brush noise on beat 4 in the second half
    if bar >= 8:
        nz = rng.standard_normal(int(0.25 * RATE))
        nz = (nz - lowpass(nz, 12)) * np.exp(-np.arange(len(nz)) / RATE * 14)
        add(start + 3 * BEAT, nz * 0.02)
        for note, octave, beat, length in MELODY[bar - 8]:
            n = osc(freq(note, octave), length * BEAT, "triangle")
            vib = 1 + 0.006 * np.sin(2 * np.pi * 5.5 * np.arange(len(n)) / RATE)
            add(start + beat * BEAT, n * vib * envelope(len(n), 0.12, 0.5) * 0.035)

song[:TAIL] += song[LENGTH:]
song = song[:LENGTH]
song = lowpass(song, 4)
song = song / np.max(np.abs(song)) * 0.8

OUT.parent.mkdir(parents=True, exist_ok=True)
wav_path = OUT.with_suffix(".wav")
with wave.open(str(wav_path), "wb") as w:
    w.setnchannels(1)
    w.setsampwidth(2)
    w.setframerate(RATE)
    w.writeframes((song * 32767).astype(np.int16).tobytes())
subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-i", str(wav_path), "-c:a", "libvorbis", "-q:a", "4", str(OUT)], check=True)
wav_path.unlink()
print(f"wrote {OUT} ({LENGTH / RATE:.1f}s)")
