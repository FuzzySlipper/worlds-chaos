// Redgate dispatch revolver. Distances are relative to the centre of the grip.
import { supportGlove } from './support-glove.mjs';
import { drum, speedloader } from './dispatch.mjs';
import { workshop, skeleton, X, Y, Z } from './workshop.mjs';
import { gauntlet } from './glove.mjs';
const t = workshop();
const { rod, lathe, slab, ribbon, badge, tube, plate, vert, save } = t;
const rig = skeleton();
const hinge = rig.pivot('Hinge', [0, 4.97, 10.02]);
function bind(start, joint) {
  for (let i = start; i < t.pts.length; i++) rig.weights[i] = [joint];
}
const axle = 7.96;
const bore = 9.39;
const turned = (y, profile, finish, n = 12, bias = 0) => lathe([0, y, 0], Z, X, profile, n, finish, bias);
function bezel(y, z, length, r, finish, n = 12, bias = 0) {
  const w = Math.min(0.075, length * 0.3);
  turned(
    y,
    [
      [z, r - w],
      [z + w, r],
      [z + length - w, r],
      [z + length, r - w],
    ],
    finish,
    n,
    bias,
  );
}
// A curved walnut bird's-head butt. The brass back strap follows the grip.
const outline = [
  [-7.3, 1.61, 2.13, 0, 4.82],
  [-6.71, 1.95, 2.6, 0, 4.65],
  [-5.85, 2.11, 2.66, 0, 4.11],
  [-4.6, 2.0, 2.4, 0, 2.66],
  [-3, 1.91, 2.24, 0, 1.53],
  [-0.3, 1.7, 2.11, 0, 0.28],
  [2.13, 1.77, 2.12, 0, -0.69],
  [4.1, 1.88, 2.25, 0, -1.24],
  [5.77, 1.71, 2.48, 0, -1.75],
  [6.65, 1.2, 1.94, 0, -2.29],
];
lathe([0, 0, 0], Y, X, outline, 16, 'walnut');
lathe(
  [0, 0, 0],
  Y,
  X,
  [
    [-7.55, 1.4, 1.92, 0, 4.84],
    [-7.4, 1.82, 2.36, 0, 4.79],
    [-6.98, 2.04, 2.64, 0, 4.69],
    [-6.76, 1.98, 2.68, 0, 4.63],
  ],
  16,
  'gold',
);
tube(
  outline.slice(1).map(([y, , r, , off]) => [0, y, -off - r + 0.12]),
  0.36,
  'bronze',
);
for (const side of [-1, 1]) {
  badge(side * 1.93, -5.83, -4.13, 0.82, 'bronze', false);
  badge(side * 2.08, -5.83, -4.13, 0.55, 'ivory', false);
  badge(side * 2.22, -5.83, -4.13, 0.24, 'iron');
}
// The lower spine and recoil shield stay in the shooting hand.
ribbon(
  -1.51,
  1.51,
  [
    [-1.12, 6.39],
    [-0.51, 8.42],
    [0.75, 9.02],
    [2.17, 8.43],
    [2.36, 5.96],
    [2, 4.3],
    [0.66, 3.53],
    [-0.68, 4.47],
  ],
  'bronze',
);
ribbon(
  -1.76,
  1.76,
  [
    [0.36, 5.47],
    [9.92, 5.47],
    [10.54, 5.18],
    [10.57, 4.72],
    [6.68, 4.46],
    [1.86, 4.11],
    [0.93, 4.48],
  ],
  'gold',
);
turned(
  axle,
  [
    [0.17, 1.24],
    [0.78, 2.19],
    [1.92, 2.57],
    [2.32, 2.53],
  ],
  'gold',
  20,
);
slab(0, 10.48, 1.49, 1.06, 0.31, 1.61, 'iron');
bezel(axle, 2.2, 0.19, 2.55, 'bronze', 20, -0.4);
// Hinge, and release lever just ahead of the right thumb.
for (const side of [-1, 1]) {
  badge(side * 1.71, 4.97, 10.02, 0.81, 'bronze', false);
  badge(side * 1.76, 4.97, 10.02, 0.65, 'gold', false);
  badge(side * 1.87, 4.97, 10.02, 0.43, 'iron');
}
let start = t.pts.length;
tube(
  [
    [-1.76, 7.45, 1.13],
    [-2.14, 6.72, 0.73],
    [-2.24, 6.16, 0.12],
  ],
  0.235,
  'bronze',
);
badge(-2.18, 6.03, 0.1, 0.72, 'steel', false);
for (let j = -2; j <= 2; j++) rod([-2.53, 6.02 + j * 0.197, -0.34], [-2.54, 6.02 + j * 0.197, 0.6], 0.057, 'gold');
bind(start, rig.pivot('Catch', [-1.76, 7.45, 1.13]));
start = t.pts.length;
rod([-1.71, 4.97, 10.02], [1.71, 4.97, 10.02], 0.78, 'iron', 16);
ribbon(
  -1.3,
  1.3,
  [
    [8.88, 4.94],
    [9.47, 9.84],
    [10.24, 10.32],
    [12, 10.27],
    [12.64, 9.48],
    [12.28, 5.51],
  ],
  'bronze',
);
slab(0, 10.56, 6.32, 1.05, 0.23, 8.19, 'steel', 0.54);
bind(start, hinge);
// Fluted cylinder, alternating steel flats and blackened scallops.
const cylinder = drum(t, rig, hinge, axle);
start = t.pts.length;
bezel(axle, 8.64, 0.32, 2.3, 'steel', 30);
for (let i = 0; i < 6; i++) {
  const a = (i * Math.PI) / 3;
  const radial = (r, z, turn = 0) => [r * Math.sin(a + turn), axle + r * Math.cos(a + turn), z];
  const flute = (b, z) => radial(2.4, z, b);
  // Recessed panels have a rounded heel and a worn bright edge.
  const frame = [
    [-0.14, 7.98],
    [-0.14, 5.34],
    [-0.09, 4.86],
    [0, 4.7],
    [0.09, 4.86],
    [0.14, 5.34],
    [0.14, 7.98],
  ];
  plate(
    frame.map(([b, z]) => vert(radial(2.46, z, b))),
    'black',
  );
  tube(
    frame.map(([b, z]) => flute(b, z)),
    0.071,
    'steel',
    5,
    0.52,
  );
  // One small brass lozenge makes the chamber advance readable even at rest.
  if (i === 5) {
    plate(
      [radial(2.49, 5.55), radial(2.49, 6.17, -0.09), radial(2.49, 6.79), radial(2.49, 6.17, 0.09)].map((p) => vert(p)),
      'gold',
      1.1,
    );
  }
  rod(radial(2.28, 3.94), radial(2.48, 3.94), 0.19, 'gold', 8, 0.55);
  for (let j of [-1, 1]) rod(radial(2.36, 3.91, j * 0.14), radial(2.41, 3.91, j * 0.14), 0.099, 'bronze', 6);
}
bind(start, cylinder);
start = t.pts.length;
// A long octagonal rib above the blued barrel, with a smaller lever below.
turned(
  bore,
  [
    [10.32, 1.25],
    [11.8, 1.24],
    [14.3, 1.17],
    [25.4, 0.97],
    [26.12, 1.06],
    [26.53, 0.98],
  ],
  'steel',
  8,
  -0.18,
);
slab(0, 10.42, 18.09, 0.58, 0.31, 15.67, 'iron');
slab(0, 10.58, 18.09, 0.15, 0.039, 15.5, 'gold', 0.55);
for (const [z, r, w] of [
  [12.32, 1.29, 0.48],
  [13.1, 1.24, 0.15],
  [23.94, 1.08, 0.13],
  [24.4, 1.08, 0.25],
  [25.94, 1.12, 0.3],
])
  bezel(bore, z, w, r, 'gold', 8);
bezel(bore, 26.29, 0.26, 1.075, 'iron', 12);
turned(
  7.18,
  [
    [10.61, 0.69],
    [11.56, 0.76],
    [13.46, 0.59],
    [23.5, 0.43],
    [24, 0.42],
  ],
  'iron',
);
bezel(7.18, 12.85, 0.45, 0.81, 'gold');
ribbon(
  -0.39,
  0.39,
  [
    [22.39, 8.91],
    [23.69, 8.91],
    [23.91, 7.08],
    [22.52, 6.79],
  ],
  'bronze',
);
bezel(7.18, 23.77, 0.5, 0.6, 'steel');
for (let j of [-1, 1]) {
  tube(
    [
      [j * 1.19, 9.36, 13.28],
      [j * 1.08, 9.38, 16.55],
      [j * 0.96, 9.4, 23.88],
    ],
    0.052,
    'bronze',
    6,
    1,
  );

  // The cross pin sits inside a bevelled brass rosette.
  badge(j * 1.305, 7.68, 10.86, 1.02, 'gold', false);
  badge(j * 1.46, 7.68, 10.86, 0.76, 'bronze', false);
  badge(j * 1.58, 7.68, 10.86, 0.45, 'iron');
  for (let k = 0; k < 8; k++) {
    const a = (k * Math.PI) / 4;
    const y = 7.68 + 0.84 * Math.cos(a),
      z = 10.86 + 0.84 * Math.sin(a);
    rod([j * 1.42, y, z], [j * 1.49, y, z], 0.08, 'ivory', 6, 0.81);
  }
  tube(
    [
      [j * 1.345, 9.55, 9.63],
      [j * 1.35, 9.8, 10.54],
      [j * 1.35, 9.8, 11.8],
      [j * 1.35, 9.4, 12.24],
    ],
    0.068,
    'gold',
    6,
    0.87,
  );
  bind(start, hinge);
  badge(j * 1.75, 5.15, 3.63, 0.344, 'iron');
  badge(j * 1.75, 5.21, 8.85, 0.26, 'steel');
  tube(
    [
      [j * 1.765, 4.48, 2.32],
      [j * 1.765, 4.53, 6.6],
      [j * 1.765, 4.89, 10.8],
    ],
    0.048,
    'bronze',
    6,
    -1.24,
  );
  // Curled brass fillets on the cheeks of the receiver.
  for (let angle of [-1, 1]) {
    const p = [];
    for (let i = 0; i <= 16; i++) {
      const r = 0.55 - 0.023 * i,
        a = i * 0.36;
      p.push([1.782 * j, 5.18 + r * 0.85 * Math.sin(a), 6.2 + angle * (0.76 - r * Math.cos(a))]);
    }
    tube(p, 0.065, 'bronze', 6, -0.7);
  }
  start = t.pts.length;
}
// Cocking spur and rear notch under a bright barleycorn foresight.
start = t.pts.length;
ribbon(
  -0.43,
  0.43,
  [
    [1.66, 7.01],
    [-1.39, 6.87],
    [-1.86, 8.85],
    [-1.79, 9.52],
    [-1.03, 10.19],
    [0.64, 10.22],
    [0.39, 8.44],
  ],
  'steel',
  -0.54,
);
tube(
  [
    [-0.01, 8.82, -1.18],
    [-0.01, 9.06, -1.95],
    [-0.01, 9.41, -3.12],
    [-0.01, 9.79, -3.87],
  ],
  [0.57, 0.37, 0.34, 0.43],
  'iron',
);
for (let j = 0; j < 6; j++)
  rod(
    [-0.48, 9.7 + 0.091 * j, -2.78 - 0.213 * j],
    [0.48, 9.7 + 0.091 * j, -2.78 - 0.213 * j],
    0.104,
    j === 5 ? 'gold' : 'steel',
    6,
    0.6,
  );
for (const side of [-1, 1]) {
  badge(side * 0.45, 8.91, -1.08, 0.47, 'gold', false);
  badge(side * 0.62, 8.91, -1.08, 0.24, 'iron', false);
}
bind(start, rig.pivot('Hammer', [0, 6.53, 0.31]));
for (let j of [-1, 1]) {
  badge(j * 1.46, 6.53, 0.31, 0.584, 'iron');
  slab(j * 0.562, 10.79, 1.26, 0.626, 0.548, 0.47, 'iron', -0.57);
  slab(j * 0.562, 11.08, 1.26, 0.612, 0.063, 0.44, 'gold');
  rod([j * 0.56, 10.76, 1.02], [j * 0.56, 10.76, 0.944], 0.091, 'ivory', 7, 1);
}
start = t.pts.length;
slab(0, 10.68, 25.18, 0.26, 0.63, 0.93, 'steel');
slab(0, 10.995, 25.18, 0.253, 0.211, 0.5, 'red', 1.6);
bind(start, hinge);
tube(
  [
    [0, 4.61, 3.28],
    [0, 2.51, 2.99],
    [0, 1.29, 3.53],
    [0, 0.82, 4.43],
    [0, 0.88, 6.1],
    [0, 1.39, 7.42],
    [0, 2.23, 7.81],
    [0, 4.62, 7.75],
  ],
  0.21,
  'gold',
);
start = t.pts.length;
tube(
  [
    [0, 4.8, 5.89],
    [0, 3.68, 5.38],
    [0, 2.86, 5.43],
    [0, 2.47, 6.18],
  ],
  [0.31, 0.22, 0.16, 0.1],
  'iron',
);
bind(start, rig.pivot('Trigger', [0, 4.8, 5.89]));
gauntlet(t, 'pistol', rig);
await save('pistol', { rig, woodAxis: Y, brushed: true });

const offhand = workshop(),
  support = skeleton();
supportGlove(offhand, support, 'loader');
speedloader(offhand, support);
await offhand.save('loader', { rig: support, brushed: true });
