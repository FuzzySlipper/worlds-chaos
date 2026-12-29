// The packer copies each rectangular UV island into the common atlas.
// Always take one colour from inside the island. Mixing neighbours here
// would bake a fringe into the paint even with point sampling in game.
export function resized(image, x0, y0, x1, y1, w, h) {
  // UV islands can cross the repeat seam, including the six-pixel gutter.
  const wrap = (v, n) => ((v % n) + n) % n;
  const out = new Uint8Array(w * h * 4);
  for (let y = 0; y < h; y++) {
    const row = wrap(Math.floor(y0 + ((y + 0.5) * (y1 - y0)) / h), image.height) * image.width;
    for (let x = 0; x < w; x++) {
      const src = 4 * (row + wrap(Math.floor(x0 + ((x + 0.5) * (x1 - x0)) / w), image.width));
      const dest = 4 * (y * w + x);
      for (let d = 0; d < 4; d++) out[dest + d] = image.data[src + d];
    }
  }
  return out;
}
