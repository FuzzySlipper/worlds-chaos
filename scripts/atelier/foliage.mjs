// Original indexed cutouts for the painted grass and tree modes. Each atlas
// has four equal cells, left to right. Run with node scripts/atelier/foliage.mjs.
import sharp from 'sharp';
import { fileURLToPath } from 'node:url';

function atlas(name, width, height, palette, paint) {
  const pixels = Buffer.alloc(width * 4 * height * 4);
  const colours = palette.map((hex) => Buffer.from(hex + 'ff', 'hex'));
  for (let tile = 0; tile < 4; tile++) {
    let state = 7919 + 3571 * tile;
    const rand = () => ((state = (Math.imul(1664525, state) + 1013904223) >>> 0) / 4294967296);
    function dab(x, y, ink) {
      x = Math.round(x);
      y = Math.round(y);
      if (x < 1 || x >= width - 1 || y < 0 || y >= height) return;
      colours[ink].copy(pixels, 4 * (y * width * 4 + tile * width + x));
    }
    paint(tile, rand, dab);
  }
  const path = new URL('../../content/textures/foliage/' + name + '.png', import.meta.url);
  return sharp(pixels, { raw: { width: width * 4, height, channels: 4 } })
    .png({ palette: true, dither: 0 })
    .toFile(fileURLToPath(path));
}

// Tussocks. Lay the fans over one another, each with a shared sweep and
// a few sun-catching shoulders. Only the last cell carries ripe seed.
await atlas('verge', 48, 32,
  ['203732', '294730', '395a34', '526b38', '738641', '94a355', 'ae934e', 'd3b571'],
  (tile, rand, dab) => {
    const sweep = [-6, 7, 3, -4][tile];
    for (const [x, h, lean] of [[15, 16, -10], [31, 14, 9], [25, 24, 2], [18, 19, -3], [26, 11, 7]]) {
      const length = h * (0.76 + 0.34 * rand());
      const shoulder = 0.48 + 0.35 * rand();
      for (let blade = 0; blade < 8; blade++) {
        const root = x + rand() * 9 - 4;
        const reach = lean + rand() * 11 - 5;
        const top = length * (0.55 + 0.45 * rand());
        const ink = rand() > 0.6 ? 1 : 0;
        for (let s = 0; s <= 48; s++) {
          const t = s / 48;
          const at = root + reach * t + sweep * t * t;
          const y = 31 - top * (t + 0.22 * t * (1 - t));
          const shade = ink + (t > 0.16) + (t > 0.38) + (t > shoulder) + (t > 0.88 && blade % 3 === 0);
          dab(at, y, shade);
          if (t < 0.79) dab(at + 1, y, shade);
          if (t < 0.46) dab(at - 1, y, Math.max(0, shade - 1));
        }
      }
    }
    if (tile === 3) {
      for (const [x, height, lean] of [[25, 29, -10], [31, 23, 4]]) {
        for (let i = 0; i <= height; i++) {
          const tip = x + lean * (i / height) ** 2;
          dab(tip, 31 - i, i > 15 ? 6 : 3);
          if (height - i < 7 && i % 2) dab(tip + (i % 4 === 1 ? 1 : -1), 30 - i, 7);
        }
      }
    }
  });

// Oak ends. Each spray has a dense heart and separate stair-stepped tips.
// Vary the edge and the holes more than the interior of each cluster.
await atlas('oak-sprays', 64, 64,
  ['16302f', '203f36', '2c5038', '416438', '58783b', '768c42', '95a655'],
  (tile, rand, dab) => {
    const lobes = [[30, 42, 14], [15, 34, 11], [48, 37, 12], [31, 30, 14],
      [45, 21, 9], [18, 22, 10], [31, 16, 10]];
    for (const [x, y, radius] of lobes) {
      const cx = x + rand() * 7 - 4;
      const cy = y + rand() * 8 - 4;
      const base = (y > 37 ? 0 : y > 23 ? 1 : 2) + (rand() > 0.65 ? 1 : 0);
      for (let k = 0; k < 57; k++) {
        const a = k * 2.4 + rand() * .34;
        const reach = radius * rand() ** .7;
        const u = cx + Math.cos(a) * reach * 1.14;
        const v = cy + Math.sin(a) * reach;
        const tone = base + (v < cy) + (rand() > .62);
        const turn = rand() > .5 ? 1 : -1;
        // A fork of four overlapping leaves. Break up the outside of the
        // spray, with holes big enough to survive the first mip level.
        for (let j = 0; j < 4; j++) {
          const dx = u + turn * (j - 1.5) * 1.35;
          const dy = v - j + rand() * 2;
          const ink = j === 0 ? Math.max(0, tone - 1) : tone + (j === 3 && rand() > .55);
          dab(dx, dy, ink);
          dab(dx + turn, dy, ink);
          dab(dx, dy - 1, ink);
          if (j < 3) {
            dab(dx - turn, dy, ink);
            dab(dx - turn, dy + 1, ink);
            dab(dx + turn, dy - 1, ink);
          }
        }
      }
    }
  });
