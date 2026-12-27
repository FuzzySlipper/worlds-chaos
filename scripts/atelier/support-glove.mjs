// The glove shares a rig and sleeve, with a separate fit for each grip.
import { X } from './workshop.mjs';
import { sleeve } from './sleeve.mjs';
import { leather } from './leather.mjs';

export function supportGlove(tools, rig, grip = 'stock') {
  const loading = grip === 'loader';
  const { pts } = tools;
  const { pivot } = rig;
  const palm = pivot('Support palm', [0, -2, 18.18]);
  const cuff = pivot('Support cuff', [-4.55, -14.47, 10.6]);
  const elbow = pivot('Elbow', [-8, -27, 2]);
  // The hinge and the two sleeve sections share the same centre.
  const upper = pivot('Upper sleeve', rig.bones[elbow].centre);
  const fold = pivot('Elbow fold', rig.bones[elbow].centre);
  const wrist = [-2.1, -8.5, 15.2];
  const along = (joint) => rig.bones[joint].centre.map((n, i) => n - wrist[i]);
  const length = Math.hypot(...along(elbow));
  sleeve(tools, wrist, along(elbow), X, 2.35, (i, d) => {
    if (d < 10) {
      rig.weights[i] = [cuff, elbow, Math.max(0, (d - 1) / 9)];
    } else {
      // Preserve a short, firm section between the wrist and elbow.
      const u = Math.min(1, Math.abs(d - length) / 8.5);
      rig.weights[i] = [fold, d < length ? elbow : upper, u * (2 - u)];
    }
  });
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
  // On the loader the thumb grows out of the index side of the palm
  // (+Z in atelier space) and reaches around the end onto the cap.
  const thumb = loading
    ? [
        [-2.54, -6.93, 17.78],
        [-3.36, -5.0, 20.12],
        [-3.06, -3.16, 21.9],
        [-2.15, -1.82, 23.2],
        [-0.46, -1.35, 23.71],
        [1.01, -1.26, 23.64],
      ]
    : [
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
    loading ? [0, -4.4, 18.55] : [0, -4.8, 17.5],
    palm,
    [
      [-2.05, -8.85, 15.4, 3.25, 2.9, 3.39],
      [-1.56, -7.03, 16.68, 3.24, 2.64, 3.87],
      ...(loading
        ? [
            [-0.58, -5.91, 17.88, 3.47, 2.11, 4.48],
            [0.91, -5.57, 18.15, 2.35, 1.6, 4.52],
            [-2.26, -5.38, 19.43, 2.15, 2.09, 2.43],
          ]
        : [
            [-0.48, -5.82, 17.92, 3.57, 2.2, 4.65],
            [0.81, -5.35, 18.01, 2.39, 1.7, 4.53],
            [-2.48, -5.49, 15.72, 2.01, 2.37, 2.29],
          ]),
    ],
    digits,
    loading ? 17.55 : 15.6,
  );
  for (let i = skin; i < pts.length; i++) {
    const [, y] = pts[i];
    if (y < -7.38) rig.weights[i] = [palm, cuff, Math.min(1, (-7.38 - y) / 2.77)];
  }
}
