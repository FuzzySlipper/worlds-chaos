import { rightSleeve } from './sleeve.mjs';
import { supportGlove } from './support-glove.mjs';
import { unit, X, Y, Z } from './workshop.mjs';

export function paperCartridge(tools, rig) {
  const { pts, lathe, rod, slab } = tools;
  // A rolled paper cartridge with a creased end, two turns of thread and
  // a narrow overlapping fold. Its resting position is inside the stock.
  const paperStart = pts.length;
  lathe(
    [0, 0, 8],
    Z,
    X,
    [
      [0, 0.48],
      [0.31, 0.72],
      [1.58, 0.76],
      [2, 0.65],
      [2.34, 0.73],
      [7.22, 0.75],
      [7.68, 0.57],
      [8, 0.51],
    ],
    12,
    'ivory',
    -0.18,
  );
  for (const z of [9.65, 9.86, 14.63]) rod([0, 0, z], [0, 0, z + 0.11], 0.764, 'wood', 12);
  slab(-0.64, 0.32, 12.28, 0.11, 0.22, 5.75, 'ivory', -1.4);
  slab(0, 0, 16.17, 1.02, 0.39, 0.62, 'ivory', 0.55);
  const paper = rig.pivot('Paper cartridge', [0, 0, 8]);
  for (let i = paperStart; i < pts.length; i++) rig.weights[i] = [paper];
}
export function rifleHands(tools, rig) {
  const { pts, tube, fold, finger, rod } = tools;
  const { pivot } = rig;
  function rigid(start, joint) {
    for (let i = start; i < pts.length; i++) rig.weights[i] = [joint];
  }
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
  const triggerStart = pts.length;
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
  rigid(triggerStart, pivot('Trigger', [0, -3.9, 0.73]));
  supportGlove(tools, rig);
  const start = pts.length,
    lines = [];
  // Each digit's centre line, kept as it is built.
  const digit = (path, radii, ...rest) => {
    lines.push({ path, radii, joints: [] });
    finger(path, radii, ...rest);
  };
  // Grip hand. The thumb hooks over the stock, three fingers below the guard.
  // The fingers stay set in the wrist of the stock. The coat can now turn
  // around that grasp as the right elbow comes across the body.
  const wrist = [6.74, -7.48, -9.7];
  const axis = unit([0.7, -0.34, -0.63]);
  rightSleeve(tools, rig, wrist, axis, Y, 2.65);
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
  const indexStart = pts.length;
  digit(
    [
      [4, -3.1, -3.12],
      [3.58, -3.61, -1.73],
      [3.12, -4.16, -0.18],
      [2.62, -4.57, 1.35],
      [1.74, -4.93, 1.95],
      [0.76, -5.06, 1.95],
      [0.1, -5.12, 1.72],
    ],
    [1.12, 1.06, 1, 0.97, 0.94, 0.87, 0.81],
    'leather',
  );
  const index = pivot('Shooting index', [2.62, -4.57, 1.35]);
  for (let i = indexStart; i < pts.length; i++)
    rig.weights[i] = [0, index, Math.min(1, Math.max(0, (pts[i][2] + 0.18) / 1.53))];
  for (let i = 0; i < 3; i++) {
    const z = -4.02 - 2.26 * i,
      b = -i * 0.53;
    digit(
      [
        [3.64, -5.38 + b, z - 0.1],
        [2.14, -5.9 + b, z - 0.11],
        [0.19, -5.92 + b, z - 0.18],
        [-1.64, -5.13 + b, z - 0.13],
        [-2.7, -4.17 + b, z - 0.02],
        [-2.81, -3.29 + b, z + 0.28],
        [-2.59, -2.97 + b, z + 0.53],
      ],
      [1.07, 1.09, 1.05, 1.03, 1.03, 0.93, 0.87],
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
  digit(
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

  const thumb = pivot('Shooting thumb', [0, -2.54, -7.4]);
  rigid(thumbStart, thumb);
  lines[0].joints = [[index, 3]];
  lines[4].joints = [[thumb, 0]];
  tools.wear(start, { side: 'right', palm: 0, wrist, across: Y, fingers: lines.slice(0, 4), thumb: lines[4] });
}
