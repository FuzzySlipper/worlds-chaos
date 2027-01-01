// The two field pieces share a lock, a paper roll and the brass priming flask.
// Coordinates run from the breech toward the muzzle, in workshop centimetres.
import { workshop, skeleton, X, Y, Z } from './workshop.mjs';
import { paperCartridge, rifleHands } from './longarm.mjs';
import { gauntlet } from './glove.mjs';
import { swordBayonet } from './bayonet.mjs';
import { supportGlove } from './support-glove.mjs';
import { ShapeUtils, Vector2 } from 'three';

const { sin, cos, PI } = Math;
function bind(t, rig, start, name, pivot) {
  const joint = rig.pivot(name, pivot);
  for (let i = start; i < t.pts.length; i++) rig.weights[i] = [joint];
}

function sun(t, x, y, z, r, trim) {
  const d = Math.sign(x);
  t.badge(x, y, z, r, trim, false);
  t.badge(x + d * 0.125, y, z, r * 0.81, 'iron', false);
  for (let i = 0; i < 8; i++) {
    const a = (i * PI) / 4;
    const point = (u, v) =>
      t.vert([x + d * 0.282, y + r * (u * cos(a) - v * sin(a)), z + r * (u * sin(a) + v * cos(a))]);
    t.plate([point(0.16, 0.105), point(i % 2 ? 0.49 : 0.71, 0), point(0.16, -0.105)], i % 2 ? trim : 'ivory', 1);
  }
  t.badge(x + d * 0.28, y, z, 0.26 * r, 'red', false);
}

function lock(t, rig, trim) {
  // The S neck and the return on the steel both have concave contours.
  // Cut the faces to shape so their hollows stay open in silhouette.
  function forged(front, back, profile, finish, bias) {
    const face = profile.map(([z, y]) => t.vert([front, y, z]));
    const rear = profile.map(([z, y]) => t.vert([back, y, z]));
    for (const triangle of ShapeUtils.triangulateShape(
      profile.map(([z, y]) => new Vector2(z, y)),
      [],
    )) {
      t.plate(
        triangle.map((i) => face[i]),
        finish,
        bias,
      );
      t.plate(
        triangle.reverse().map((i) => rear[i]),
        finish,
        bias,
      );
    }
    t.rings([face, rear], 'steel', 0.66, false);
  }
  const { ribbon, rod, badge, slab, tube, lathe, pts, vert, plate } = t;
  // The near lockplate follows the lower edge of the walnut.
  const shape = [
    [-4.12, -1.73],
    [-1.25, -0.26],
    [1.48, 0.3],
    [5, 0.16],
    [8.23, 0.18],
    [10.72, -0.54],
    [11.23, -1.24],
    [10.31, -2.09],
    [7.25, -2.72],
    [1.27, -3.1],
    [-1.7, -2.64],
  ];
  const inset = (s) => shape.map(([z, y]) => [3.4 + (z - 3.4) * s, -1.34 + (y + 1.34) * s]);
  ribbon(-1.69, -2.26, shape, 'black');
  ribbon(-2.25, -2.4, inset(0.972), 'gold', 0.72);
  ribbon(-2.39, -2.46, inset(0.866), 'iron', -1.31);
  sun(t, -2.48, -1.21, 3.67, 0.94, 'gold');
  for (const end of [-1, 1]) {
    const path = [];
    for (let i = 0; i < 14; i++) {
      const a = i * 0.33,
        r = 0.61 - i * 0.036;
      path.push([-2.53, -1.38 + r * Math.sin(a), 3.69 + end * (1.62 - r * Math.cos(a))]);
    }
    tube(path, 0.06, 'gold', 6, 0.8);
  }
  ribbon(1.71, 2.28, inset(0.948), trim);
  for (const s of [-1, 1]) {
    badge(s * 2.44, -1.22, 9.85, 0.39, 'iron');
    badge(s * 2.36, -1.57, -1.56, 0.36, 'bronze');
    tube(
      [
        [s * 2.44, -1.95, 2.3],
        [s * 2.46, -2.26, 3.35],
        [s * 2.46, -2.21, 4.45],
        [s * 2.46, -1.65, 5.51],
      ],
      0.062,
      trim,
      6,
      0.8,
    );
  }
  sun(t, 2.3, -1.24, 2.04, 1.3, trim);
  // A bowl with a rolled lip, dark well and vent. The lid belongs to the frizzen.
  lathe(
    [-2.83, 0, 6.25],
    Y,
    X,
    [
      [-0.62, 0.37, 0.51],
      [-0.23, 0.84, 1.28],
      [0.28, 1.09, 1.51],
      [0.47, 1.1, 1.54],
    ],
    14,
    'bronze',
    0.4,
  );
  lathe(
    [-2.83, 0, 6.25],
    Y,
    X,
    [
      [0.37, 1.11, 1.55],
      [0.52, 1.15, 1.58],
      [0.56, 1.04, 1.46],
    ],
    14,
    'gold',
    0.75,
  );
  slab(-2.84, 0.56, 6.25, 1.5, 0.07, 2.33, 'black');
  badge(-2.38, 0.61, 6.18, 0.24, 'black', false);
  // The tail of the steel rides over the bright spring as it flips up.
  tube(
    [
      [-2.72, -1.76, 7.23],
      [-2.75, -1.77, 9.48],
      [-2.75, -1.3, 10.56],
      [-2.75, -0.88, 10.48],
      [-2.75, -0.81, 9.51],
      [-2.75, -0.52, 8.44],
    ],
    [0.18, 0.14, 0.13, 0.16, 0.17, 0.27],
    'iron',
    9,
    0.84,
  );
  rod([-2.02, 0.35, 7.62], [-3.97, 0.35, 7.62], 0.432, 'steel');
  badge(-3.9, 0.35, 7.62, 0.365, trim);

  // Steel striking face curved along the sweep of the flint.
  const start = pts.length;
  const cheek = [
    [5.02, 0.61],
    [7.16, 0.49],
    [7.58, -0.12],
    [8.61, -0.26],
    [8.83, 0.14],
    [7.84, 0.84],
    [7.13, 1.23],
    [6.56, 2.68],
    [6.04, 3.77],
    [5.74, 4.71],
    [5.41, 4.93],
    [5.02, 4.58],
    [5.12, 3.91],
    [5.58, 3.17],
    [6.02, 2.43],
    [6.39, 1.18],
    [5.02, 1.08],
  ];
  forged(-3.82, -2.09, cheek, 'iron', 0.06);
  tube(
    [
      [-3.85, 4.55, 5.31],
      [-3.85, 3.82, 5.52],
      [-3.85, 2.7, 6.18],
      [-3.85, 1.23, 6.78],
    ],
    [0.094, 0.083, 0.105, 0.123],
    'steel',
    7,
    1.04,
  );
  for (const [z, y] of [
    [5.15, 3.9],
    [5.59, 3.17],
    [6.03, 2.43],
    [6.33, 1.63],
  ])
    rod([-3.72, y, z], [-2.16, y + 0.04, z], 0.1, 'steel', 6, 0.55);
  slab(-2.86, 0.78, 6.1, 2.06, 0.32, 2.65, 'steel', 0.76);
  rod([-3.84, 4.53, 5.42], [-2.07, 4.53, 5.42], 0.238, trim, 12);
  bind(t, rig, start, 'Frizzen', [-2.92, 0.35, 7.62]);

  // Sculpted S neck, inset cheek, jaws and a chipped, pale flint edge.
  const cock = pts.length;
  const neck = [
    [-0.04, -2.12],
    [-0.97, -1.36],
    [-0.84, -0.12],
    [-0.05, 0.96],
    [0.12, 1.51],
    [-0.52, 2.02],
    [-1.78, 2.56],
    [-2.29, 3.53],
    [-2.18, 4.36],
    [-1.48, 4.88],
    [-0.39, 4.76],
    [0.19, 4.13],
    [0.01, 3.45],
    [0.42, 2.92],
    [1.55, 2.33],
    [1.94, 1.27],
    [1.71, 0.38],
    [1.44, -0.54],
    [1.46, -1.35],
    [0.93, -2.05],
  ];
  forged(-3.47, -2.48, neck, 'iron', 0.42);
  tube(
    [
      [-3.51, -0.87, 0.48],
      [-3.52, 0.55, 0.84],
      [-3.52, 1.35, 1.02],
      [-3.52, 1.98, 0.6],
      [-3.52, 2.71, -0.71],
      [-3.52, 3.67, -1.19],
    ],
    [0.32, 0.18, 0.13, 0.11, 0.095, 0.075],
    'gold',
    8,
    0.75,
  );
  ribbon(
    -3.84,
    -2.08,
    [
      [-2.28, 4.12],
      [0.21, 4.08],
      [1.41, 4.45],
      [1.6, 4.88],
      [-2.32, 4.79],
    ],
    'steel',
    0.21,
  );
  ribbon(
    -3.86,
    -2.08,
    [
      [-2.12, 5.9],
      [0.63, 5.88],
      [1.08, 6.26],
      [-1.15, 6.65],
      [-2.04, 6.46],
    ],
    'steel',
    0.44,
  );
  slab(-2.96, 5.34, -0.21, 1.73, 1.18, 2.41, 'leather');
  ribbon(
    -3.78,
    -2.11,
    [
      [0.07, 4.89],
      [1.82, 4.99],
      [2.75, 5.24],
      [2.03, 5.79],
      [0.08, 5.92],
    ],
    'black',
  );
  const cutting = [
    [-3.78, 5.21, 2.64],
    [-3.44, 5.33, 2.7],
    [-3.08, 5.24, 2.75],
    [-2.62, 5.29, 2.67],
    [-2.11, 5.22, 2.73],
  ];
  for (let i = 1; i < cutting.length; i++) {
    const a = cutting[i - 1],
      b = cutting[i];
    plate([vert(a), vert(b), vert([b[0], 5.78, 1.92]), vert([a[0], 5.66, 2.11])], 'steel', i % 2 ? 0.63 : -0.19);
    rod(a, b, 0.042, 'ivory', 5, 1);
  }
  lathe(
    [-2.92, 0, -1.32],
    Y,
    X,
    [
      [3.45, 0.33],
      [6.42, 0.33],
      [6.51, 0.47],
      [6.81, 0.59],
      [7.28, 0.51],
      [7.44, 0.31],
    ],
    12,
    'iron',
    0.5,
  );
  rod([-2.92, 6.53, -1.32], [-2.92, 6.88, -1.32], 0.59, trim, 12);
  slab(-2.92, 7.431, -1.32, 0.12, 0.06, 0.85, 'black');
  bind(t, rig, cock, 'Cock', [-2.92, -0.96, 0.45]);
  rod([-2.35, -0.96, 0.45], [-3.58, -0.96, 0.45], 0.938, 'steel');
  sun(t, -3.57, -0.96, 0.45, 0.93, trim);
}

function pistolGrip(t, rig) {
  const { pts, lathe, rod, tube, badge } = t;
  // Curl the grip into a metal-capped butt. The palm is set behind the breech.
  const stock = (profile, material) => lathe([0, -7.7, -3.6], Y, X, profile, 18, material);
  stock(
    [
      [-8.22, 1.97, 2.52, 0, 5.7],
      [-7.08, 2.12, 2.69, 0, 5.24],
      [-5.7, 2.09, 2.64, 0, 4.02],
      [-3.15, 1.93, 2.25, 0, 1.56],
      [0, 1.71, 2.08],
      [3.1, 1.76, 2.24, 0, -1.05],
      [4.47, 2.08, 2.84, 0, -1.58],
      [6.54, 2.26, 3.72, 0, -2.07],
      [7.76, 1.72, 3.48, 0, -2.13],
    ],
    'walnut',
  );
  stock(
    [
      [-9.35, 0.56, 0.77, 0, 5.73],
      [-8.87, 1.69, 2.1, 0, 5.83],
      [-8.48, 2.18, 2.62, 0, 5.76],
      [-7.93, 2.23, 2.79, 0, 5.55],
      [-7.47, 2.16, 2.71, 0, 5.43],
    ],
    'steel',
  );
  stock(
    [
      [-8.19, 2.24, 2.79, 0, 5.63],
      [-7.96, 2.27, 2.8, 0, 5.6],
    ],
    'gold',
  );
  for (const side of [-1, 1]) badge(side * 2.08, -15.76, -9.26, 0.69, 'bronze');
  tube(
    [
      [0, -3.2, -0.37],
      [0, -5.82, -0.45],
      [0, -6.81, 0.37],
      [0, -6.96, 2.43],
      [0, -6.65, 3.56],
      [0, -5.39, 4.19],
      [0, -3.41, 4.43],
      [0, -2.95, 7.15],
    ],
    0.254,
    'steel',
    10,
    0.45,
  );
  rod([0, -3.42, 4.46], [0, -3.1, 7.42], 0.217, 'gold');
  const trigger = pts.length;
  tube(
    [
      [0, -2.9, 2.29],
      [0, -4.02, 1.78],
      [0, -4.84, 1.83],
      [0, -5.23, 2.58],
    ],
    [0.31, 0.22, 0.16, 0.1],
    'bronze',
  );
  bind(t, rig, trigger, 'Trigger', [0, -2.9, 2.29]);
  const start = pts.length,
    bone = rig.bones.length;
  const grip = gauntlet(t, 'pistol', rig);
  // The forearm, upper sleeve and fold share one elbow pivot. Translate
  // each point once, including any shared between a joint and the mesh.
  for (const p of new Set([...pts.slice(start), ...rig.bones.slice(bone).map((b) => b.centre)])) {
    p[1] -= 7.7;
    p[2] -= 3.6;
  }
  for (const p of [grip.wrist, ...[...grip.fingers, grip.thumb].flatMap(({ path }) => path)]) {
    p[1] -= 7.7;
    p[2] -= 3.6;
  }
  supportGlove(t, rig, 'loader', rig.pivot('Lower hand', [0, 0, 0]));
}

function primer(t, rig) {
  const { pts, lathe, rod, tube, badge } = t;
  const start = pts.length;
  // Small flattened powder flask. Local origin is the mouth of the spout.
  const turn = (profile, m, bias = 0) => lathe([0, 0, 0], Z, X, profile, 16, m, bias);
  turn(
    [
      [-16, 0.73, 0.54],
      [-15.55, 2.08, 1.12],
      [-14.5, 2.36, 1.51],
      [-7.1, 1.83, 1.36],
      [-4.4, 1.36, 1.12],
    ],
    'bronze',
  );
  turn(
    [
      [-15.67, 1.96, 1.11],
      [-15.29, 2.23, 1.32],
    ],
    'gold',
  );
  turn(
    [
      [-4.9, 1.52, 1.24],
      [-3.88, 1.36, 1.11],
      [-3.62, 0.87, 0.77],
    ],
    'gold',
    0.6,
  );
  turn(
    [
      [-3.77, 0.59],
      [-0.29, 0.32],
      [0, 0.4],
    ],
    'steel',
    0.5,
  );
  for (const side of [-1, 1]) {
    tube(
      [
        [side * 1.09, 0.92, -4.19],
        [side * 1.39, 0.85, -6.91],
        [side * 1.92, 0.95, -11.94],
      ],
      0.082,
      'gold',
      6,
      0.9,
    );
    badge(side * 1.94, 0, -7.96, 0.57, 'iron');
  }
  bind(t, rig, start, 'Priming flask', [0, 0, 0]);
  const grains = pts.length;
  for (let i = 0; i < 15; i++) {
    const p = [0.1 * sin(i * 12), -i * 0.157, 0.12 * cos(i * 5)];
    rod(p, [p[0] + 0.06, p[1] - 0.12, p[2]], 0.083, 'black', 5);
  }
  bind(t, rig, grains, 'Priming dust', [0, 0, 0]);
}

async function build(pistol) {
  const t = workshop(),
    rig = skeleton();
  const { pts, vert, rings, rod, tube, badge, slab, lathe } = t;
  const length = pistol ? 32 : 79,
    trim = pistol ? 'steel' : 'gold';
  const section = [
    [0, 1],
    [0.62, 1],
    [0.92, 0.9],
    [1, 0.68],
    [0.96, 0.33],
    [0.73, 0.105],
    [0.33, 0.025],
    [0, 0],
    [-0.33, 0.025],
    [-0.73, 0.105],
    [-0.96, 0.33],
    [-1, 0.68],
    [-0.92, 0.9],
    [-0.62, 1],
  ];
  const timber = (rows, finish) =>
    rings(
      rows.map(([z, w, top, bottom]) => section.map(([x, y]) => vert([x * w, bottom + (top - bottom) * y, z]))),
      finish,
    );
  timber(
    [
      ...(pistol
        ? [
            [-5.46, 1.12, -1.35, -3.21],
            [-5.12, 1.64, -0.41, -3.42],
            [-4.66, 1.9, -0.06, -3.83],
            [-3.24, 2.22, 0.21, -4.28],
          ]
        : [
            [-40, 2.48, -2.2, -11.53],
            [-36, 2.55, -1.79, -11.04],
            [-23, 2.43, -0.67, -8.54],
            [-15, 2.26, -0.12, -6.82],
            [-11, 2, 0.18, -5.93],
            [-7, 1.86, 0.18, -4.88],
            [-4.46, 1.9, 0.16, -4.58],
          ]),
      [-1.21, 2.18, 0.19, -4.1],
      [4, 2.29, 0.08, -4.02],
      [11.7, 2.13, 0.02, -3.64],
      [16.2, 2.02, 0, -3.47],
      ...(pistol
        ? []
        : [
            [23, 1.96, 0.04, -3.38],
            [32, 1.71, 0, -2.73],
            [58, 1.48, -0.02, -2.36],
          ]),
      [length - 4, 1.31, -0.02, -2.31],
      [length - 3.5, 1.3, -0.06, -2.16],
    ],
    'walnut',
  );
  timber(
    [
      [length - 5.6, 1.42, -0.01, -2.4],
      [length - 3.56, 1.35, 0, -2.4],
      [length - 3.28, 1.28, -0.05, -2.22],
    ],
    trim,
  );
  if (!pistol) {
    timber(
      [
        [-40.74, 2.45, -2.14, -11.41],
        [-40.48, 2.53, -2.05, -11.65],
        [-39.18, 2.58, -2.08, -11.59],
      ],
      'bronze',
    );
    for (const s of [-1, 1]) {
      sun(t, 2.52 * s, -5.92, -34.4, 2.12, 'gold');
      tube(
        [
          [s * 2.58, -9.21, -38.1],
          [s * 2.47, -6.87, -30],
          [s * 2.46, -5.96, -24.1],
          [s * 2.47, -4.7, -27.1],
        ],
        0.12,
        'gold',
        7,
        0.64,
      );
    }
  }
  // Swamped octagonal barrel with an inset breech flat and hand-filed ribs.
  const barrel = (profile, m, bias = 0) =>
    lathe([0, 0, 0], Z, X, profile, pistol ? 16 : 8, m, bias, PI / (pistol ? 16 : 8));
  barrel(
    [
      [-1.22, 1.64],
      [-0.92, 1.86],
      [1.2, 1.88],
      [10.2, 1.77],
      [13.6, 1.62],
      [length - 8, 1.19],
      [length - 1.14, 1.34],
      [length - 0.22, 1.35],
      [length, 1.28],
    ],
    pistol ? 'steel' : 'iron',
    0.46,
  );
  for (const [z, r, w] of [
    [-0.84, 1.93, 0.54],
    [0.27, 1.96, 0.18],
    [1.15, 1.94, 0.17],
    [10.44, 1.82, 0.18],
    [11.01, 1.8, 0.24],
    [length - 1.87, 1.4, 0.34],
    [length - 0.92, 1.41, 0.26],
  ])
    barrel(
      [
        [z, r - 0.035],
        [z + 0.055, r],
        [z + w, r],
        [z + w + 0.054, r - 0.035],
      ],
      'gold',
      0.74,
    );
  rod([0, 0, length - 0.02], [0, 0, length + 0.04], 0.947, 'black', 16, -3);
  for (const s of [-1, 1]) {
    tube(
      [
        [s * 0.74, 1.69, 1.32],
        [s * 0.66, 1.62, 9.4],
        [s * 0.54, 1.51, 13.5],
        [s * 0.45, 1.14, length - 8],
        [s * 0.46, 1.25, length - 2],
      ],
      0.052,
      trim,
      6,
      1.2,
    );
    for (let j = 0; j < 5; j++) {
      const z = 3.6 + j * 1.09;
      tube(
        [
          [s * 0.08, 1.82, z - 0.48],
          [s * 0.39, 1.77, z],
          [s * 0.08, 1.82, z + 0.48],
        ],
        0.063,
        j % 2 ? 'gold' : 'steel',
        6,
        0.85,
      );
    }
    rod([s * 0.65, 2.17, 3.15], [s * 0.65, 2.17, 3.77], 0.412, 'iron', 8);
    rod([s * 0.65, 2.49, 3.12], [s * 0.65, 2.49, 3.61], 0.101, 'ivory', 8);
  }
  slab(0, 1.87, 3.46, 2.12, 0.45, 0.68, 'bronze');
  slab(0, 1.42, length - 3.1, 0.73, 0.35, 1.27, 'iron');
  slab(0, 2.05, length - 3.12, 0.26, 1.13, 0.57, 'gold', 0.63);
  slab(0, 2.51, length - 3.12, 0.28, 0.19, 0.58, 'ivory', 1.31);
  // A tapering tang and a pair of slotted heads run into the wrist of the stock.
  tube(
    [
      [0, 0.16, -5.12],
      [0, 0.36, -3.36],
      [0, 0.42, -1.04],
    ],
    [0.25, 0.41, 0.62],
    'iron',
    10,
    0.54,
  );
  for (const [z, y] of [
    [-3.78, 0.76],
    [-1.88, 0.95],
  ]) {
    rod([0, y - 0.22, z], [0, y, z], 0.31, 'gold', 12, 0.89);
    rod([-0.21, y, z - 0.09], [0.21, y, z + 0.09], 0.056, 'black', 5);
  }
  for (const side of [-1, 1]) {
    tube(
      [
        [side * 0.35, 0.19, -4.78],
        [side * 0.83, 0.32, -3.31],
        [side * 1.43, 0.31, -1.05],
      ],
      0.076,
      trim,
      7,
      0.8,
    );
    tube(
      [
        [side * 1.98, -0.38, 13.1],
        [side * 1.78, -0.45, 16.2],
        [side * 1.67, -0.72, 18.57],
      ],
      0.072,
      'gold',
      6,
      1,
    );
  }
  // Three pierced thimbles on the long stock, two on the travelling pistol.
  for (const [z, width] of pistol
    ? [
        [18.8, 1.79],
        [25.4, 1.39],
      ]
    : [
        [33, 1.66],
        [54, 1.48],
        [72.35, 1.31],
      ]) {
    rod([0, -2.18, z], [0, -2.18, z + 1.92], 0.64, trim, 12);
    for (const d of [0, 1.64]) rod([0, -2.18, z + d], [0, -2.18, z + d + 0.32], 0.72, 'bronze', 12);
    for (const side of [-1, 1]) badge(side * width, -1.38, z + 0.92, 0.37, trim);
  }
  const start = pts.length;
  rod([0, -2.18, 4], [0, -2.18, length - 2.08], 0.295, 'wood', 12);
  rod([0, -2.18, length - 3.04], [0, -2.18, length - 1.69], 0.406, 'bronze', 12, 0.54, 0.651);
  rod([0, -2.18, length - 1.69], [0, -2.18, length - 1.41], 0.698, 'gold', 12, 0.85);
  bind(t, rig, start, 'Ramrod', [0, -2.18, 4]);
  lock(t, rig, trim);
  paperCartridge(t, rig);
  primer(t, rig);
  if (pistol) pistolGrip(t, rig);
  else {
    rifleHands(t, rig);
    swordBayonet(t, rig, length);
  }
  await t.save(pistol ? 'flint-pistol' : 'flint-rifle', { rig, brushed: true });
}

await build(true);
await build(false);
