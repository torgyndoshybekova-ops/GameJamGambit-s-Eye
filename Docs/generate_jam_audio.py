"""Render the project's original PCM WAV assets. Requires Python and NumPy."""
from pathlib import Path
import wave

import numpy as np


ASSETS = Path(__file__).resolve().parents[1] / "Unity/Assets/_Project"
RATE = 44100


def seconds(duration):
    return np.arange(round(duration * RATE)) / RATE


def write(path, samples):
    pcm = np.asarray(np.clip(samples, -1, 1) * 32767, dtype="<i2")
    with wave.open(str(path), "wb") as target:
        target.setnchannels(1 if pcm.ndim == 1 else pcm.shape[1])
        target.setsampwidth(2)
        target.setframerate(RATE)
        target.writeframes(pcm.tobytes())


def tone(note, duration, decay):
    t = seconds(duration)
    hz = 440 * 2 ** ((note - 69) / 12)
    phase = 2 * np.pi * hz * t
    bell = np.sin(phase) + 0.20 * np.sin(phase * 2.005) + 0.07 * np.sin(phase * 3.99)
    envelope = np.minimum(t / 0.035, 1) * np.exp(-t / decay)
    envelope *= np.clip((duration - t) / 0.45, 0, 1)
    return bell * envelope


def menu():
    mix = np.zeros((len(seconds(70.4)), 2))
    chords = [(50, 57, 60, 64), (46, 53, 57, 60),
              (53, 60, 64, 67), (48, 55, 58, 62)]

    def add(start, note, duration, gain, pan):
        i = round(start * RATE)
        signal = tone(note, duration, duration * 0.46)
        for delay, level in ((0.0, 1.0), (0.39, 0.28), (0.78, 0.11)):
            offset = i + round(delay * RATE)
            count = min(len(signal), len(mix) - offset)
            if count > 0:
                stereo = np.sqrt([(1 - pan) / 2, (1 + pan) / 2])
                mix[offset:offset + count] += signal[:count, None] * gain * level * stereo

    for phrase in range(14):
        root, fifth, third, upper = chords[phrase % len(chords)]
        start = phrase * 5
        add(start, root - 12, 4.9, 0.17, 0)
        add(start + 0.08, fifth, 4.5, 0.10, -0.28)
        for beat, note in enumerate((upper + 12, third + 12, fifth + 12, upper + 7)):
            add(start + 0.65 + beat * 0.91, note, 2.5, 0.115, (-1) ** beat * 0.45)

    mix *= np.clip((70.4 - seconds(70.4)) / 1.7, 0, 1)[:, None]
    write(ASSETS / "Audio/MainMenuTheme.wav", mix)


def board():
    recipes = {
        "Bluff": (0.30, 660, 1480, 0.04),
        "End": (0.67, 570, 160, 0.10),
        "Fooled": (0.24, 950, 570, 0.11),
        "Jump": (0.17, 190, 520, 0.12),
        "Land": (0.12, 150, 52, 0.24),
        "Read": (0.23, 380, 230, 0.05),
    }
    rng = np.random.default_rng(27)
    for name, (duration, start, end, grit) in recipes.items():
        t = seconds(duration)
        phase = 2 * np.pi * (start * t + (end - start) * t * t / (2 * duration))
        env = np.clip(t / 0.007, 0, 1) * np.exp(-4 * t / duration)
        env *= np.clip((duration - t) / 0.018, 0, 1)
        signal = env * (0.46 * np.sin(phase) + 0.12 * np.sin(2.13 * phase)
                        + grit * rng.uniform(-1, 1, len(t)))
        write(ASSETS / f"Scenes/DefaultTheme/{name}.wav", signal)


if __name__ == "__main__":
    menu()
    board()
