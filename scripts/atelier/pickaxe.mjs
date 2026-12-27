// A survey crew's pick. The crooked haft is oval where the hand slides and
// swells into a wedged eye. Wear is concentrated at the two working edges.
import { workshop, skeleton, X, Y } from './workshop.mjs';
import { gauntlet } from './glove.mjs';
import { supportGlove } from './support-glove.mjs';
const t = workshop();
const { lathe, rings, rod, slab, vert, tube, plate, ribbon, badge } = t;
const haft = (profile, material = 'walnut', s = 0) => lathe([0, 0, 0], Y, X, profile, 14, material, s);
haft([
  [-37.5, 2.37, 2.68, 0, -1.44],
  [-36.1, 2.63, 2.86, 0, -1.32],
  [-32, 2.09, 2.41, 0, -0.75],
  [-25, 1.93, 2.28, 0, -0.34],
  [-10, 1.82, 2.1],
  [-4, 1.75, 2.04],
  [4, 1.7, 2.06],
  [10, 1.6, 2.17, 0, 0.13],
  [20, 1.75, 2.33, 0, 0.4],
  [30, 2.04, 2.7],
  [36, 2.21, 2.75],
  [39.3, 2.23, 2.72],
  [39.82, 2.02, 2.6],
]);
haft(
  [
    [39.81, 2.01, 2.59],
    [39.92, 1.98, 2.56],
  ],
  'wood',
);
slab(0, 39.94, 0.04, 0.52, 0.25, 4.25, 'iron');
slab(-0.08, 40.07, 0.17, 0.21, 0.023, 3.81, 'steel');
function sleeve(y, h, a, b, mat, s = 0) {
  let c = Math.min(h * 0.22, 0.095);
  haft(
    [
      [y, a - c, b - c],
      [y + c, a, b],
      [y + h - c, a, b],
      [y + h, a - c, b - c],
    ],
    mat,
    s,
  );
}
sleeve(-35.97, 1.33, 2.64, 2.92, 'iron');
sleeve(5.19, 0.44, 1.91, 2.34, 'bronze');
sleeve(5.74, 0.68, 1.96, 2.39, 'red');
sleeve(6.41, 0.27, 1.87, 2.37, 'gold');
sleeve(18.02, 0.78, 1.95, 2.84, 'iron');
sleeve(19.01, 2.23, 2.04, 2.89, 'wood');
sleeve(21.29, 0.42, 2.09, 2.93, 'bronze');
// The pitched rawhide strips have a separate rolled lip on the exposed side.
for (let j = 0; j < 7; j++) {
  let start = 21.52 + j * 1.26;
  const strip = (h, m, s) => {
    const loop = (dy, b) =>
      Array.from({ length: 28 }, (_, i) => {
        const a = (i * Math.PI) / 14;
        return vert([
          (2.053 + j * 0.024 + b) * Math.cos(a),
          start + dy - 0.53 * Math.sin(a + 0.54),
          (2.91 + b) * Math.sin(a) - 0.22,
        ]);
      });
    rings([loop(0, 0), loop(0.09, 0.064), loop(h - 0.08, 0.062), loop(h, 0)], m, s);
  };
  strip(1.29, j % 2 ? 'seam' : 'leather', -0.38);
}
sleeve(30, 1.67, 2.53, 3.25, 'iron');
sleeve(30.28, 0.48, 2.6, 3.31, 'bronze', 0.27);
sleeve(31.57, 1.0, 2.78, 3.49, 'steel', -0.62);
// Interlocking octagonal sections carry the curve from the square socket
// to a broad chisel heel on one side and a fine diamond point on the other.
const shank = (sections, face, bevel, light = 0) => {
  const outline = [
    [-0.67, -1],
    [-1, -0.62],
    [-1, 0.58],
    [-0.64, 1],
    [0.64, 1],
    [1, 0.58],
    [1, -0.62],
    [0.67, -1],
  ];
  const shape = sections.map(([z, y, w, half, lean = 0]) =>
    outline.map(([x, h]) => vert([x * w, y + half * h, z + lean * h])),
  );
  rings(shape, (i) => (i === 1 || i === 5 ? face : bevel), light);
};
shank(
  [
    [-18, 30.77, 3.52, 0.94, -0.44],
    [-15.87, 31.92, 2.92, 1.3, -0.47],
    [-12.4, 33.26, 2.14, 1.49, -0.42],
    [-8.7, 34.53, 1.68, 1.76, -0.38],
    [-5.1, 35.17, 1.86, 2.2, -0.29],
    [-2.61, 35.31, 2.77, 2.64],
    [2.99, 35.41, 2.76, 2.61],
    [5.51, 35.27, 1.94, 2.13, 0.24],
    [9.98, 34.85, 1.53, 1.87, 0.34],
    [15.5, 33.56, 1.2, 1.41, 0.42],
    [20.6, 31.56, 0.78, 0.99, 0.49],
  ],
  'iron',
  'steel',
  -0.6,
);
shank(
  [
    [-21.87, 27.86, 4.45, 0.087, -0.072],
    [-20.34, 29.12, 4.13, 0.65, -0.26],
    [-17.68, 30.89, 3.39, 0.97, -0.4],
  ],
  'steel',
  'steel',
  0.62,
);
shank(
  [
    [-21.95, 27.79, 4.49, 0.076, -0.06],
    [-21.41, 28.26, 4.4, 0.31, -0.22],
  ],
  'steel',
  'steel',
  3.21,
);
shank(
  [
    [20.44, 31.65, 0.803, 1.01, 0.48],
    [23.36, 30.18, 0.56, 0.72, 0.38],
    [26.77, 28.01, 0.21, 0.27, 0.21],
    [27.47, 27.45, 0.058, 0.061],
  ],
  'steel',
  'steel',
  0.69,
);
shank(
  [
    [25.13, 29.12, 0.363, 0.49, 0.23],
    [27.64, 27.31, 0.044, 0.052],
  ],
  'steel',
  'steel',
  1.9,
);
// Dark forged socket, proud pin, maker's bronze sun and fine brass scales.
lathe(
  [0, 0, 0],
  Y,
  X,
  [
    [31.71, 2.61, 3.51],
    [32.38, 3.16, 4.14],
    [34.82, 3.35, 4.42],
    [37.88, 3.21, 4.12],
    [38.7, 2.81, 3.73],
    [38.96, 2.61, 3.46],
  ],
  12,
  'iron',
);
sleeve(38.31, 0.45, 3.12, 4.06, 'steel');
sleeve(38.69, 0.39, 2.85, 3.84, 'bronze');
for (const side of [-1, 1]) {
  const x = (v) => v * side;
  // Tapered guard plates keep an overstrike away from the handle.
  ribbon(
    x(2.06),
    x(2.32),
    [
      [-1.24, 31.67],
      [-1.08, 25.22],
      [-0.54, 20.94],
      [0.12, 20.11],
      [0.77, 21.01],
      [1.21, 31.8],
    ],
    'iron',
    -1.32,
  );
  tube(
    [
      [x(2.33), 31.52, -1.1],
      [x(2.33), 25.27, -0.95],
      [x(2.33), 21, -0.39],
      [x(2.33), 20.35, 0.12],
    ],
    0.063,
    'steel',
    6,
    0.93,
  );
  rod([x(2.33), 24.3, 0], [x(2.33), 27.83, 0], 0.066, 'black', 6);
  for (const [z, h] of [
    [0, 29],
    [0, 23],
  ])
    badge(x(2.32), h, z, 0.43, 'bronze', false);
  badge(x(3.03), 35.38, 0, 1.99, 'black', false);
  badge(x(3.24), 35.38, 0, 1.65, 'bronze', false);
  badge(x(3.42), 35.38, 0, 1.31, 'black', false);
  for (let j = 0; j < 8; j++) {
    const a = (j * Math.PI) / 4;
    const mark = (u, v) =>
      vert([x(3.59), 35.38 + u * Math.cos(a) - v * Math.sin(a), u * Math.sin(a) + v * Math.cos(a)]);
    plate([mark(0.37, -0.135), mark(j % 2 ? 0.88 : 1.19, 0), mark(0.37, 0.135)], 'gold', 0.52);
  }
  badge(x(3.57), 35.38, 0, 0.5, 'gold', false);
  badge(x(3.71), 35.38, 0, 0.26, 'red', false);
  for (const [z, y, w, dz, dy, dw] of [
    [5.02, 35.92, 2.13, 4.54, -0.41, -0.53],
    [9.57, 35.51, 1.6, 5.71, -1.24, -0.37],
    [15.41, 34.24, 1.23, 4.18, -1.67, -0.34],
    [-6.61, 34.79, 1.85, -2.18, -0.52, -0.143],
    [-8.84, 34.21, 1.7, -3.41, -1.16, 0.45],
  ]) {
    rod([x(w), y, z], [x(w + dw), y + dy, z + dz], 0.07, 'steel', 5, 1.05, 0.029);
  }
  for (let j = 0; j < 7; j++) {
    const u = Math.sin(j * 54.3),
      z = 13.88 + j * 0.19;
    rod(
      [x(1.34 - 0.01 * j), 34.28 + u * 0.41, z],
      [x(1.32 - 0.01 * j), 34.47 + u * 0.36, z + 0.21],
      0.06,
      'black',
      5,
      -1,
      0.024,
    );
  }
  // A repaired split and three tally cuts belong to this handle alone.
  tube(
    [
      [x(1.78), 17.92, -0.34],
      [x(1.72), 16.83, -0.58],
      [x(1.69), 14.21, -0.46],
      [x(1.62), 12.95, -0.72],
    ],
    [0.042, 0.071, 0.049, 0.012],
    'wood',
    5,
  );
  for (let j = 0; j < 3; j++)
    rod([x(1.67), 10.61 + j * 0.58, -0.43], [x(1.63), 10.35 + j * 0.58, 0.36], 0.059, 'wood', 6);
}
const rig = skeleton();
gauntlet(t, 'pickaxe', rig);
supportGlove(t, rig, 'loader', rig.pivot('Lower hand', [0, 0, 0]));
await t.save('pickaxe', { rig, woodAxis: Y, brushed: true });
