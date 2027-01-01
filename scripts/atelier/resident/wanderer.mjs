// An unmounted star. Two small bodies travel in different planes around
// the same point. Only the little stones and their trails are in motion.
import { join } from 'node:path';
import sharp from 'sharp';
import { Vector3, SphereGeometry, OctahedronGeometry } from 'three';
import { headPiece } from './head-piece.mjs';
import { pivotJoint } from './ratchet.mjs';

const { PI, sin, cos } = Math,
  turn = 2 * PI;
const paint = [
  '522f42',
  'b65b34',
  'eda83a',
  'ffe393',
  'fffad6',
  '0c2746',
  '0e7883',
  '54e4df',
  'e5ffff',
  'ad3144',
  'ff7962',
];
function orrery(level) {
  const positions = [],
    uv = [],
    indices = [],
    paths = [];
  const center = new Vector3(181, level - 11, 70);
  function vertex(p, dye) {
    positions.push(p.x / 1000, p.y / 1000, p.z / 1000);
    uv.push((dye + 0.5) / paint.length, 0.5);
  }
  function jewel(p, r, dye, shape = new SphereGeometry(1, 10, 7)) {
    const offset = positions.length / 3,
      a = shape.attributes.position;
    for (let i = 0; i < a.count; i++)
      vertex(new Vector3().fromBufferAttribute(a, i).multiplyScalar(r).add(p), dye);
    if (shape.index) for (const i of shape.index.array) indices.push(offset + i);
    else for (let i = 0; i < a.count; i++) indices.push(offset + i);
  }
  // Eight tapered rays in two lengths, like the star on the robe.
  for (let i = 0; i < 8; i++) {
    const a = (turn * i) / 8,
      d = i % 2 ? 14 : 21,
      first = positions.length / 3;
    for (const [x, y, z] of [
      [0, d, 0],
      [-3, 4, -2],
      [0, 4, 4],
      [3, 4, -2],
    ])
      vertex(center.clone().add(new Vector3(x * cos(a) - y * sin(a), x * sin(a) + y * cos(a), z)), 3);
    for (const k of [0, 1, 2, 0, 2, 3, 0, 3, 1]) indices.push(first + k);
  }
  jewel(center, 9, 2);
  jewel(center.clone().add(new Vector3(0, 0, 3)), 7, 4);
  for (const [name, axis, r, advance, dye] of [
    ['Blue moon', new Vector3(-0.3, 0.73, 0.59).normalize(), 48, 1, 7],
    ['Red moon', new Vector3(0.66, -0.13, 0.74).normalize(), 33, -2, 10],
  ]) {
    const u = new Vector3(0, 1, 0).cross(axis).normalize(),
      v = axis.clone().cross(u);
    const at = (a, radius = r) =>
      center
        .clone()
        .addScaledVector(u, radius * cos(a))
        .addScaledVector(v, radius * sin(a));
    for (let i = 0; i < 32; i++) {
      if (i % 8 === 0) jewel(at((i * turn) / 32), 1.85, 3, new OctahedronGeometry());
      else if (i % 8 < 5) jewel(at((i * turn) / 32), 0.88, 2, new OctahedronGeometry());
    }
    const first = positions.length / 3;
    const size = advance > 0 ? 6.8 : 4.8;
    jewel(at(0), size, advance > 0 ? 6 : 9);
    jewel(at(0).add(new Vector3(-0.26, 0.34, 0.3).multiplyScalar(size)), 0.74 * size, dye);
    for (let i = 1; i < 5; i++)
      jewel(at(-Math.sign(advance) * (0.13 + 0.092 * i)), (5 - i) * 0.48, dye, new OctahedronGeometry());
    paths.push({ first, end: positions.length / 3, name, axis, advance });
  }
  function articulate(doc, p) {
    for (const { first, end, name, axis, advance } of paths) {
      const { move } = pivotJoint(
        doc,
        name,
        'head',
        center.x,
        center.y,
        center.z,
        function* (clip) {
          const idle = clip.getName() === 'Standing-Idle';
          const duration = idle ? 8 : clip.listSamplers()[0].getInput().getMax([])[0];
          const revolutions = idle ? advance : Math.sign(advance);
          for (let i = 0; i <= 64; i++) yield [(duration * i) / 64, (revolutions * turn * i) / 64];
        },
        axis,
      );
      const joints = p.getAttribute('JOINTS_0');
      for (let i = first; i < end; i++) joints.setElement(i, move.j);
    }
  }
  return { positions, indices, uv, articulate };
}
export async function wanderer(base, out) {
  await sharp(Buffer.from(paint.join(''), 'hex'), { raw: { width: paint.length, height: 1, channels: 3 } })
    .png()
    .toFile(join(out, 'sun.png'));
  for (const [id, frame, level] of [
    ['lilac', 'f', 1488],
    ['alder', 'm', 1621],
  ]) {
    const model = orrery(level);
    await headPiece(
      join(base, id + '.glb'),
      join(out, 'sun-' + frame + '.glb'),
      'wandering-sun',
      model,
      'OPAQUE',
      'wandering-sun',
      model.articulate,
    );
  }
}
