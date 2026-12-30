// Work in millimetres in the regular male bind frame. Metal, leather
// and webbing use the same swatch sheet as the civilian works.
import {
  Vector3,
  Quaternion,
  BufferGeometry,
  Float32BufferAttribute,
  BoxGeometry,
  SphereGeometry,
  CylinderGeometry,
} from 'three';
import { primitive } from '../../../glb.mjs';
import { worksDyes } from '../../works-tailor.mjs';
import { clothBand } from '../../braid.mjs';
import { headwear } from './headwear.mjs';
import { uniform } from './uniform.mjs';
import { stores } from './stores.mjs';

const palette = [
  'panel',
  'facing',
  'brass',
  'gold',
  'leather',
  'ink',
  'linen',
  'jet',
  ...Object.keys(worksDyes),
];
const vec = (p) => new Vector3(...p);
const up = new Vector3(0, 1, 0);
const { abs, max } = Math;
const sheet = () => ({
  positions: [],
  normals: [],
  colors: [],
  joints: [],
  weights: [],
  indices: [],
  uv: [],
});

function equipment(doc) {
  const skin = doc.getRoot().listSkins()[0],
    joints = skin.listJoints();
  const mesh = doc.getRoot().listMeshes()[0];
  const cloth = mesh.listPrimitives().flatMap((p) => {
    const a = p.getAttribute('POSITION'),
      points = [];
    for (let i = 0; i < a.getCount(); i++) {
      const [x, y, z] = a.getElement(i, []).map((t) => t * 1000);
      if (abs(x) < 248 && y > 850) points.push({ x, y, z });
    }
    return points;
  });
  function surface(x, y, side = 1) {
    let z = 0;
    for (const point of cloth) {
      const d = (point.x - x) ** 2 + (point.y - y) ** 2;
      if (d < 4600) z = max(z, point.z * side - 0.011 * d);
    }
    return side * z;
  }
  function shoulder(x, z) {
    let y = 0;
    for (const p of cloth) y = max(y, p.y - 0.019 * ((p.x - x) ** 2 + (p.z - z) ** 2));
    return y;
  }
  // The three material slots also take care of headdress dye. No
  // extra draw per button, cartridge, rolled edge or length of braid.
  const parts = { notions: sheet(), panel: sheet(), facing: sheet() };
  function sew(g, id, joint = 'spine_04', value = 1) {
    const p = parts[id] ?? parts.notions,
      offset = p.positions.length / 3,
      swatch = palette.indexOf(id);
    const bone = joints.findIndex((b) => b.getName() === joint);
    const { position, normal, uv } = g.attributes;
    for (let i = 0; i < position.count; i++) {
      p.positions.push(position.getX(i) / 1000, position.getY(i) / 1000, position.getZ(i) / 1000);
      p.normals.push(normal.getX(i), normal.getY(i), normal.getZ(i));
      p.uv.push(0.02 + 0.96 * uv.getX(i), (swatch + 0.02 + 0.96 * uv.getY(i)) / palette.length);
      const c = typeof value === 'function' ? value(uv.getX(i), uv.getY(i)) : value;
      p.colors.push(c, c, c);
      p.joints.push(bone, 0, 0, 0);
      p.weights.push(1, 0, 0, 0);
    }
    for (const i of g.index.array) p.indices.push(offset + i);
  }
  function panel(id, n, m, vertex, joint, value) {
    const positions = [],
      uv = [],
      ix = [],
      g = new BufferGeometry();
    for (let j = 0; j <= m; j++)
      for (let i = 0; i <= n; i++) {
        positions.push(...vertex(i / n, j / m));
        uv.push(i / n, j / m);
        if (i < n && j < m) {
          const a = j * (n + 1) + i,
            b = a + n + 1;
          ix.push(a, a + 1, b, b, a + 1, b + 1);
        }
      }
    g.setAttribute('position', new Float32BufferAttribute(positions, 3));
    g.setAttribute('uv', new Float32BufferAttribute(uv, 2));
    g.setIndex(ix);
    g.computeVertexNormals();
    sew(g, id, joint, value);
  }
  function rod(id, a, b, r, joint, r2 = r, sides = 10) {
    const d = vec(b).sub(vec(a));
    const g = new CylinderGeometry(r2, r, d.length(), sides);
    g.applyQuaternion(new Quaternion().setFromUnitVectors(up, d.normalize()));
    g.translate(...vec(a).lerp(vec(b), 0.5).toArray());
    sew(g, id, joint);
  }
  function box(id, at, size, joint, angle = 0) {
    const g = new BoxGeometry(...size);
    g.rotateZ(angle);
    g.translate(...at);
    sew(g, id, joint);
  }
  function stud(id, at, size, joint) {
    const g = new SphereGeometry(1, 10, 6);
    g.scale(...size);
    g.translate(...at);
    sew(g, id, joint);
  }
  function bar(id, a, b, width, depth, joint) {
    const d = vec(b).sub(vec(a));
    const g = new BoxGeometry(width, d.length(), depth);
    g.applyQuaternion(new Quaternion().setFromUnitVectors(up, d.normalize()));
    g.translate(...vec(a).lerp(vec(b), 0.5).toArray());
    sew(g, id, joint);
  }
  function finish() {
    for (const body of mesh.listPrimitives()) body.dispose();
    for (const [name, piece] of Object.entries(parts)) {
      const material = doc.createMaterial(name).setDoubleSided(true).setRoughnessFactor(0.92);
      primitive(doc, mesh, material, piece);
    }
  }
  function sleeve(dye, level, width, depth) {
    // Project along the bind-pose upper arm, letting the actual sleeve
    // carry the chevrons through both a salute and a march.
    const coat = mesh.listPrimitives().find((p) => p.getMaterial().getName() === 'outer');
    clothBand(coat, parts[dye] ?? parts.notions, palette, dye, 1.07, 1.435, ([x, y, z]) => {
      const dx = abs(x) * 1000 - 180,
        dy = y * 1000 - 1368;
      const d = 0.576 * dx - 0.817 * dy,
        h = 0.817 * dx + 0.576 * dy;
      const u = 0.5 + (Math.atan2(z * 1000 + 19, max(0, h)) - 0.46) / 1.76;
      return { u, v: (d - level + depth * abs(2 * u - 1)) / width, inside: h < 0 };
    });
  }
  return { panel, rod, box, stud, bar, shoulder, surface, finish, sleeve };
}

export function fitKit(doc, job) {
  const tools = equipment(doc);
  headwear(tools, job);
  uniform(tools, job);
  stores(tools, job);
  tools.finish();
}
