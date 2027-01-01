import { Matrix4, Vector3, BufferGeometry, Float32BufferAttribute } from 'three';
import { attribute, model, primitive, io } from '../glb.mjs';
import { chip, patch, size, weave } from './weave.mjs';

const { PI, sin, cos, abs } = Math;
const tau = 2 * PI;
const up = new Vector3(0, 1, 0),
  forward = new Vector3(0, 0, 1);
const point = (x, y, z) => new Vector3(x, y, z);

export function makeRig(name) {
  const { doc, mesh } = model(name);
  const root = doc.getRoot(),
    scene = root.listScenes()[0];
  const skin = doc.createSkin(name),
    bind = [];
  scene.listChildren()[0].setSkin(skin);
  const base = doc.createNode('ground');
  scene.addChild(base);
  skin.setSkeleton(base);
  function pin(j, p, parent) {
    const n = j === 'ground' ? base : doc.createNode(j);
    if (n !== base) (parent ?? base).addChild(n);
    const offset = parent
      ? new Vector3().fromArray(parent.getWorldMatrix().slice(12, 15))
      : new Vector3();
    n.setTranslation(p.clone().sub(offset).toArray());
    skin.addJoint(n);
    bind.push(...new Matrix4().makeTranslation(-p.x, -p.y, -p.z).elements);
    return skin.listJoints().length - 1;
  }
  pin('ground', point(0, 0, 0));
  const vals = { positions: [], colors: [], uv: [], indices: [], joints: [], weights: [] };
  function vertex(p, coord, bone = 0, weight = 1) {
    const id = vals.positions.length / 3;
    vals.positions.push(...p.toArray());
    vals.colors.push(1, 1, 1);
    vals.uv.push(...coord);
    vals.joints.push(bone, 0, 0, 0);
    vals.weights.push(weight, 1 - weight, 0, 0);
    return id;
  }
  function grid(n, m, fn, paint, bone = 0, weight = () => 1, flip = false) {
    const start = vals.positions.length / 3;
    for (let j = 0; j <= m; j++)
      for (let i = 0; i <= n; i++) {
        const u = i / n,
          v = j / m,
          p = fn(u, v);
        const pick = typeof paint === 'function' ? paint(u, v) : paint;
        let coord;
        if (typeof pick === 'number') coord = chip(pick);
        else {
          const [x, y, a, b] = patch[pick];
          coord = [(x + 0.5 + u * (a - 1)) / size, (y + 0.5 + v * (b - 1)) / size];
        }
        const joint = typeof bone === 'function' ? bone(u, v) : bone;
        const q = vertex(p, coord, joint, weight(u, v));
        if (i && j) {
          const a = q - n - 2,
            b = a + 1,
            c = q - 1,
            d = q;
          vals.indices.push(...(flip ? [a, b, c, b, d, c] : [a, c, b, b, c, d]));
        }
      }
    return start;
  }
  function tube(p, q, r, end, colour, joint = 0, sides = 8) {
    const d = q.clone().sub(p).normalize();
    const x = point(0, 0, 0)
      .crossVectors(d, abs(d.z) < 0.9 ? forward : up)
      .normalize();
    const z = point(0, 0, 0).crossVectors(x, d);
    grid(
      sides,
      1,
      (u, v) =>
        p
          .clone()
          .lerp(q, v)
          .addScaledVector(x, (v ? end : r) * sin(u * tau))
          .addScaledVector(z, (v ? end : r) * cos(u * tau)),
      colour,
      joint,
      undefined,
      true,
    );
  }
  function round(p, r, colour, joint = 0, yaw = 0, n = 12, m = 7) {
    grid(
      n,
      m,
      (u, v) => {
        const a = (u - 0.5) * tau,
          b = (0.5 - v) * PI;
        return point(r[0] * cos(b) * sin(a), r[1] * sin(b), r[2] * cos(b) * cos(a))
          .applyAxisAngle(up, yaw)
          .add(p);
      },
      colour,
      joint,
    );
  }
  function ring(p, r, t, colour, joint = 0) {
    grid(
      24,
      6,
      (u, v) => {
        const a = u * tau,
          b = v * tau;
        return p.clone().add(point(sin(a) * (r + cos(b) * t), cos(a) * (r + cos(b) * t), sin(b) * t));
      },
      colour,
      joint,
    );
  }

  function finish() {
    const geom = new BufferGeometry();
    geom.setAttribute('position', new Float32BufferAttribute(vals.positions, 3));
    geom.setIndex(vals.indices);
    geom.computeVertexNormals();
    vals.normals = geom.attributes.normal.array;
    primitive(doc, mesh, doc.createMaterial('woven').setDoubleSided(true), vals);
    skin.setInverseBindMatrices(attribute(doc, 'MAT4', new Float32Array(bind)));
  }
  async function save(out, style) {
    await weave(style).toFile(out + name + '.png');
    await io.write(out + name + '.glb', doc);
  }
  return { doc, skin, vals, pin, grid, tube, round, ring, finish, save };
}
