// The latch origin is the pivot on the face of the iron backplate.
// The hand grasps the vertical spindle 12.3 cm below it.
import { workshop, X, Y, Z } from './workshop.mjs';
const { lathe, rod, tube, vert, plate, save } = workshop();
const disc = (z1, z2, r1, r2, mat) =>
  lathe(
    [0, 0, 0],
    Z,
    X,
    [
      [z1, r1],
      [z2, r2],
    ],
    16,
    mat,
  );
disc(-0.5, 0.46, 6.14, 5.83, 'iron');
disc(0.46, 0.87, 5.6, 5.24, 'bronze');
disc(0.87, 1.29, 4.92, 4.54, 'iron');
for (let i = 0; i < 8; i++) {
  const a = (i * Math.PI) / 4;
  const x = 4.07 * Math.sin(a),
    y = 4.07 * Math.cos(a);
  rod([x, y, 1.2], [x, y, 1.51], 0.35, 'gold', 8);
}
disc(1.27, 2.11, 3.42, 2.39, 'gold');
disc(2.11, 8.4, 1.94, 1.52, 'steel');
disc(7.76, 8.27, 2.09, 2.09, 'gold');
disc(8.22, 10.68, 2.84, 2.94, 'bronze');
disc(10.68, 11.04, 2.94, 2.57, 'gold');
disc(11.04, 11.12, 2.44, 2.37, 'iron');
for (let i = 0; i < 8; i++) {
  const a = (i * Math.PI) / 4;
  const point = (u, v) => vert([u * Math.sin(a) + v * Math.cos(a), u * Math.cos(a) - v * Math.sin(a), 11.15]);
  plate([point(0.33, -0.38), point(i % 2 ? 1.44 : 2.13, 0), point(0.33, 0.38)], 'gold', 0.83);
}
disc(11.13, 11.57, 0.74, 0.54, 'bronze');
lathe(
  [0, 0, 9.4],
  Y,
  X,
  [
    [-18.41, 1.91],
    [-17.2, 2.34],
    [-16.45, 1.98],
    [-12, 1.85],
    [-7.62, 1.79],
    [-3.8, 2.01],
    [-2.1, 1.96],
    [-1.42, 1.64],
  ],
  14,
  'walnut',
);
for (const y of [-16.6, -4.2]) {
  for (const [a, b, r, k] of [
    [-0.75, -0.39, 2.18, 'wood'],
    [-0.39, 0.1, 2.22, 'gold'],
    [0.1, 0.35, 2.16, 'bronze'],
  ])
    lathe(
      [0, y, 9.4],
      Y,
      X,
      [
        [a, r],
        [b, r],
      ],
      14,
      k,
    );
}
tube(
  [
    [0, -17.52, 9.4],
    [0, -19.74, 9.35],
    [0, -21.54, 8.22],
    [0, -22.65, 6.27],
    [0, -22, 4.44],
    [0, -20.58, 4.21],
  ],
  [2.01, 1.73, 1.38, 1.21, 0.89, 0.69],
  'bronze',
  12,
);
await save('latch', { woodAxis: Y });
