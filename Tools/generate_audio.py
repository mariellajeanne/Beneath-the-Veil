"""
Synthesises the original placeholder audio for Beneath the Veil.

Run from the project root:  python Tools/generate_audio.py
Output: Assets/Game/Audio/Ambience/*.wav and Assets/Game/Audio/SFX/*.wav

Every sound is built from sine partials, filtered noise and a simple FFT
convolution reverb (numpy only, fixed seeds). These are deliberately soft,
atmospheric placeholders; they can be replaced by Asset Store audio later
without changing any scene references if the file names are kept.
"""
import os
import wave
import numpy as np

SR = 44100
ROOT = os.path.join("Assets", "Game", "Audio")
rng = np.random.default_rng(1234)


# ---------------------------------------------------------------- building blocks

def t_axis(seconds):
    return np.arange(int(seconds * SR)) / SR


def note(freq):
    """Frequency of a note name such as 'A3' or 'C#4'."""
    names = {"C": -9, "C#": -8, "D": -7, "D#": -6, "E": -5, "F": -4, "F#": -3,
             "G": -2, "G#": -1, "A": 0, "A#": 1, "B": 2}
    name, octave = freq[:-1], int(freq[-1])
    return 440.0 * 2 ** ((names[name] + (octave - 4) * 12) / 12)


def envelope(n, attack, release, sustain_level=1.0, hold=None):
    """Attack / hold / exponential-release envelope in samples count n."""
    env = np.ones(n) * sustain_level
    a = max(1, int(attack * SR))
    env[:a] = np.linspace(0, sustain_level, a) ** 1.5
    if hold is None:
        r_start = max(a, n - int(release * SR))
    else:
        r_start = min(n, a + int(hold * SR))
    r_len = n - r_start
    if r_len > 0:
        env[r_start:] = sustain_level * np.exp(-np.linspace(0, 6, r_len))
    return env


def decay(n, seconds):
    return np.exp(-np.arange(n) / (seconds * SR))


def sine(freq, t, phase=0.0):
    return np.sin(2 * np.pi * freq * t + phase)


def bell(freq, seconds, brightness=1.0, decay_time=None):
    """Inharmonic bell made of a few partials with individual decays."""
    t = t_axis(seconds)
    decay_time = decay_time or seconds * 0.5
    partials = [(1.0, 1.0, 1.0), (2.0, 0.5, 0.7), (2.76, 0.35 * brightness, 0.5),
                (5.4, 0.2 * brightness, 0.3), (8.9, 0.1 * brightness, 0.2)]
    out = np.zeros_like(t)
    for ratio, amp, dec in partials:
        out += amp * sine(freq * ratio, t, rng.random() * 6.28) * decay(len(t), decay_time * dec)
    out *= envelope(len(t), 0.004, 0.05)
    return out


def filtered_noise(seconds, low, high, seed=None):
    """Band-limited noise via FFT masking (soft edges)."""
    g = np.random.default_rng(seed) if seed is not None else rng
    n = int(seconds * SR)
    spectrum = np.fft.rfft(g.standard_normal(n))
    freqs = np.fft.rfftfreq(n, 1 / SR)
    mask = 1 / (1 + (low / np.maximum(freqs, 1)) ** 4) / (1 + (freqs / high) ** 4)
    out = np.fft.irfft(spectrum * mask, n)
    return out / (np.max(np.abs(out)) + 1e-9)


def reverb(signal, seconds=2.5, wet=0.35, seed=7):
    """Convolution with exponentially decaying stereo-ish noise tail."""
    g = np.random.default_rng(seed)
    n = int(seconds * SR)
    impulse = g.standard_normal(n) * np.exp(-np.arange(n) / (n / 5))
    impulse = lowpass(impulse, 5000)
    impulse /= np.sqrt(np.sum(impulse ** 2))
    size = len(signal) + n
    fft_size = 1 << (size - 1).bit_length()
    wet_sig = np.fft.irfft(np.fft.rfft(signal, fft_size) * np.fft.rfft(impulse, fft_size), fft_size)[:size]
    dry = np.concatenate([signal, np.zeros(n)])
    return dry * (1 - wet) + wet_sig * wet * 2.0


def lowpass(signal, cutoff):
    n = len(signal)
    spectrum = np.fft.rfft(signal)
    freqs = np.fft.rfftfreq(n, 1 / SR)
    return np.fft.irfft(spectrum / (1 + (freqs / cutoff) ** 4), n)


def pad(freqs, seconds, detune=0.15, vibrato=0.08, brightness=0.3):
    """Slow evolving pad from detuned saw-like stacks of sines."""
    t = t_axis(seconds)
    out = np.zeros_like(t)
    for f in freqs:
        for d in (-detune, 0.0, detune):
            ff = f * 2 ** (d / 12)
            lfo = 1 + 0.002 * np.sin(2 * np.pi * vibrato * t + rng.random() * 6)
            for h in range(1, 6):
                out += (brightness ** (h - 1)) / h * sine(ff * h * lfo, t, rng.random() * 6.28)
    return out / (len(freqs) * 3)


def make_loop(signal, crossfade=2.0):
    """Crossfade the tail into the head so the clip loops without a click."""
    n = int(crossfade * SR)
    head, body, tail = signal[:n], signal[n:-n], signal[-n:]
    fade = np.linspace(0, 1, n)
    blended = tail * (1 - fade) + head * fade
    return np.concatenate([blended, body])


def normalize(signal, peak=0.8):
    return signal / (np.max(np.abs(signal)) + 1e-9) * peak


def write(name, signal, folder="SFX", peak=0.8):
    path = os.path.join(ROOT, folder)
    os.makedirs(path, exist_ok=True)
    data = (normalize(signal, peak) * 32767).astype(np.int16)
    with wave.open(os.path.join(path, name + ".wav"), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(data.tobytes())
    print("  ", folder, name, f"{len(data) / SR:.1f}s")


def pad_to(signal, seconds):
    n = int(seconds * SR)
    if len(signal) >= n:
        return signal[:n]
    return np.concatenate([signal, np.zeros(n - len(signal))])


# ---------------------------------------------------------------- ambience loops

def amb_tower_drone():
    seconds = 32
    t = t_axis(seconds + 2)
    base = pad([note("A1"), note("E2"), note("A2"), note("C3")], seconds + 2, detune=0.12, vibrato=0.05, brightness=0.25)
    swell = 0.6 + 0.4 * np.sin(2 * np.pi * t / 16) ** 2
    wind = filtered_noise(seconds + 2, 200, 900, seed=3) * (0.35 + 0.25 * np.sin(2 * np.pi * t / 8 + 1))
    sig = lowpass(base * swell + wind * 0.5, 1800)
    return make_loop(sig)


def amb_floor_whispers():
    seconds = 24
    t = t_axis(seconds + 2)
    air = filtered_noise(seconds + 2, 600, 3500, seed=5)
    gusts = 0.25 + 0.75 * (0.5 + 0.5 * np.sin(2 * np.pi * t / 6)) * (0.5 + 0.5 * np.sin(2 * np.pi * t / 11 + 2))
    shimmer = sum(0.05 * sine(f, t, i) * (0.5 + 0.5 * np.sin(2 * np.pi * t / (5 + i) + i))
                  for i, f in enumerate([note("E5"), note("B5"), note("F#6")]))
    return make_loop(air * gusts * 0.6 + shimmer)


def amb_veil_hum():
    seconds = 12
    t = t_axis(seconds + 2)
    tones = [note("E4"), note("B4"), note("G#5"), note("D#6")]
    sig = sum(sine(f, t) * (0.6 / (i + 1)) * (0.6 + 0.4 * np.sin(2 * np.pi * t * (0.15 + i * 0.07)))
              for i, f in enumerate(tones))
    sig += sum(0.2 * sine(f * 1.004, t) for f in tones)  # slow beating for a glassy shimmer
    sig += filtered_noise(seconds + 2, 2000, 8000, seed=9) * 0.05
    return make_loop(sig)


def amb_sanctuary_peace():
    seconds = 20
    t = t_axis(seconds + 2)
    chord = pad([note("D3"), note("A3"), note("F#4"), note("E4"), note("A4")], seconds + 2, detune=0.08, vibrato=0.1, brightness=0.35)
    sparkle = np.zeros_like(t)
    for i in range(10):
        start = int(rng.random() * (len(t) - SR * 3))
        b = bell(note(["D5", "F#5", "A5", "E6"][i % 4]), 3.0, brightness=0.4)
        sparkle[start:start + len(b)] += b * 0.08
    return make_loop(lowpass(chord * 0.8 + sparkle, 4000))


def amb_floor21_deep():
    seconds = 28
    t = t_axis(seconds + 2)
    sub = sine(note("D1"), t) * 0.8 + sine(note("A1"), t) * 0.4 + sine(note("D#2"), t) * 0.15
    pulse = 0.6 + 0.4 * np.sin(2 * np.pi * t / 7) ** 4
    rumble = filtered_noise(seconds + 2, 30, 200, seed=13) * 0.6
    return make_loop(lowpass(sub * pulse + rumble, 600))


# ---------------------------------------------------------------- one-shots

def sfx_chest_open():
    grind = filtered_noise(1.4, 80, 700, seed=21) * envelope(int(1.4 * SR), 0.05, 0.4)
    grind *= 0.6 + 0.4 * np.abs(np.sin(np.linspace(0, 18, len(grind))))
    chime = pad_to(np.zeros(int(0.6 * SR)), 0.6)
    chime = np.concatenate([chime, bell(note("E5"), 1.6, 0.6) * 0.5])
    return reverb(pad_to(grind, 2.2) + pad_to(chime, 2.2), 1.8, 0.3)


def sfx_gem_reveal():
    out = np.zeros(int(3.0 * SR))
    for i, n_ in enumerate(["A4", "C#5", "E5", "A5", "C#6"]):
        b = bell(note(n_), 2.2, 0.8) * 0.5
        start = int(i * 0.09 * SR)
        out[start:start + len(b)] += b[:len(out) - start]
    return reverb(out, 2.5, 0.4)


def sfx_elixir_throw():
    n = int(0.9 * SR)
    t = np.arange(n) / SR
    noise = filtered_noise(0.9, 500, 4000, seed=31)
    sweep = sine(600 + 900 * t, t) * 0.15
    return reverb((noise * 0.6 + sweep) * envelope(n, 0.2, 0.4), 1.0, 0.2)


def sfx_elixir_shatter():
    n = int(1.6 * SR)
    burst = filtered_noise(1.6, 1500, 12000, seed=41) * decay(n, 0.08)
    pings = np.zeros(n)
    t = np.arange(n) / SR
    for _ in range(26):
        start = int(rng.random() * 0.25 * SR)
        f = 2500 + rng.random() * 6000
        length = n - start
        pings[start:] += sine(f, t[:length]) * decay(length, 0.05 + rng.random() * 0.15) * (0.2 + rng.random() * 0.3)
    magic = bell(note("B5"), 1.6, 1.0) * 0.3
    return reverb(burst * 0.8 + pings + magic, 2.0, 0.35)


def sfx_veil_dissolve():
    n = int(3.0 * SR)
    t = np.arange(n) / SR
    out = np.zeros(n)
    for i in range(6):
        f0 = note("E6") * (1 + i * 0.12)
        out += sine(f0 * (1 - 0.35 * t / 3), t, i) * envelope(n, 0.05, 2.0) * 0.15
    air = filtered_noise(3.0, 1000, 6000, seed=51) * envelope(n, 0.4, 2.0) * 0.4
    return reverb(out + air, 2.5, 0.45)


def sfx_wisdom_absorb():
    n = int(2.4 * SR)
    t = np.arange(n) / SR
    out = np.zeros(n)
    for i, base in enumerate([note("A4"), note("E5"), note("A5"), note("C#6")]):
        out += sine(base * (1 + 0.25 * t / 2.4), t, i) * 0.2
    out *= envelope(n, 0.6, 1.0)
    return reverb(out, 2.5, 0.45)


def sfx_walkway_rebuild():
    n = int(4.0 * SR)
    t = np.arange(n) / SR
    rumble = filtered_noise(4.0, 40, 400, seed=61) * envelope(n, 0.3, 1.0) * 0.8
    knocks = np.zeros(n)
    for i in range(6):
        start = int((0.5 + i * 0.5) * SR)
        k = filtered_noise(0.3, 80, 900, seed=70 + i) * decay(int(0.3 * SR), 0.06)
        knocks[start:start + len(k)] += k * 0.9
    rise = sine(note("A3") * (1 + 0.5 * t / 4), t) * envelope(n, 1.5, 1.0) * 0.25
    return reverb(rumble + knocks + rise, 2.0, 0.35)


def sfx_sanctuary_restore():
    seconds = 6.5
    n = int(seconds * SR)
    t = np.arange(n) / SR
    chord = pad([note("D3"), note("A3"), note("D4"), note("F#4"), note("A4")], seconds, 0.1, 0.1, 0.4)
    chord *= envelope(n, 2.5, 2.5)
    bells = np.zeros(n)
    for i, n_ in enumerate(["D5", "F#5", "A5", "D6"]):
        b = bell(note(n_), 3.5, 0.6) * 0.35
        start = int((2.6 + i * 0.18) * SR)
        bells[start:start + len(b)] += b[:n - start]
    return reverb(chord + bells, 3.0, 0.45)


def sfx_recovery_chime():
    out = bell(note("A4"), 3.0, 0.3) * 0.6 + bell(note("E5"), 3.0, 0.3) * 0.4
    return reverb(out, 2.5, 0.4)


def sfx_monument_ignite():
    deep = bell(note("D3"), 4.0, 0.5, decay_time=2.0)
    high = np.concatenate([np.zeros(int(0.15 * SR)), bell(note("A5"), 3.0, 0.9) * 0.3])
    return reverb(pad_to(deep, 4.5) + pad_to(high, 4.5), 3.0, 0.45)


def sfx_energy_converge():
    seconds = 5.0
    n = int(seconds * SR)
    t = np.arange(n) / SR
    rise = sum(sine(f * (1 + 0.8 * (t / seconds) ** 2), t, i) * 0.15 for i, f in enumerate([note("D3"), note("A3"), note("D4")]))
    noise = filtered_noise(seconds, 300, 5000, seed=81) * (t / seconds) ** 2 * 0.5
    sig = (rise + noise) * envelope(n, 3.5, 0.6)
    boom = np.concatenate([np.zeros(int(4.2 * SR)), bell(note("D2"), 2.0, 0.4) * 0.8])
    return reverb(pad_to(sig, 6.5) + pad_to(boom, 6.5), 3.0, 0.4)


def sfx_ascent_swell():
    seconds = 34
    n = int(seconds * SR)
    t = np.arange(n) / SR
    # From a hollow minor colour towards a bright major chord.
    dark = pad([note("D2"), note("A2"), note("F3"), note("A3")], seconds, 0.12, 0.07, 0.25)
    light = pad([note("D3"), note("A3"), note("F#4"), note("A4"), note("D5")], seconds, 0.08, 0.1, 0.45)
    mix = np.clip(t / (seconds * 0.8), 0, 1)
    sig = dark * (1 - mix) + light * mix * 1.2
    sig *= envelope(n, 3.0, 3.0)
    air = filtered_noise(seconds, 2000, 9000, seed=91) * mix * 0.12
    return reverb(sig + air, 3.5, 0.4)


def sfx_elevator_door():
    n = int(1.6 * SR)
    slide = filtered_noise(1.6, 60, 600, seed=101) * envelope(n, 0.1, 0.4) * 0.8
    thud = np.concatenate([np.zeros(int(1.35 * SR)), filtered_noise(0.25, 40, 300, seed=102) * decay(int(0.25 * SR), 0.05)])
    return reverb(pad_to(slide, 1.8) + pad_to(thud, 1.8), 1.2, 0.25)


def sfx_reveal_light():
    out = np.zeros(int(3.5 * SR))
    for i, n_ in enumerate(["D5", "F#5", "A5", "D6"]):
        b = bell(note(n_), 3.0, 0.7) * 0.4
        start = int(i * 0.06 * SR)
        out[start:start + len(b)] += b[:len(out) - start]
    return reverb(out, 2.8, 0.45)


def sfx_reveal_night():
    out = np.zeros(int(3.5 * SR))
    for i, n_ in enumerate(["C4", "F#4", "C5"]):
        b = bell(note(n_) * (1 + 0.01 * i), 3.2, 1.0) * 0.45
        start = int(i * 0.1 * SR)
        out[start:start + len(b)] += b[:len(out) - start]
    out += pad_to(filtered_noise(1.5, 50, 300, seed=111) * decay(int(1.5 * SR), 0.6) * 0.5, 3.5)
    return reverb(out, 3.0, 0.5)


def sfx_drink():
    n = int(1.8 * SR)
    gulps = np.zeros(n)
    for i in range(3):
        start = int((0.1 + i * 0.32) * SR)
        g = filtered_noise(0.22, 150, 900, seed=121 + i) * envelope(int(0.22 * SR), 0.03, 0.12)
        gulps[start:start + len(g)] += g * 0.6
    shimmer = np.concatenate([np.zeros(int(0.9 * SR)), bell(note("E6"), 0.9, 0.5) * 0.25])
    return reverb(gulps + pad_to(shimmer, 1.8), 1.5, 0.3)


def sfx_artifact_acquire():
    out = np.zeros(int(3.0 * SR))
    for i, n_ in enumerate(["G4", "D5", "G5", "B5"]):
        b = bell(note(n_), 2.4, 0.9) * 0.4
        start = int(i * 0.12 * SR)
        out[start:start + len(b)] += b[:len(out) - start]
    return reverb(out, 2.5, 0.4)


def sfx_artifact_fuse():
    n = int(2.5 * SR)
    t = np.arange(n) / SR
    whoosh = filtered_noise(2.5, 400, 6000, seed=131) * envelope(n, 0.8, 1.4) * 0.4
    tone = sine(note("G4") * (1 + 0.5 * t / 2.5), t) * envelope(n, 0.8, 1.4) * 0.3
    hit = np.concatenate([np.zeros(int(0.9 * SR)), bell(note("G5"), 1.6, 1.0) * 0.6])
    return reverb(whoosh + tone + pad_to(hit, 2.5), 2.0, 0.4)


def main():
    print("Ambience:")
    write("amb_tower_drone", amb_tower_drone(), "Ambience", 0.6)
    write("amb_floor_whispers", amb_floor_whispers(), "Ambience", 0.6)
    write("amb_veil_hum", amb_veil_hum(), "Ambience", 0.6)
    write("amb_sanctuary_peace", amb_sanctuary_peace(), "Ambience", 0.6)
    write("amb_floor21_deep", amb_floor21_deep(), "Ambience", 0.6)
    print("SFX:")
    write("sfx_chest_open", sfx_chest_open())
    write("sfx_gem_reveal", sfx_gem_reveal())
    write("sfx_elixir_throw", sfx_elixir_throw())
    write("sfx_elixir_shatter", sfx_elixir_shatter())
    write("sfx_veil_dissolve", sfx_veil_dissolve())
    write("sfx_wisdom_absorb", sfx_wisdom_absorb())
    write("sfx_walkway_rebuild", sfx_walkway_rebuild())
    write("sfx_sanctuary_restore", sfx_sanctuary_restore())
    write("sfx_recovery_chime", sfx_recovery_chime())
    write("sfx_monument_ignite", sfx_monument_ignite())
    write("sfx_energy_converge", sfx_energy_converge())
    write("sfx_ascent_swell", sfx_ascent_swell())
    write("sfx_elevator_door", sfx_elevator_door())
    write("sfx_reveal_light", sfx_reveal_light())
    write("sfx_reveal_night", sfx_reveal_night())
    write("sfx_drink", sfx_drink())
    write("sfx_artifact_acquire", sfx_artifact_acquire())
    write("sfx_artifact_fuse", sfx_artifact_fuse())


if __name__ == "__main__":
    main()
