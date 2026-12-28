// A Redgate sapper's two-handed sledgehammer for breaching masonry and timber.
// Thick straight-flared hickory haft, rawhide upper wrap, forged iron guard straps,
// and a massive double-faced octagonal iron head with bright hammered steel faces.
import { workshop, skeleton, X, Y, Z } from './workshop.mjs';
import { gauntlet } from './glove.mjs';
import { supportGlove } from './support-glove.mjs';

const t = workshop();
const { lathe, rings, rod, slab, vert, tube, plate, ribbon, badge } = t;
const haft = (profile, material = 'walnut', s = 0) => lathe([0, 0, 0], Y, X, profile, 14, material, s);

// Heavy straight-flared oval hickory haft (-41 cm butt to +40.6 cm eye crown).
haft([
  [-41.0, 2.55, 2.95, 0, -0.55],
  [-39.4, 2.82, 3.22, 0, -0.46],
  [-35.0, 2.18, 2.56, 0, -0.22],
  [-26.0, 2.02, 2.38],
  [-12.0, 1.94, 2.26],
  [-4.0, 1.88, 2.22],
  [4.0, 1.88, 2.24],
  [12.0, 1.94, 2.34],
  [22.0, 2.12, 2.58],
  [31.0, 2.36, 2.92],
  [36.5, 2.48, 3.04],
  [40.0, 2.44, 2.96],
  [40.6, 2.18, 2.74],
]);
haft(
  [
    [40.58, 2.16, 2.72],
    [40.76, 2.10, 2.66],
  ],
  'wood',
);
// Proud iron wedge driven across the top of the eye.
slab(0, 40.82, 0, 0.56, 0.34, 4.45, 'iron', -0.25);
slab(-0.08, 40.98, 0.08, 0.24, 0.035, 3.95, 'steel', 0.45);

function sleeve(y, h, a, b, mat, s = 0) {
  const c = Math.min(h * 0.22, 0.10);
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

// Iron butt ferrule, sapper's rank bands, and lower overstrike collar.
sleeve(-39.25, 1.48, 2.86, 3.28, 'iron', -0.25);
sleeve(-39.02, 0.36, 2.92, 3.34, 'bronze', 0.2);
sleeve(5.2, 0.46, 2.06, 2.46, 'bronze');
sleeve(5.78, 0.72, 2.10, 2.50, 'red');
sleeve(6.52, 0.28, 2.04, 2.46, 'gold');
sleeve(18.0, 0.85, 2.14, 2.78, 'iron');
sleeve(19.0, 2.15, 2.22, 2.84, 'wood');
sleeve(21.25, 0.44, 2.28, 2.90, 'bronze');

// Pitched rawhide upper grip wrap (7 lapped strips, matching pickaxe construction).
for (let j = 0; j < 7; j++) {
  const start = 21.55 + j * 1.24;
  const loop = (dy, b) =>
    Array.from({ length: 28 }, (_, i) => {
      const a = (i * Math.PI) / 14;
      return vert([
        (2.26 + j * 0.028 + b) * Math.cos(a),
        start + dy - 0.50 * Math.sin(a + 0.54),
        (2.88 + j * 0.032 + b) * Math.sin(a) - 0.14,
      ]);
    });
  rings([loop(0, 0), loop(0.09, 0.068), loop(1.20, 0.065), loop(1.28, 0)], j % 2 ? 'seam' : 'leather', -0.35);
}

// Heavy forged iron throat collar under the hammer head.
sleeve(29.8, 1.85, 2.72, 3.36, 'iron', -0.3);
sleeve(30.15, 0.50, 2.79, 3.44, 'bronze', 0.25);
sleeve(31.55, 1.12, 2.98, 3.66, 'steel', -0.55);

// Double-faced octagonal sledgehammer head: broad waisted cheeks swelling to massive
// bevelled striking faces along +/-Z (centre at y = 36.2 cm, length 22.4 cm, width 7.4 cm, height 7.8 cm).
const head = (sections, face, bevel, light = 0) => {
  const outline = [
    [-0.64, -1],
    [-1, -0.64],
    [-1, 0.64],
    [-0.64, 1],
    [0.64, 1],
    [1, 0.64],
    [1, -0.64],
    [0.64, -1],
  ];
  const shape = sections.map(([z, y, w, h]) => outline.map(([x, v]) => vert([x * w, y + h * v, z])));
  rings(shape, (i) => (i === 1 || i === 5 ? face : bevel), light);
};

// Main dark-forged iron body.
head(
  [
    [-9.3, 36.2, 3.72, 3.85],
    [-7.6, 36.2, 3.92, 4.05],
    [-4.8, 36.2, 3.55, 3.76],
    [-2.4, 36.2, 3.88, 3.95],
    [2.4, 36.2, 3.88, 3.95],
    [4.8, 36.2, 3.55, 3.76],
    [7.6, 36.2, 3.92, 4.05],
    [9.3, 36.2, 3.72, 3.85],
  ],
  'iron',
  'steel',
  -0.65,
);

// Bright case-hardened steel striking crowns on both ends (+Z forward strike face, -Z rear face).
for (const dir of [-1, 1]) {
  const z0 = dir * 9.2;
  const z1 = dir * 10.6;
  const z2 = dir * 11.25;
  const rows = dir > 0
    ? [
        [z0, 36.2, 3.74, 3.86],
        [z1, 36.2, 3.66, 3.78],
        [z2, 36.2, 3.12, 3.24],
      ]
    : [
        [z2, 36.2, 3.12, 3.24],
        [z1, 36.2, 3.66, 3.78],
        [z0, 36.2, 3.74, 3.86],
      ];
  head(rows, 'steel', 'steel', 0.85);
  // Subtle chamfer glint right on the peened crown rim.
  const rim = dir > 0
    ? [
        [dir * 10.55, 36.2, 3.67, 3.79],
        [dir * 11.30, 36.2, 3.04, 3.16],
      ]
    : [
        [dir * 11.30, 36.2, 3.04, 3.16],
        [dir * 10.55, 36.2, 3.67, 3.79],
      ];
  head(rim, 'steel', 'steel', 2.2);
}

// Raised forged eye boss and bronze crown lip around the haft socket.
lathe(
  [0, 0, 0],
  Y,
  X,
  [
    [32.0, 2.95, 3.78],
    [32.6, 3.55, 4.35],
    [39.8, 3.55, 4.35],
    [40.25, 3.18, 3.96],
    [40.48, 2.86, 3.64],
  ],
  12,
  'iron',
  -0.35,
);
sleeve(39.95, 0.36, 3.16, 3.96, 'steel', 0.35);
sleeve(40.28, 0.34, 2.94, 3.72, 'bronze', 0.25);

// Reinforcing bronze straps, forged bevel ribs, overstrike plates, and Redgate sunburst cheeks.
for (const side of [-1, 1]) {
  const x = (v) => v * side;
  // Side overstrike langets bolted to the upper haft.
  ribbon(
    x(2.22),
    x(2.52),
    [
      [-1.35, 32.1],
      [-1.18, 25.0],
      [-0.62, 20.5],
      [0.10, 19.6],
      [0.82, 20.6],
      [1.32, 32.1],
    ],
    'iron',
    -1.15,
  );
  tube(
    [
      [x(2.53), 31.9, -1.2],
      [x(2.53), 25.1, -1.04],
      [x(2.53), 20.6, -0.45],
      [x(2.53), 19.85, 0.10],
    ],
    0.072,
    'steel',
    6,
    0.9,
  );
  for (const h of [29.2, 25.6, 22.4]) badge(x(2.52), h, 0, 0.44, 'bronze', false);

  // Maker's sunburst medallion set flush into each cheek of the iron head.
  badge(x(3.84), 36.2, 0, 2.15, 'black', false);
  badge(x(3.98), 36.2, 0, 1.78, 'bronze', false);
  badge(x(4.10), 36.2, 0, 1.38, 'black', false);
  for (let j = 0; j < 8; j++) {
    const a = (j * Math.PI) / 4;
    const mark = (u, v) =>
      vert([x(4.22), 36.2 + u * Math.cos(a) - v * Math.sin(a), u * Math.sin(a) + v * Math.cos(a)]);
    plate([mark(0.40, -0.15), mark(j % 2 ? 0.96 : 1.28, 0), mark(0.40, 0.15)], 'gold', 0.52);
  }
  badge(x(4.20), 36.2, 0, 0.54, 'gold', false);
  badge(x(4.32), 36.2, 0, 0.28, 'red', false);

  // Hammered chamfer highlights along the waist and shoulder ridges.
  for (const dir of [-1, 1]) {
    rod([x(3.90), 38.65, dir * 4.8], [x(3.92), 38.75, dir * 8.9], 0.085, 'steel', 6, 1.1);
    rod([x(3.90), 33.75, dir * 4.8], [x(3.92), 33.65, dir * 8.9], 0.085, 'steel', 6, 1.1);
  }
  // Workshop chisel scars on the forged shoulders.
  for (let j = 0; j < 5; j++) {
    const z = 5.4 + j * 0.55;
    const u = Math.sin(j * 39.7);
    rod([x(3.78), 36.1 + u * 0.9, z], [x(3.78), 36.55 + u * 0.8, z + 0.32], 0.065, 'black', 5, -1, 0.03);
  }
}

// Same two-hand sliding-grip + lower support glove rig as pickaxe so procedural swings share proven hand contacts.
const rig = skeleton();
gauntlet(t, 'pickaxe', rig);
supportGlove(t, rig, 'loader', rig.pivot('Lower hand', [0, 0, 0]));
await t.save('sledgehammer', { rig, woodAxis: Y, brushed: true });
