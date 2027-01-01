// A previous face in a railway case. The back of the casing sits at z=0,
// the feet at y=0. Dimensions below are in mm, looking at the ticket desk.
import {
  BoxGeometry,
  CylinderGeometry,
  Matrix4,
  PlaneGeometry,
  SphereGeometry,
  TorusGeometry,
} from 'three';
import sharp from 'sharp';
import { join } from 'node:path';
import { model, primitive, attribute, io } from '../glb.mjs';
import { letter } from '../railway.mjs';

const { PI, cos, sin } = Math;
const paints = {
  walnut: 0x693b2e,
  shadow: 0x381f21,
  edge: 0x94523a,
  brass: 0xc98b41,
  gold: 0xf1c46e,
  rim: 0x81512d,
  enamel: 0x143b42,
  silk: 0x42232c,
  felt: 0x191622,
  copper: 0xab5e38,
  pearl: 0xffe3b3,
  black: 0x161c24,
};
const slots = Object.keys(paints);
async function chart(file) {
  const data = Buffer.alloc(128 * 128 * 3);
  function rect(x, y, w, h, c) {
    for (let j = y; j < y + h; j++)
      for (let i = x; i < x + w; i++) data.writeUIntBE(c, 3 * (j * 128 + i), 3);
  }
  // The same lettering and calls as the departures board in this room.
  for (const [i, word] of ['NORTHBANK', 'REDGATE', '06.40', '08.10', 'LIDA   I'].entries()) {
    rect(0, 16 * i, 64, 16, [0x174441, 0x732929, 0x174441, 0x732929, 0xc6893e][i]);
    letter(rect, word, 33 - 3 * word.length, 16 * i + 4, 1, i === 4 ? 0x301e25 : 0xffebbb);
  }
  for (const [i, id] of slots.entries()) {
    rect(64, 10 * i, 64, 10, paints[id]);
    for (let j = 0; j < 64; j++) {
      const grain = sin(j * 0.7 + i) + sin(j * 0.24);
      const shift = Math.round(grain * [5, 3, 4, 5, 5, 3, 2, 2, 1, 4, 3, 1][i]);
      for (let k = 0; k < 10; k++)
        for (let b = 0; b < 3; b++) {
          const ix = 3 * ((10 * i + k) * 128 + 64 + j) + b;
          data[ix] = Math.min(255, Math.max(0, data[ix] + shift));
        }
    }
  }
  await sharp(data, { raw: { width: 128, height: 128, channels: 3 } })
    .png()
    .toFile(file);
}

const batch = () => ({
  positions: [],
  normals: [],
  uv: [],
  colors: [],
  indices: [],
  joints: [],
  weights: [],
});
function vertex(buf, p, n, uv, bone = 0) {
  buf.positions.push(...p.map((x) => x * 0.001));
  buf.normals.push(...n);
  buf.uv.push(...uv);
  buf.colors.push(1, 1, 1);
  buf.joints.push(bone, 0, 0, 0);
  buf.weights.push(1, 0, 0, 0);
}

function cabinet() {
  const out = batch();
  function add(geo, id, x, y, z, bone = 0) {
    const slot = slots.indexOf(id);
    geo.translate(x, y, z);
    const offset = out.positions.length / 3;
    for (const i of geo.index.array) out.indices.push(offset + i);
    const { position: p, normal: n, uv } = geo.attributes;
    for (let i = 0; i < p.count; i++) {
      const px = p.getX(i),
        py = p.getY(i),
        pz = p.getZ(i);
      const coord =
        slot < 0
          ? [uv.getX(i) * 0.499, (id + 1 - uv.getY(i)) * 0.125]
          : [(65 + Math.abs((px + 0.06 * py + 0.31 * pz) % 61)) / 128, (slot * 10 + 5) / 128];
      vertex(out, [px, py, pz], [n.getX(i), n.getY(i), n.getZ(i)], coord, bone);
    }
  }
  const box = (id, x, y, z, w, h, d, j = 0) => add(new BoxGeometry(w, h, d), id, x, y, z, j);
  const bead = (id, x, y, z, r, h = r, d = r) =>
    add(new SphereGeometry(1, 12, 8).scale(r, h, d), id, x, y, z);
  const ring = (id, w, h, z, t) => add(new TorusGeometry(1, t / w, 8, 48).scale(w, h, w), id, 0, 307, z);
  const pin = (id, x, y, z, r, h) => add(new CylinderGeometry(r, r, h, 14), id, x, y, z);
  // Blackwood foot, turned stiles and a round pediment.
  box('shadow', 0, 13, 61, 297, 26, 122);
  box('brass', 0, 27, 60, 288, 5, 118);
  box('edge', 0, 34, 57, 280, 10, 113);
  box('walnut', 0, 177, 44, 258, 280, 88);
  add(new CylinderGeometry(129, 129, 88, 48).rotateX(PI / 2), 'walnut', 0, 307, 44);
  box('enamel', 0, 243, 90, 215, 176, 8);
  box('shadow', 0, 170, 95, 262, 14, 22);
  box('gold', 0, 175, 102, 259, 4, 10);
  for (const s of [-1, 1]) {
    const x = 119 * s;
    box('edge', x, 180, 92, 24, 280, 24);
    pin('brass', x, 246, 107, 8, 133);
    for (const y of [189, 295, 312]) pin('gold', x, y, 107, 13, 7);
    for (const y of [57, 144]) bead('brass', x, y, 108, 7);
    for (const i of [-1, 0, 1]) {
      const a = s * (0.83 + 0.19 * i);
      bead('gold', 117 * sin(a), 307 + 117 * cos(a), 90, 4);
    }
  }
  box('shadow', 0, 55, 93, 168, 35, 10);
  box('brass', 0, 55, 99, 143, 28, 4);
  add(new PlaneGeometry(116, 29), 4, 0, 55, 102);
  // A reversible enamel destination flap, on trunnions outside the frame.
  box('felt', 0, 117, 90, 211, 85, 4);
  for (const s of [-1, 1]) box('brass', s * 101, 117, 106, 8, 15, 32);
  box('brass', 0, 117, 110, 192, 73, 9, 1);
  for (let i = 0; i <= 1; i++) {
    const side = 1 - i * 2;
    add(new PlaneGeometry(186, 33).rotateX(PI * i), i, 0, 117 + 16.5 * side, 110 + 5 * side, 1);
    add(new PlaneGeometry(186, 33).rotateX(PI * i), i + 2, 0, 117 - 16.5 * side, 110 + 5 * side, 1);
  }
  // Raised bezel and the dark bed behind the eye and mouth openings.
  bead('silk', 0, 307, 91, 110, 117, 10);
  ring('shadow', 106, 115, 92, 9);
  ring('brass', 104, 113, 98, 5);
  ring('gold', 99, 108, 100, 2);
  ring('copper', 88, 99, 97, 3);
  bead('felt', 0, 301, 97, 70, 86, 9);
  for (let i = 0; i < 30; i++) {
    const a = (2 * PI * i) / 30;
    bead(i % 5 ? 'brass' : 'gold', 94 * sin(a), 307 + 104 * cos(a), 101, i % 5 ? 2 : 4);
  }
  // Pull ring, bell and acorn finial.
  for (const sign of [-1, 1]) {
    add(new CylinderGeometry(7, 7, 29, 12).rotateZ(PI / 2), 'brass', sign * 142, 206, 47);
    add(new TorusGeometry(21, 5, 6, 18), 'brass', sign * 157, 186, 47);
  }
  pin('rim', 0, 434, 46, 34, 15);
  pin('gold', 0, 443, 46, 39, 6);
  bead('brass', 0, 444, 46, 34, 24, 34);
  pin('rim', 0, 468, 46, 5, 11);
  bead('gold', 0, 476, 46, 7);
  return out;
}

// Clip Lida's fitted head at the painted rim. Carry the original UVs and
// expression deltas across the new edge. Only the lips and jaw can move.
function cameo(source, distance) {
  const mesh = source
    .getRoot()
    .listMeshes()
    .find((m) => m.getName() === 'face');
  const p = mesh.listPrimitives()[0],
    idx = p.getIndices().getArray();
  const morph = (name) =>
    p.listTargets()[mesh.getExtras().targetNames.indexOf(name)].getAttribute('POSITION');
  const pos = p.getAttribute('POSITION'),
    normal = p.getAttribute('NORMAL'),
    uv = p.getAttribute('TEXCOORD_0');
  const blinks = ['blink_L', 'blink_R'].map(morph),
    mouths = ['mouth_open', 'mouth_oh'].map(morph);
  const out = batch(),
    keys = [[], []],
    ids = new Map();
  const verts = Array.from({ length: pos.getCount() }, (_, i) => {
    const xyz = pos
      .getElement(i, [])
      .map((v, j) => 1000 * (v + blinks.reduce((sum, m) => sum + m.getElement(i, [])[j], 0)));
    const [x, y, z] = xyz;
    const edge = Math.min(distance(x, y, z) + 1, z - 34);
    const fade = Math.max(0, Math.min(1, edge / 33));
    const shape = mouths.flatMap((m) => m.getElement(i, []).map((v, k) => v * fade * (k === 2 ? 0.7 : 1)));
    return {
      i,
      edge,
      v: [
        x,
        y - 1156,
        99 + (z - 41) * 0.69,
        ...normal.getElement(i, []),
        ...uv.getElement(i, []),
        ...shape,
      ],
    };
  });
  function index({ i, v }) {
    if (ids.has(i)) return ids.get(i);
    const id = out.positions.length / 3;
    vertex(out, v.slice(0, 3), v.slice(3, 6), v.slice(6, 8));
    for (let j = 0; j < 2; j++) keys[j].push(...v.slice(8 + j * 3, 11 + j * 3));
    ids.set(i, id);
    return id;
  }
  function clip(a, b) {
    const t = a.edge / (a.edge - b.edge);
    return index({
      i: [Math.min(a.i, b.i), Math.max(a.i, b.i)].join('-'),
      v: a.v.map((v, k) => v + t * (b.v[k] - v)),
    });
  }
  for (let i = 0; i < idx.length; i += 3) {
    const ring = [];
    for (let j = 0; j < 3; j++) {
      const a = verts[idx[i + j]],
        b = verts[idx[i + ((j + 1) % 3)]];
      if (a.edge >= 0) ring.push(index(a));
      if (a.edge >= 0 !== b.edge >= 0) ring.push(clip(a, b));
    }
    for (let j = 1; j < ring.length - 1; j++) out.indices.push(ring[0], ring[j], ring[j + 1]);
  }
  return { out, keys };
}
export async function makeCaller(source, folder, distance) {
  const { doc, mesh } = model('Northbank and Redgate');
  const base = doc.createNode('Case'),
    flap = doc.createNode('Departure').setTranslation([0, 0.117, 0.11]);
  const node = doc.getRoot().listNodes()[0];
  node.addChild(base);
  base.addChild(flap);
  node.setSkin(
    doc
      .createSkin()
      .addJoint(base)
      .addJoint(flap)
      .setSkeleton(base)
      .setInverseBindMatrices(
        attribute(
          doc,
          'MAT4',
          new Float32Array([
            ...new Matrix4().elements,
            ...new Matrix4().makeTranslation(0, -0.117, -0.11).elements,
          ]),
        ),
      ),
  );
  await chart(join(folder, 'station-call.png'));
  const { out, keys } = cameo(source, distance);
  primitive(doc, mesh, doc.createMaterial('porcelain').setDoubleSided(true), out);
  const wood = cabinet();
  primitive(doc, mesh, doc.createMaterial('cabinet').setDoubleSided(true), wood);
  const names = ['mouth_open', 'mouth_oh'];
  mesh.setWeights([0, 0]).setExtras({ targetNames: names });
  for (const [i, p] of mesh.listPrimitives().entries()) {
    for (const [j, name] of names.entries()) {
      const delta = i === 0 ? Float32Array.from(keys[j]) : new Float32Array(wood.positions.length);
      p.addTarget(doc.createPrimitiveTarget(name).setAttribute('POSITION', attribute(doc, 'VEC3', delta)));
    }
  }
  const times = [0, 3.48, 3.58, 3.73, 3.88, 4, 7.48, 7.58, 7.73, 7.88, 8];
  const angles = [0, 0, -0.1, 0.44, 0.89, 1, 1, 1.04, 1.56, 1.94, 2];
  const sampler = doc
    .createAnimationSampler()
    .setInput(attribute(doc, 'SCALAR', Float32Array.from(times)))
    .setOutput(
      attribute(
        doc,
        'VEC4',
        Float32Array.from(angles.flatMap((a) => [sin((a * PI) / 2), 0, 0, cos((a * PI) / 2)])),
      ),
    );
  doc
    .createAnimation('Next departure')
    .addSampler(sampler)
    .addChannel(
      doc.createAnimationChannel().setTargetNode(flap).setTargetPath('rotation').setSampler(sampler),
    );
  await io.write(join(folder, 'station-call.glb'), doc);
}
