// Measurements in mm. BodyParts3D 4.3 uses +Z up, -Y forward. The adult
// fitting frame uses +Y up, +Z forward. Keep each piece rigid in a pose.
// See docs/second-shift.md for the data source and the list of adaptations.
import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { Vector3, Matrix4 } from 'three';
import { MeshoptSimplifier } from 'three/examples/jsm/libs/meshopt_simplifier.module.js';

const vec = (...p) => new Vector3(...p);
const axis = (a, b) => b.clone().sub(a);
const turn = (from, to, across) => {
  const z = axis(from, to).normalize(),
    y = vec().crossVectors(z, across).normalize();
  return new Matrix4().makeBasis(vec().crossVectors(y, z), y, z);
};

// Land the ends on actual joint centres. Preserve the shaft section
// independently of the length. The small extra reach seats each knuckle.
function segment(a, b, from, to, across, roll, thickness = 1, length = 1) {
  const along = (length * from.distanceTo(to)) / a.distanceTo(b);
  const map = turn(from, to, roll)
    .multiply(new Matrix4().makeScale(thickness, thickness, along))
    .multiply(turn(a, b, across).transpose());
  return (p) => p.sub(a).applyMatrix4(map).add(from);
}
function read(path, limit) {
  const positions = [],
    indices = [];
  for (const line of readFileSync(path, 'utf8').split('\n')) {
    if (line.startsWith('v ')) positions.push(...line.trim().split(/\s+/).slice(1).map(Number));
    if (line.startsWith('f '))
      indices.push(
        ...line
          .trim()
          .split(/\s+/)
          .slice(1)
          .map((f) => Number(f.split('/')[0]) - 1),
      );
  }
  const p = new Float32Array(positions),
    tri = new Uint32Array(indices);
  const [reduced] = MeshoptSimplifier.simplify(tri, p, 3, Math.min(tri.length, limit * 3), 0.025);
  return { p, tri: reduced };
}
const cranium = [
  // Frontal, parietals, occipital and temporals
  [6310, 1600],
  [6385, 670],
  [6472, 670],
  [6411, 980],
  [6391, 1040],
  [6478, 1040],
  // Orbital floors, maxillae, zygomatic arches and nasal opening
  [6485, 1190],
  [6309, 600],
  [6380, 1460],
  [6468, 1460],
  [6397, 740],
  [6483, 740],
  [6376, 114],
  [6465, 114],
  [6383, 195],
  [6470, 195],
  [6374, 124],
  [6463, 124],
  [6384, 235],
  [6471, 235],
  [6486, 190],
  [6399, 2130],
];
const teeth = Array.from({ length: 28 }, (_, i) => 1254 + i);
const cervical = [3176, 3177, 3161, 3164, 3167, 3170, 3172];
const wrist = [3257, 3261, 3268, 3276, 3278, 3283, 3284, 3285];
// One set of hand bones, mirrored before binding. Each row starts at the
// carpus, then the hinges of a single finger, then its distal tuft.
const fingers = [
  [
    'index',
    [3243, 3313, 3296, 3183],
    [
      [271, -123, 783],
      [287, -140, 721],
      [296, -154, 689],
      [305, -171, 674],
      [307, -186, 663],
    ],
  ],
  [
    'middle',
    [3246, 3316, 3299, 3186],
    [
      [258, -121, 782],
      [268, -140, 721],
      [274, -161, 687],
      [275, -178, 665],
      [276, -195, 654],
    ],
  ],
  [
    'ring',
    [3249, 3317, 3291, 3187],
    [
      [246, -121, 783],
      [247, -140, 725],
      [248, -158, 692],
      [249, -178, 672],
      [249, -194, 665],
    ],
  ],
  [
    'pinky',
    [3252, 3314, 3297, 3184],
    [
      [235, -122, 784],
      [232, -142, 732],
      [225, -156, 707],
      [224, -171, 688],
      [222, -182, 677],
    ],
  ],
  [
    'thumb',
    [3240, 3318, 3188],
    [
      [278, -130, 794],
      [304, -148, 763],
      [314, -160, 739],
      [319, -174, 719],
    ],
  ],
];

export async function anatomy(dir, skin) {
  await MeshoptSimplifier.ready;
  const files = new Map(
    readdirSync(dir).map((file) => [Number(file.match(/^FJ(\d+)(?:_|\.obj)/)?.[1]), file]),
  );
  const parts = [],
    joints = skin.listJoints(),
    cache = new Map();
  const joint = (name) => joints.findIndex((j) => j.getName() === name);
  const centre = (name) => vec(...joints[joint(name)].getWorldMatrix().slice(12, 15)).multiplyScalar(1000);
  function add(id, limit, owner, fit, kind, mirrored = false) {
    if (!cache.has(id)) cache.set(id, read(join(dir, files.get(id)), limit));
    const { p, tri } = cache.get(id);
    const verts = [],
      remap = new Map();
    const index = Array.from(tri, (i) => {
      if (!remap.has(i)) {
        const v = fit(vec().fromArray(p, 3 * i));
        if (mirrored) v.x *= -1;
        remap.set(i, verts.length);
        verts.push(v);
      }
      return remap.get(i);
    });
    if (mirrored)
      for (let i = 0; i < index.length; i += 3) [index[i], index[i + 1]] = [index[i + 1], index[i]];
    parts.push({ id, verts, index, kind, bone: joint(owner) });
  }
  // Seat the jaw on its condyles. Leave only a narrow dark space at
  // the incisors, with the molars nearly together. No permanent grin.
  const skull = (jaw) => (p) => {
    const up = p.z - 1536,
      depth = -p.y - 83;
    return vec(
      1.075 * p.x,
      1614 + 1.047 * up + 0.055 * depth - (jaw ? 0.043 * (depth - 7) : 0),
      depth - 0.055 * up + (jaw ? 0.043 * (up + 35) : 0),
    );
  };
  for (const [id, limit] of cranium) add(id, limit, 'head', skull(id === 6399), 'skull');
  for (const id of teeth) {
    const lower = (id - 1254) % 14 < 7;
    add(id, 136, 'head', skull(lower), lower ? 'lower' : 'upper');
  }
  // The column disappears into the open collar. Its two highest bones
  // travel with the head. C3 to C7 are carried by the neck.
  for (const [i, id] of cervical.entries()) add(id, 426, i < 2 ? 'head' : 'neck_01', skull(false), 'neck');
  const hand = centre('hand_l'),
    elbow = centre('lowerarm_l');
  const from = vec(249, -119, 805),
    to = vec(218, -65, 1036);
  const radial = vec(1, 0, 0);
  const across = axis(centre('pinky_01_l'), centre('index_01_l'));
  const palm = segment(from, vec(257, -140, 724), hand, centre('middle_01_l'), radial, across, 0.98);
  for (const side of ['l', 'r']) {
    const put = (id, n, name, fit) => add(id, n, name + '_' + side, fit, 'hand', side === 'r');
    const forearm = segment(from, to, hand, elbow, radial, across, 1.04);
    for (const id of [3277, 3286]) put(id, 435, 'lowerarm', forearm);
    for (const id of wrist) put(id, 97, 'hand', palm);
    for (const [digit, ids, points] of fingers) {
      const marks = points.map((v) => vec(...v));
      const names = [1, 2, 3].map((n) => digit + '_0' + n);
      const target = names.map((n) => centre(n + '_l'));
      const tip = target[2]
        .clone()
        .addScaledVector(axis(target[1], target[2]).normalize(), digit === 'thumb' ? 23 : 17);
      target.push(tip);
      if (digit !== 'thumb') {
        target.unshift(palm(marks[0].clone()));
        names.unshift('hand');
      }
      for (const [i, id] of ids.entries())
        put(
          id,
          i === 0 ? 190 : 119,
          names[i],
          segment(marks[i], marks[i + 1], target[i], target[i + 1], radial, across, 1.08, 1.015),
        );
    }
  }
  return parts;
}
