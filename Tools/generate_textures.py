"""
Generates the original procedural textures used by Beneath the Veil.

Run from the project root:  python Tools/generate_textures.py
Output: Assets/Game/Art/Textures/*.png  (overwrites only the files listed here)

Requires numpy and Pillow. Everything is deterministic (fixed seeds), so the
textures can be regenerated identically. Albedo maps are intentionally close to
neutral grey: the Unity materials tint them into the purple/twilight palette, so
one texture set serves every floor theme.
"""
import os
import numpy as np
from PIL import Image

OUT = os.path.join("Assets", "Game", "Art", "Textures")


# ---------------------------------------------------------------- helpers

def value_noise(size, cells, seed):
    """Tileable smooth value noise in [0,1]."""
    rng = np.random.default_rng(seed)
    grid = rng.random((cells, cells))
    coords = np.arange(size) * cells / size
    i0 = np.floor(coords).astype(int)
    f = coords - i0
    f = f * f * (3 - 2 * f)
    i1 = (i0 + 1) % cells
    a = grid[np.ix_(i0, i0)]
    b = grid[np.ix_(i0, i1)]
    c = grid[np.ix_(i1, i0)]
    d = grid[np.ix_(i1, i1)]
    fy = f[:, None]
    fx = f[None, :]
    top = a * (1 - fx) + b * fx
    bottom = c * (1 - fx) + d * fx
    return top * (1 - fy) + bottom * fy


def fbm(size, base_cells, octaves, seed, gain=0.5):
    total = np.zeros((size, size))
    amp, norm = 1.0, 0.0
    cells = base_cells
    for o in range(octaves):
        total += value_noise(size, cells, seed + o * 31) * amp
        norm += amp
        amp *= gain
        cells *= 2
    return total / norm


def height_to_normal(height, strength):
    """Tileable tangent-space normal map from a height field (OpenGL / Unity convention)."""
    dx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * strength
    dy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * strength
    nx, ny, nz = -dx, dy, np.ones_like(height)
    length = np.sqrt(nx * nx + ny * ny + nz * nz)
    normal = np.stack([nx / length, ny / length, nz / length], axis=-1)
    return ((normal * 0.5 + 0.5) * 255).astype(np.uint8)


def save_gray(arr, name):
    img = (np.clip(arr, 0, 1) * 255).astype(np.uint8)
    Image.fromarray(img, "L").convert("RGB").save(os.path.join(OUT, name))


def save_rgb(arr, name):
    Image.fromarray(arr, "RGB").save(os.path.join(OUT, name))


def save_rgba(rgb, alpha, name):
    rgba = np.dstack([rgb, (np.clip(alpha, 0, 1) * 255).astype(np.uint8)])
    Image.fromarray(rgba, "RGBA").save(os.path.join(OUT, name))


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


# ---------------------------------------------------------------- stone textures

def masonry(size, rows, cols, seed, mortar=0.035, irregular=0.0):
    """Running-bond ashlar blocks. Returns (albedo, height) in [0,1]."""
    rng = np.random.default_rng(seed)
    y, x = np.mgrid[0:size, 0:size] / size
    row = np.floor(y * rows).astype(int)
    offset = (row % 2) * 0.5 / cols
    if irregular > 0:
        jitter = rng.random(rows) * irregular / cols
        offset = offset + jitter[row]
    xs = (x + offset) % 1.0
    col = np.floor(xs * cols).astype(int)
    fx = xs * cols - col
    fy = y * rows - row
    edge = np.minimum(np.minimum(fx, 1 - fx) / cols * rows, np.minimum(fy, 1 - fy))
    block_id = row * 97 + col
    tone = rng.random(rows * 97 + cols + 1)[block_id]

    grain = fbm(size, 8, 5, seed + 5)
    chips = fbm(size, 32, 3, seed + 9)
    bevel = smoothstep(0.0, mortar * 2.2, edge)

    height = bevel * (0.75 + 0.25 * grain) + (chips - 0.5) * 0.08
    albedo = 0.62 + 0.16 * tone + 0.16 * (grain - 0.5) + 0.06 * (chips - 0.5)
    albedo = albedo * (0.55 + 0.45 * bevel)  # darker mortar joints
    return np.clip(albedo, 0, 1), np.clip(height, 0, 1)


def flagstones(size, seed):
    """Large floor flagstones with subtle cracks."""
    albedo, height = masonry(size, 4, 3, seed, mortar=0.02, irregular=0.4)
    cracks = fbm(size, 6, 4, seed + 77)
    crack_lines = 1 - smoothstep(0.0, 0.015, np.abs(cracks - 0.5))
    albedo = albedo * (1 - 0.35 * crack_lines)
    height = height - 0.15 * crack_lines
    return np.clip(albedo, 0, 1), np.clip(height, 0, 1)


def plain_stone(size, seed):
    grain = fbm(size, 6, 6, seed)
    speck = fbm(size, 64, 2, seed + 3)
    albedo = 0.7 + 0.18 * (grain - 0.5) + 0.08 * (speck - 0.5)
    height = grain * 0.7 + speck * 0.3
    return np.clip(albedo, 0, 1), height


# ---------------------------------------------------------------- effect textures

def radial(size):
    y, x = np.mgrid[0:size, 0:size]
    c = (size - 1) / 2
    return np.sqrt((x - c) ** 2 + (y - c) ** 2) / c, np.arctan2(y - c, x - c)


def particle_soft(size=128):
    r, _ = radial(size)
    return np.exp(-(r ** 2) * 4.5) * smoothstep(1.0, 0.85, r)


def particle_spark(size=128):
    r, a = radial(size)
    core = np.exp(-(r ** 2) * 40)
    rays = np.exp(-(r ** 2) * 3) * (np.abs(np.cos(2 * a)) ** 60)
    rays2 = np.exp(-(r ** 2) * 6) * (np.abs(np.cos(2 * a + np.pi / 4)) ** 80) * 0.5
    halo = np.exp(-(r ** 2) * 10) * 0.35
    return np.clip(core + rays + rays2 + halo, 0, 1) * smoothstep(1.0, 0.9, r)


def particle_smoke(size=256, seed=11):
    r, _ = radial(size)
    n = fbm(size, 4, 5, seed)
    return np.clip(smoothstep(1.0, 0.2, r + (n - 0.5) * 0.6) * (0.6 + 0.4 * n), 0, 1)


def glyph_ring(size=1024, seed=21):
    """Concentric engraved rings with tick marks and abstract glyph blocks.
    Used as an emission mask on sanctuary floors and the ascension platform."""
    rng = np.random.default_rng(seed)
    r, a = radial(size)
    mask = np.zeros((size, size))

    def ring(radius, width):
        return 1 - smoothstep(0, width, np.abs(r - radius))

    for radius, width in [(0.96, 0.008), (0.9, 0.004), (0.62, 0.006), (0.56, 0.003), (0.3, 0.006), (0.12, 0.01)]:
        mask = np.maximum(mask, ring(radius, width))

    # Ticks between the two outer rings
    ticks = (np.abs(np.sin(a * 36)) > 0.985) & (r > 0.9) & (r < 0.96)
    mask = np.maximum(mask, ticks.astype(float))

    # Abstract glyph band: random short arcs and dots between 0.62 and 0.9
    sector = np.floor((a + np.pi) / (2 * np.pi) * 24).astype(int)
    sector_frac = (a + np.pi) / (2 * np.pi) * 24 - sector
    pattern = rng.integers(0, 4, 24)
    band = (r > 0.66) & (r < 0.86)
    for i in range(24):
        sel = band & (sector == i)
        kind = pattern[i]
        if kind == 0:
            m = sel & (np.abs(sector_frac - 0.5) < 0.06)
        elif kind == 1:
            m = sel & (np.abs(r - 0.76) < 0.012) & (np.abs(sector_frac - 0.5) < 0.35)
        elif kind == 2:
            m = sel & ((np.abs(sector_frac - 0.3) < 0.05) | (np.abs(sector_frac - 0.7) < 0.05)) & (r < 0.8)
        else:
            m = sel & ((r - 0.76) ** 2 * 400 + (sector_frac - 0.5) ** 2 * 8 < 0.08)
        mask = np.maximum(mask, m.astype(float))

    # Six spokes between the inner rings (one per gemstone)
    spokes = (np.abs(np.sin(a * 3)) < 0.03) & (r > 0.3) & (r < 0.56)
    mask = np.maximum(mask, spokes.astype(float))
    mask *= smoothstep(1.0, 0.97, r)
    return np.clip(mask, 0, 1)


def light_beam(width=64, height=256):
    """Vertical gradient used by fake light-shaft cones (alpha fades to the ends and edges)."""
    v = np.linspace(0, 1, height)[:, None]
    u = np.linspace(-1, 1, width)[None, :]
    along = smoothstep(0.0, 0.15, v) * smoothstep(1.0, 0.45, v)
    across = np.exp(-(u ** 2) * 2.5)
    return np.clip(along * across, 0, 1)


def main():
    os.makedirs(OUT, exist_ok=True)

    alb, h = masonry(1024, 8, 4, seed=1)
    save_gray(alb, "T_StoneBlocks_Albedo.png")
    save_rgb(height_to_normal(h, 6.0), "T_StoneBlocks_Normal.png")

    alb, h = flagstones(1024, seed=2)
    save_gray(alb, "T_Flagstone_Albedo.png")
    save_rgb(height_to_normal(h, 5.0), "T_Flagstone_Normal.png")

    alb, h = plain_stone(512, seed=3)
    save_gray(alb, "T_StonePlain_Albedo.png")
    save_rgb(height_to_normal(h, 3.0), "T_StonePlain_Normal.png")

    white = np.full((128, 128, 3), 255, np.uint8)
    save_rgba(white, particle_soft(), "T_Particle_Soft.png")
    save_rgba(np.full((128, 128, 3), 255, np.uint8), particle_spark(), "T_Particle_Spark.png")
    save_rgba(np.full((256, 256, 3), 255, np.uint8), particle_smoke(), "T_Particle_Smoke.png")
    save_gray(glyph_ring(), "T_GlyphRing_Mask.png")
    save_rgba(np.full((256, 64, 3), 255, np.uint8), light_beam(), "T_LightBeam.png")
    print("Textures written to", OUT)


if __name__ == "__main__":
    main()
