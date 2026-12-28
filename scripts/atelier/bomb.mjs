// A 19th-century sapper's cast-iron black-powder hand bomb sized for HandAction's palm socket.
// Ribbed dark-iron casing with equatorial casting flange, threaded bronze fuse neck,
// braided slow-match fuse, and a glowing vermilion ember at the tip.
import { workshop, X, Y, Z } from './workshop.mjs';

const t = workshop();
const { vert, plate, rings, lathe, tube, badge, rod } = t;

const radius = 4.25;
const point = (a, b, r = radius) => [r * Math.sin(a) * Math.cos(b), r * Math.sin(b), r * Math.cos(a) * Math.cos(b)];

// Cast-iron sphere in 6 slightly faceted vertical segments with subtle forged ribs.
for (let seg = 0; seg < 6; seg++) {
  const start = (seg * Math.PI) / 3;
  const rows = Array.from({ length: 19 }, (_, j) => {
    const b = (j / 18 - 0.5) * Math.PI;
    return Array.from({ length: 7 }, (_, i) => {
      const a = start + (i * Math.PI) / 18;
      // Subtle flattened panels and raised equatorial casting seam.
      const eq = Math.exp(-((b * 7.5) ** 2)) * 0.16;
      const rib = Math.cos(i * Math.PI / 3) ** 6 * 0.07;
      return vert(point(a, b, radius + eq + rib));
    });
  });
  for (let i = 0; i < 6; i++) {
    for (let j = 0; j < 18; j++) {
      const p = rows[j];
      const q = rows[j + 1];
      const isBand = j === 8 || j === 9;
      const mat = isBand ? 'steel' : 'iron';
      const shade = isBand ? -0.35 : (seg % 2 ? -0.55 : -0.32);
      if (j === 0) plate([p[i], q[i + 1], q[i]], mat, shade);
      else if (j === 17) plate([p[i], p[i + 1], q[i]], mat, shade);
      else plate([p[i], p[i + 1], q[i + 1], q[i]], mat, shade);
    }
  }
}

// Raised equatorial iron belt & 6 brass/bronze rivets around the belly.
lathe(
  [0, 0, 0],
  Y,
  X,
  [
    [-0.46, radius + 0.02],
    [-0.30, radius + 0.24],
    [0.30, radius + 0.24],
    [0.46, radius + 0.02],
  ],
  24,
  'iron',
  -0.2,
);
for (let i = 0; i < 6; i++) {
  const a = (i * Math.PI) / 3 + Math.PI / 6;
  const cx = (radius + 0.22) * Math.sin(a);
  const cz = (radius + 0.22) * Math.cos(a);
  rod([cx * 0.94, 0, cz * 0.94], [cx * 1.06, 0, cz * 1.06], 0.34, 'bronze', 8, 0.35);
}

// Threaded bronze fuse neck and steel plug collar crowning the bomb (+Y top).
lathe(
  [0, radius - 0.35, 0],
  Y,
  X,
  [
    [0.0, 1.92],
    [0.42, 2.02],
    [0.58, 1.62],
    [1.35, 1.56],
    [1.52, 1.76],
    [1.82, 1.76],
    [1.96, 1.44],
  ],
  14,
  'bronze',
  0.22,
);
lathe(
  [0, radius + 1.48, 0],
  Y,
  X,
  [
    [0.0, 1.44],
    [0.24, 1.18],
    [0.34, 0.56],
  ],
  12,
  'steel',
  0.4,
);
lathe(
  [0, radius + 0.56, 0],
  Y,
  X,
  [
    [0.0, 1.64],
    [0.24, 1.64],
  ],
  14,
  'gold',
  0.45,
);

// Braided tarred hemp slow-match fuse curving out and forward-right.
const fusePath = [
  [0.0, radius + 1.65, 0.0],
  [0.28, radius + 2.55, 0.18],
  [0.95, radius + 3.35, 0.52],
  [1.92, radius + 3.72, 0.78],
  [2.85, radius + 3.46, 0.92],
  [3.48, radius + 2.95, 0.95],
];
tube(fusePath, [0.34, 0.32, 0.30, 0.28, 0.26, 0.22], 'seam', 8, 0.15);

// Diagonal hemp braid wraps along the fuse cord.
for (let i = 1; i < fusePath.length - 1; i++) {
  const p = fusePath[i];
  const n = fusePath[i + 1];
  const mid = [(p[0] + n[0]) * 0.5, (p[1] + n[1]) * 0.5, (p[2] + n[2]) * 0.5];
  rod([mid[0] - 0.18, mid[1] + 0.14, mid[2]], [mid[0] + 0.18, mid[1] - 0.14, mid[2] + 0.08], 0.12, 'ivory', 6, 0.2);
}

// Glowing lit ember tip at the end of the fuse.
const tip = fusePath[fusePath.length - 1];
lathe(
  [tip[0], tip[1], tip[2]],
  [0.7, -0.7, 0.1],
  Y,
  [
    [-0.18, 0.26],
    [0.14, 0.44],
    [0.44, 0.34],
    [0.62, 0.10],
  ],
  10,
  'red',
  2.8,
);

// Small brass Redgate ordnance stamp on one side.
badge(radius + 0.02, 1.4, 0, 0.88, 'gold', false);

await t.save('bomb', { brushed: true });
