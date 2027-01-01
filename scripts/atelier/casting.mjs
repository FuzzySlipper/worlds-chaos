// Open counterparts to fists.mjs. Palm and fingers are one leather surface,
// with a separate root for each arm so a single cast can leave one hand free.
import { workshop, skeleton, Y } from './workshop.mjs';
import { armSleeve } from './sleeve.mjs';
import { leather } from './leather.mjs';

const tools = workshop();
const rig = skeleton();
for (const side of [-1, 1]) {
  const name = side < 0 ? 'Left' : 'Right';
  const root = rig.pivot(name + ' arm', [0, 0, 0]);
  const palm = rig.pivot(name + ' palm', [0, 0, 0], root);
  const mirror = ([x, y, z, ...rest]) => [side * x, y, z, ...rest];
  const digits = [];

  // From the index to the little finger, stagger the knuckles as well as the tips.
  for (const [i, [y, start, length, rake, width]] of [
    [3.0, 8.94, 7.12, 0.68, 0.97],
    [1.01, 9.26, 7.86, 0.2, 1],
    [-1.04, 8.88, 7.27, -0.21, 0.965],
    [-2.94, 8.01, 5.93, -0.71, 0.86],
  ].entries()) {
    const path = [
      [0.2, y * 0.86, start - 1.94],
      [0.23, y, start],
      [0.18, y + rake * 0.22, start + 0.22 * length],
      [0.12, y + rake * 0.46, start + 0.46 * length],
      [0.025, y + rake * 0.66, start + 0.64 * length],
      [-0.1, y + rake * 0.79, start + 0.79 * length],
      [-0.28, y + rake, start + length],
    ].map(mirror);
    const base = rig.pivot(name + ' finger ' + i, path[1], palm);
    const mid = rig.pivot(name + ' middle ' + i, path[3], base);
    const tip = rig.pivot(name + ' tip ' + i, path[5], mid);
    digits.push({
      path,
      radii: [1.16, 1.064, 0.974, 0.949, 0.865, 0.832, 0.739].map((r) => r * width),
      joints: [
        [base, 1],
        [mid, 3],
        [tip, 5],
      ],
    });
  }
  const thumb = [
    [-0.64, 1.45, 1.13],
    [-1.22, 2.41, 2.53],
    [-1.91, 3.48, 3.88],
    [-2.63, 4.4, 5.36],
    [-3.04, 5.04, 6.68],
    [-3.39, 5.52, 7.91],
    [-3.57, 5.78, 8.98],
  ].map(mirror);
  const hinge = rig.pivot(name + ' thumb', thumb[1], palm);
  const last = rig.pivot(name + ' thumb tip', thumb[4], hinge);
  digits.push({
    path: thumb,
    radii: [1.71, 1.56, 1.34, 1.19, 1.04, 0.93, 0.848],
    joints: [
      [hinge, 1],
      [last, 4],
    ],
  });
  const first = tools.pts.length;
  const surface = leather(
    tools,
    rig,
    [0, 0, 7.58],
    palm,
    [
      [0, 0, -0.53, 2.69, 2.96, 2.19],
      [0, -0.08, 1.33, 2.61, 3.44, 2.65],
      [0.26, -0.08, 3.92, 1.885, 4.13, 3.65],
      [0.31, 0.06, 6.36, 1.64, 4.18, 2.92],
      [0.41, 0.23, 7.82, 1.43, 3.81, 1.96],
      [-0.98, -1.92, 3.97, 1.1, 1.87, 2.86],
      [-1.16, 1.63, 3.58, 1.535, 2.02, 2.85],
    ].map(mirror),
    digits,
    23.4,
  );

  const start = tools.pts.length;
  for (const row of [-1, 0, 1]) {
    const points = [];
    for (let i = 0; i <= 16; i++) {
      const t = i / 16;
      const y = row * (0.95 + 1.03 * t);
      const z = 1.12 + 6.42 * t - 0.28 * Math.abs(row);
      let x = 3;
      for (let j = 0; j < 5; j++) x -= surface(mirror([x, y, z]));
      points.push(mirror([x, y, z]));
    }
    tools.tube(
      points,
      points.map((_, i) => 0.026 + 0.087 * Math.min(i / 2, 1, (16 - i) / 3)),
      'seam',
      7,
    );
  }
  for (let i = start; i < tools.pts.length; i++) rig.weights[i] = [palm];
  armSleeve(tools, rig, [0, 0, 0], [0, 0, -1], Y, 2.35, name, root);
  tools.wear(first, { side: name.toLowerCase(), palm, wrist: [0, 0, 0], across: Y, fingers: digits.slice(0, 4), thumb: digits[4] });
}

// A small faceted spark and fragments live on independent pivots. The
// material uses the facet value as a colour step, including in deep shade.
for (let i = 0; i < 10; i++) {
  const spark = rig.pivot('Spark ' + i, [0, 0, 0]);
  const start = tools.pts.length;
  const r = i === 0 ? 1.24 : 0.246;
  const tip = tools.vert([0, 0, -r * 0.85]);
  const back = tools.vert([0, 0, r * 0.85]);
  const sides = 8;
  const ring = Array.from({ length: sides }, (_, j) => {
    const a = (j * 2 * Math.PI) / sides;
    return tools.vert([r * Math.cos(a), r * 1.17 * Math.sin(a), 0]);
  });
  for (let j = 0; j < sides; j++) {
    const a = ring[j],
      b = ring[(j + 1) % sides];
    tools.plate([a, b, tip], 'steel', 0.68 + 0.105 * (j % 4));
    tools.plate([b, a, back], 'steel', 0.73 + 0.08 * (j % 4));
    if (i === 0 && j % 2 === 0) {
      const angle = (j * Math.PI) / 4;
      const x = Math.cos(angle),
        y = Math.sin(angle);
      const point = tools.vert([x * 3.6, y * 4.28, 0]);
      const l = tools.vert([x * r - y * 0.41, y * r + x * 0.41, 0]);
      const h = tools.vert([x * r + y * 0.41, y * r - x * 0.41, 0]);
      tools.plate([l, h, point], 'steel', 0.41);
    }
  }
  for (let j = start; j < tools.pts.length; j++) rig.weights[j] = [spark];
}
await tools.save('casting', { rig });
