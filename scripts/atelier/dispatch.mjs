// Redgate's paired cylinder and brass loading tool. The cartridge head is
// the datum on the chamber face, the bullet pointing down the positive Z axis.
import { ShapeUtils, Vector2 } from 'three';
import { X, Z } from './workshop.mjs';

function circle(x, y, r, n) {
  return Array.from({ length: n }, (_, i) => {
    const a = (i * Math.PI * 2) / n;
    return new Vector2(x + Math.sin(a) * r, y + Math.cos(a) * r);
  });
}
const seats = circle(0, 0, 1.43, 6);

function round(t, x, y, z, fresh) {
  const turn = (profile, material, bias = 0) => t.lathe([x, y, z], Z, X, profile, 12, material, bias);
  turn(
    [
      [-0.134, 0.603],
      [-0.084, 0.658],
      [0.038, 0.658],
      [0.083, 0.55],
      [0.26, 0.53],
      [0.32, 0.574],
      [2.94, 0.57],
      [3, 0.55],
    ],
    'gold',
    0.7,
  );
  turn(
    [
      [-0.144, 0.42],
      [-0.134, 0.46],
    ],
    'bronze',
  );
  turn(
    [
      [-0.16, 0.217],
      [-0.146, 0.24],
    ],
    fresh ? 'gold' : 'iron',
    1.2,
  );
  if (fresh)
    turn(
      [
        [2.97, 0.5],
        [3.29, 0.52],
        [3.72, 0.441],
        [4.01, 0.29],
        [4.09, 0.138],
      ],
      'bronze',
      1.28,
    );
  else
    turn(
      [
        [2.996, 0.492],
        [3.02, 0.505],
      ],
      'black',
    );
}

export function drum(t, rig, hinge, axle) {
  const { plate, vert, pts, lathe, rod } = t;
  const origin = [0, axle, 2.56];
  const cylinder = rig.pivot('Cylinder', origin, hinge);
  let start = pts.length;
  // Annular rims, hollow chambers and a perforated face. Solid bands would
  // cover the bores when the gun is open.
  const rim = circle(0, 0, 2.16, 36);
  const holes = seats.map((p) => circle(p.x, p.y, 0.652, 16));
  const triangles = ShapeUtils.triangulateShape(rim, holes);
  const face = [rim, ...holes].flat().map((p) => vert([p.x, p.y + axle, 2.56]));
  for (const tri of triangles)
    plate(
      tri.reverse().map((i) => face[i]),
      'steel',
      0.05,
    );
  lathe(
    [0, axle, 0],
    Z,
    X,
    [
      [2.56, 2.16],
      [2.74, 2.39],
      [2.84, 2.39],
      [2.88, 2.45],
      [3.0, 2.45],
      [3.04, 2.39],
      [3.22, 2.39],
      [3.23, 2.44],
      [3.31, 2.44],
      [3.32, 2.39],
      [8.24, 2.39],
      [8.27, 2.45],
      [8.36, 2.45],
      [8.4, 2.39],
      [8.58, 2.39],
      [8.71, 2.23],
    ],
    36,
    (i) => ((i > 1 && i < 5) || (i > 9 && i < 13) ? 'gold' : i > 5 && i < 9 ? 'bronze' : 'iron'),
    0,
    0,
    false,
  );
  for (const p of seats) {
    lathe(
      [p.x, axle + p.y, 0],
      Z,
      X,
      [
        [7.56, 0.608],
        [2.63, 0.608],
        [2.56, 0.652],
      ],
      16,
      (i) => (i === 0 ? 'black' : 'iron'),
      0,
      0,
      false,
    );
  }
  for (let i = start; i < pts.length; i++) rig.weights[i] = [cylinder];

  const star = rig.pivot('Extractor', origin, cylinder);
  start = pts.length;
  lathe(
    origin,
    Z,
    X,
    [
      [-0.174, 0.39],
      [-0.12, 0.61],
      [-0.01, 0.65],
      [0.042, 0.34],
      [2.54, 0.32],
    ],
    12,
    'iron',
  );
  lathe(
    origin,
    Z,
    X,
    [
      [-0.19, 0.21],
      [-0.174, 0.26],
    ],
    10,
    'gold',
  );
  for (let i = 0; i < 6; i++) {
    const a = (Math.PI * (i + 0.5)) / 3;
    rod([0, axle, 2.5], [1.43 * Math.sin(a), axle + 1.43 * Math.cos(a), 2.5], 0.095, 'steel', 6, 0.36);
  }
  for (let i = start; i < pts.length; i++) rig.weights[i] = [star];
  // The extractor carries the brass until the reload gives each case
  // its own model-space trajectory.
  const brass = rig.pivot('Chamber contents', origin, star);
  seats.forEach(({ x, y }, i) => {
    const joint = rig.pivot('Case ' + i, [x, y + axle, 2.56], brass);
    start = pts.length;
    round(t, x, y + axle, 2.56, false);
    for (let k = start; k < pts.length; k++) rig.weights[k] = [joint];
  });
  return cylinder;
}

export function speedloader(t, rig) {
  const { lathe, rod, pts } = t;
  const barrel = (profile, material, bias = 0) => lathe([0, 0, 0], Z, X, profile, 24, material, bias);
  // Raised ribs, turned ebony and a brass release collar. The flat against
  // the six rims is at z = -0.16, in the same coordinates as the cartridges.
  const tool = rig.pivot('Loader', [0, 0, 0]);
  let start = pts.length;
  barrel(
    [
      [-10.12, 1.31],
      [-9.89, 1.84],
      [-9.72, 1.93],
      [-8.88, 1.92],
      [-8.7, 1.76],
      [-4.3, 1.88],
      [-2.6, 2.01],
      [-1.99, 2.07],
    ],
    'walnut',
  );
  barrel(
    [
      [-10.16, 1.1],
      [-10.08, 1.38],
      [-9.84, 1.87],
      [-9.63, 2.02],
      [-9.38, 1.92],
    ],
    'gold',
  );
  // A recessed black collar with an inset ivory index mark.
  barrel(
    [
      [-9.32, 1.95],
      [-9.05, 1.96],
    ],
    'black',
  );
  rod([0, 1.92, -9.19], [0, 2.02, -9.19], 0.12, 'ivory');
  barrel(
    [
      [-10.25, 0.59],
      [-10.15, 0.83],
    ],
    'red',
  );
  barrel(
    [
      [-2.8, 1.99],
      [-2.5, 2.24],
      [-1.85, 2.24],
      [-1.8, 2.23],
    ],
    'bronze',
  );
  barrel(
    [
      [-1.98, 2.18],
      [-1.76, 2.36],
      [-0.38, 2.36],
      [-0.16, 2.12],
    ],
    'iron',
  );
  for (const z of [-2.42, -1.67, -0.6])
    barrel(
      [
        [z, 2.24],
        [z + 0.04, 2.41],
        [z + 0.18, 2.41],
        [z + 0.21, 2.29],
      ],
      'gold',
      0.45,
    );
  for (let i = 0; i < 24; i++) {
    const a = (i * Math.PI) / 12;
    const x = Math.sin(a) * 2.34,
      y = Math.cos(a) * 2.34;
    rod([x, y, -1.49], [x, y, -0.68], 0.096, i % 4 === 0 ? 'gold' : 'steel', 7);
  }
  for (let i = start; i < pts.length; i++) rig.weights[i] = [tool];
  const load = rig.pivot('Cartridges', [0, 0, 0]);
  // Each cartridge can leave the loader separately when reserves run low.
  for (const [index, { x, y }] of seats.entries()) {
    const cartridge = rig.pivot('Round ' + index, [x, y, 0], load);
    start = pts.length;
    round(t, x, y, 0, true);
    for (let i = start; i < pts.length; i++) rig.weights[i] = [cartridge];
  }
}
