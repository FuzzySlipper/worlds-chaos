// The survey guard's sabre. A cut fuller and changing sections, rather than
// a flat painted streak, carry the highlight along the curve of the blade.
import { workshop, skeleton, X, Y } from './workshop.mjs';
import { gauntlet } from './glove.mjs';
const t = workshop();
const { rod, lathe, tube, vert, plate, badge } = t;
const turn = (profile, m, bias = 0, n = 16) => lathe([0, 0, 0], Y, X, profile, n, m, bias);
const ring = (y, r, m = 'gold', s = 0, h = 0.34) =>
  turn(
    [
      [y, r - 0.1],
      [y + 0.095, r],
      [y + h - 0.071, r],
      [y + h, r - 0.08],
    ],
    m,
    s,
  );
// Ribbed leather over a wood grip, bright wire laid along the twist.
turn(
  [
    [-8.38, 1.29, 1.67],
    [-6, 1.48, 1.99],
    [0.72, 1.63, 2.002],
    [5.64, 1.43, 1.84],
    [7, 1.52, 1.99],
  ],
  'wood',
);
for (let j = 0; j < 11; j++) {
  const y = -6 + j * 1.085,
    r = 1.66 + 0.14 * Math.sin(j * 0.31);
  turn(
    [
      [y - 0.17, r - 0.09, 2.06],
      [y + 0.2, r, 2.14],
      [y + 0.92, r - 0.061, 2.07],
    ],
    'seam',
  );
  turn(
    [
      [y + 0.828, r, 2.14],
      [y + 0.939, r, 2.14],
    ],
    'bronze',
    0.31,
  );
}
turn(
  [
    [-9.42, 1.08, 1.61, 0, 0.38],
    [-8.84, 1.94, 2.53, 0, 0.21],
    [-8.32, 2.22, 2.65],
    [-7.21, 2.11, 2.44],
    [-6.81, 1.89, 2.26],
    [-5.86, 1.77, 2.22],
  ],
  'bronze',
);
ring(-8.52, 2.32, 'gold');
ring(-6.48, 2.11, 'gold', 0.5);
ring(4.72, 2.06, 'walnut', 0, 0.55);
ring(5.23, 2.11, 'gold');
ring(5.57, 2.19, 'bronze');
for (let side of [-1, 1]) {
  badge(2.085 * side, -7.68, -0.22, 0.62, 'gold', false);
  badge(2.21 * side, -7.68, -0.22, 0.38, 'red', false);
}
// A swept knuckle bow with a pierced basket on the back of the hand.
const bow = [
  [0.3, -8.05, 1.17],
  [0.82, -7.01, 4.79],
  [0.85, -5.25, 6.56],
  [0.88, -1.71, 7.15],
  [0.67, 3.24, 7.41],
  [0, 5.64, 8.17],
  [0, 6.12, 9.88],
  [0, 6.8, 10.55],
  [0, 7.77, 10.61],
  [0, 8.67, 9.74],
  [0, 8.96, 8.18],
  [0, 8.11, 6.72],
  [0, 7.4, 4.12],
  [0, 7, 1.09],
  [0, 7.11, -2.7],
  [0, 7.76, -5.41],
  [0, 8.93, -7.58],
  [0, 9.21, -8.96],
  [0, 8.51, -9.66],
  [0, 7.62, -9.39],
];
tube(
  bow,
  [
    0.7, 0.47, 0.48, 0.52, 0.57, 0.79, 0.69, 0.6, 0.58, 0.52, 0.51, 0.75, 0.94, 1.17, 1.03, 0.76, 0.58, 0.54, 0.51,
    0.49,
  ],
  'gold',
  12,
);
tube(
  bow.slice(0, 6).map(([x, y, z]) => [x - 0.46, y, z]),
  0.12,
  'bronze',
);
tube(
  [
    [0.78, -6.22, 5.73],
    [3.94, -5.51, 6.05],
    [6.5, -2.76, 4.43],
    [7.33, 1.44, 1.81],
    [6.51, 4.52, -1.08],
    [3.97, 6.63, -2.78],
    [0.05, 7.39, -3.21],
  ],
  [0.4, 0.46, 0.41, 0.37, 0.45, 0.71, 0.56],
  'bronze',
  9,
  0.53,
);
tube(
  [
    [0.75, -5.96, 6.05],
    [3.19, -3.67, 6.65],
    [5.08, -0.32, 5.98],
    [4.56, 2.96, 5.49],
    [2.85, 5.82, 5.49],
    [0, 7.54, 4.48],
  ],
  [0.46, 0.32, 0.44, 0.5, 0.62, 0.75],
  'gold',
);
tube(
  [
    [7.06, 0.76, 2.52],
    [6.87, 2.34, 3.33],
    [5.71, 3.61, 4.26],
    [4.3, 3.75, 5.07],
    [3.4, 3.11, 5.38],
    [3.51, 2.01, 5.37],
    [4.01, 1.78, 5.34],
  ],
  0.31,
  'gold',
);
for (const [y, z, r] of [
  [7.66, -9.39, 0.79],
  [7.39, 8.45, 0.82],
]) {
  rod([-1.04, y, z], [1.04, y, z], r, 'gold', 12);
  badge(-1.04, y, z, r * 0.77, 'bronze', false);
  badge(-1.17, y, z, r * 0.47, 'red', false);
}
// Brass shell with a dark underside, a garnet and ivory rays on the langet.
turn(
  [
    [5.81, 2.33, 2.65],
    [6.36, 3.81, 4.45],
    [6.72, 4.3, 5.36],
    [6.87, 4.34, 5.61],
  ],
  'bronze',
  -0.4,
);
turn(
  [
    [6.88, 4.29, 5.53],
    [7.06, 4.46, 5.74],
    [7.32, 4.16, 5.22],
    [7.8, 3.04, 3.84],
    [8.05, 2.6, 3.31],
  ],
  'gold',
  0.16,
);
turn(
  [
    [8.06, 2.62, 3.34],
    [8.36, 2.35, 3.13],
    [8.6, 2.16, 3.09],
  ],
  'iron',
);
turn(
  [
    [8.28, 2.36, 3.18],
    [8.49, 2.25, 3.18],
  ],
  'black',
);
turn(
  [
    [8.52, 2.19, 3.11],
    [8.85, 2.05, 3.0],
    [9.23, 1.21, 2.95],
  ],
  'bronze',
);
for (let side of [-1, 1]) {
  const boss = (x, y = 7.36, z = 0.14) => [x * side, y, z];
  rod(boss(2.48), boss(4.41), 2.13, 'bronze', 16, 0.21, 1.9);
  rod(boss(4.4), boss(4.59), 1.87, 'gold', 16, 0.71, 1.8);
  rod(boss(4.59), boss(4.65), 1.58, 'iron', 16, -0.88);
  for (let j = 0; j < 12; j++) {
    const a = (j * Math.PI) / 6;
    const gem = (x, y) =>
      vert(boss(4.7, 7.36 + x * Math.sin(a) + y * Math.cos(a), 0.14 + x * Math.cos(a) - y * Math.sin(a)));
    plate([gem(-0.15, 0.53), gem(0, j % 2 ? 1.06 : 1.49), gem(0.15, 0.53)], j % 2 ? 'bronze' : 'ivory', 1.2);
  }
  rod(boss(4.69), boss(4.83), 0.731, 'gold');
  rod(boss(4.83), boss(5.07), 0.594, 'red', 8, 0.52, 0.42);
  rod(boss(5.066), boss(5.13), 0.28, 'red', 7, 2.45, 0.116);
}
// Each station gives the height, sweep, half-width, thickness and local
// polishing value. The fuller ends short of the point, which has a false edge.
const sections = [
  [8.66, 0, 2.68, 0.56, -1.32],
  [10.8, 0, 2.56, 0.51, -0.78],
  [12.4, 0, 2.46, 0.49, -0.27],
  [13.6, 0, 2.42, 0.48, 0.32],
  [17, 0.12, 2.41, 0.48, 1.27],
  [19.5, 0.14, 2.39, 0.47, 0.55],
  [26, 0.23, 2.36, 0.46, -0.28],
  [36, 0.18, 2.28, 0.44, 0.07],
  [39, 0.06, 2.25, 0.42, 1.31],
  [42, -0.11, 2.21, 0.42, 0.68],
  [54, -1.37, 2.14, 0.39, 0.36],
  [61, -2.74, 2.06, 0.37, -0.84],
  [65, -3.65, 2.04, 0.34, -0.41],
  [71, -5.36, 2.04, 0.31, 1.52],
  [72.22, -5.77, 2.03, 0.31, 1.6],
  [76, -7.11, 2.0, 0.31, 0.26],
  [79, -8.26, 1.73, 0.26, -0.25],
  [82, -9.64, 1.34, 0.22, -0.31],
  [84, -10.84, 0.77, 0.15, 0.45],
  [86.78, -13.24, 0.015, 0.015, 2.43],
];
for (let side of [-1, 1]) {
  const rows = sections.map(([y, z, r, x, s]) => {
    const f = y < 12.45 || y > 72.2 ? 1 : 0.47;
    return [
      [-1, 0.2],
      [-0.96, 0.99],
      [-0.64, 1],
      [-0.56, f],
      [-0.11, f],
      [0.01, 1],
      [0.57, 0.61],
      [0.84, 0.31],
      [1, 0],
    ].map(([u, w]) => vert([x * w * side, y, z + r * u, s]));
  });
  const surfaces = [
    ['steel', 1.53],
    ['steel', 0.05],
    ['iron', -0.94],
    ['steel', -1.98],
    ['steel', 0.94],
    ['steel', -0.32],
    ['steel', 1.71],
    ['steel', 3.31],
  ];
  for (let j = 1; j < rows.length; j++)
    for (let k = 0; k < surfaces.length; k++) {
      const [m, s] = surfaces[k];
      const ids = [rows[j - 1][k], rows[j][k], rows[j][k + 1], rows[j - 1][k + 1]];
      plate(side === 1 ? ids : ids.reverse(), m, s);
    }
  // Inlaid line and maker's device run down the broad flat above the guard.
  const run = [
    [9.3, 0],
    [10.35, 0.55],
    [11.83, 0],
    [10.35, -0.55],
    [9.3, 0],
  ];
  tube(
    run.map(([y, z]) => [0.576 * side, y, z]),
    0.078,
    'gold',
    6,
    0.78,
  );
  for (const dz of [-0.47, -1.1]) {
    tube(
      [
        [0.503 * side, 12.05, dz],
        [0.291 * side, 14.03, dz],
        [0.265 * side, 20.81, dz + 0.18],
        [0.236 * side, 28.91, dz + 0.23],
      ],
      [0.1, 0.085, 0.065, 0.012],
      'bronze',
      6,
      1.25,
    );
  }
}
const spine = sections.map(([y, z, r, x, s]) => [vert([-0.2 * x, y, z - r, s]), vert([0.2 * x, y, z - r, s])]);
for (let j = 1; j < spine.length; j++) plate([...spine[j - 1], spine[j][1], spine[j][0]], 'iron');
const rig = skeleton();
gauntlet(t, 'sword', rig);
await t.save('sword', { rig, woodAxis: Y, metalAxis: Y, brushed: true });
