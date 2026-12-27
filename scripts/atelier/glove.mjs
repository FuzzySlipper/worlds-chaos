// The same right gauntlet in three holds. The thumb and trigger finger take
// different paths round a raked pistol stock and a nearly vertical shaft.
import { leather } from './leather.mjs';
import { X, Y, add, mul, unit, cross } from './workshop.mjs';

export function gauntlet(tools, hold, rig) {
  const { finger, fold, rod, tube, lathe } = tools;
  const pistol = hold === 'pistol',
    sword = hold === 'sword';
  const size = hold === 'pickaxe' ? 1.06 : sword ? 0.94 : 1;
  const grip = ([x, y, z]) => [x * size, y, z * size + (pistol ? 0.35 * y : 0)];
  const digits = [];
  const digit = (p, r, name) => {
    const path = p.map(grip);
    if (!pistol) return finger(path, r);
    const joints = name ? [[rig.pivot(name, path[1]), 1]] : undefined;
    digits.push({ path, radii: r, joints });
  };
  const crease = (p, w = 0.063, dye = 'seam') => tube(p.map(grip), w, dye, 6);
  // Roll the palm over the back of the handle. Keep the knuckles to
  // the outside of the guard, with an overlapping pad at the thumb root.
  if (!pistol)
    fold(
      [
        [2.25, -1.7, -5.47, 2.92, 3.27],
        [2.38, -0.62, -4.62, 3.26, 3.94],
        [2.15, 0.1, -3.42, 3.17, 4.64],
        [2.66, 0.06, -1.54, 2.45, 4.81],
        [3.14, -0.21, 0.28, 1.92, 4.47],
        [3.25, -0.35, 1.51, 1.14, 3.55],
      ].map(([x, y, z, w, h]) => [...grip([x, y, z]), w, h]),
      X,
      Y,
      'leather',
    );
  for (let i = pistol ? 1 : 0; i < 4; i++) {
    const y = 3.28 - 2.12 * i,
      slender = i === 3 ? 0.88 : 1;
    const p = [
      [3.8, y - 0.31, -0.65],
      [3.95, y + 0.06, 1.09],
      [3.17, y + 0.26, 2.54],
      [1.21, y + 0.1, 3.31],
      [-0.67, y - 0.08, 3.17],
      [-2.14, y - 0.23, 2.19],
      [pistol ? -2.76 : -2.57, y - 0.27, pistol ? 0.69 : 0.6],
    ];
    digit(
      p,
      [1.13, 1.19, 1.12, 1.1, 1.06, 1.01, 0.96].map((r) => r * slender * (pistol ? 0.928 : 1)),
    );
    if (pistol) continue;
    crease(
      [
        [-3.48, y - 0.14, 0.77],
        [-3.41, y - 0.06, 1.44],
        [-3.09, y + 0.03, 2.18],
        [-2.67, y + 0.17, 2.67],
      ],
      0.067,
    );
    crease(
      [
        [-3.5, y - 0.47, 1.61],
        [-3.38, y - 0.07, 1.78],
        [-3.12, y + 0.34, 1.92],
      ],
      0.055,
    );
    crease(
      [
        [3.25, y + 0.93, 1.11],
        [2.94, y + 1, 2.67],
        [2.25, y + 0.77, 3.55],
      ],
      0.077,
    );
  }
  if (pistol) {
    digit(
      [
        [3.82, 2.64, -0.47],
        [3.54, 3.12, 1.55],
        [3.18, 3.69, 3.31],
        [2.33, 4.01, 5.4],
        [1.88, 4.31, 7.16],
      ],
      [1.11, 1.05, 1.0, 0.95, 0.864],
      'Dispatch index',
    );
    digit(
      [
        [1.64, 1.18, -4.85],
        [0.11, 1.31, -4.06],
        [-1.82, 1.6, -2.73],
        [-2.78, 2.88, -1.64],
        [-2.93, 3.79, -0.61],
        [-2.48, 4.39, 0.94],
      ],
      [1.58, 1.48, 1.249, 1.1, 0.983, 0.88],
      'Dispatch thumb',
    );
    leather(
      tools,
      rig,
      [0.6, 0, 1],
      0,
      [
        [2.29, -1.66, -4.9, 2.94, 3.5, 2.89],
        [2.21, 0.12, -3.42, 2.99, 4.17, 2.43],
        [3.09, 0.04, -1.51, 2.14, 4.43, 2.64],
        [3.54, -0.18, 0.13, 1.49, 4.16, 2.11],
        [0.11, 1.42, -3.68, 2.06, 1.78, 1.56],
      ],
      digits,
      21,
    );
  } else {
    digit(
      [
        [1.8, 1.27, -4.41],
        [0.16, 1.43, -3.93],
        [-1.53, 1.74, -3.42],
        [-2.73, 2.25, -2.21],
        [-3.32, 2.51, -0.72],
        [-3.56, 2.69, 0.81],
        [-3.39, 2.54, 2.09],
      ],
      [1.85, 1.91, 1.7, 1.5, 1.35, 1.19, 1.09],
    );
    crease(
      [
        [-1.86, 2.9, -4.44],
        [-3.35, 3.12, -3.18],
        [-4.13, 3.29, -1.7],
        [-4.36, 3.21, 0.15],
        [-4.22, 3.25, 1.62],
        [-3.8, 3.29, 2.33],
      ],
      0.085,
    );
  }
  const back = -1.73;
  if (!pistol)
    for (let i = 0; i < 3; i++) {
      const x = back + 0.62 * i;
      crease(
        [
          [x - 1.35, 1.0, -3.32],
          [x - 1.0, 1.4, -3.96],
          [x - 0.11, 1.7, -4.83],
        ],
        0.063,
      );
    }
  // Cuff falls toward the elbow. A separate roll of dark leather meets
  // the wool, with a brass stud and a double row of saddle stitching.
  const wrist = grip([2.14, -1.84, -4.1]);
  const axis = unit(sword ? [0.37, -0.92, -0.21] : pistol ? [0.42, -0.48, -0.87] : [0.31, -0.66, -0.67]);
  const outside = unit(cross(axis, Y)),
    top = unit(cross(axis, outside));
  const cuff = (profile, m) => lathe(wrist, axis, outside, profile, 16, m);
  cuff(
    [
      [-1, 3.72, 4.11],
      [0.5, 3.88, 4.09],
      [2.11, 3.61, 3.84],
      [3.2, 3.95, 4.02],
      [4.56, 3.81, 4.1],
      [5.83, 4.6, 4.43],
      [6.48, 4.8, 4.59],
    ],
    'leather',
  );
  cuff(
    [
      [2.42, 3.94, 4.11],
      [2.66, 4.21, 4.25],
      [4.3, 4.22, 4.45],
      [4.48, 4, 4.2],
    ],
    'seam',
  );
  cuff(
    [
      [4.9, 4.66, 4.48],
      [5.16, 4.91, 4.81],
      [5.59, 4.87, 4.61],
    ],
    'ivory',
  );
  cuff(
    [
      [5.37, 4.98],
      [5.69, 5.29],
      [7.01, 5.04],
      [9.11, 5.29],
      [9.76, 5.57],
      [10.5, 5.05],
      [11.51, 5.92],
      [12.3, 6.13],
      [13, 5.44],
      [15.11, 6.51],
      [18.95, 6.2],
      [21.3, 6.8],
      [27.4, 7.3],
      [35.2, 7.21],
    ],
    'cloth',
  );
  cuff(
    [
      [5.69, 5.33],
      [6.31, 5.25],
    ],
    'red',
  );
  cuff(
    [
      [6.3, 5.28],
      [6.49, 5.24],
    ],
    'gold',
  );
  cuff(
    [
      [8.87, 5.35],
      [9.16, 5.41],
    ],
    'bronze',
  );
  function radial(a) {
    return add(mul(outside, Math.cos(a)), mul(top, Math.sin(a)));
  }
  function point(a, y, r) {
    return add(add(wrist, mul(axis, y)), mul(radial(a), r));
  }
  for (let h of [3.02, 4.01])
    for (let i = 0; i < 30; i++) rod(point(i * 0.21, h, 4.33), point(i * 0.21 + 0.104, h, 4.33), 0.06, 'wood', 5);
  for (const a of [2.23, 3.01, 4.0]) {
    rod(point(a, 3.52, 4.05), point(a, 3.52, 4.51), 0.47, 'bronze', 10);
    rod(point(a, 3.52, 4.49), point(a, 3.52, 4.61), 0.28, 'gold', 9, 0.37);
  }
}
