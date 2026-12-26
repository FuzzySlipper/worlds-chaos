// Dimensions in centimetres from the breech. +Z points toward the muzzle.
import { io, model, primitive, linear, output, attribute } from './glb.mjs';
import sharp from 'sharp';
import { Matrix4 } from 'three';
import { weld } from '@gltf-transform/functions';
const { PI, cos, sin, abs, sqrt, max, min } = Math,
  TAU = 2 * PI;
const add = (a, b) => [a[0] + b[0], a[1] + b[1], a[2] + b[2]],
  sub = (a, b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]],
  mul = (a, s) => [a[0] * s, a[1] * s, a[2] * s],
  cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]],
  dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2],
  unit = (a) => mul(a, 1 / (sqrt(dot(a, a)) || 1));
const blend = (a, b, t) => a + (b - a) * t;
const X = [1, 0, 0],
  Y = [0, 1, 0],
  Z = [0, 0, 1];
const pts = [],
  tris = [];
function vert(p) {
  pts.push(p);
  return pts.length - 1;
}
function face(a, b, c, m, s = 0) {
  const u = sub(pts[b], pts[a]),
    v = sub(pts[c], pts[a]),
    n = unit(cross(u, v));
  if (dot(n, n) > 0.1) tris.push({ a, b, c, m, s, n });
}
function plate(a, m, s = 0) {
  for (let j = 1; j < a.length - 1; j++) face(a[0], a[j], a[j + 1], m, s);
}
function join(a, b, m, s = 0) {
  for (let i = 0; i < a.length; i++) {
    let j = (i + 1) % a.length;
    const k = typeof m === 'function' ? m(i) : m;
    face(a[i], b[i], a[j], k, s);
    face(b[i], b[j], a[j], k, s);
  }
}
function rings(rs, m, s = 0) {
  const center = (row) => mul(row.map((i) => pts[i]).reduce(add), 1 / row.length);
  const start = center(rs[0]),
    end = center(rs.at(-1));
  if (dot(cross(sub(pts[rs[0][0]], start), sub(pts[rs[0][1]], start)), sub(end, start)) > 0)
    for (const row of rs) row.reverse();
  plate(rs[0], typeof m === 'function' ? m(0) : m, s);
  for (let j = 1; j < rs.length; j++) join(rs[j - 1], rs[j], m, s);
  plate(rs.at(-1).slice().reverse(), typeof m === 'function' ? m(0) : m, s);
}
function lathe(o, d, U, profile, n, m, s = 0, angle = PI / n) {
  const V = unit(cross(d, U));
  rings(
    profile.map(([z, rx, ry = rx, x = 0, y = 0]) =>
      Array.from({ length: n }, (_, i) => {
        let a = angle + (i * TAU) / n;
        return vert(add(add(o, mul(d, z)), add(mul(U, x + rx * cos(a)), mul(V, y + ry * sin(a)))));
      }),
    ),
    m,
    s,
  );
}
function rod(a, b, r, m, n = 10, s = 0, t = r) {
  const d = unit(sub(b, a)),
    u = unit(cross(d, abs(d[0]) > 0.94 ? Y : X));
  lathe(
    a,
    d,
    u,
    [
      [0, r],
      [dot(sub(b, a), d), t],
    ],
    n,
    m,
    s,
  );
}
function slab(x, y, z, w, h, l, m, s = 0) {
  rings(
    [z - l / 2, z + l / 2].map((c) =>
      [
        [-1, -1],
        [-1, 1],
        [1, 1],
        [1, -1],
      ].map(([a, b]) => vert([x + (a * w) / 2, y + (b * h) / 2, c])),
    ),
    m,
    s,
  );
}
function ribbon(x1, x2, outline, m, s = 0) {
  rings(
    [x1, x2].map((x) => outline.map(([z, y]) => vert([x, y, z]))),
    m,
    s,
  );
}
function tube(path, r, m, n = 9, s = 0) {
  let U = X;
  const sections = path.map((p, j) => {
    const d = unit(sub(path[min(j + 1, path.length - 1)], path[max(j - 1, 0)]));
    let V = unit(cross(d, U));
    U = unit(cross(V, d));
    let rad = Array.isArray(r) ? r[j] : r;
    return Array.from({ length: n }, (_, i) => {
      const a = (i * TAU) / n;
      return vert(add(p, add(mul(U, rad * cos(a)), mul(V, rad * sin(a)))));
    });
  });
  rings(sections, m, s);
}
function badge(x, y, z, r, m, slot = true) {
  const h = x < 0 ? -1 : 1;
  lathe(
    [x, y, z],
    [h, 0, 0],
    Y,
    [
      [0, r],
      [0.09, r],
      [0.14, r * 0.77],
    ],
    12,
    m,
    0.4,
  );
  if (slot)
    rod(
      [x + h * 0.14, y - 0.24 * r, z - 0.65 * r],
      [x + h * 0.14, y + 0.24 * r, z + 0.65 * r],
      min(0.075, r * 0.13),
      'black',
      6,
      -1,
    );
}

function band(z, w, r, m = 'gold', n = 12, s = 0) {
  const b = min(w * 0.24, 0.085);
  lathe(
    [0, 0, z],
    Z,
    X,
    [
      [0, r - 0.095],
      [b, r],
      [w - b, r],
      [w, r - 0.095],
    ],
    n,
    m,
    s,
  );
}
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
// Top rib, brass strip, leaf sight, raised ivory foresight.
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
rod([-2.33, 0.76, 5], [-2.33, 1.22, 5], 0.49, 'bronze', 10);
rod([-2.33, 1.22, 5], [-2.33, 1.69, 5], 0.287, 'gold', 10, 1);
// High swept hammer. Thick forged spine with facet planes and inset cheek.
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
badge(-2.57, -1.23, 1.5, 1.12, 'iron', false);
badge(-3.82, -1.16, 1.5, 0.77, 'bronze', false);
badge(-3.96, -1.16, 1.5, 0.48, 'steel');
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
// Trigger guard.
tube(
  [
    [0, -3.64, 5],
    [0, -4.55, 3.8],
    [0, -6, 3.27],
    [0, -6.59, 2.18],
    [0, -6.68, 0],
    [0, -6.18, -1.96],
    [0, -5.23, -2.53],
    [0, -4.36, -3.25],
    [0, -4.51, -5.5],
  ],
  0.27,
  'bronze',
  9,
);
tube(
  [
    [0, -3.9, 0.73],
    [0, -4.93, 0.45],
    [0, -5.58, 0.91],
    [0, -5.7, 1.41],
  ],
  [0.28, 0.22, 0.19, 0.1],
  'iron',
);
// Leather gauntlets. Each ring follows the previous ring's local cross section.
function fold(sections, axis, other, m, s = 0, n = 12) {
  const U = unit(axis),
    V = unit(other);
  rings(
    sections.map(([x, y, z, r, b = r]) =>
      Array.from({ length: n }, (_, i) => {
        const t = (TAU * (i + 0.5)) / n;
        return vert(add([x, y, z], add(mul(U, r * cos(t)), mul(V, b * sin(t)))));
      }),
    ),
    m,
    s,
  );
}
const finger = (p, r, m = 'leather', s = 0) => {
  const v0 = unit(sub(p[1], p[0])),
    v1 = unit(sub(p.at(-1), p.at(-2))),
    r0 = r[0],
    r1 = r.at(-1);
  tube(
    [sub(p[0], mul(v0, r0 * 0.57)), ...p, add(p.at(-1), mul(v1, r1 * 0.54)), add(p.at(-1), mul(v1, r1 * 0.74))],
    [r0 * 0.52, ...r, r1 * 0.79, r1 * 0.47],
    m,
    10,
    s,
  );
};
// Support hand and cuff.
const F = [0.1, -0.61, 0.81];
fold(
  [
    [-8, -27, 2, 6.2, 6.2],
    [-6, -20, 7.4, 6.8, 6.1],
    [-5.9, -18.1, 8.4, 5.65, 5.71],
    [-5.7, -17.8, 9, 6.11, 5.84],
    [-5.3, -16.4, 9.2, 5.29, 5.35],
    [-4.9, -15.25, 9.93, 5.16, 5.46],
    [-4.55, -14.47, 10.6, 5.67, 5.3],
    [-4.04, -13.74, 11.06, 4.7, 4.38],
    [-3.62, -12, 12.4, 4.4, 4.21],
  ],
  X,
  F,
  'cloth',
  -0.36,
);
fold(
  [
    [-4.48, -14.3, 10.42, 5.16, 5.03],
    [-4.36, -13.7, 10.89, 5.52, 5.24],
    [-2.75, -9.78, 14.07, 4.25, 3.82],
    [-2.64, -9.55, 14.18, 4, 3.7],
  ],
  X,
  F,
  'cloth',
  0.18,
);
fold(
  [
    [-3.12, -10.93, 13.28, 4.72, 4.25],
    [-3.05, -10.84, 13.37, 4.77, 4.25],
    [-2.91, -10.47, 13.64, 4.69, 4.08],
  ],
  X,
  F,
  'red',
  0.24,
);
fold(
  [
    [-2.89, -10.43, 13.66, 4.69, 4.1],
    [-2.84, -10.27, 13.76, 4.62, 4.08],
  ],
  X,
  F,
  'gold',
);
fold(
  [
    [-3.05, -10.59, 13.64, 3.72, 3.43],
    [-2.7, -9.27, 14.18, 4.04, 3.76],
    [-2.02, -8.43, 15.36, 3.8, 3.3],
    [-1.57, -7.82, 15.83, 3.51, 3.09],
  ],
  X,
  F,
  'seam',
  -0.1,
);
fold(
  [
    [-2.59, -9.5, 14.18, 4.22, 3.94],
    [-2.5, -9.21, 14.39, 4.22, 3.89],
    [-2.16, -8.51, 15.17, 3.95, 3.68],
  ],
  X,
  F,
  'wood',
);
rod([-4.7, -7.47, 12.87], [-4.8, -7.38, 12.59], 0.5, 'bronze', 10);
rod([-4.8, -7.37, 12.59], [-4.84, -7.33, 12.51], 0.33, 'gold', 10);
fold(
  [
    [-2.2, -8.97, 15.18, 3.54, 3.25],
    [-1.9, -7.84, 15.98, 3.67, 3.8],
    [-1.08, -6.72, 17.14, 4.03, 4.48],
    [-0.43, -5.37, 17.84, 4.09, 4.6],
    [-0.26, -4.37, 18.26, 3.78, 4.4],
    [-0.22, -3.5, 18.3, 2.62, 3.98],
  ],
  X,
  [0, -0.21, 0.97],
  'leather',
  -0.8,
);
for (let j = 0; j < 4; j++) {
  const z = 14.88 + 2.2 * j,
    h = j === 3 ? 0.2 : j === 0 ? -0.94 : 0;
  finger(
    [
      [1.09, -6.45 + 0.13 * j, z - 0.56],
      [2.68, -5.23 + 0.08 * j, z - 0.22],
      [3.53, -3.67, z],
      [3.47, -1.64 + h, z + 0.14],
      [2.89, -0.22 + h, z + 0.28],
      [2.3, 0.24 + h, z + 0.36],
    ],
    [1.05, 1.14, 1.11, 1.07, 1.02, 0.97],
    'leather',
    -0.16,
  );
}
finger(
  [
    [-3.14, -6.88, 14.64],
    [-3.77, -5.14, 14.78],
    [-3.57, -3.84, 15.56],
    [-3.24, -2.4, 17.15],
    [-3.1, -1.8, 18.36],
    [-2.92, -1.43, 19.77],
  ],
  [1.84, 1.93, 1.61, 1.28, 1.17, 1.1],
  'leather',
  0.2,
);
finger(
  [
    [-4.39, -5.87, 14.14],
    [-4.6, -5.06, 14.3],
    [-4.37, -4.35, 14.69],
  ],
  [0.54, 0.44, 0.27],
  'leather',
  0.38,
);
tube(
  [
    [-4.59, -5.85, 13.89],
    [-4.21, -4.05, 14.2],
    [-3.54, -2.89, 14.86],
    [-3.1, -2, 15.61],
    [-2.82, -1.15, 16.79],
    [-2.55, -0.65, 18.53],
    [-2.36, -0.6, 19.83],
  ],
  0.098,
  'seam',
  6,
  0.54,
);
tube(
  [
    [-4.5, -2.68, 17.35],
    [-4.38, -2.09, 16.96],
    [-4.06, -1.49, 16.73],
    [-3.52, -1.28, 16.61],
  ],
  0.082,
  'seam',
  6,
  -1,
);
for (let i = 0; i < 5; i++)
  rod(
    [-4.85 + 0.15 * i, -6.09 + 0.38 * i, 13.89 + 0.16 * i],
    [-4.73 + 0.15 * i, -5.88 + 0.38 * i, 13.98 + 0.16 * i],
    0.052,
    'ivory',
    5,
    -1.47,
  );
for (let i = 0; i < 5; i++) {
  const j = i + 0.41;
  rod(
    [-4.93 + j * 0.216, -4.8 + j * 0.64, 14.02 + j * 0.51],
    [-4.79 + j * 0.216, -4.49 + j * 0.64, 14.27 + j * 0.51],
    0.064,
    'bronze',
    6,
    0.3,
  );
}
for (let i = 0; i < 3; i++) {
  const k = i * 0.36;
  tube(
    [
      [-4.91, -6.72 + k, 14.63],
      [-5, -6.25 + k, 15.24],
      [-4.73, -5.86 + k, 15.53],
    ],
    0.079,
    'seam',
    6,
    -0.77,
  );
}
// Grip hand. The thumb hooks over the stock, three fingers below the guard.
fold(
  [
    [14, -11, -16, 5.8],
    [10.6, -9.57, -12, 5.81],
    [7.92, -8.36, -10.05, 4.57],
  ],
  Y,
  [0.64, 0, -0.78],
  'cloth',
  -0.8,
);
fold(
  [
    [10.6, -8.7, -11.96, 4.16],
    [8.4, -7.66, -10.75, 4.03],
    [7.7, -7.4, -10.28, 4.1],
    [5.76, -6.23, -9.5, 3.58],
  ],
  Y,
  [0.64, 0, -0.78],
  'seam',
  -0.1,
);
fold(
  [
    [7.41, -7.81, -10.41, 3.78, 3.4],
    [5.39, -5.78, -8.67, 4.35, 3.63],
    [3.98, -4.82, -7.34, 4.35, 3.41],
    [3.12, -3.5, -5.44, 3.52, 2.11],
    [3.16, -3.41, -3.43, 2.66, 1.41],
  ],
  X,
  Y,
  'leather',
  -0.61,
);
finger(
  [
    [4, -3.1, -3.12],
    [3.58, -3.61, -1.73],
    [3.24, -3.46, 0.64],
    [2.62, -3.09, 2.84],
    [2.35, -2.81, 4.31],
  ],
  [1.21, 1.15, 1.09, 1, 0.91],
  'leather',
);
for (let i = 0; i < 3; i++) {
  const z = -4.02 - 2.26 * i,
    b = -i * 0.53;
  finger(
    [
      [3.64, -5.38 + b, z - 0.1],
      [2.14, -5.9 + b, z - 0.11],
      [0.19, -5.92 + b, z - 0.18],
      [-1.64, -5.13 + b, z - 0.13],
      [-2.7, -4.17 + b, z - 0.02],
      [-2.81, -3.29 + b, z + 0.28],
      [-2.59, -2.97 + b, z + 0.53],
    ],
    [1.15, 1.18, 1.14, 1.12, 1.12, 1.01, 0.94],
    'leather',
    -0.15 * i,
  );
  tube(
    [
      [-3.81, -4.37 + b, z],
      [-3.74, -4.64 + b, z - 0.27],
      [-3.55, -4.95 + b, z - 0.51],
    ],
    0.071,
    'seam',
    6,
    0.26,
  );
}

const thumbStart = pts.length;
finger(
  [
    [4.3, -1.4, -9.71],
    [2.82, 0.14, -9.22],
    [1.42, 0.81, -8.75],
    [0.1, 0.94, -8.48],
    [-1.32, 0.91, -7.95],
    [-2.68, 0.05, -7.13],
    [-2.91, -0.51, -5.92],
    [-2.77, -0.78, -4.36],
  ],
  [1.93, 1.66, 1.34, 1.23, 1.32, 1.3, 1.1, 1.01],
  'leather',
  0.04,
);
tube(
  [
    [1.61, 2.04, -9.1],
    [0.32, 2.1, -8.8],
    [-1.08, 2.052, -8.39],
    [-2.23, 1.67, -7.83],
    [-3.15, 1.05, -7.06],
    [-3.46, 0.32, -5.68],
    [-3.54, -0.06, -4.39],
    [-3.25, -0.19, -3.9],
  ],
  0.099,
  'seam',
  7,
  1.9,
);
for (let i = 0; i < 3; i++) {
  let j = 0.23 * i;
  tube(
    [
      [-3.97 + j * 0.44, -0.06 + j, -6.84 - j],
      [-3.71 + j * 0.44, 0.6 + j * 0.79, -6.63 - j],
      [-3.05 + j * 0.6, 1.13 + j * 0.65, -6.57 - j],
      [-2.32 + j * 0.8, 1.22 + j * 0.5, -6.84 - j],
    ],
    0.07,
    'seam',
    6,
    i === 1 ? -0.8 : 1,
  );
}
for (let i = 0; i < 4; i++) {
  rod(
    [-3.91 + 0.013 * i, -0.84 - 0.03 * i, -6.19 + 0.47 * i],
    [-3.954 + 0.013 * i, -0.83 - 0.03 * i, -5.92 + 0.47 * i],
    0.055,
    'bronze',
    6,
    0.65,
  );
}

const thumbEnd = pts.length;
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
// Keep ornament, checkering, inlay and finish local to each part. The wood
// coordinates follow the full length of the stock under the moving light.
const palettes = {
  steel: '151520 1c1d29 282933 323441 404653 555e6a 6e7c87 95a3a7 bec3bd e4dec8 fff0d0',
  iron: '16131a 201c23 26262f 363542 3e4550 525868 717880 89919a aeaead d9d3ba fbf0d9',
  gold: '2b1816 46271d 5d3a27 765030 986538 b18448 c79756 ddb569 f1cf8f ffe7a7 fff4d2',
  bronze: '281917 35211b 53301f 694126 885633 a6733a c6924e d8a464 f2c881 ffdba1 fff0b4',
  walnut: '21151a 2d1b1b 41231c 552b21 643424 7c4129 904d2d a85f35 b47442 d9985c f0bf81',
  wood: '211318 2a181a 351c19 46231d 52291f 673021 7e4025 99542f b8723d e39a5a fdc979',
  leather: '16141b 20191e 2d2224 342728 42322e 54413a 6a5141 85694f a1825c c29b6e dabc90',
  cloth: '151a21 212730 293338 314245 3f5252 506460 61786b 809071 9da57a b9bf91 d7c493',
  seam: '1d161c 291c20 302023 3e2c29 4a362d 5a4134 775437 946a45 b67b59 c99965 e6c796',
  ivory: '4d3a2a 766047 958160 b39d72 cbb480 d7c895 ebdca7 fce4b2 ffebca fff7d3 fff6d7',
  red: '280e1a 401423 621f26 842825 9e3229 c3462d da582e e07938 e88e58 fdbe7f ffebab',
  black: '120f16 171219 1c181f 201b21 292429 302b2d 433735 5b4a3d 735944 9c8668 ae9f79',
};
const lut = Buffer.from(Object.values(palettes).join('').replaceAll(' ', ''), 'hex');
await sharp(lut, { raw: { width: 11, height: Object.keys(palettes).length, channels: 3 } })
  .png()
  .toFile(output + 'carbine-ramps.png');
const { doc, mesh } = model('Redgate carbine');
// A fixed, two-handed grip with a separate thumb joint. It rolls around
// the wrist of the stock as the butt seats against the shoulder.
const grip = doc.createNode('Hold');
const thumb = doc.createNode('Shooting thumb').setTranslation([0, -0.0254, 0.074]);
grip.addChild(thumb);
const binding = [...new Matrix4().elements, ...new Matrix4().makeTranslation(0, 0.0254, -0.074).elements];
const skin = doc
  .createSkin()
  .addJoint(grip)
  .addJoint(thumb)
  .setSkeleton(grip)
  .setInverseBindMatrices(attribute(doc, 'MAT4', new Float32Array(binding)));
doc.getRoot().listScenes()[0].listChildren()[0].setSkin(skin);
doc.getRoot().listScenes()[0].addChild(grip);
const sums = pts.map(() => [0, 0, 0]);
for (const { a, b, c, n } of tris) for (const i of [a, b, c]) sums[i] = add(sums[i], n);
for (const [slot, ramp] of Object.entries(palettes)) {
  const paint = linear('#' + ramp.split(' ')[5]);
  const positions = [],
    normals = [],
    uv = [],
    colors = [],
    joints = [],
    weights = [];
  for (const { a, b, c, m, n, s } of tris) {
    if (m !== slot) continue;
    // Reflect Z into the Engine camera's -Z and reverse winding.
    for (const i of [a, c, b]) {
      const [x, y, z] = pts[i];
      positions.push(0.01 * x, 0.01 * y, -0.01 * z);
      const supple = slot === 'leather' || slot === 'cloth' || slot === 'seam';
      const norm = supple ? unit(add(mul(n, 0.28), mul(unit(sums[i]), 0.72))) : n;
      normals.push(norm[0], norm[1], -norm[2]);
      colors.push(...paint.map((v) => Math.min(1, v * 1.18 ** s)));
      uv.push(z, supple || slot === 'walnut' || slot === 'wood' ? y - 0.48 * x : s);
      joints.push(i >= thumbStart && i < thumbEnd ? 1 : 0, 0, 0, 0);
      weights.push(1, 0, 0, 0);
    }
  }
  primitive(doc, mesh, doc.createMaterial(slot).setDoubleSided(true), {
    positions,
    normals,
    uv,
    colors,
    joints,
    weights,
  });
}
// Index the shared corners while preserving the normal splits along engraved edges.
await doc.transform(weld());
await io.write(output + 'carbine.glb', doc);
