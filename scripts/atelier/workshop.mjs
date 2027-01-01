import { io, model, primitive, linear, output, attribute } from './glb.mjs';
import { mkdirSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import sharp from 'sharp';
import { Matrix4 } from 'three';
import { weld } from '@gltf-transform/functions';
const { PI, cos, sin, abs, sqrt, max, min } = Math,
  TAU = 2 * PI;
const add = (a, b) => [a[0] + b[0], a[1] + b[1], a[2] + b[2]],
  sub = (a, b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]],
  mul = (a, s) => [a[0] * s, a[1] * s, a[2] * s],
  cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]],
  dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2],
  unit = (a) => mul(a, 1 / (sqrt(dot(a, a)) || 1));
const X = [1, 0, 0],
  Y = [0, 1, 0],
  Z = [0, 0, 1];
export { add, mul, cross, unit, X, Y, Z };
// Keep ornament, checkering, inlay and finish local to each part. The wood
// coordinates follow the full length of the stock under the moving light.
const palettes = {
  steel: '151520 1c1d29 282933 323441 404653 555e6a 6e7c87 95a3a7 bec3bd e4dec8 fff0d0',
  iron: '16131a 201c23 26262f 363542 3e4550 525868 717880 89919a aeaead d9d3ba fbf0d9',
  gold: '2b1816 46271d 5d3a27 765030 986538 b18448 c79756 ddb569 f1cf8f ffe7a7 fff4d2',
  bronze: '281917 35211b 53301f 694126 885633 a6733a c6924e d8a464 f2c881 ffdba1 fff0b4',
  walnut: '21151a 2d1b1b 41231c 552b21 643424 7c4129 904d2d a85f35 b47442 d9985c f0bf81',
  wood: '211318 2a181a 351c19 46231d 52291f 673021 7e4025 99542f b8723d e39a5a fdc979',
  leather: '16141b 20191e 2d2224 342728 42322e 54413a 6a5141 85694f a1825c c29b6e dabc90',
  cloth: '151a21 212730 293338 314245 3f5252 506460 61786b 809071 9da57a b9bf91 d7c493',
  seam: '1d161c 291c20 302023 3e2c29 4a362d 5a4134 775437 946a45 b67b59 c99965 e6c796',
  ivory: '4d3a2a 766047 958160 b39d72 cbb480 d7c895 ebdca7 fce4b2 ffebca fff7d3 fff6d7',
  red: '280e1a 401423 621f26 842825 9e3229 c3462d da582e e07938 e88e58 fdbe7f ffebab',
  black: '120f16 171219 1c181f 201b21 292429 302b2d 433735 5b4a3d 735944 9c8668 ae9f79',
};
export async function writeRamps() {
  const lut = Buffer.from(Object.values(palettes).join('').replaceAll(' ', ''), 'hex');
  await sharp(lut, { raw: { width: 11, height: Object.keys(palettes).length, channels: 3 } })
    .png()
    .toFile(output + 'carbine-ramps.png');
}

// Joint centres share the model's centimetre coordinates. Rigid parts
// default to Hold. Connected surfaces can supply a blend at each vertex.
export function skeleton() {
  const bones = [{ name: 'Hold', centre: [0, 0, 0] }],
    weights = [];
  return {
    bones,
    weights,
    pivot(name, centre, parent = 0) {
      return bones.push({ name, centre, parent }) - 1;
    },
  };
}

// What a glove built into a model holds, for arms that play clips: the
// centre line of each digit, and the joints that move it. See authoring/tools/arms.
const grips = fileURLToPath(new URL('../../authoring/tools/arms/grips/', import.meta.url));

// Local centimetres, X right, Y up, Z away. Each build owns a fresh mesh.
export function workshop() {
  const pts = [],
    tris = [];
  const skinNormals = [];
  const worn = [],
    held = [];
  // Everything built since start is glove and sleeve. Returns a copy of the
  // grip, which a model that moves its glove afterwards has to move too.
  function wear(start, grip) {
    worn.length = pts.length;
    worn.fill(true, start);
    return held[held.push(structuredClone(grip)) - 1];
  }
  function vert(p, skinNormal) {
    if (skinNormal) skinNormals[pts.length] = skinNormal;
    pts.push(p);
    return pts.length - 1;
  }
  function face(a, b, c, m, s = 0) {
    const u = sub(pts[b], pts[a]),
      v = sub(pts[c], pts[a]),
      n = unit(cross(u, v));
    if (dot(n, n) > 0.1) tris.push({ a, b, c, m, s, n });
  }
  function plate(a, m, s = 0) {
    for (let j = 1; j < a.length - 1; j++) face(a[0], a[j], a[j + 1], m, s);
  }
  function join(a, b, m, s = 0) {
    for (let i = 0; i < a.length; i++) {
      let j = (i + 1) % a.length;
      const k = typeof m === 'function' ? m(i) : m;
      face(a[i], b[i], a[j], k, s);
      face(b[i], b[j], a[j], k, s);
    }
  }
  function rings(rs, m, s = 0, caps = true) {
    const center = (row) => mul(row.map((i) => pts[i]).reduce(add), 1 / row.length);
    const start = center(rs[0]),
      end = center(rs.at(-1));
    if (dot(cross(sub(pts[rs[0][0]], start), sub(pts[rs[0][1]], start)), sub(end, start)) > 0)
      for (const row of rs) row.reverse();
    if (caps) plate(rs[0], typeof m === 'function' ? m(0) : m, s);
    for (let j = 1; j < rs.length; j++) join(rs[j - 1], rs[j], m, s);
    if (caps) plate(rs.at(-1).slice().reverse(), typeof m === 'function' ? m(0) : m, s);
  }
  function lathe(o, d, U, profile, n, m, s = 0, angle = PI / n, caps = true) {
    const V = unit(cross(d, U));
    rings(
      profile.map(([z, rx, ry = rx, x = 0, y = 0]) =>
        Array.from({ length: n }, (_, i) => {
          let a = angle + (i * TAU) / n;
          return vert(add(add(o, mul(d, z)), add(mul(U, x + rx * cos(a)), mul(V, y + ry * sin(a)))));
        }),
      ),
      m,
      s,
      caps,
    );
  }
  function rod(a, b, r, m, n = 10, s = 0, t = r) {
    const d = unit(sub(b, a)),
      u = unit(cross(d, abs(d[0]) > 0.94 ? Y : X));
    lathe(
      a,
      d,
      u,
      [
        [0, r],
        [dot(sub(b, a), d), t],
      ],
      n,
      m,
      s,
    );
  }
  function slab(x, y, z, w, h, l, m, s = 0) {
    rings(
      [z - l / 2, z + l / 2].map((c) =>
        [
          [-1, -1],
          [-1, 1],
          [1, 1],
          [1, -1],
        ].map(([a, b]) => vert([x + (a * w) / 2, y + (b * h) / 2, c])),
      ),
      m,
      s,
    );
  }
  function ribbon(x1, x2, outline, m, s = 0) {
    rings(
      [x1, x2].map((x) => outline.map(([z, y]) => vert([x, y, z]))),
      m,
      s,
    );
  }
  function tube(path, r, m, n = 9, s = 0) {
    const tangent = unit(sub(path[1], path[0]));
    let U = abs(tangent[0]) === 1 ? Y : X;
    const sections = path.map((p, j) => {
      const d = unit(sub(path[min(j + 1, path.length - 1)], path[max(j - 1, 0)]));
      let V = unit(cross(d, U));
      U = unit(cross(V, d));
      let rad = Array.isArray(r) ? r[j] : r;
      return Array.from({ length: n }, (_, i) => {
        const a = (i * TAU) / n;
        return vert(add(p, add(mul(U, rad * cos(a)), mul(V, rad * sin(a)))));
      });
    });
    rings(sections, m, s);
    return sections;
  }
  function badge(x, y, z, r, m, slot = true) {
    const h = x < 0 ? -1 : 1;
    lathe(
      [x, y, z],
      [h, 0, 0],
      Y,
      [
        [0, r],
        [0.09, r],
        [0.14, r * 0.77],
      ],
      12,
      m,
      0.4,
    );
    if (slot)
      rod(
        [x + h * 0.14, y - 0.24 * r, z - 0.65 * r],
        [x + h * 0.14, y + 0.24 * r, z + 0.65 * r],
        min(0.075, r * 0.13),
        'black',
        6,
        -1,
      );
  }

  function band(z, w, r, m = 'gold', n = 12, s = 0) {
    const b = min(w * 0.24, 0.085);
    lathe(
      [0, 0, z],
      Z,
      X,
      [
        [0, r - 0.095],
        [b, r],
        [w - b, r],
        [w, r - 0.095],
      ],
      n,
      m,
      s,
    );
  }
  // Leather gauntlets. Each ring follows the previous ring's local cross section.
  function fold(sections, axis, other, m, s = 0, n = 12) {
    const U = unit(axis),
      V = unit(other);
    const rows = sections.map(([x, y, z, r, b = r]) =>
      Array.from({ length: n }, (_, i) => {
        const t = (TAU * (i + 0.5)) / n;
        return vert(add([x, y, z], add(mul(U, r * cos(t)), mul(V, b * sin(t)))));
      }),
    );
    rings(rows, m, s);
    return rows;
  }
  const finger = (p, r, m = 'leather', s = 0) => {
    const v0 = unit(sub(p[1], p[0])),
      v1 = unit(sub(p.at(-1), p.at(-2))),
      r0 = r[0],
      r1 = r.at(-1);
    return tube(
      [sub(p[0], mul(v0, r0 * 0.57)), ...p, add(p.at(-1), mul(v1, r1 * 0.54)), add(p.at(-1), mul(v1, r1 * 0.74))],
      [r0 * 0.52, ...r, r1 * 0.79, r1 * 0.47],
      m,
      10,
      s,
    );
  };
  async function save(name, finish = {}) {
    await write(name, finish, () => true);
    if (!held.length) return;
    const { bones } = finish.rig;
    mkdirSync(grips, { recursive: true });
    writeFileSync(grips + name + '.json', JSON.stringify({ joints: bones, hands: held }) + '\n');
    // The same model without the hands, for arms that are a model of their own.
    if (tris.every(({ a }) => worn[a])) return;
    mkdirSync(output + 'bare', { recursive: true });
    await write('bare/' + name, finish, ({ a }) => !worn[a]);
  }
  async function write(name, { rig, woodAxis = Z, brushed = false, metalAxis = Z }, keep) {
    const { doc, mesh } = model('Redgate ' + name);
    if (rig) {
      // Author pivots on the finished grip. Convert to parent-relative offsets
      // in GLB metres, retaining the exact closed hand as the bind pose.
      const nodes = [],
        binding = [],
        skin = doc.createSkin();
      for (const { name, centre, parent } of rig.bones) {
        const [x, y, z] = centre;
        const relative = sub(centre, rig.bones[parent]?.centre ?? [0, 0, 0]);
        const joint = doc
          .createNode(name)
          .setTranslation([relative[0] * 0.01, relative[1] * 0.01, -relative[2] * 0.01]);
        if (parent !== undefined) nodes[parent].addChild(joint);
        nodes.push(joint);
        skin.addJoint(joint);
        binding.push(...new Matrix4().makeTranslation(-x * 0.01, -y * 0.01, z * 0.01).elements);
      }
      skin.setSkeleton(nodes[0]).setInverseBindMatrices(attribute(doc, 'MAT4', new Float32Array(binding)));
      doc.getRoot().listScenes()[0].listChildren()[0].setSkin(skin);
      doc.getRoot().listScenes()[0].addChild(nodes[0]);
    }
    const sums = pts.map(() => [0, 0, 0]);
    for (const { a, b, c, n } of tris) for (const i of [a, b, c]) sums[i] = add(sums[i], n);
    for (const [slot, ramp] of Object.entries(palettes)) {
      // Keep slot indices in palette order even if a future piece omits a finish.
      const material = doc.createMaterial(slot).setDoubleSided(true);
      const paint = linear('#' + ramp.split(' ')[5]);
      const supple = slot === 'leather' || slot === 'cloth' || slot === 'seam';
      const metal = slot === 'steel' || slot === 'iron' || slot === 'gold' || slot === 'bronze';
      // For Asset Studio's first-person tab. The game has finishes of its own.
      if (name.startsWith('bare/')) material.setMetallicFactor(metal ? 0.3 : 0).setRoughnessFactor(metal ? 0.5 : 0.9);
      const positions = [],
        normals = [],
        uv = [],
        colors = [],
        joints = [],
        weights = [];
      for (const { a, b, c, m, n, s } of tris) {
        if (m !== slot || !keep({ a })) continue;
        // Reflect Z into the Engine camera's -Z and reverse winding.
        for (const i of [a, c, b]) {
          const [x, y, z] = pts[i];
          positions.push(0.01 * x, 0.01 * y, -0.01 * z);
          const norm = skinNormals[i] ?? (supple ? unit(add(mul(n, 0.28), mul(unit(sums[i]), 0.72))) : n);
          normals.push(norm[0], norm[1], -norm[2]);
          // Two directions of local grain on cold-worked metal. Store the polish
          // of each facet in its colour instead of sacrificing a texture axis.
          const finish = s + (pts[i][3] ?? 0);
          colors.push(...paint.map((v) => Math.min(1, v * 1.18 ** finish)));
          if (metal && brushed) {
            if (metalAxis === Y) uv.push(y, z - 0.43 * x);
            else uv.push(z - 0.29 * x, y - 0.52 * x);
          } else if (slot === 'walnut' || slot === 'wood') {
            uv.push(dot(pts[i], woodAxis), woodAxis === Z ? y - 0.48 * x : z - 0.48 * x);
          } else uv.push(z, supple ? y - 0.48 * x : finish);
          if (rig) {
            const [joint, second = 0, blend = 0] = rig.weights[i] ?? [0];
            joints.push(joint, second, 0, 0);
            weights.push(1 - blend, blend, 0, 0);
          }
        }
      }
      if (!positions.length) continue;
      primitive(doc, mesh, material, {
        positions,
        normals,
        uv,
        colors,
        ...(rig ? { joints, weights } : {}),
      });
    }
    // Index the shared corners while preserving the normal splits along engraved edges.
    await doc.transform(weld());
    await io.write(output + name + '.glb', doc);
  }
  return { pts, vert, plate, rings, lathe, rod, slab, ribbon, tube, badge, band, fold, finger, wear, save };
}
