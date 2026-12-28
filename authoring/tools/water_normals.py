"""Bake the two periodic surface slopes for ChaosInlandWater with NumPy and Pillow."""

from pathlib import Path

import numpy as np
from PIL import Image

OUTPUT = Path(__file__).resolve().parents[2] / "content" / "textures" / "water"
SIZE = 1024


def normal_map(index, repeat, angle):
    # Frequencies in cycles/metre. Integer cycles per tile make the slopes
    # continuous across its edges even as the two layers drift apart.
    k = np.fft.fftfreq(SIZE, d=repeat / SIZE)
    x, z = np.meshgrid(k, k)
    radius = np.hypot(x, z)
    direction = (x * np.cos(angle) + z * np.sin(angle)) / (radius + 1e-20)

    def band(wavelength, spread):
        return np.exp(-0.5 * (np.log(np.maximum(radius, 1e-6) * wavelength) / spread) ** 2)

    if index == 0:
        amplitude = band(1.3, 0.63) + 0.5 * band(7, 0.8) + 0.28 * band(0.26, 0.48)
    else:
        amplitude = 0.6 * band(2.1, 0.85) + band(0.51, 0.64)

    noise = np.random.default_rng(481 + index).normal(size=(SIZE, SIZE))
    spectrum = np.fft.fft2(noise) * amplitude * (0.25 + abs(direction) ** 3) / (radius ** 2 + 1e-8)
    slopes = np.stack([np.fft.ifft2(1j * q * spectrum).real for q in (x, z)], axis=-1)
    slopes *= 0.155 / np.std(slopes)
    normals = np.concatenate([slopes, np.ones((SIZE, SIZE, 1))], axis=2)
    normals /= np.linalg.norm(normals, axis=-1, keepdims=True)
    return np.round((normals + 1) * 127.5).astype(np.uint8)


if __name__ == "__main__":
    # MaterialWater samples the second layer at 1.37 times the first frequency.
    for layer, width, heading in [(0, 48, 0.38), (1, 48 / 1.37, 1.16)]:
        Image.fromarray(normal_map(layer, width, heading)).save(OUTPUT / f"slope{layer}.png")
