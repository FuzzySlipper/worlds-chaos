import { Vector3, Quaternion, Euler, Matrix4, BufferGeometry, Float32BufferAttribute } from 'three';
import { model, io, primitive, attribute, output } from '../glb.mjs';
import { clay } from './clay.mjs';

const { sin, cos, PI, max, min, abs, sign, floor } = Math;
export const turn = 2 * PI;
export const pt = (x = 0, y = 0, z = 0) => new Vector3(x, y, z);
export const rot = (x = 0, y = 0, z = 0) => new Quaternion().setFromEuler(new Euler(x, y, z, 'YXZ'));
export const arc = (v, k) => sign(v) * abs(v) ** k;
export const up = pt(0, 1, 0),
  forward = pt(0, 0, 1),
  right = pt(1, 0, 0);
export const ease = (x) => {
  const s = max(0, min(1, x));
  return s * s * (3 - 2 * s);
};
export const pulse = (t, a, b, c, d) => ease((t - a) / (b - a)) - ease((t - c) / (d - c));

export function sculpt(style) {
  const atlas = clay(style),
    { doc, mesh } = model(style.id),
    root = doc.getRoot();
  const scene = root.listScenes()[0],
    skin = doc.createSkin('choir'),
    bind = [],
    joints = [];
  scene.listChildren()[0].setSkin(skin);
  function pin(name, p, parent) {
    const bone = doc.createNode(name);
    if (parent == null) {
      scene.addChild(bone);
      skin.setSkeleton(bone);
    } else joints[parent].bone.addChild(bone);
    bone.setTranslation(
      p
        .clone()
        .sub(joints[parent]?.p ?? pt())
        .toArray(),
    );
    skin.addJoint(bone);
    bind.push(...new Matrix4().makeTranslation(-p.x, -p.y, -p.z).elements);
    joints.push({ bone, p });
    return joints.length - 1;
  }
  pin('ground', pt());
  const vals = { positions: [], colors: [], normals: [], uv: [], indices: [], joints: [], weights: [] };
  function grid(n, m, bone, paint, f, reverse = false) {
    // Spare the tight arcs on the eyelids and the little holes along
    // the ear. Broad surfaces take their smallest marks from the atlas.
    if (n > 20) n = Math.round(n * 0.72);
    if (m > 18) m = Math.round(m * 0.72);
    if (n === 24 && m === 16) {
      n = 14;
      m = 10;
    }
    for (let j = 0; j <= m; j++)
      for (let i = 0; i <= n; i++) {
        const u = i / n,
          v = j / m,
          label = typeof paint === 'function' ? paint(u, v) : paint;
        const relief = typeof label === 'number' ? 0 : atlas.sample(label, u, v);
        vals.positions.push(...f(u, v, relief).toArray());
        vals.colors.push(1, 1, 1);
        vals.uv.push(...atlas.uv(label, u, v));
        vals.joints.push(bone, 0, 0, 0);
        vals.weights.push(1, 0, 0, 0);
        const d = vals.positions.length / 3 - 1,
          c = d - 1,
          b = d - 1 - n,
          a = b - 1;
        if (i && j) vals.indices.push(...(reverse ? [a, b, c, b, d, c] : [a, c, b, b, c, d]));
      }
  }
  function egg(bone, p, r, label, orientation = rot(), n = 24, m = 16, bump = 0.5, k = 1) {
    grid(n, m, bone, label, (u, v, s) => {
      const a = (u - 0.5) * turn,
        t = (0.5 - v) * PI;
      const f = arc(cos(t), k),
        d = s * bump * f;
      return pt((r[0] + d) * f * sin(a), r[1] * arc(sin(t), k), (r[2] + d) * f * cos(a))
        .applyQuaternion(orientation)
        .add(p);
    });
  }
  // Sections of one continuous thrown vessel, from lip to foot.
  // Each row gives height, two radii and the offset of the centre.
  function vessel(bone, rows, label, n = 84, m = 52, bump = 1) {
    grid(n, m, bone, label, (u, v, s) => {
      const row = v * (rows.length - 1),
        i = min(floor(row), rows.length - 2),
        t = row - i;
      const blend = (j) => (rows[i][j] ?? 0) * (1 - t) + (rows[i + 1][j] ?? 0) * t;
      const a = (u - 0.5) * turn,
        cut = s * bump * sin(PI * v) ** 0.33;
      return pt(blend(3) + sin(a) * (blend(1) + cut), blend(0), blend(4) + cos(a) * (blend(2) + cut));
    });
  }
  // Parallel transport prevents a seam or flip around the bend of a scroll.
  function pipe(bone, path, radius, label, n = 16, m = 32, axis = forward, bump = 0.35) {
    const rows = [];
    let z = axis.clone();
    for (let j = 0; j <= m; j++) {
      const v = j / m,
        p = path(v),
        t = path(min(1, v + 0.0001))
          .sub(path(max(0, v - 0.0001)))
          .normalize();
      if (abs(t.dot(z)) > 0.9999) z = abs(t.y) < 0.97 ? up.clone() : right.clone();
      const x = t.clone().cross(z).normalize();
      z = x.clone().cross(t);
      const r = typeof radius === 'function' ? radius(v) : radius;
      rows.push({ x, z, p, r });
    }
    grid(
      n,
      m,
      bone,
      label,
      (u, v, s) => {
        const { x, z, p, r } = rows[Math.round(m * v)];
        const a = (u - 0.5) * turn;
        return p
          .clone()
          .addScaledVector(x, sin(a) * (r + s * bump))
          .addScaledVector(z, cos(a) * (r + s * bump));
      },
      true,
    );
  }
  function tube(bone, p, q, r, end, label, n = 12, m = 1) {
    pipe(
      bone,
      (t) => p.clone().lerp(q, t),
      (t) => r + (end - r) * t,
      label,
      n,
      m,
    );
  }
  function ring(bone, p, rx, ry, thick, paint, orientation = rot(), n = 48) {
    pipe(
      bone,
      (t) =>
        pt(rx * sin(t * turn), ry * cos(t * turn), 0)
          .applyQuaternion(orientation)
          .add(p),
      thick,
      paint,
      10,
      n,
      forward.clone().applyQuaternion(orientation),
      0,
    );
  }
  // Motion is sampled once at authoring time and remains ordinary glTF.
  const motion = [];
  function animate(f) {
    motion.push(f);
  }
  async function save() {
    const geo = new BufferGeometry();
    geo.setAttribute('position', new Float32BufferAttribute(vals.positions, 3));
    geo.setIndex(vals.indices);
    geo.computeVertexNormals();
    vals.normals = geo.attributes.normal.array;
    primitive(doc, mesh, doc.createMaterial('slip').setDoubleSided(true), vals);
    skin.setInverseBindMatrices(attribute(doc, 'MAT4', new Float32Array(bind)));
    const clip = doc.createAnimation('Sounding'),
      tracks = new Map();
    const times = Array.from({ length: 301 }, (_, i) => i / 30);
    function key(id, pos, q, scale) {
      if (!tracks.has(id)) tracks.set(id, { translation: [], rotation: [], scale: [] });
      const k = tracks.get(id);
      if (pos) k.translation.push(...pos.toArray());
      if (q) k.rotation.push(...q.toArray());
      if (scale) k.scale.push(...scale.toArray());
    }
    for (const t of times) for (const f of motion) f(t, key);
    const input = attribute(doc, 'SCALAR', new Float32Array(times));
    for (const [id, k] of tracks)
      for (const [path, v] of Object.entries(k)) {
        if (!v.length) continue;
        const out = attribute(doc, path === 'rotation' ? 'VEC4' : 'VEC3', new Float32Array(v));
        const curve = doc
          .createAnimationSampler()
          .setInput(input)
          .setOutput(out)
          .setInterpolation('LINEAR');
        clip
          .addSampler(curve)
          .addChannel(
            doc
              .createAnimationChannel()
              .setSampler(curve)
              .setTargetNode(joints[id].bone)
              .setTargetPath(path),
          );
      }
    const dest = output + 'choir/' + style.id;
    await atlas.save(dest);
    await io.write(dest + '.glb', doc);
  }
  return { pin, grid, egg, vessel, pipe, tube, ring, animate, save };
}
