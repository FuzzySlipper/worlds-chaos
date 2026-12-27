// Dimensions in centimetres from the breech. +Z points toward the muzzle.
import { paperCartridge, rifleHands } from './longarm.mjs';
import { swordBayonet } from './bayonet.mjs';
import { workshop, skeleton, writeRamps, X, Y, Z } from './workshop.mjs';
const tools = workshop();
const { vert, plate, rings, lathe, rod, slab, ribbon, tube, badge, band, pts, save } = tools;
const rig = skeleton();
const { pivot } = rig;
function rigid(start, joint) {
  for (let i = start; i < pts.length; i++) rig.weights[i] = [joint];
}
const { PI, cos, sin } = Math;
const blend = (a, b, t) => a + (b - a) * t;
// Walnut furniture with a raised comb and a channel underneath the barrel.
const stock = [
  [-37, 2.74, -1.65, -12],
  [-25, 2.6, -0.76, -9.8],
  [-18, 2.46, -0.41, -8],
  [-14, 2.27, -0.32, -7.4],
  [-12, 2.17, 0.02, -6.4],
  [-9, 1.91, 0.38, -5.33],
  [-7, 1.83, 0.2, -4.89],
  [-5, 1.82, 0.12, -4.52],
  [-3, 2.03, 0.24, -4.31],
  [-1.3, 2.23, 0.36, -4.21],
  [1, 2.31, 0.28, -4.15],
  [7.5, 2.28, 0.2, -3.95],
  [10, 2.16, 0.13, -3.75],
  [13, 2.05, 0.08, -3.72],
  [21, 1.98, 0.06, -3.49],
  [26, 1.88, 0.03, -3.2],
  [38, 1.7, 0, -2.85],
  [48, 1.56, 0.035, -2.52],
  [51, 1.56, 0.035, -2.47],
  [51.5, 1.32, -0.2, -2.27],
];
const section = [
  [0, 1],
  [0.57, 1],
  [0.84, 0.97],
  [0.98, 0.89],
  [1, 0.72],
  [1, 0.43],
  [0.9, 0.23],
  [0.68, 0.088],
  [0.39, 0.025],
  [0, 0],
  [-0.39, 0.025],
  [-0.68, 0.088],
  [-0.9, 0.23],
  [-1, 0.43],
  [-1, 0.72],
  [-0.98, 0.89],
  [-0.84, 0.97],
  [-0.57, 1],
];
rings(
  stock.map(([z, w, top, bottom]) => section.map(([x, y]) => vert([x * w, blend(bottom, top, y), z]))),
  'walnut',
);
// The heel turns into view during the stock strike. Wrap a brass shoe
// around the walnut, with a dark bedding line and a polished outer lip.
function heel(z, width, top, bottom) {
  return section.map(([x, y]) => vert([x * width, blend(bottom, top, y), z]));
}
rings([heel(-36.68, 2.755, -1.61, -12.02), heel(-37.09, 2.78, -1.6, -12.04)], 'iron');
rings([heel(-36.91, 2.8, -1.58, -12.07), heel(-37.73, 2.8, -1.58, -12.07)], 'bronze', 0.5);
rings(
  [heel(-37.63, 2.82, -1.55, -12.09), heel(-37.96, 2.77, -1.59, -12.03), heel(-38.12, 2.51, -1.84, -11.79)],
  'gold',
  0.85,
);
for (const y of [-3.53, -9.98]) {
  rod([0, y, -38.1], [0, y, -38.2], 0.43, 'steel', 12);
  rod([-0.3, y - 0.09, -38.2], [0.3, y + 0.09, -38.2], 0.068, 'iron');
}
for (const side of [-1, 1]) {
  badge(side * 2.64, -6.95, -33.53, 1.36, 'bronze', false);
  badge(side * 2.76, -6.95, -33.53, 0.89, 'gold');
}
lathe(
  [0, 0, 0],
  Z,
  X,
  [
    [-1.4, 1.61],
    [-1.27, 1.79],
    [-0.8, 1.79],
    [-0.24, 1.92],
    [4, 1.92],
    [7.3, 1.82],
    [8.3, 1.68],
    [19, 1.65],
    [19.3, 1.58],
    [26.5, 1.5],
  ],
  8,
  'steel',
);
lathe(
  [0, 0, 0],
  Z,
  X,
  [
    [26.46, 1.39],
    [41, 1.28],
    [54.5, 1.18],
    [55.5, 1.26],
    [56.3, 1.28],
    [56.42, 1.2],
  ],
  16,
  'steel',
);
// The muzzle turns toward the eye during the reload. Leave a dark recess
// inside the bright cut edge for the paper and rod to disappear into.
lathe(
  [0, 0, 56.42],
  Z,
  X,
  [
    [0, 1.2],
    [0.055, 1.17],
    [0.055, 0.95],
    [0.01, 0.9],
  ],
  16,
  'steel',
  0.8,
  PI / 16,
  false,
);
rod([0, 0, 56.4], [0, 0, 56.435], 0.91, 'black', 16, -4);

// The iron rod rests under the stock. The two brass ferrules stay on the
// rifle when the flared head and shaft slide out as one piece.
for (const z of [46.8, 50.8]) {
  rod([0, -2.1, z], [0, -2.1, z + 0.72], 0.54, 'bronze', 10);
  rod([0, -2.1, z + 0.72], [0, -2.1, z + 0.88], 0.56, 'gold', 10);
}
const rodStart = pts.length;
rod([0, -2.1, 5.8], [0, -2.1, 53.4], 0.295, 'steel', 10, 0.35);
rod([0, -2.1, 5.8], [0, -2.1, 6.64], 0.352, 'bronze', 10);
rod([0, -2.1, 53.3], [0, -2.1, 54.57], 0.34, 'iron', 12, 0.6, 0.71);
rod([0, -2.1, 54.57], [0, -2.1, 54.8], 0.71, 'gold', 12, 1);
rigid(rodStart, pivot('Ramrod', [0, -2.1, 5.8]));

paperCartridge(tools, rig);
for (const [z, w, r, m, n] of [
  [-0.85, 0.31, 1.94, 'gold', 8],
  [0.04, 0.12, 1.97, 'bronze', 8],
  [2.8, 0.18, 1.97, 'gold', 8],
  [3.2, 0.12, 1.97, 'gold', 8],
  [7.2, 0.55, 1.95, 'iron', 8],
  [7.85, 0.16, 1.85, 'bronze', 8],
  [17.4, 0.17, 1.74, 'bronze', 8],
  [18.1, 0.44, 1.75, 'iron', 8],
  [26, 0.62, 1.55, 'bronze', 12],
  [53.5, 0.44, 1.31, 'gold', 16],
  [55.34, 0.2, 1.32, 'iron', 16],
])
  band(z, w, r, m, n);
for (const [z, w, r, lo] of [
  [12.5, 1.18, 2.13, -3.91],
  [27, 1.4, 1.95, -3.3],
  [45.8, 1.2, 1.68, -2.77],
  [50.3, 1.24, 1.63, -2.69],
]) {
  const loop = [
    [0, r * 0.89],
    [0.43, 0.87 * r],
    [0.92, 0.46 * r],
    [1, 0],
    [1, lo * 0.55],
    [0.88, lo * 0.8],
    [0.53, lo * 0.95],
    [0, lo],
    [-0.53, lo * 0.95],
    [-0.88, lo * 0.8],
    [-1, lo * 0.55],
    [-1, 0],
    [-0.92, 0.46 * r],
    [-0.43, 0.87 * r],
  ];
  rings(
    [
      [0, 0.98],
      [0.095, 1.04],
      [w - 0.095, 1.04],
      [w, 0.98],
    ].map(([a, s]) => loop.map(([x, y]) => vert([r * x * s, y * s, z + a]))),
    z === 27 ? 'iron' : 'gold',
  );
  badge(-r * 1.026, -1, z + w / 2, 0.27, 'iron');
}
// Top rib, brass strip, leaf sight, raised red-tipped foresight.
slab(0, 1.44, 36.5, 0.34, 0.13, 33, 'iron');
slab(0, 1.5, 36.5, 0.1, 0.04, 33, 'bronze', 0.5);
slab(0, 1.82, 5.3, 1.33, 0.21, 2.3, 'iron');
slab(0, 1.956, 5.3, 1.08, 0.11, 1.7, 'bronze');
slab(0, 2.09, 4.65, 1.88, 0.32, 0.46, 'steel');
for (const h of [-1, 1]) {
  slab(h * 0.59, 2.45, 4.65, 0.7, 0.61, 0.42, 'iron', -0.9);
  slab(h * 0.59, 2.756, 4.65, 0.68, 0.035, 0.38, 'gold', 0.6);
  rod([h * 0.51, 2.48, 4.43], [h * 0.51, 2.48, 4.37], 0.105, 'ivory', 8, 1.1);
}
slab(0, 1.42, 52, 0.87, 0.42, 1.8, 'iron');
slab(0, 2.02, 52, 0.31, 0.98, 0.74, 'iron');
slab(0, 2.58, 52, 0.41, 0.27, 0.68, 'red', 1.32);
// Breech face, tang and compass rose.
slab(0, 0.29, -3.37, 1.12, 0.25, 4.98, 'iron');
rod([0, 0.38, -5.78], [0, 0.43, -5.78], 0.54, 'gold', 12);
for (const z of [-5.65, -2.83]) {
  rod([0, 0.4, z], [0, 0.49, z], 0.34, 'bronze', 12);
  rod([0, 0.48, z], [0, 0.54, z], 0.252, 'iron', 10);
  rod([-0.18, 0.54, z - 0.1], [0.18, 0.54, z + 0.1], 0.06, 'black');
}
for (const side of [-1, 1]) {
  rod([side * 0.71, 0.96, -1.44], [side * 0.71, 0.96, -1.5], 0.21, 'gold', 10, 1);
  rod([side * 0.32, 0.43, -4.82], [side * 0.32, 0.43, -3.52], 0.032, 'gold', 6);
}
rod([0, 0.94, -1.41], [0, 0.94, -1.5], 0.347, 'bronze', 10);
rod([0, 0.94, -1.49], [0, 0.94, -1.55], 0.262, 'red', 8);
for (let i = 0; i < 8; i++) {
  let a = (i * PI) / 4;
  const arrow = [
    [-0.12, 0],
    [0, i % 2 ? 0.56 : 0.82],
    [0.12, 0],
    [0, -0.07],
  ];
  plate(
    arrow.map(([x, z]) => vert([x * cos(a) + z * sin(a), 1.788, 1.61 + z * cos(a) - x * sin(a)])),
    'gold',
    1,
  );
}
rod([0, 1.78, 1.61], [0, 1.805, 1.61], 0.16, 'red', 10, 1);
// Lockplate and bolster on the near side.
const lock = [
  [-2.64, -1.6],
  [-1.36, -0.64],
  [0.1, -0.23],
  [3, -0.3],
  [5, 0.07],
  [6.45, -0.52],
  [7.58, -0.9],
  [8.41, -1.35],
  [8.5, -1.92],
  [7.55, -2.34],
  [4, -2.66],
  [1.1, -2.65],
  [-0.75, -2.28],
];
ribbon(-2.08, -2.39, lock, 'black');
ribbon(
  -2.37,
  -2.48,
  lock.map(([z, y]) => [3 + (z - 3) * 0.967, -1.42 + (y + 1.42) * 0.9]),
  'gold',
);
ribbon(
  -2.46,
  -2.53,
  lock.map(([z, y]) => [3 + (z - 3) * 0.91, -1.42 + (y + 1.42) * 0.75]),
  'bronze',
  -0.6,
);
for (const z of [-0.69, 6.78]) badge(-2.55, -1.47, z, 0.35, 'steel');
for (let j = 0; j < 3; j++) badge(-2.5, -1.28, 4.11 + j * 0.64, j === 1 ? 0.315 : 0.154, 'gold', false);
rod([-1.2, 0.38, 5.0], [-2.75, 0.38, 5.0], 0.68, 'steel', 12);
rod([-2.33, 0.76, 5], [-2.33, 1.12, 5], 0.53, 'bronze', 10);
rod([-2.33, 1.12, 5], [-2.33, 1.21, 5], 0.47, 'iron', 10);
// A bright collar rides with the exposed pin. The dark socket stays put.
const pinStart = pts.length;
rod([-2.33, 0.94, 5], [-2.33, 1.83, 5], 0.275, 'steel', 10, 1);
rod([-2.33, 1.71, 5], [-2.33, 1.89, 5], 0.425, 'gold', 12, 1);
const pin = pivot('Firing pin', [-2.33, 1.97, 5]);
rigid(pinStart, pin);
const capStart = pts.length;
rod([-2.33, 1.41, 5], [-2.33, 1.87, 5], 0.5, 'bronze', 12, 1.25, 0.55);
rod([-2.33, 1.87, 5], [-2.33, 1.97, 5], 0.55, 'gold', 12, 1.62, 0.46);
rigid(capStart, pivot('Copper cap', [-2.33, 1.97, 5], pin));
// High swept hammer. Thick forged spine with facet planes and inset cheek.
badge(-2.57, -1.23, 1.5, 1.12, 'iron', false);
badge(-3.82, -1.16, 1.5, 0.77, 'bronze', false);
badge(-3.96, -1.16, 1.5, 0.48, 'steel');
const hammerStart = pts.length;
const neck = [
  [-2.92, -1.08, 1.54],
  [-2.97, -0.41, 1.5],
  [-2.95, 0.42, 1.05],
  [-2.9, 1.14, 0.38],
  [-2.82, 2.15, 0.04],
  [-2.7, 3.12, 0.4],
  [-2.56, 3.62, 1.32],
  [-2.5, 3.54, 2.03],
  [-2.45, 3.16, 2.86],
];
tube(neck, [0.95, 0.79, 0.56, 0.49, 0.5, 0.58, 0.75, 0.72, 0.58], 'steel', 9);
badge(-3.06, 3.6, 1.43, 0.49, 'gold', false);
badge(-3.22, 3.6, 1.43, 0.27, 'iron');
rod([-2.52, 3.45, 2.44], [-2.34, 2.74, 3.48], 0.64, 'iron', 10, 0, 0.75);
rod([-2.35, 2.83, 3.37], [-2.33, 2.63, 3.62], 0.8, 'bronze', 10);
rod([-2.34, 2.63, 3.62], [-2.31, 2.55, 3.75], 0.74, 'iron', 10);
tube(
  [
    [-2.59, 3.8, 1.3],
    [-2.62, 4.35, 0.83],
    [-2.67, 4.65, 0.18],
    [-2.74, 4.78, -0.63],
    [-2.76, 5.09, -1.19],
  ],
  [0.53, 0.37, 0.26, 0.32, 0.36],
  'iron',
  9,
);
for (let i = 0; i < 5; i++)
  rod(
    [-3.13, 4.91 + i * 0.082, 0.1 - i * 0.27],
    [-2.23, 4.91 + i * 0.082, 0.1 - i * 0.27],
    0.1,
    i === 4 ? 'gold' : 'steel',
    6,
    0.3,
  );
rigid(hammerStart, pivot('Hammer', [-2.92, -1.16, 1.5]));
rifleHands(tools, rig);
// A pair of scrolls on the lock and a brass wire inlay.
for (const side of [-1, 1]) {
  tube(
    [
      [side * 1.99, -0.24, 14.02],
      [side * 2.02, -0.27, 17.65],
      [side * 1.953, -0.28, 20.72],
      [side * 1.88, -0.29, 26.92],
    ],
    0.054,
    'gold',
    6,
  );
  rod([side * 0.59, 1.29, 27.99], [side * 0.48, 1.21, 46], 0.07, 'gold', 6, 1);
}
for (let j = 0; j < 2; j++) {
  let path = [];
  for (let i = 0; i < 12; i++) {
    const t = i * 0.49,
      r = 0.5 - i * 0.034;
    path.push([-2.552, -0.98 + (j ? -0.83 : 0) + r * sin(t) * (j ? 1 : -1), 3.41 + cos(t) * r]);
  }
  tube(path, 0.072, 'gold', 6, 1.22);
}
for (let i = 0; i < 4; i++)
  rod([-0.78 + 0.39 * i, 0.34, -1.435], [-0.65 + 0.39 * i, 0.57, -1.435], 0.049, 'gold', 6, 0.7);

swordBayonet(tools, rig);
await writeRamps();
await save('carbine', { rig });
