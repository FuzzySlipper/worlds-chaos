// The same fitted left glove for the carbine fore-end and the loader.
// Its grasp centre points down the long axis of either object.
import { X } from './workshop.mjs';
import { leather } from './leather.mjs';

export function supportGlove(tools, rig) {
  const { fold, rod, pts } = tools;
  const { pivot } = rig;
  const palm = pivot('Support palm', [0, -2, 18.18]);
  const cuff = pivot('Support cuff', [-4.55, -14.47, 10.6]);
  const elbow = pivot('Sleeve end', [-8, -27, 2]);
  const F = [0.1, -0.61, 0.81];
  const sleeve = fold(
    [
      [-12, -38, -6, 6.44, 6.44],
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
  // Put the loose fabric on the forearm. Keep the cuff itself with the wrist.
  const sleeveEnd = pts.length;
  for (const row of sleeve) {
    const height = row.reduce((sum, i) => sum + pts[i][1], 0) / row.length;
    const mix = Math.min(1, Math.max(0, (-height - 14.47) / (27 - 14.47)));
    for (const i of row) rig.weights[i] = [cuff, elbow, mix];
  }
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

  // The band sits on the forearm. The round heel of the palm covers
  // its open end as the wrist turns.
  for (let i = sleeveEnd; i < pts.length; i++) rig.weights[i] = [cuff];
  const digits = [];
  for (let j = 0; j < 4; j++) {
    const z = 14.88 + 2.2 * j;
    const h = [-0.92, 0.03, 0.46, 0.15][j];
    const path = [
      [1.09, -6.45 + 0.13 * j, z - 0.56],
      [2.68, -5.43 + 0.12 * j, z - 0.22],
      [3.52, -3.67, z],
      [3.53, -1.64 + h * 0.56, z + 0.14],
      [2.85, -0.22 + h, z + 0.28],
      [2.19, 0.28 + h, z + 0.36],
    ];

    const r = j === 0 ? 0.865 : j === 3 ? 0.94 : 1;
    const base = pivot('Finger ' + j, path[1], palm);
    const middle = pivot('Knuckle ' + j, path[3], base);
    const tip = pivot('Tip ' + j, path[4], middle);
    digits.push({
      path,
      radii: [1.27, 1.13, 0.99, 1.01, 0.92, 0.83].map((v) => v * r),
      joints: [
        [base, 1],
        [middle, 3],
        [tip, 4.2],
      ],
    });
  }
  const thumb = [
    [-2.81, -6.56, 15.3],
    [-3.53, -5.14, 14.98],
    [-3.4, -3.84, 15.72],
    [-3.1, -2.4, 17.19],
    [-2.98, -1.8, 18.39],
    [-2.76, -1.43, 19.77],
  ];
  const base = pivot('Support thumb', thumb[1], palm);
  const end = pivot('Thumb tip', thumb[3], base);
  digits.push({
    path: thumb,
    radii: [1.55, 1.44, 1.26, 1.07, 0.976, 0.91],
    joints: [
      [base, 1],
      [end, 3.1],
    ],
  });
  const skin = pts.length;
  leather(
    tools,
    rig,
    [0, -4.8, 17.5],
    palm,
    [
      [-2.05, -8.85, 15.4, 3.25, 2.9, 3.39],
      [-1.56, -7.03, 16.68, 3.24, 2.64, 3.87],
      [-0.48, -5.82, 17.92, 3.57, 2.2, 4.65],
      [0.81, -5.35, 18.01, 2.39, 1.7, 4.53],
      [-2.48, -5.49, 15.72, 2.01, 2.37, 2.29],
    ],
    digits,
  );
  for (let i = skin; i < pts.length; i++) {
    const [, y] = pts[i];
    if (y < -7.38) rig.weights[i] = [palm, cuff, Math.min(1, (-7.38 - y) / 2.77)];
  }
}
