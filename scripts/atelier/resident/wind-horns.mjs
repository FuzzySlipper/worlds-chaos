// Paired keratin crests. Curves run from the temple back over the shoulder.
// All dimensions are millimetres on the adult bind frame.
import { join } from 'node:path';
import { readFileSync } from 'node:fs';
import { CatmullRomCurve3, Vector3 } from 'three';
import sharp from 'sharp';
import { forms } from './face-chart.mjs';
import { headPiece } from './head-piece.mjs';

const { PI, sin, cos, round, max, min, abs } = Math;
const base = 'content/atelier/village',
  out = join(base, 'wind');
const { horns } = JSON.parse(readFileSync(join(base, 'roster.json')));
const crests = {
  swift: [
    [62, 22, 44],
    [107, 36, 25],
    [137, 67, -26],
    [151, 95, -113],
    [143, 118, -204],
    [118, 142, -296],
  ],
  bow: [
    [60, 31, 42],
    [114, 33, 28],
    [158, 10, -18],
    [181, -2, -86],
    [173, 13, -143],
    [153, 63, -180],
    [121, 114, -204],
  ],
  plume: [
    [60, 21, 39],
    [107, 35, 23],
    [136, 86, -35],
    [149, 151, -94],
    [143, 195, -169],
    [122, 206, -226],
  ],
};
const paints = {
  swift: ['593633', '986341', 'ce9e64', 'f5d6a0', 'fce9c3', 'dbbc88', '967151', '513338', '2b2030'],
  bow: ['463237', '594038', '7d5644', 'a9835c', 'c19d72', 'd8ba8f', 'e9d4a9', 'f4dfb7', 'fff2d1'],
  plume: ['352433', '483342', '694848', '90554a', 'af714d', 'c99a64', 'eebe78', 'f5da9c', 'fef4cc'],
};
// Rows 0–31 carry the grain of the horn. The last rows are the
// burnished ferrule, a folded ear, and the two colours of the cord.
async function texture(key) {
  const buf = Buffer.alloc(128 * 64 * 3);
  const metal = ['582e2b', '976039', 'e39949', 'eed27d', 'fff0ad', 'bc763e', '66353a', 'dd9649'];
  const ear = ['512c33', '834431', 'bc7045', 'dfaf78', 'ffe4a9', 'b68350', '895235', '553337'];
  for (let y = 0; y < 64; y++)
    for (let x = 0; x < 128; x++) {
      let k = (8 * x) / 127 + 0.57 * sin(y * 2.5 + 0.06 * x) + 0.34 * cos(y * 0.78 - 0.09 * x);
      if (x < 70) k += 0.65 * sin(x * 0.98 + y * 0.12);
      let hex = paints[key][min(8, max(0, round(k)))];
      if (y >= 32) hex = metal[(x >> 4) % 8];
      if (y >= 40) hex = ear[min(7, max(0, round((y - 40) * 0.44 + 0.3 * sin(0.3 * x))))];
      if (y >= 56)
        hex = ['9a1931', 'd42e38', 'ee7f31', 'f3b94d', '354059', '177d87', '59b9ac', 'fce09b'][y - 56];
      buf.writeUIntBE(parseInt(hex, 16), 3 * (y * 128 + x), 3);
    }
  await sharp(buf, { raw: { width: 128, height: 64, channels: 3 } }).toFile(join(out, key + '.png'));
}
function sculpt(key, frame, level) {
  const positions = [],
    uv = [],
    indices = [];
  const size = frame === 'm' ? 1.05 : 0.966;
  for (const side of [-1, 1]) {
    function tube(knots, segments, around, radii, paint) {
      const curve = new CatmullRomCurve3(knots.map((k) => new Vector3(...k)));
      const { normals, binormals } = curve.computeFrenetFrames(segments, false);
      for (let i = 0; i <= segments; i++) {
        const t = i / segments,
          at = curve.getPointAt(t);
        for (let j = 0; j <= around; j++) {
          const v = j / around,
            a = 2 * PI * v;
          const [r, s] = radii(t, a);
          const p = at
            .clone()
            .addScaledVector(normals[i], r * cos(a))
            .addScaledVector(binormals[i], s * sin(a));
          const l = positions.length / 3,
            h = l + around + 1;
          positions.push((side * size * p.x) / 1000, (level + size * p.y) / 1000, (size * p.z) / 1000);
          const [x, y] = paint(t, v);
          uv.push((x + 0.5) / 128, (y + 0.5) / 64);
          if (i < segments && j < around)
            indices.push(...(side > 0 ? [l, l + 1, h, h, l + 1, h + 1] : [l, h, l + 1, h, h + 1, l + 1]));
        }
      }
    }
    function horn(knots, root, ratio, band) {
      const path = new CatmullRomCurve3(knots.map((k) => new Vector3(...k)));
      const r = (t) => 0.65 + root * (1 - t) ** 0.78;
      const grain = (t, a) =>
        1 + 0.055 * cos(a * 3 + 0.1 * t) + 0.043 * cos(59 * t + 0.16 * sin(a)) * (1 - t);
      tube(
        knots,
        60,
        14,
        (t, a) => [r(t) * grain(t, a), ratio * r(t) * grain(t, a)],
        (t, v) => [127 * t, v * 31],
      );
      if (!band) return;
      const section = (a, b) =>
        Array.from({ length: 6 }, (_, j) => path.getPointAt(a + ((b - a) * j) / 5).toArray());
      // A pair of brass edges over a narrow coloured winding.
      const start = key === 'bow' ? 0.31 : 0.265;
      tube(
        section(start, start + 0.074),
        16,
        18,
        (u, a) => {
          const radius = r(start + 0.074 * u) * grain(start + 0.074 * u, a);
          const edge = u < 0.01 || u > 0.99 ? -3 : u < 0.19 || u > 0.81 ? 4 : 2.4;
          return [radius + edge, ratio * radius + edge];
        },
        (u, v) =>
          u < 0.19 || u > 0.81
            ? [127 * (u < 0.5 ? u : 1 - u) * 5.15, 35]
            : [60, u < 0.39 || u > 0.61 ? 57 : 63],
      );
      // On the side away from the reins, count the passes with turquoise.
      if (side === 1) {
        const p = path.getPointAt(start + 0.037);
        const drop = (dy, dz = 0) => [p.x + 11, p.y - dy, p.z + dz];
        tube(
          [drop(0), drop(32, 4), drop(54, 8)],
          9,
          6,
          () => [1.55, 1.55],
          () => [1, 56],
        );
        for (const [y, k] of [
          [36, 58],
          [43, 61],
          [51, 62],
        ]) {
          tube(
            [drop(y - 4, 7), drop(y, 7), drop(y + 4, 8)],
            6,
            9,
            (t) => {
              const w = (k === 61 ? 5 : 3.7) * sin(PI * t) + 0.12;
              return [w, w];
            },
            () => [6, k],
          );
        }
      }
    }
    horn(crests[key], key === 'bow' ? 36 : 28, key === 'bow' ? 1.09 : 0.89, true);
    if (key === 'plume') {
      horn(
        [
          [80, 19, 24],
          [124, 32, -19],
          [160, 74, -93],
          [179, 110, -168],
          [172, 146, -247],
        ],
        18,
        0.8,
        false,
      );
      horn(
        [
          [96, 7, 8],
          [141, 18, -50],
          [178, 42, -124],
          [191, 74, -200],
        ],
        12,
        0.68,
        false,
      );
    }
    // Leaf-shaped ears with cupped, pale edges held below the horn roots.
    const down = key === 'bow' ? 29 : 0;
    for (let i = 0; i <= 16; i++) {
      const t = i / 16,
        span = 21 * sin(PI * t ** 0.79) ** 0.69 + 0.3;
      for (let j = 0; j <= 16; j++) {
        const a = (j * PI) / 8,
          y = cos(a),
          front = sin(a);
        const l = positions.length / 3,
          h = l + 17;
        const x = 63 + 103 * t;
        const dy = -15 - 30 * t + 18 * t * t - down * t + span * y;
        const z = 22 + 25 * sin(t * PI) - 34 * t + span * (0.65 * y * y + 0.31 * front);
        positions.push((side * size * x) / 1000, (level + size * dy) / 1000, (z * size) / 1000);
        uv.push((0.5 + 127 * t) / 128, (40.5 + (front >= 0 ? abs(y) * 10 : 10 + 5 * -front)) / 64);
        if (i < 16 && j < 16)
          indices.push(...(side > 0 ? [l, l + 1, h, h, l + 1, h + 1] : [l, h, l + 1, h, h + 1, l + 1]));
      }
    }
  }
  return { positions, uv, indices };
}
for (const key of Object.keys(horns)) {
  await texture(key);
  for (const [f, id] of [
    ['m', 'alder'],
    ['f', 'lilac'],
  ])
    await headPiece(
      join(base, id + '.glb'),
      join(out, key + '-' + f + '.glb'),
      'horns',
      sculpt(key, f, forms[id][1]),
    );
}
