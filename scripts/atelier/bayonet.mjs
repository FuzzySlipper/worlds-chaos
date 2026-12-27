// Redgate's artillery-pattern sword bayonet. On both rifles, +Z runs
// toward the muzzle. The grip centre is the pivot for the travelling prop.
import { X, Z } from './workshop.mjs';

export function swordBayonet(tools, rig, muzzle = 56.42) {
  const { pts, rod, lathe, tube, slab, vert, plate } = tools;
  const x = 5.2;
  const extension = muzzle - 56.42;
  const bore = extension ? 1.46 : 1.38;
  const z = 48.45 + extension;
  const guard = 55.69 + extension;
  const bind = (start, joint) => {
    for (let i = start; i < pts.length; i++) rig.weights[i] = [joint];
  };

  // The stud stays on the right of the stock. The front sight and ramrod
  // are independent of the fitting.
  slab(1.72, -0.32, 42.95 + extension, 0.55, 1.6, 5.05, 'iron');
  if (extension) slab(1.36, -0.41, 42.95 + extension, 0.49, 1.38, 4.88, 'bronze');
  slab(2.4, -0.14, 42.85 + extension, 1.25, 0.78, 3.35, 'bronze');
  slab(3.17, -0.14, 42.88 + extension, 0.57, 1.12, 3.68, 'steel', 0.75);
  for (const k of [41.21, 44.6]) rod([1.91, -0.33, k + extension], [2.07, -0.33, k + extension], 0.22, 'gold', 8);

  const start = pts.length;
  const blade = rig.pivot('Sword bayonet', [x, 0, z]);
  const turn = (profile, material, polish = 0) => lathe([x, 0, z], Z, X, profile, 16, material, polish);
  // Beaked pommel with a dark spring, ribbed hide scales and brass rivets.
  turn(
    [
      [-7.65, 1.52, 1.1, 0.34],
      [-7.44, 1.91, 1.35, 0.4],
      [-6.46, 2.08, 1.46, 0.37],
      [-5.66, 1.94, 1.42, 0.11],
      [-4.97, 1.85, 1.3],
      [-4.53, 1.61, 1.16],
    ],
    'steel',
    0.48,
  );
  turn(
    [
      [-5.06, 1.87, 1.32],
      [-4.87, 1.92, 1.37],
      [-4.64, 1.83, 1.33],
    ],
    'gold',
    0.45,
  );
  turn(
    [
      [-4.81, 1.75, 1.23],
      [-0.88, 1.61, 1.17],
      [4.95, 1.74, 1.27],
      [6, 1.92, 1.34],
    ],
    'leather',
  );
  for (let i = 0; i < 15; i++) {
    const a = -4.62 + 0.68 * i;
    const radius = 1.67 + 0.12 * Math.abs(a / 5);
    turn(
      [
        [a, radius, 1.27],
        [a + 0.17, radius + 0.11, 1.39],
        [a + 0.53, radius + 0.09, 1.37],
        [a + 0.62, radius, 1.28],
      ],
      'seam',
    );
  }
  for (const side of [-1, 1]) {
    for (const at of [-3.5, 0.57, 4.02]) {
      rod([x, 1.14 * side, z + at], [x, 1.47 * side, z + at], 0.32, 'bronze', 10);
      rod([x, 1.47 * side, z + at], [x, 1.5 * side, z + at], 0.215, 'gold', 10, 1);
    }
    slab(x - 0.34, side * 1.35, z - 4.53, 0.43, 0.15, 3.5, 'iron');
  }
  turn(
    [
      [5.36, 1.82, 1.4],
      [5.62, 2, 1.51],
      [6.56, 2, 1.56],
    ],
    'bronze',
  );
  turn(
    [
      [5.65, 2.03, 1.55],
      [5.92, 2.03, 1.55],
    ],
    'gold',
    0.7,
  );

  // Hollow ring and a turned-down quillon. Keep the opening visible all
  // the way from the draw to the moment the ring meets the muzzle.
  const collar = (profile, m, polish = 0) => lathe([0, 0, guard], Z, X, profile, 24, m, polish, Math.PI / 24, false);
  collar(
    [
      [-0.57, bore],
      [-0.58, 1.79],
      [-0.47, 1.89],
      [0.42, 1.89],
      [0.53, 1.76],
      [0.53, bore],
      [-0.57, bore],
    ],
    'steel',
    0.7,
  );
  collar(
    [
      [-0.17, 1.9],
      [0.09, 1.9],
    ],
    'gold',
    1.12,
  );
  slab(4.39, 0, guard, 5.4, 1.33, 1.25, 'iron');
  slab(4.5, 0, guard + 0.56, 5.53, 1.46, 0.27, 'gold', 0.52);
  tube(
    [
      [6.55, 0, guard],
      [7.67, 0, guard - 0.05],
      [8.64, 0, guard - 0.39],
      [9.32, 0, guard - 1.18],
      [9.9, 0, guard - 1.56],
    ],
    [0.79, 0.6, 0.43, 0.5, 0.69],
    'steel',
    10,
    0.48,
  );
  rod([9.9, -0.68, guard - 1.56], [9.9, 0.68, guard - 1.56], 0.61, 'bronze', 12);
  for (const s of [-1, 1]) rod([9.9, 0.68 * s, guard - 1.56], [9.9, 0.72 * s, guard - 1.56], 0.35, 'gold', 10, 1);

  // The offset and width vary independently along the double curve.
  // Paired ridges border a recessed fuller which runs out before the point.
  const sections = [
    [0, 0, 1.69, 0.42],
    [2.8, 0, 1.66, 0.4],
    [3.2, 0, 1.58, 0.37],
    [6, -0.07, 1.48, 0.35],
    [11, -0.24, 1.42, 0.34],
    [16, -0.44, 1.38, 0.32],
    [22, -0.56, 1.38, 0.3],
    [27, -0.48, 1.43, 0.27],
    [32, -0.2, 1.5, 0.26],
    [37, 0.29, 1.56, 0.24],
    [41, 0.76, 1.54, 0.23],
    [44, 1.13, 1.47, 0.21],
    [46, 1.42, 1.31, 0.2],
    [48, 1.55, 1.02, 0.16],
    [50, 1.46, 0.57, 0.11],
    [52, 1.12, 0.027, 0.02],
  ];
  const profile = [
    [-1, 0.5],
    [-0.91, 1],
    [-0.69, 1],
    [-0.51, 0.6],
    [-0.11, 0.54],
    [0.09, 0.95],
    [0.51, 0.83],
    [1, 0.05],
  ];
  const rows = sections.map(([d, offset, width, thickness]) => {
    const groove = Math.max(0, Math.min(1, (d - 2.8) / 1.4, (45 - d) / 5));
    return [1, -1].flatMap((s) =>
      (s > 0 ? profile : [...profile].reverse()).map(([a, b]) =>
        vert([
          x + offset + width * a,
          s * thickness * (b < 0.9 && Math.abs(a) < 0.65 ? 0.94 + groove * (b - 0.94) : b),
          guard + 0.52 + d,
        ]),
      ),
    );
  });
  const light = [1.8, -0.2, -2.6, -1.75, 0.64, 0.19, 2.36, -1, 2.36, 0.19, 0.64, -1.75, -2.6, -0.2, 1.8, -1.3];
  for (let i = 1; i < rows.length; i++) {
    for (let j = 0; j < light.length; j++) {
      const k = (j + 1) % light.length;
      const bias = i < 3 ? -0.54 : i > 11 ? Math.max(-0.44, light[j]) : light[j];
      plate([rows[i - 1][j], rows[i][j], rows[i][k], rows[i - 1][k]], 'steel', bias);
    }
  }
  // An inlaid brass dot at the heel echoes the centre of the compass.
  for (const s of [-1, 1]) {
    rod([x, 0.28 * s, guard + 1.99], [x, 0.437 * s, guard + 1.99], 0.55, 'bronze', 8);
    rod([x, 0.436 * s, guard + 1.99], [x, 0.448 * s, guard + 1.99], 0.28, 'gold', 8, 1.5);
  }
  bind(start, blade);

  const button = pts.length;
  const stud = rig.pivot('Bayonet catch', [x, 0, z - 6.15], blade);
  rod([x, -1.18, z - 6.15], [x, 1.77, z - 6.15], 0.59, 'iron', 12);
  rod([x, 1.68, z - 6.15], [x, 1.95, z - 6.15], 0.53, 'gold', 12, 0.98);
  rod([x, 1.94, z - 6.15], [x, 1.97, z - 6.15], 0.33, 'red', 10, 0.7);
  bind(button, stud);
}
