// The Two-Sighted walk on two broad toes. The shoe opens to the ball
// under the dark leather tongue. Keep the ground keys of the existing boot.
import { join } from 'node:path';
import { io, primitive, attribute } from '../glb.mjs';
import { prune } from '@gltf-transform/functions';
import { BufferGeometry, Float32BufferAttribute, Vector3 } from 'three';
import sharp from 'sharp';
import { selvedge } from './road-weave.mjs';

const { abs, min, max, round, floor, cos, sin, PI, sign } = Math;
const clamp = (x) => min(1, max(0, x));
const turn = 2 * PI;
const village = 'content/atelier/village',
  out = join(village, 'wind');
const v = (...a) => new Vector3(...a);
const issues = {
  caravan: [0, '653030', '3a2129', '4e2631', 'efa941', 'c98549', 'ae6742'],
  festival: [1, '204351', '15233a', '166762', 'ffe7a5', 'df9d4a', 'ae3036'],
  lancer: [2, '262839', '151823', '382728', 'd6ba77', '916841', '90292b'],
};
async function texture(id) {
  const [lot, body, welt, light, brass, edge, tab] = issues[id];
  const dyes = [
    body,
    welt,
    light,
    brass,
    edge,
    tab,
    '211925',
    '554044',
    'b99167',
    'f3d6a2',
    'ece2c5',
    '311c26',
  ];
  const data = Buffer.alloc(128 * 16 * dyes.length * 3);
  for (let j = 0; j < dyes.length; j++)
    for (let x = 0; x < 128; x++)
      for (let y = 0; y < 16; y++) {
        let base = parseInt(dyes[j], 16);
        let delta =
          round(1.1 * sin(0.18 * x + 0.31 * y) + 0.63 * cos(x * 0.47 - 0.29 * y)) * 5 +
          (y < 3 ? -10 : y > 12 ? 8 : 0);
        if (j === 3) delta = [-62, -38, -12, 4, 46, 32, 21, 13, 7, 4, -12, -30, -9, 8, 21, -26][y];
        if (j === 4 && y > 4 && y < 10) base = x % 5 < 3 ? 0xffd799 : 0x603226;
        if (j === 7) {
          base = y < 3 ? 0x281920 : y < 7 ? 0x503134 : y < 12 ? 0x3b2732 : y < 14 ? 0x866555 : 0xdbad7b;
          delta = round(5 * cos(x * 0.29) + 5 * sin(y * 0.73 + x * 0.11));
        }
        if (j === 10) {
          base = selvedge(lot, floor((x * 84) / 128), floor((11 * y) / 16));
          delta = 0;
        }
        if (j === 11 && y % 6 < 2) delta += 11;
        if (j === 0 || j === 2)
          delta += round(5 * sin(x * 0.11 - y * 0.43) + 3 * cos(x * 0.26 + y * 0.5)) - 3;
        const scale = (n) => min(255, max(0, n + delta));
        data.set(
          [scale(base >> 16), scale((base >> 8) & 255), scale(base & 255)],
          3 * ((j * 16 + y) * 128 + x),
        );
      }
  await sharp(data, { raw: { width: 128, height: dyes.length * 16, channels: 3 } }).toFile(
    join(out, id + '-leather.png'),
  );
}

function boots(side, frame, bone, patch) {
  const small = frame === 'f',
    s = small ? 0.91 : 1;
  const ankle = bone('foot'),
    axis = bone('ball').sub(ankle).setY(0).normalize();
  const right = v(axis.z * side, 0, -axis.x * side);
  const point = (x, y, z) =>
    ankle
      .clone()
      .addScaledVector(right, x * s)
      .addScaledVector(axis, z * s)
      .setY(y * s);
  function at(x, y, z, flourish = 0) {
    // Roll over the original ball joint. The last few centimetres
    // turn up, keeping the tips off the ground even on push-off.
    const roll = clamp((z - (small ? 86 : 103)) / 58);
    const shin = clamp((y - 54) / 97);
    const pos = point(x, y, z);
    const curl = v(0, flourish * s, 0);
    return {
      pos,
      curl,
      j: ['foot', 'ball', 'calf'],
      w: [(1 - roll) * (1 - shin), roll * (1 - shin), shin],
    };
  }
  const power = (x) => sign(x) * abs(x) ** 0.71;
  // Rounded heel and the creased throat of the shoe.
  const profile = [
    [0, 0.2, -8, -7],
    [0, 37, -51, 30],
    [5, 42, -56, 34],
    [20, 42, -56, 35],
    [22, 40, -53, 32],
    [25, 45, -57, 56],
    [31, 49, -60, 100],
    [42, 53, -59, 141],
    [62, 56, -54, 159],
    [87, 63, -65, 116],
    [104, 66, -73, 92],
    [122, 67, -75, 83],
    [155, 71, -72, 81],
    [173, 72, -76, 82],
    [179, 68, -72, 76],
    [175, 39, -44, 45],
    [167, 0, 0, 1],
  ];
  const ankleRow = (i, t, d = 0) => {
    const [y, r, back, front] = profile[i];
    const a = turn * t;
    return at((r + d) * sin(a), y, (front + back) / 2 + ((front - back) / 2 + d) * cos(a));
  };
  patch(0, 32, profile.length - 1, (t, b) => ankleRow(round(b * (profile.length - 1)), t), side < 0);
  function strip(dye, k, l, extra) {
    patch(
      dye,
      32,
      4,
      (u, t) => {
        const a = ankleRow(k, u, extra),
          b = ankleRow(l, u, extra);
        a.pos.lerp(b.pos, t);
        a.w = a.w.map((w, i) => w + (b.w[i] - w) * t);
        return a;
      },
      side < 0,
    );
  }
  strip(11, 1, 3, 2);
  strip(4, 5, 6, 2.7);
  strip(1, 10, 11, 4);
  strip(10, 11, 13, 4);
  strip(4, 13, 14, 6);
  // The skirt of the collar covers both short shoes and the riding gaiter.
  // A stamped boss fastens the cross band on the outside and at the instep.
  function button(theta, y, r) {
    for (const [dye, ratio, depth] of [
      [1, 1, 0],
      [3, 0.8, 3],
      [5, 0.46, 6],
      [3, 0.2, 9],
    ]) {
      patch(
        dye,
        12,
        6,
        (u, t) => {
          const a = theta + (cos(turn * u) * sin(t * PI) * r * ratio) / 75;
          return at(
            (74 + depth + 3 * t) * sin(a),
            y + sin(turn * u) * sin(t * PI) * r * ratio,
            5 + (81 + depth + 3 * t) * cos(a),
          );
        },
        side > 0,
      );
    }
  }
  button(1.27, 144, 22);
  button(0, 119, 14);
  // One bridge strap crosses both toes. Stitched lips bend around
  // the high part of each toe and meet just above the cleft.
  function bridge(u, t, edge = 0) {
    const a = (u - 0.5) * PI,
      side = abs(sin(a)),
      z = 88 + 25 * t + 16 * (1 - side);
    return at(3 + (74 + edge) * sin(a), 32 + (72 + edge) * max(0, cos(a)) ** 0.46 - 4 * side ** 2, z);
  }
  patch(1, 38, 5, (u, t) => bridge(u, t), false);
  for (const trim of [0, 0.86]) patch(4, 38, 2, (u, t) => bridge(u, trim + 0.14 * t, 1.3), false);
  for (const [dye, r, y] of [
    [1, 16, 104],
    [3, 13, 106],
    [5, 9, 108],
    [3, 4, 110],
  ])
    patch(
      dye,
      8,
      5,
      (u, t) => at(3 + r * cos(turn * u) * sin(t * PI), y + 3 * t, 116 + r * sin(turn * u) * sin(t * PI)),
      false,
    );
  for (const toe of [-1, 1]) {
    // Each toe has its own outsole, welt, leather upper and brass toe iron.
    function cap(t, row, extra = 0) {
      const [y, rx, z0, z1] = row;
      const a = turn * t,
        k = power(cos(a)),
        z = (z1 + z0) * 0.5 + ((z1 - z0) * 0.5 + extra) * k;
      const open = clamp((z - 158) / 68);
      const x = 3 + toe * (34 + 13 * clamp((z - 119) / 107)) + (rx + extra) * power(sin(a));
      const lift = 1.2 + max(0, 97 - z) * 0.19 + (small ? 20 : 16) * open ** 2;
      return at(
        x,
        y + lift + 15 * clamp((y - 18) / 30) * clamp((z - 100) / 68),
        z,
        open ** 2 * (5 + 31 * clamp(y / 37)),
      );
    }
    const stacked = (dye, rows, edge = 0) =>
      patch(dye, 28, rows.length - 1, (t, b) => cap(t, rows[round(b * (rows.length - 1))], edge), side < 0);
    stacked(11, [
      [0, 0.1, 136, 137],
      [0, 28, 63, 212],
      [5, 32, 58, 217],
      [13, 33, 56, 219],
      [15, 32, 57, 220],
    ]);
    stacked(4, [
      [13, 34, 55, 220],
      [17, 34, 55, 221],
      [19, 33, 56, 220],
    ]);
    stacked(0, [
      [16, 32, 54, 219],
      [23, 34, 53, 224],
      [33, 35, 51, 226],
      [46, 34, 47, 220],
      [57, 32, 43, 208],
      [66, 30, 44, 188],
      [77, 25, 45, 168],
      [84, 16, 54, 136],
      [88, 0, 79, 80],
    ]);
    // The reinforced outer cup follows the toe. A line of saddle
    // stitches runs from each cup to the instep straps.
    function iron(u, t, d = 0) {
      const f = (u - 0.5) * (0.52 - 0.24 * t);
      const row = [
        [23, 34, 53, 224],
        [33, 35, 51, 226],
        [46, 34, 47, 220],
        [57, 32, 43, 208],
        [66, 30, 44, 188],
      ][round(4 * t)];
      return cap(f, row, 2.4 + d);
    }
    patch(2, 20, 4, iron, side < 0);
    for (const end of [0, 0.936]) patch(3, 2, 4, (u, t) => iron(end + u * 0.052, t, 0.83), side < 0);

    patch(
      3,
      12,
      5,
      (u, t) =>
        cap((u - 0.5) * (0.075 - 0.052 * abs(2 * t - 1)), [50 + 11 * t, 35 - t, 45, 220 - 14 * t], 4.2),
      side < 0,
    );
    for (const [k, dye] of [
      [5, 1],
      [2, 4],
    ]) {
      patch(
        dye,
        3,
        9,
        (u, t) =>
          at(
            3 + toe * (32 + 8 * t) + (u - 0.5) * k,
            88 - 6 * t + 5 * sin(PI * t) + 3 / k,
            110 + 77 * t,
            12 * t * t,
          ),
        side > 0,
      );
    }
  }
}

// A close-fitting horn plate on the last joint follows the actual finger,
// including the small cuff adjustments of the eight approved body fits.
function nails(side, frame, bone, patch, skin, rig) {
  const suffix = side > 0 ? '_l' : '_r';
  const pos = skin.getAttribute('POSITION'),
    joints = skin.getAttribute('JOINTS_0'),
    weights = skin.getAttribute('WEIGHTS_0');
  const palm = bone('middle_01').sub(bone('hand'));
  const back = bone('index_01').sub(bone('pinky_01')).cross(palm).normalize().multiplyScalar(side);
  for (const finger of ['thumb', 'index', 'middle', 'ring', 'pinky']) {
    const name = finger + '_03',
      root = bone(name),
      dir = root
        .clone()
        .sub(bone(finger + '_02'))
        .normalize();
    const verts = [];
    for (let i = 0; i < pos.getCount(); i++) {
      const w = weights.getElement(i, []),
        id = joints.getElement(i, [])[w.indexOf(max(...w))];
      if (rig[id].getName() === name + suffix) verts.push(i);
    }
    const vertex = (i) => v(...pos.getElement(i, [])).multiplyScalar(1000);
    verts.sort((a, b) => vertex(b).sub(vertex(a)).dot(dir));
    const tip = verts
      .slice(0, 6)
      .reduce((s, i) => s.add(vertex(i)), v())
      .multiplyScalar(1 / 6);
    const axis = tip.clone().sub(root).normalize();
    const ref = finger === 'thumb' ? v(-side * 0.5, 0.28, 1) : back;
    const across = axis.clone().cross(ref).normalize(),
      normal = across.clone().cross(axis);
    const radius =
      (frame === 'm' ? 8.7 : 7.3) * (finger === 'thumb' ? 1.18 : finger === 'pinky' ? 0.78 : 1);
    const keys = skin.listTargets().map((t) => t.getAttribute('POSITION').getElement(verts[0], []));
    patch(
      7,
      12,
      10,
      (t, u) => {
        // The point cloud ends at the pad, 3 to 5 mm below the nail.
        // Round the corners of the plate. Let its base disappear under the cuticle.
        const a = turn * t;
        const r =
          radius *
          0.88 *
          (0.45 + 0.55 * clamp(u * 4)) *
          (1 - 0.23 * u) *
          (0.09 + 0.91 * clamp((1 - u) * 5) ** 0.45);
        const centre = tip
          .clone()
          .addScaledVector(axis, radius * (3.29 * u - 2.84))
          .addScaledVector(normal, radius * (0.52 + 0.4 * sin(PI * u) - 0.13 * u));
        const offset = normal
          .clone()
          .multiplyScalar(r * 0.52 * cos(a))
          .addScaledVector(across, r * sin(a));
        const p = centre.add(offset);
        const hook = axis
          .clone()
          .multiplyScalar(13 * u ** 2)
          .addScaledVector(normal, 5 * u - 4 * u ** 3)
          .addScaledVector(offset, -0.72 * u * u);
        return {
          pos: p,
          j: [name],
          w: [1],
          keys,
          hook,
          filed: tip.clone().sub(p).addScaledVector(axis, -6),
        };
      },
      false,
    );
  }
}
async function fit(frame, source, part) {
  const doc = await io.read(join(village, source + '.glb')),
    root = doc.getRoot();
  const skin = root.listSkins()[0],
    rig = skin.listJoints();
  const cloth = root.listMeshes()[0],
    hand = cloth.listPrimitives()[4];
  const names = cloth.getExtras().targetNames;
  const builds = names.filter((n) => n.startsWith(frame + '-'));
  const offsets = [...builds, 'curl', 'hook', 'filed'].map(() => []);
  const positions = [],
    colors = [],
    indices = [],
    joints = [],
    weights = [],
    uv = [];
  for (const side of [-1, 1]) {
    const bone = (name) => rig.findIndex((n) => n.getName() === name + (side === 1 ? '_l' : '_r'));
    const at = (name) => v(...rig[bone(name)].getWorldMatrix().slice(12, 15)).multiplyScalar(1000);
    function patch(slot, n, m, fn, flip) {
      for (let row = 0; row <= m; row++)
        for (let col = 0; col <= n; col++) {
          const u = col / n,
            t = row / m;
          const { pos, j, w, keys, curl, hook, filed } = fn(u, t);
          const a = positions.length / 3,
            b = a + n + 1;
          if (row < m && col < n)
            indices.push(...(flip ? [a, b, a + 1, b, b + 1, a + 1] : [a, a + 1, b, b, a + 1, b + 1]));
          positions.push(pos.x / 1000, pos.y / 1000, pos.z / 1000);
          colors.push(1, 1, 1);
          for (let k = 0; k < 4; k++) {
            joints.push(k < j.length ? bone(j[k]) : 0);
            weights.push(w[k] ?? 0);
          }
          uv.push((0.5 + 127 * u) / 128, (0.75 + slot * 16 + 14.5 * t) / 192);
          for (const [k, key] of builds.entries())
            offsets[k].push(...(keys?.[names.indexOf(key)] ?? [0, 0, 0]));
          for (const [k, d] of [curl, hook, filed].entries())
            offsets[builds.length + k].push(...(d ? d.multiplyScalar(0.001).toArray() : [0, 0, 0]));
        }
    }
    boots(side, frame, at, patch);
    nails(side, frame, at, patch, hand, rig);
  }
  const shape = new BufferGeometry();
  shape.setAttribute('position', new Float32BufferAttribute(positions, 3));
  shape.setIndex(indices);
  shape.computeVertexNormals();
  const mesh = doc.createMesh('cloven');
  const wearer = root.listNodes().find((n) => n.getMesh() === cloth);
  wearer.setMesh(mesh);
  primitive(doc, mesh, doc.createMaterial('cloven').setDoubleSided(true), {
    positions,
    colors,
    indices,
    joints,
    weights,
    uv,
    normals: shape.attributes.normal.array,
  });
  const piece = mesh.listPrimitives()[0];
  const keys = [...builds, 'curl', 'hook', 'filed'];
  for (const [k, key] of keys.entries())
    piece.addTarget(
      doc
        .createPrimitiveTarget(key)
        .setAttribute('POSITION', attribute(doc, 'VEC3', new Float32Array(offsets[k]))),
    );
  mesh.setWeights(keys.map(() => 0)).setExtras({ targetNames: keys });
  await doc.transform(prune({ keepAttributes: true, keepLeaves: true }));
  await io.write(join(out, part + '.glb'), doc);
}
for (const id of Object.keys(issues)) await texture(id);
for (const [frame, source, name] of [
  ['m', 'spokes', 'kit-m'],
  ['f', 'swifts', 'kit-f'],
  ['f', 'parasol', 'kit-parasol'],
  ['f', 'rose-fan', 'kit-rose-fan'],
])
  await fit(frame, source, name);
