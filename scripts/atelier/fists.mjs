// Closed leather gloves for boxing and an off-hand guard. The neutral wrist
// points along +Z with the thumb uppermost. Mirror the anatomy before meshing.
import { workshop, skeleton, Y } from './workshop.mjs';
import { leather } from './leather.mjs';
import { armSleeve } from './sleeve.mjs';

const tools = workshop();
const rig = skeleton();
for (const side of [-1, 1]) {
  const name = side < 0 ? 'Left' : 'Right';
  const root = rig.pivot(name + ' arm', [0, 0, 0]);
  const palm = rig.pivot(name + ' fist', [0, 0, 0], root);
  const mirror = ([x, y, z, ...tail]) => [side * x, y, z, ...tail];

  // A longer middle knuckle, a receding little finger, curled tips against
  // the palm. The thumb crosses the index and middle fingers on the outside.
  const digits = [];
  for (const [y, end, r] of [
    [3.12, 9.07, 1.035],
    [1.03, 9.25, 1.09],
    [-1.07, 8.79, 1],
    [-3, 7.96, 0.9],
  ]) {
    digits.push({
      path: [
        [1.16, y * 0.87, end - 3.86],
        [1.38, y, end - 1.56],
        [1.01, y, end - 0.3],
        [-0.22, y, end],
        [-2.38, y + 0.05, end - 0.47],
        [-3.37, y + 0.16, end - 1.32],
        [-3.41, y + 0.28, end - 2.79],
        [-2.49, y + 0.42, end - 3.85],
        [-1.31, y + 0.52, end - 4.01],
      ].map(mirror),
      radii: [1.14, 1.11, 1.04, 1, 0.97, 0.94, 0.901, 0.86, 0.82].map((k) => k * r),
    });
  }
  digits.push({
    path: [
      [-0.95, 1.3, 0.42],
      [-1.93, 2.24, 1.94],
      [-2.99, 2.9, 3.57],
      [-4.24, 2.97, 4.88],
      [-4.81, 2.32, 5.96],
      [-4.96, 1.05, 6.76],
      [-4.61, -0.28, 7.32],
    ].map(mirror),
    radii: [1.49, 1.55, 1.26, 1.16, 1.06, 0.978, 0.906],
  });
  const first = tools.pts.length;
  const surface = leather(
    tools,
    rig,
    mirror([-1, 0, 3.47]),
    palm,
    [
      [0, 0, -0.53, 2.71, 2.99, 2.21],
      [0, -0.03, 1.63, 2.69, 3.57, 2.83],
      [0.24, 0.03, 4.18, 2.03, 4.25, 3.78],
      [0.68, 0.24, 6.54, 1.58, 4.18, 2.65],
      [-1.35, 0.11, 6.11, 1.96, 3.84, 2.73],
      [-1.41, 1.34, 2.58, 1.94, 2.17, 2.51],
      [-1.05, -1.48, 2.92, 1.64, 2.1, 2.3],
    ].map(mirror),
    digits,
    17.2,
  );

  // Three raised seams over the back of the hand and a short crease at
  // each finger joint. Stop short of the striking surface.
  const start = tools.pts.length;
  const thread = (p, r) => tools.tube(p.map(mirror), r, 'seam', 6);
  // Three sewn points fan out from the wrist towards the knuckles.
  // Follow the curved leather instead of stretching a straight line over it.
  for (const row of [-1, 0, 1]) {
    const rib = [];
    for (let i = 0; i <= 18; i++) {
      const t = i / 18;
      const y = row * (0.84 + 1.1 * t) + 0.075;
      const z = 1.17 + (0.5 - Math.abs(row)) * 0.37 + 5.57 * t;
      let x = 3.4;
      for (let j = 0; j < 5; j++) x -= surface(mirror([x, y, z]));
      rib.push(mirror([x + 0.007, y, z]));
    }
    tools.tube(
      rib,
      rib.map((_, i) => 0.031 + 0.079 * Math.min(i / 2, 1, (18 - i) / 3)),
      'seam',
      8,
    );
    for (let i = 2; i < 16; i += 2) {
      const stitch = rib.slice(i, i + 2).map(([x, y, z]) => [x + side * 0.093, y, z]);
      tools.tube(stitch, 0.032, 'wood', 5);
    }
  }
  for (const { path, radii } of digits.slice(0, 4)) {
    const [x, y, z] = path[5];
    const r = radii[5];
    thread(
      [
        [side * x - 0.48 * r, y - 0.61 * r, z + 0.56 * r],
        [side * x - 0.79 * r, y, z + 0.64 * r],
        [side * x - 0.62 * r, y + 0.56 * r, z + 0.59 * r],
      ],
      [0.022, 0.058, 0.018],
    );
  }
  for (let i = start; i < tools.pts.length; i++) rig.weights[i] = [palm];
  armSleeve(tools, rig, [0, 0, 0], [0, 0, -1], Y, 2.35, name, root);
  const lines = digits.map((digit) => ({ ...digit, joints: [] }));
  tools.wear(first, { side: name.toLowerCase(), palm, wrist: [0, 0, 0], across: Y, fingers: lines.slice(0, 4), thumb: lines[4] });
}

await tools.save('fists', { rig });
