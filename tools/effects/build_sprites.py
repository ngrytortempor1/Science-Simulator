#!/usr/bin/env python3
"""Generate procedural particle sprite PNGs for PlanetSurvivalVR.

Outputs 256x256 RGBA transparent PNGs to unity/Assets/Art/Effects/:
  - soft_circle.png : Smooth radial glow / bubble base
  - droplet.png     : Teardrop water droplet silhouette
  - spark.png       : 4-point star sparkle with soft core
  - ring.png        : Crisp ring with subtle dark contrast rim (VR-readable)
  - steam_puff.png  : Organic multi-lobe steam / vapor puff
"""

from __future__ import annotations

import argparse
from pathlib import Path
import numpy as np
from PIL import Image


DEFAULT_SIZE = 256
DEFAULT_OUTPUT_DIR = (
    Path(__file__).resolve().parents[2] / "unity" / "Assets" / "Art" / "Effects"
)


def _normalized_grid(size: int) -> tuple[np.ndarray, np.ndarray]:
    """Return (x, y) coordinate grids in [-1, 1], with y=-1 at top."""
    lin = np.linspace(-1.0, 1.0, size, dtype=np.float32)
    x, y = np.meshgrid(lin, lin)
    return x, y


def _smoothstep(edge0: float, edge1: float, x: np.ndarray) -> np.ndarray:
    t = np.clip((x - edge0) / (edge1 - edge0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def _to_rgba_image(rgb: np.ndarray, alpha: np.ndarray) -> Image.Image:
    rgba = np.zeros((*alpha.shape, 4), dtype=np.uint8)
    rgba[..., :3] = np.clip(rgb * 255.0, 0.0, 255.0).astype(np.uint8)
    rgba[..., 3] = np.clip(alpha * 255.0, 0.0, 255.0).astype(np.uint8)
    return Image.fromarray(rgba, mode="RGBA")


def build_soft_circle(size: int) -> Image.Image:
    x, y = _normalized_grid(size)
    r = np.sqrt(x * x + y * y)
    # Smooth radial falloff that reaches 0 well before border r=1.0
    alpha = (1.0 - _smoothstep(0.05, 0.94, r)) ** 1.35
    rgb = np.ones((*r.shape, 3), dtype=np.float32)
    return _to_rgba_image(rgb, alpha)


def build_droplet(size: int) -> Image.Image:
    x, y = _normalized_grid(size)
    # Shift vertically so teardrop is centered nicely
    cy = y - 0.12
    # Teardrop implicit shape: bulb at bottom (cy > 0), pointed tip at top (cy < 0)
    # Width narrows smoothly toward top tip (cy = -0.82)
    tip_t = np.clip((0.68 - cy) / 1.50, 0.0, 1.0)
    radius_x = 0.44 * (1.0 - tip_t ** 1.6) + 0.02 * (1.0 - tip_t)
    # Normalized elliptical distance inside teardrop bounds
    dy = np.where(cy > 0.0, cy / 0.56, cy / 0.82)
    dx = x / np.maximum(radius_x, 1e-4)
    dist = np.sqrt(dx * dx + dy * dy)

    alpha = 1.0 - _smoothstep(0.86, 1.0, dist)
    # Subtle inner highlight for crisp water drop feel while keeping tintable white RGB
    highlight = np.exp(-(((x + 0.10) ** 2 + (cy - 0.05) ** 2) / 0.08))
    shade = np.clip(0.86 + 0.14 * highlight, 0.0, 1.0)
    rgb = np.stack([shade, shade, np.clip(shade + 0.04, 0.0, 1.0)], axis=-1)
    return _to_rgba_image(rgb, alpha)


def build_spark(size: int) -> Image.Image:
    x, y = _normalized_grid(size)
    r = np.sqrt(x * x + y * y)
    ax = np.abs(x)
    ay = np.abs(y)

    # 4-point star rays (sharp along axes, tapering with distance)
    ray_h = np.exp(-ay * (12.0 + 18.0 * ax)) * (1.0 - _smoothstep(0.45, 0.95, ax))
    ray_v = np.exp(-ax * (12.0 + 18.0 * ay)) * (1.0 - _smoothstep(0.45, 0.95, ay))
    # Subtle diagonal glint
    d1 = np.abs(x + y) * 0.7071
    d2 = np.abs(x - y) * 0.7071
    diag = (np.exp(-d1 * 22.0) + np.exp(-d2 * 22.0)) * 0.35 * (
        1.0 - _smoothstep(0.20, 0.65, r)
    )
    core = np.exp(-(r * r) / 0.045)

    alpha = np.clip(core + 0.85 * np.maximum(ray_h, ray_v) + diag, 0.0, 1.0)
    alpha *= 1.0 - _smoothstep(0.85, 0.98, r)
    rgb = np.ones((*r.shape, 3), dtype=np.float32)
    return _to_rgba_image(rgb, alpha)


def build_ring(size: int) -> Image.Image:
    x, y = _normalized_grid(size)
    r = np.sqrt(x * x + y * y)

    # Ring centered at r = 0.72, half-width ~0.11
    ring_dist = np.abs(r - 0.72)
    core_alpha = 1.0 - _smoothstep(0.055, 0.115, ring_dist)
    # Subtle dark contrast rim slightly outside core so ring reads clearly in bright VR scenes
    rim_alpha = (1.0 - _smoothstep(0.095, 0.145, ring_dist)) * 0.55
    alpha = np.maximum(core_alpha, rim_alpha)

    # Core is bright white (1.0), outer rim is darkened (0.25) for contrast
    brightness = 0.25 + 0.75 * core_alpha
    rgb = np.stack([brightness, brightness, brightness], axis=-1)
    return _to_rgba_image(rgb, alpha)


def build_steam_puff(size: int) -> Image.Image:
    x, y = _normalized_grid(size)
    r = np.sqrt(x * x + y * y)

    # Deterministic overlapping soft lobes for organic vapor cloud
    lobes = [
        (0.00, 0.02, 0.42, 0.90),
        (-0.22, 0.10, 0.34, 0.75),
        (0.24, 0.08, 0.32, 0.72),
        (-0.10, -0.20, 0.30, 0.70),
        (0.16, -0.18, 0.28, 0.65),
        (0.02, 0.24, 0.28, 0.60),
    ]
    density = np.zeros_like(r)
    for lx, ly, rad, weight in lobes:
        d = np.sqrt((x - lx) ** 2 + (y - ly) ** 2) / rad
        density += weight * (1.0 - _smoothstep(0.0, 1.0, d)) ** 1.4

    # Soft wispy modulation
    wisp = 0.85 + 0.15 * np.sin(x * 7.5 + 0.8) * np.cos(y * 6.5 - 0.4)
    alpha = np.clip(density * wisp * 0.65, 0.0, 1.0)
    alpha *= 1.0 - _smoothstep(0.68, 0.96, r)

    rgb = np.ones((*r.shape, 3), dtype=np.float32)
    return _to_rgba_image(rgb, alpha)


SPRITE_BUILDERS = {
    "soft_circle.png": build_soft_circle,
    "droplet.png": build_droplet,
    "spark.png": build_spark,
    "ring.png": build_ring,
    "steam_puff.png": build_steam_puff,
}


def main() -> None:
    parser = argparse.ArgumentParser(
        description="Generate particle sprite PNGs for PlanetSurvivalVR."
    )
    parser.add_argument(
        "--size",
        type=int,
        default=DEFAULT_SIZE,
        help="Square sprite resolution in pixels (default: 256).",
    )
    parser.add_argument(
        "--output-dir",
        type=Path,
        default=DEFAULT_OUTPUT_DIR,
        help="Output directory for generated PNGs.",
    )
    args = parser.parse_args()

    args.output_dir.mkdir(parents=True, exist_ok=True)
    for filename, builder in SPRITE_BUILDERS.items():
        out_path = args.output_dir / filename
        img = builder(args.size)
        img.save(out_path, format="PNG")
        print(f"Generated {out_path} ({img.size[0]}x{img.size[1]}, {img.mode})")


if __name__ == "__main__":
    main()
