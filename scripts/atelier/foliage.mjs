// Original indexed cutouts for the meadow, trees and garden. Each atlas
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

// Kitchen garden. Three upright sprays and a spread of leaves seen from
// above. Give the tallest bloom a side view to the right and a top below.
await atlas('garden', 64, 64, [
  '132e2b', '1d4138', '2f553e', '496b41', '6d8546', '99a05c',
  '531e2b', '852433', 'b53534', 'd34e37', 'f39259',
  '7c4022', 'b46420', 'db8b26', 'efb940', 'f8da81',
  '37314d', '51487a', '72659f', '9485bd', 'c4b9df',
], (tile, rand, dot) => {
  function dab(x, y, ink) {
    if (x > 46 && x < 49) return; // gutter between the spray and the side profile
    dot(x, y, ink);
  }
  // A stroke curves away from the root, widens, then breaks into a point.
  function leaf(x, y, dx, dy, width, light) {
    const len = Math.hypot(dx, dy);
    const curl = rand() * 5 - 2.5;
    for (let i = 0; i <= 30; i++) {
      const t = i / 30;
      const r = width * Math.sin(t * Math.PI) * (.6 + t);
      const bend = curl * 4 * t * (1 - t);
      for (let w = -r; w <= r; w += .65) {
        const tone = light + (t > .28) + (w > 0) + (t > .64 && w > 0);
        dab(x + dx * t - dy / len * (w + bend), y + dy * t + dx / len * (w + bend), tone);
      }
    }
  }
  if (tile === 3) {
    for (let i = 0; i < 23; i++) {
      const a = i * 2.4;
      const r = 21 - i * .49 + rand() * 2;
      leaf(24, 23, Math.cos(a) * r, Math.sin(a) * r, 2 + rand() * 2, (i > 11) + (rand() > .71));
    }
    return;
  }

  const base = 6 + tile * 5;
  function fleck(x, y, radius, ink) {
    for (let i = -radius; i <= radius; i++)
      for (let j = -radius; j <= radius; j++)
        if (i * i + j * j <= radius * radius + 1) dab(x + i, y + j, base + ink);
  }
  function head(x, y, radius, above) {
    if (tile === 2) {
      // Narrow spires, with gaps between the lower whorls.
      if (above) {
        fleck(x, y, 2, 1);
        fleck(x - 1, y, 1, 3);
      } else {
        for (let i = 0; i < 6 + radius; i++) {
          const side = i % 2 ? 1 : -1;
          const u = x + side * (i > 7 ? 1 : 1.6);
          const v = y + 7 - i * 1.4;
          fleck(u, v, 1, i < 4 ? 1 : 2);
          dab(u - 1, v - 1, base + (i > 7 ? 4 : 3));
          dab(x, v, base + 1);
        }
      }
      return;
    }
    const squash = above ? 1 : tile === 1 ? .49 : .76;
    // Geranium florets in little knots, calendula rays around a dark eye.
    for (let i = 0; i < 23; i++) {
      const angle = i * 2.4;
      const r = radius * (1 - i / 26);
      const u = x + Math.cos(angle) * r;
      const v = y + Math.sin(angle) * r * squash;
      const tone = (v < y ? 2 : 0) + (rand() > .45);
      fleck(u, v, tile === 0 && radius > 3 && i < 14 ? 2 : 1, tone);
      if (tone > 1 && i % 2) dab(u - 1, v - 1, base + 4);
    }
    if (tile === 1) fleck(x, y - 1, above ? 2 : 1, 0);
  }
  for (let i = 0; i < 14; i++) {
    const dx = (i % 2 ? -1 : 1) * (6 + rand() * 16);
    leaf(24, 47, dx, -4 - rand() * 20, tile === 2 ? 1.2 : 2.8, i % 2);
  }
  for (const [x, y, r] of [[37, 22, 2], [11, 17, 3], [24, 10, 5]]) {
    const stem = t => 24 + (x - 24) * t + Math.sin(t * Math.PI) * (x > 22 ? 2 : -3);
    for (let i = 47; i >= y; i--) {
      const u = stem((47 - i) / (47 - y));
      dab(u, i, 1);
      dab(u - 1, i, 3);
    }
    for (let i = 0; i < 5; i++) {
      const t = .12 + i * .14;
      const dx = (i % 2 ? -1 : 1) * (6 + rand() * 7);
      leaf(stem(t), 47 + (y - 47) * t, dx, -1 - rand() * 7, tile === 2 ? 1 : 2.6, 1 + (i === 3));
    }
    if (r === 2 && tile !== 2) {
      fleck(x, y, 2, 1);
      fleck(x, y - 2, 1, 3);
    } else {
      head(x, y, r, false);
    }
  }
  head(24, 56, 5, true);
  for (let y = 10; y < 48; y++) {
    dab(56, y, 1);
    dab(55, y, 3);
  }
  for (let i = 0; i < 5; i++)
    leaf(56, 44 - 5 * i, i % 2 ? -6 : 6, -5, tile === 2 ? 1 : 2, 1);
  head(56, 10, 5, false);
});

// Ivy. Paint each folded blade from its stem at the bottom to its tip.
// The fourth cell is a strip of ridged brown wood for the climbing stems.
await atlas('ivy', 32, 32, [
  '102927', '17392f', '254a33', '376039', '526f39', '738847', '9ea85e',
  '32282a', '563d2d', '755538', '95764b',
], (tile, rand, dab) => {
  if (tile === 3) {
    for (let y = 0; y < 32; y++)
      for (let x = 1; x < 31; x++)
        dab(x, y, x < 6 || x > 25 ? 7 : x < 11 ? 9 : x < 16 && rand() > .3 ? 10 : 8);
    return;
  }

  // Five lobes on the old growth, three on the runner and a narrow new leaf.
  const outline = [
    [[17, 2], [22, 10], [30, 9], [26, 17], [29, 22], [23, 25],
      [16, 23], [9, 26], [3, 23], [6, 18], [2, 11], [10, 12]],
    [[14, 3], [21, 11], [29, 10], [28, 19], [22, 25],
      [16, 23], [11, 26], [5, 22], [3, 12], [9, 13]],
    [[18, 3], [23, 12], [26, 14], [24, 23], [19, 25],
      [16, 23], [12, 25], [6, 18], [10, 11]],
  ][tile];
  // Fan triangular planes out from the fold. Keep the veins close in
  // value so that at a distance the whole blade is a single mark.
  const shades = [3, 2, 3, 1, 2, 1, 2, 3, 2, 4, 3, 4];
  for (let i = 0; i < outline.length; i++) {
    const [ax, ay] = outline[i];
    const [bx, by] = outline[(i + 1) % outline.length];
    for (let j = 0; j <= 24; j++) {
      const x = ax + (bx - ax) * j / 24;
      const y = ay + (by - ay) * j / 24;
      for (let k = 0; k <= 36; k++) {
        const t = k / 36;
        const ink = shades[i] + (tile === 2) + (t > .82 && y < 17) - (t < .32);
        dab(16 + (x - 16) * t, 21 + (y - 21) * t, ink);
      }
    }
  }
  for (const [x, y] of [outline.at(-2), outline[2], outline[0]]) {
    for (let i = 0; i <= 17; i++) {
      const t = i / 21;
      dab(16 + (x - 16) * t, 22 + (y - 22) * t, 3 + (y < 5) + (tile === 2));
    }
  }
  for (let y = 22; y < 32; y++) {
    dab(15, y, 2);
    dab(16, y, 8);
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
