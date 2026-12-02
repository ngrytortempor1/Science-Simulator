#!/usr/bin/env python3
"""
Procedural SE Synthesizer for PlanetSurvivalVR (Mission 1: Water Purification).

Generates 15 mono 44.1kHz / 16-bit PCM WAV files into unity/Assets/Audio/.
Design follows Sakurai Review principles:
  - Strong, fast attack (1-3ms) and controlled short/moderate tail
  - Frequency band separation across concurrent sounds
  - Seamless loop boundaries for all looping SEs
  - Peak-normalized to -1.0 dBFS without clipping
"""

from __future__ import annotations

import os
import wave
from pathlib import Path
from typing import Callable

import numpy as np
from scipy import signal

SAMPLE_RATE = 44100
TARGET_PEAK_DBFS = -1.0
TARGET_PEAK_LINEAR = 10.0 ** (TARGET_PEAK_DBFS / 20.0)


def get_output_dir() -> Path:
    repo_root = Path(__file__).resolve().parents[2]
    out_dir = repo_root / "unity" / "Assets" / "Audio"
    out_dir.mkdir(parents=True, exist_ok=True)
    return out_dir


def butter_filter(
    data: np.ndarray,
    cutoff: float | tuple[float, float],
    btype: str,
    order: int = 4,
) -> np.ndarray:
    nyq = 0.5 * SAMPLE_RATE
    if isinstance(cutoff, tuple):
        norm = (max(1.0, cutoff[0]) / nyq, min(nyq - 10.0, cutoff[1]) / nyq)
    else:
        norm = min(max(1.0, cutoff), nyq - 10.0) / nyq
    sos = signal.butter(order, norm, btype=btype, output="sos")
    return signal.sosfilt(sos, data)


def fade_edges(
    data: np.ndarray,
    fade_in_ms: float = 2.0,
    fade_out_ms: float = 8.0,
) -> np.ndarray:
    out = data.copy()
    n_in = min(len(out) // 4, int(SAMPLE_RATE * fade_in_ms / 1000.0))
    n_out = min(len(out) // 2, int(SAMPLE_RATE * fade_out_ms / 1000.0))
    if n_in > 0:
        out[:n_in] *= np.linspace(0.0, 1.0, n_in)
    if n_out > 0:
        out[-n_out:] *= np.linspace(1.0, 0.0, n_out)
    return out


def make_seamless_loop(
    generator_fn: Callable[[int], np.ndarray],
    duration_sec: float,
    overlap_sec: float = 0.25,
) -> np.ndarray:
    """
    Generate duration + overlap samples and equal-power crossfade the tail
    onto the head so the loop wraps seamlessly from end to start.
    """
    n_main = int(round(duration_sec * SAMPLE_RATE))
    n_ov = int(round(overlap_sec * SAMPLE_RATE))
    raw = generator_fn(n_main + n_ov)

    head = raw[:n_ov]
    body = raw[n_ov:n_main]
    tail = raw[n_main : n_main + n_ov]

    theta = np.linspace(0.0, 0.5 * np.pi, n_ov, endpoint=False)
    fade_in = np.sin(theta)
    fade_out = np.cos(theta)

    # At sample 0, head starts at 0 and tail starts at full -> matches end of body!
    # At sample n_ov-1, head is full and tail is 0 -> matches start of body!
    blended_head = head * fade_in + tail * fade_out
    return np.concatenate([blended_head, body])


def normalize_peak(data: np.ndarray, target_dbfs: float = TARGET_PEAK_DBFS) -> np.ndarray:
    data = data.astype(np.float64)
    data -= np.mean(data)
    peak = np.max(np.abs(data))
    if peak < 1e-9:
        return np.zeros_like(data)
    target_amp = 10.0 ** (target_dbfs / 20.0)
    scaled = data * (target_amp / peak)
    return np.clip(scaled, -1.0, 1.0)


def write_wav_mono16(path: Path, data: np.ndarray) -> None:
    pcm = np.round(np.clip(data, -1.0, 1.0) * 32767.0).astype(np.int16)
    with wave.open(str(path), "wb") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(SAMPLE_RATE)
        wf.writeframes(pcm.tobytes())


def exp_env(n: int, tau_sec: float) -> np.ndarray:
    t = np.arange(n, dtype=np.float64) / SAMPLE_RATE
    return np.exp(-t / max(1e-5, tau_sec))


def add_bubble(
    buf: np.ndarray,
    start_idx: int,
    f_start: float,
    f_end: float,
    dur_sec: float,
    amp: float,
) -> None:
    n = int(dur_sec * SAMPLE_RATE)
    if n <= 4 or start_idx >= len(buf):
        return
    end_idx = min(len(buf), start_idx + n)
    actual_n = end_idx - start_idx
    t = np.arange(actual_n, dtype=np.float64) / SAMPLE_RATE
    # Exponential frequency rise gives natural resonant bubble pop
    k = np.log(max(f_end, f_start + 1.0) / f_start) / dur_sec
    phase = 2.0 * np.pi * f_start * (np.exp(k * t) - 1.0) / k
    win = np.sin(np.pi * np.arange(actual_n) / n) ** 1.4
    buf[start_idx:end_idx] += amp * np.sin(phase) * win


# ---------------------------------------------------------------------------
# Individual SE Generators
# ---------------------------------------------------------------------------

def gen_ui_select() -> np.ndarray:
    rng = np.random.default_rng(101)
    dur = 0.12
    n = int(dur * SAMPLE_RATE)
    t = np.arange(n) / SAMPLE_RATE

    # Crisp 1.5ms click transient + two-step bright harmonic ping (880 -> 1320 Hz)
    step_idx = int(0.028 * SAMPLE_RATE)
    freq = np.full(n, 880.0)
    freq[step_idx:] = 1320.0
    phase = 2.0 * np.pi * np.cumsum(freq) / SAMPLE_RATE

    tone = 0.75 * np.sin(phase) + 0.25 * np.sin(2.0 * phase)
    env = np.exp(-t / 0.032)
    env[:step_idx] = np.exp(-t[:step_idx] / 0.045)

    click_noise = butter_filter(rng.standard_normal(n), (2200.0, 6000.0), "bandpass")
    click = click_noise * np.exp(-t / 0.003) * 0.6

    sig = tone * env + click
    return normalize_peak(fade_edges(sig, fade_in_ms=1.0, fade_out_ms=6.0))


def gen_grab() -> np.ndarray:
    rng = np.random.default_rng(102)
    dur = 0.09
    n = int(dur * SAMPLE_RATE)
    t = np.arange(n) / SAMPLE_RATE

    # Short tactile grip transient (mid-high) + damped body thump (low-mid)
    f_body = 260.0 * np.exp(-t / 0.025) + 120.0
    phase = 2.0 * np.pi * np.cumsum(f_body) / SAMPLE_RATE
    body = np.sin(phase) * np.exp(-t / 0.022)

    contact = butter_filter(rng.standard_normal(n), (900.0, 3200.0), "bandpass")
    contact *= np.exp(-t / 0.008) * 0.85

    sig = 0.7 * body + 0.65 * contact
    return normalize_peak(fade_edges(sig, fade_in_ms=1.0, fade_out_ms=5.0))


def gen_socket_snap() -> np.ndarray:
    rng = np.random.default_rng(103)
    dur = 0.22
    n = int(dur * SAMPLE_RATE)
    t = np.arange(n) / SAMPLE_RATE

    # 1) Immediate crisp mechanical latch click (0ms)
    latch_noise = butter_filter(rng.standard_normal(n), (2400.0, 5800.0), "bandpass")
    latch = latch_noise * np.exp(-t / 0.005) * 0.9
    latch += np.sin(2.0 * np.pi * 3100.0 * t) * np.exp(-t / 0.006) * 0.4

    # 2) Heavy seating thud (slight 10ms offset for "ka-chan!" two-part lock)
    t2 = np.maximum(0.0, t - 0.010)
    mask2 = (t >= 0.010).astype(np.float64)
    f_thud = 195.0 * np.exp(-t2 / 0.022) + 85.0
    ph2 = 2.0 * np.pi * np.cumsum(f_thud) / SAMPLE_RATE
    thud = np.sin(ph2) * np.exp(-t2 / 0.032) * mask2 * 0.95

    # 3) Subtle positive confirmation ring (22ms)
    t3 = np.maximum(0.0, t - 0.022)
    mask3 = (t >= 0.022).astype(np.float64)
    ring = (
        0.55 * np.sin(2.0 * np.pi * 1046.5 * t3)
        + 0.25 * np.sin(2.0 * np.pi * 1567.98 * t3)
    ) * np.exp(-t3 / 0.050) * mask3 * 0.35

    sig = latch + thud + ring
    return normalize_peak(fade_edges(sig, fade_in_ms=1.0, fade_out_ms=10.0))


def gen_pour_loop() -> np.ndarray:
    rng = np.random.default_rng(104)

    def _make(total_n: int) -> np.ndarray:
        t = np.arange(total_n) / SAMPLE_RATE
        white = rng.standard_normal(total_n)
        # Water stream: two mid-band formants + gentle organic wobble
        band1 = butter_filter(white, (450.0, 1100.0), "bandpass", order=3)
        band2 = butter_filter(white, (1200.0, 2600.0), "bandpass", order=3)
        lfo = 1.0 + 0.14 * np.sin(2.0 * np.pi * 2.4 * t) + 0.08 * np.sin(2.0 * np.pi * 5.7 * t)
        stream = (0.75 * band1 + 0.50 * band2) * lfo

        # Micro-bubbles & splashes in stream
        bubbles = np.zeros(total_n, dtype=np.float64)
        n_bubbles = int(total_n / SAMPLE_RATE * 42)
        for _ in range(n_bubbles):
            idx = int(rng.integers(0, total_n - int(0.04 * SAMPLE_RATE)))
            f0 = rng.uniform(380.0, 950.0)
            add_bubble(bubbles, idx, f0, f0 * rng.uniform(1.4, 2.0), rng.uniform(0.015, 0.032), rng.uniform(0.06, 0.16))

        return stream + bubbles

    sig = make_seamless_loop(_make, duration_sec=2.50, overlap_sec=0.25)
    return normalize_peak(sig)


def gen_splash() -> np.ndarray:
    rng = np.random.default_rng(105)
    dur = 0.38
    n = int(dur * SAMPLE_RATE)
    t = np.arange(n) / SAMPLE_RATE

    # Low impact thump + splash noise burst + scattered droplets
    f_imp = 210.0 * np.exp(-t / 0.025) + 75.0
    ph = 2.0 * np.pi * np.cumsum(f_imp) / SAMPLE_RATE
    impact = np.sin(ph) * np.exp(-t / 0.035) * 0.65

    burst = butter_filter(rng.standard_normal(n), (550.0, 4800.0), "bandpass", order=3)
    burst *= np.exp(-t / 0.085) * 0.9

    drops = np.zeros(n, dtype=np.float64)
    for _ in range(12):
        idx = int(rng.uniform(0.025, 0.28) * SAMPLE_RATE)
        f0 = rng.uniform(550.0, 1700.0)
        add_bubble(drops, idx, f0, f0 * 1.75, rng.uniform(0.018, 0.038), rng.uniform(0.15, 0.35))

    sig = impact + burst + drops
    return normalize_peak(fade_edges(sig, fade_in_ms=1.5, fade_out_ms=20.0))


def gen_filter_bubbling() -> np.ndarray:
    rng = np.random.default_rng(106)

    def _make(total_n: int) -> np.ndarray:
        white = rng.standard_normal(total_n)
        # Soft dampened seepage bed
        bed = butter_filter(white, (300.0, 950.0), "bandpass", order=3) * 0.28

        bubbles = np.zeros(total_n, dtype=np.float64)
        n_bubbles = int(total_n / SAMPLE_RATE * 11)
        for _ in range(n_bubbles):
            idx = int(rng.integers(0, total_n - int(0.06 * SAMPLE_RATE)))
            f0 = rng.uniform(320.0, 880.0)
            add_bubble(
                bubbles,
                idx,
                f0,
                f0 * rng.uniform(1.5, 2.2),
                rng.uniform(0.025, 0.055),
                rng.uniform(0.25, 0.55),
            )
        return bed + bubbles

    sig = make_seamless_loop(_make, duration_sec=2.40, overlap_sec=0.25)
    return normalize_peak(sig)


def gen_clog_error() -> np.ndarray:
    dur = 0.36
    n = int(dur * SAMPLE_RATE)
    t = np.arange(n) / SAMPLE_RATE

    # Warm muted double-pulse low-mid buzz (not harsh or piercing)
    sig = np.zeros(n, dtype=np.float64)
    pulses = [(0.0, 0.11, 196.0), (0.135, 0.16, 174.61)]
    for start_s, p_dur, f0 in pulses:
        i0 = int(start_s * SAMPLE_RATE)
        pn = int(p_dur * SAMPLE_RATE)
        pt = np.arange(pn) / SAMPLE_RATE
        # Soft-clipped rich tone
        raw = (
            0.65 * np.sin(2.0 * np.pi * f0 * pt)
            + 0.30 * np.sin(2.0 * np.pi * (f0 * 1.03) * pt)
            + 0.25 * np.sin(2.0 * np.pi * (2.0 * f0) * pt)
            + 0.12 * np.sin(2.0 * np.pi * (3.0 * f0) * pt)
        )
        env = np.minimum(1.0, pt / 0.004) * np.exp(-pt / (p_dur * 0.55))
        sig[i0 : i0 + pn] += raw * env

    sig = butter_filter(sig, 750.0, "lowpass", order=3)
    return normalize_peak(fade_edges(sig, fade_in_ms=2.0, fade_out_ms=15.0))


def gen_button_click() -> np.ndarray:
    rng = np.random.default_rng(108)
    dur = 0.14
    n = int(dur * SAMPLE_RATE)
    t = np.arange(n) / SAMPLE_RATE

    # Crisp micro-switch snap (0ms)
    snap_n = butter_filter(rng.standard_normal(n), (1800.0, 4600.0), "bandpass")
    snap = snap_n * np.exp(-t / 0.004) * 0.75
    snap += np.sin(2.0 * np.pi * 1550.0 * t) * np.exp(-t / 0.006) * 0.35

    # Heavy physical bottom-out thud (3ms)
    t2 = np.maximum(0.0, t - 0.003)
    mask2 = (t >= 0.003).astype(np.float64)
    f_thud = 155.0 * np.exp(-t2 / 0.018) + 65.0
    ph = 2.0 * np.pi * np.cumsum(f_thud) / SAMPLE_RATE
    thud = np.sin(ph) * np.exp(-t2 / 0.026) * mask2 * 1.0

    # Subtle spring rebound tick (38ms)
    t3 = np.maximum(0.0, t - 0.038)
    mask3 = (t >= 0.038).astype(np.float64)
    rebound = np.sin(2.0 * np.pi * 2300.0 * t3) * np.exp(-t3 / 0.004) * mask3 * 0.18

    sig = snap + thud + rebound
    return normalize_peak(fade_edges(sig, fade_in_ms=1.0, fade_out_ms=8.0))


def gen_heater_hum() -> np.ndarray:
    rng = np.random.default_rng(109)
    dur = 2.00

    def _make(total_n: int) -> np.ndarray:
        t = np.arange(total_n) / SAMPLE_RATE
        # Integer-cycle frequencies over 2.00s for rock-solid tonal loop + warm shimmer
        hum = (
            0.55 * np.sin(2.0 * np.pi * 60.0 * t)
            + 0.35 * np.sin(2.0 * np.pi * 120.0 * t)
            + 0.18 * np.sin(2.0 * np.pi * 180.0 * t)
        )
        # Subtle pulsing harmonic swell (1.5 Hz = 3 cycles / 2s) giving rising energy feel
        swell = 0.5 + 0.5 * np.sin(2.0 * np.pi * 1.5 * t - 0.5 * np.pi)
        energy = (0.14 * np.sin(2.0 * np.pi * 240.0 * t) + 0.08 * np.sin(2.0 * np.pi * 300.0 * t)) * (0.4 + 0.6 * swell)

        # Warm low-pass thermal air noise
        air = butter_filter(rng.standard_normal(total_n), (80.0, 280.0), "bandpass", order=2) * 0.25
        return hum + energy + air

    sig = make_seamless_loop(_make, duration_sec=dur, overlap_sec=0.25)
    return normalize_peak(sig)


def gen_boiling() -> np.ndarray:
    rng = np.random.default_rng(110)

    def _make(total_n: int) -> np.ndarray:
        white = rng.standard_normal(total_n)
        rumble = butter_filter(white, (130.0, 460.0), "bandpass", order=3) * 0.55
        simmer = butter_filter(white, (1400.0, 3400.0), "bandpass", order=2) * 0.18

        bubbles = np.zeros(total_n, dtype=np.float64)
        n_bubbles = int(total_n / SAMPLE_RATE * 34)
        for _ in range(n_bubbles):
            idx = int(rng.integers(0, total_n - int(0.05 * SAMPLE_RATE)))
            f0 = rng.uniform(260.0, 820.0)
            add_bubble(
                bubbles,
                idx,
                f0,
                f0 * rng.uniform(1.4, 2.1),
                rng.uniform(0.018, 0.042),
                rng.uniform(0.14, 0.34),
            )
        return rumble + simmer + bubbles

    sig = make_seamless_loop(_make, duration_sec=2.50, overlap_sec=0.30)
    return normalize_peak(sig)


def gen_steam_hiss() -> np.ndarray:
    rng = np.random.default_rng(111)

    def _make(total_n: int) -> np.ndarray:
        t = np.arange(total_n) / SAMPLE_RATE
        white = rng.standard_normal(total_n)
        # Airy high-band hiss separated from boiling/pour bands
        hiss_main = butter_filter(white, (2600.0, 7800.0), "bandpass", order=3)
        hiss_air = butter_filter(white, 5200.0, "highpass", order=2) * 0.35
        mod = 1.0 + 0.16 * np.sin(2.0 * np.pi * 0.91 * t) + 0.09 * np.sin(2.0 * np.pi * 2.27 * t)
        return (hiss_main + hiss_air) * mod

    sig = make_seamless_loop(_make, duration_sec=2.20, overlap_sec=0.25)
    return normalize_peak(sig)


def synth_bell_note(freq: float, dur_sec: float, amp: float = 1.0) -> np.ndarray:
    n = int(dur_sec * SAMPLE_RATE)
    t = np.arange(n) / SAMPLE_RATE
    tone = (
        0.65 * np.sin(2.0 * np.pi * freq * t) * np.exp(-t / (dur_sec * 0.45))
        + 0.25 * np.sin(2.0 * np.pi * 2.0 * freq * t) * np.exp(-t / (dur_sec * 0.28))
        + 0.10 * np.sin(2.0 * np.pi * 3.0 * freq * t) * np.exp(-t / (dur_sec * 0.15))
    )
    attack = np.minimum(1.0, t / 0.002)
    return amp * tone * attack


def gen_success_chime() -> np.ndarray:
    dur = 0.68
    n = int(dur * SAMPLE_RATE)
    sig = np.zeros(n, dtype=np.float64)

    # Ascending C5 -> E5 -> G5 -> C6 arpeggio
    notes = [
        (0.00, 523.25, 0.28, 0.65),
        (0.085, 659.25, 0.28, 0.72),
        (0.170, 783.99, 0.30, 0.80),
        (0.255, 1046.50, 0.42, 1.00),
    ]
    for start_s, freq, ndur, amp in notes:
        i0 = int(start_s * SAMPLE_RATE)
        note = synth_bell_note(freq, ndur, amp)
        end = min(n, i0 + len(note))
        sig[i0:end] += note[: end - i0]

    return normalize_peak(fade_edges(sig, fade_in_ms=1.5, fade_out_ms=25.0))


def gen_mission_complete() -> np.ndarray:
    dur = 2.45
    n = int(dur * SAMPLE_RATE)
    sig = np.zeros(n, dtype=np.float64)

    # Rewarding fanfare: C5 - E5 - G5 - C6 - G5 - C6 major chord + sparkle
    melody = [
        (0.00, 523.25, 0.18, 0.60),
        (0.11, 659.25, 0.18, 0.65),
        (0.22, 783.99, 0.18, 0.72),
        (0.34, 1046.50, 0.26, 0.85),
        (0.54, 783.99, 0.18, 0.72),
    ]
    for start_s, freq, ndur, amp in melody:
        i0 = int(start_s * SAMPLE_RATE)
        note = synth_bell_note(freq, ndur, amp)
        end = min(n, i0 + len(note))
        sig[i0:end] += note[: end - i0]

    # Final celebratory chord at 0.70s
    chord_start = int(0.70 * SAMPLE_RATE)
    chord_dur = dur - 0.70
    chord_n = n - chord_start
    ct = np.arange(chord_n) / SAMPLE_RATE
    chord_freqs = [
        (130.81, 0.35),   # C3 warmth
        (523.25, 0.50),   # C5
        (659.25, 0.45),   # E5
        (783.99, 0.45),   # G5
        (1046.50, 0.65),  # C6
    ]
    chord = np.zeros(chord_n, dtype=np.float64)
    for f, a in chord_freqs:
        chord += a * (
            0.70 * np.sin(2.0 * np.pi * f * ct)
            + 0.22 * np.sin(2.0 * np.pi * 2.0 * f * ct) * np.exp(-ct / 0.55)
            + 0.08 * np.sin(2.0 * np.pi * 3.0 * f * ct) * np.exp(-ct / 0.28)
        )
    chord *= np.minimum(1.0, ct / 0.004) * np.exp(-ct / 0.75)
    sig[chord_start:] += chord

    # Sparkle chimes on top
    sparkles = [(0.78, 2093.00), (0.90, 2637.02), (1.02, 3135.96)]
    for s_time, f in sparkles:
        i0 = int(s_time * SAMPLE_RATE)
        sp = synth_bell_note(f, 0.60, 0.28)
        end = min(n, i0 + len(sp))
        sig[i0:end] += sp[: end - i0]

    return normalize_peak(fade_edges(sig, fade_in_ms=2.0, fade_out_ms=60.0))


def gen_drink() -> np.ndarray:
    dur = 0.46
    n = int(dur * SAMPLE_RATE)
    sig = np.zeros(n, dtype=np.float64)

    # Two expressive "goku! goku!" gulps
    for start_s, base_f in [(0.00, 175.0), (0.19, 195.0)]:
        i0 = int(start_s * SAMPLE_RATE)
        gdur = 0.14
        gn = int(gdur * SAMPLE_RATE)
        gt = np.arange(gn) / SAMPLE_RATE
        # Throat resonance rises then drops
        f_sweep = base_f + 160.0 * np.sin(np.pi * gt / gdur) ** 1.5
        ph = 2.0 * np.pi * np.cumsum(f_sweep) / SAMPLE_RATE
        gulp = np.sin(ph) * np.sin(np.pi * gt / gdur) ** 0.8
        # Wet bubble pop at peak of gulp
        add_bubble(gulp, int(0.045 * SAMPLE_RATE), 480.0, 920.0, 0.032, 0.45)
        end = min(n, i0 + gn)
        sig[i0:end] += gulp[: end - i0]

    return normalize_peak(fade_edges(sig, fade_in_ms=2.0, fade_out_ms=20.0))


def gen_reset() -> np.ndarray:
    rng = np.random.default_rng(115)
    dur = 0.26
    n = int(dur * SAMPLE_RATE)
    t = np.arange(n) / SAMPLE_RATE

    # Crisp button press + quick "clear / rewind" sweep (660 -> 330 -> 523 Hz)
    click = butter_filter(rng.standard_normal(n), (1600.0, 4200.0), "bandpass") * np.exp(-t / 0.004) * 0.6

    f_sweep = np.where(
        t < 0.11,
        660.0 - 330.0 * (t / 0.11),
        330.0 + 193.25 * ((t - 0.11) / 0.15),
    )
    ph = 2.0 * np.pi * np.cumsum(f_sweep) / SAMPLE_RATE
    tone = (0.75 * np.sin(ph) + 0.25 * np.sin(2.0 * ph)) * np.exp(-t / 0.095)

    sig = click + tone
    return normalize_peak(fade_edges(sig, fade_in_ms=1.0, fade_out_ms=15.0))


SOUNDS: dict[str, Callable[[], np.ndarray]] = {
    "ui_select": gen_ui_select,
    "grab": gen_grab,
    "socket_snap": gen_socket_snap,
    "pour_loop": gen_pour_loop,
    "splash": gen_splash,
    "filter_bubbling": gen_filter_bubbling,
    "clog_error": gen_clog_error,
    "button_click": gen_button_click,
    "heater_hum": gen_heater_hum,
    "boiling": gen_boiling,
    "steam_hiss": gen_steam_hiss,
    "success_chime": gen_success_chime,
    "mission_complete": gen_mission_complete,
    "drink": gen_drink,
    "reset": gen_reset,
}


def main() -> None:
    out_dir = get_output_dir()
    print(f"Generating {len(SOUNDS)} SEs into: {out_dir}")
    for name, fn in SOUNDS.items():
        samples = fn()
        out_path = out_dir / f"{name}.wav"
        write_wav_mono16(out_path, samples)
        dur = len(samples) / SAMPLE_RATE
        peak_db = 20.0 * np.log10(max(1e-9, float(np.max(np.abs(samples)))))
        size_bytes = os.path.getsize(out_path)
        print(f"  {out_path.name:22s} | {dur:5.2f}s | peak {peak_db:5.2f} dBFS | {size_bytes:7d} bytes")


if __name__ == "__main__":
    main()
