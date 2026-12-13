"""Rebuild the short pendulum marker with only the Python standard library."""
from io import BytesIO
import math
from pathlib import Path
import struct
import sys
import wave


def render():
    rate = 24000
    frames = round(rate * 0.084)
    samples = []
    for i in range(frames):
        t = i / rate
        # Soft attack, a short wooden overtone, and a taper to zero at both ends.
        tone = (0.70 * math.sin(math.tau * 720 * t)
                + 0.23 * math.sin(math.tau * 1452 * t)
                + 0.07 * math.sin(math.tau * 2154 * t))
        envelope = (1 - math.exp(-t / .002)) * math.exp(-t / .024)
        envelope *= math.cos(math.pi * i / (2 * (frames - 1))) ** 2
        samples.append(round(32767 * tone * envelope))

    output = BytesIO()
    with wave.open(output, "wb") as clip:
        clip.setparams((1, 2, rate, frames, "NONE", "not compressed"))
        clip.writeframes(struct.pack(f"<{frames}h", *samples))
    return output.getvalue()


if __name__ == "__main__":
    target = Path(__file__).resolve().parents[2] / "Assets/Audio/pendulum_tick.wav"
    if sys.argv[1:] == ["--check"]:
        if target.read_bytes() != render():
            raise SystemExit("pendulum_tick.wav differs from the generated reference")
        print("Pendulum marker matches the generated reference.")
    elif not sys.argv[1:]:
        target.write_bytes(render())
    else:
        raise SystemExit("usage: python make_tick.py [--check]")
