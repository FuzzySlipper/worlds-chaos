import { Matrix4, Quaternion, Vector3, BufferGeometry, Float32BufferAttribute } from 'three';
import { attribute, model, primitive, io } from '../glb.mjs';
import { chip, patch, size, weave } from './weave.mjs';

const { PI, cos, sin, pow, abs, min, max, floor, sign } = Math;
const tau = 2 * PI;
const point = (x, y, z) => new Vector3(x, y, z);
const flat = (v, k) => sign(v) * pow(abs(v), k);
const step = (t) => max(0, min(1, t));
const smooth = (t) => step(t) ** 2 * (3 - 2 * step(t));
const up = point(0, 1, 0),
  forward = point(0, 0, 1);

// Independently weighted spreaders let a single fold fan out and close
// under the wrap again. The feet are fixed under the moving fabric.
export async function make(out, style) {
  const { name, width: w, height: h, side, reach, slant, neck, pleats, fall } = style;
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
    const offset = parent ? new Vector3().fromArray(parent.getTranslation()) : new Vector3();
    n.setTranslation(p.clone().sub(offset).toArray());
    skin.addJoint(n);
    bind.push(...new Matrix4().makeTranslation(-p.x, -p.y, -p.z).elements);
    return skin.listJoints().length - 1;
  }
  pin('ground', point(0, 0, 0));
  const witness = pin('crown', point(0, h + neck, 0.012));
  const tail = pin('hem', point(0, h, 0));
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
  // Three weight-bearing toes, each with its own pair of shorter outriders.
  for (let j = 0; j < 3; j++) {
    const a = PI + (j * tau) / 3;
    const pole = (s, y) => point(s * sin(a), y, s * cos(a));
    tube(pole(0.09, 0.72), pole(0.196, 0.124), 0.045, 0.026, 3);
    tube(pole(0.179, 0.23), pole(0.197, 0.14), 0.04, 0.03, 29);
    round(pole(0.2, 0.109), [0.053, 0.087, 0.047], 4);
    for (const k of [-1, 0, 1]) {
      const end = pole(0.187, 0.018).add(point(0.109 * sin(a + k), 0, 0.109 * cos(a + k)));
      tube(pole(0.201, 0.106), end, 0.023, 0.012, 3);
      tube(
        end,
        pole(0.187, 0.009).add(point(0.164 * sin(a + k), 0, 0.164 * cos(a + k))),
        0.014,
        0.004,
        28,
      );
    }
  }
  // Cross-sections change from a long rounded rectangle across the mantle
  // to an ellipse close to the ground. Tier 2 is a second piece of cloth.
  const span = h - 0.16;
  function drape(tier, u, v) {
    const a = u * tau,
      front = cos(a),
      ex = sin(a),
      edge = abs(ex);
    const bib = tier === 2;
    const length = name === 'fold' ? 0.31 : name === 'sill' ? 0.147 : 0.197;
    const t = bib ? v * (length + 0.094 * pow(abs(front), 3) + 0.041 * sin(a)) + 0.026 * edge ** 3 : v;
    const raw = 1 - (1 - fall) * pow(t, name === 'reed' ? 1.27 : 1.08);
    let width = w * raw,
      depth = 0.305 + 0.067 * sin(t * PI) - 0.108 * t * t;
    let y = h - span * t - slat(edge, t);
    function slat(e, r) {
      return slant * e * e * (1 - r) + 0.045 * sin(a * 3 + 1.3) * r;
    }
    let hem =
      0.047 * sin(3 * a + style.offset) +
      0.024 * cos(7 * a - 0.6) +
      0.105 * max(0, cos(2 * a + 0.47)) ** 4;
    const k = pleats * a + 1.1 * t * sin(4 * a) + 0.56 * sin(a * 3 + style.offset);
    const fold = (0.032 * sin(k) + 0.012 * sin(2 * k) + 0.013 * cos(6 * a - 2 * t)) * (0.53 + 0.65 * t);
    width += fold;
    depth += fold;
    if (tier === 0) {
      width *= 0.78;
      depth *= 0.78;
      y -= 0.07;
    }
    if (tier === 1) {
      y += hem * t ** 5 + 0.023 * sin(23 * a) * t ** 8;
    }
    if (bib) {
      width += 0.06;
      depth += 0.07 + 0.045 * v ** 2;
      y += 0.048 + (0.046 * sin(a * 4) + 0.028 * sin(a * 11)) * v;
      if (name === 'fold') y += 0.047 * sin(a * 8) * v;
    }
    let x = width * flat(ex, 0.56 + 0.25 * t),
      z = depth * flat(front, 0.61 + 0.24 * t);
    if (tier === 1) {
      const split = pow(max(0, front), 11);
      x += split * ((u < 0.5 ? 1 : -1) * (0.009 + 0.025 * t ** 3) - 0.12 * t + 0.044 * sin(5 * t));
      z += split * (u < 0.5 ? 0.022 : 0);
    }
    return point(x + 0.055 * t * t, y, z - 0.022 * t);
  }
  const wind = (u, v) => smooth((v - 0.08) / 0.86);
  grid(44, 10, (u, t) => drape(0, u, t), 'inner', tail, wind);
  grid(128, 29, (u, t) => drape(1, u, t), 'wrap', tail, wind);
  grid(104, 14, (u, t) => drape(2, u, t), 'cape');
  grid(
    104,
    6,
    (u, v) => {
      const p = drape(2, u, 0).multiplyScalar(1 - v);
      p.y += (h + 0.117) * v;
      p.y += 0.064 * sin(v * PI);
      return p;
    },
    (u, v) => 18 + floor(5 + 1.3 * sin(9 * u * tau) + cos(11 * v)),
    0,
    undefined,
    true,
  );
  // A blunt scallop at the end of each shoulder. The rain cords pass
  // through a loop on the yoke; a plummet keeps each cord taut.
  for (const hand of [-1, 1]) {
    const p = drape(2, hand === 1 ? 0.247 : 0.753, 0.98);
    for (let i = -1; i <= 1; i++) {
      const q = p.clone().add(point(-hand * 0.011, -0.17 - 0.043 * (1 - abs(i)), 0.059 * i));
      tube(p.clone().add(point(0, 0, 0.043 * i)), q, 0.009, 0.005, 4);
      round(q, [0.017, 0.042, 0.017], i ? 29 : 51);
    }
  }
  // A single, off-centre hanging selvage. Keep its lower folds on the same
  // weight ramp as the cloth beneath it.
  if (name !== 'fold')
    grid(
      6,
      24,
      (u, v) => {
        const t = 0.155 + 0.64 * v;
        const a = 0.066 + 0.014 * sin(5 * t) + 0.012 * v;
        const p = drape(1, 1 - a + (u - 0.5) * 0.041, t);
        p.z += 0.043;
        p.y -= 0.042 * abs(u - 0.5) * v;
        return p;
      },
      'strip',
      tail,
      (u, v) => wind(u, 0.17 + 0.648 * v),
    );
  // Tufts of untwisted yarn show through the lower edge of the storm collar.
  for (let i = 0; i < 76; i++) {
    const u = (i + 0.25) / 76;
    const a = drape(2, u, 0.989);
    const b = a.clone().add(point(-a.x * 0.032, -0.042 - 0.039 * (1 + sin(i * 21.33)), a.z * 0.037));
    tube(a, b, 0.009, 0.004, i % 6 === 0 ? 28 : 3, 0, 5);
  }
  const buckle = point(0, h - 0.236, 0.46);
  if (name === 'sill') {
    tube(point(0, h - 0.236, 0.31), buckle, 0.075, 0.065, 4, 0, 16);
    ring(buckle, 0.079, 0.014, 50);
    ring(buckle, 0.059, 0.005, 33);
    round(buckle, [0.034, 0.035, 0.029], 59);
    for (let i = -1; i <= 1; i++) {
      const e = buckle.clone().add(point(i * 0.051, -0.35 + 0.09 * i, 0.011));
      tube(buckle.clone().add(point(i * 0.047, -0.059, 0)), e, 0.006, 0.004, 30);
      round(e, [0.021, 0.033, 0.021], 47 + i * 2);
      tube(e, e.clone().add(point(0, -0.106, 0)), 0.019, 0.003, 6);
    }
  } else {
    // The younger post has a closed cowl. A long seam falls down one side
    // of the mantle, leaving most of the field unbroken.
    grid(
      96,
      12,
      (u, v) => {
        const a = u * tau,
          r = 0.185 + 0.19 * (v * v);
        return point(r * sin(a), h + 0.269 - 0.243 * v + 0.027 * sin(3 * a + 1.92 * v), r * cos(a));
      },
      'inner',
    );
    if (name === 'reed') {
      for (let i = 0; i < 4; i++) {
        const p = drape(2, 0.038, 0.26 + 0.139 * i);
        p.z += 0.018;
        round(p, [0.025, 0.037, 0.017], i === 1 ? 33 : 30);
      }
    }
  }
  // A group of hollow spars across an otherwise open throat. The head
  // can turn while the shoulder and the bellows below remain quite still.
  const crown = h + neck;
  round(point(0, h + 0.109, 0), [0.31, 0.094, 0.25], 5);
  for (let i = -3; i <= 3; i++) {
    const a = i * 0.39,
      x = sin(a) * 0.16,
      z = cos(a) * 0.118;
    const foot = point(x * 1.13, h + 0.117, z),
      top = point(x * 0.82, crown + 0.03, z * 0.84);
    tube(foot, top, 0.014 + 0.004 * cos(i * 2), 0.012, 31 + (i % 3));
    tube(foot.clone().lerp(top, 0.29), foot.clone().lerp(top, 0.71), 0.018, 0.015, 30 + (i % 2));
    tube(foot.clone().lerp(top, 0.13), foot.clone().lerp(top, 0.22), 0.019, 0.018, 47);
  }
  round(point(0, (crown + h) * 0.5, -0.051), [0.072, neck * 0.59, 0.059], 'throat');
  // Rounded seed case with a continuous low brow and a row of small wet lenses.
  const section = [
    [0.411, 0],
    [0.39, 0.104],
    [0.354, 0.164],
    [0.295, 0.202],
    [0.233, 0.224],
    [0.196, 0.223],
    [0.164, 0.201],
    [0.096, 0.19],
    [0.045, 0.182],
    [0.01, 0.164],
    [-0.035, 0.118],
    [-0.079, 0.041],
    [-0.08, 0],
  ];
  const cone = style.head;
  grid(
    52,
    section.length - 1,
    (u, v) => {
      const [y, r] = section[Math.round(v * (section.length - 1))];
      const a = u * tau;
      const shell = 1 + 0.017 * sin(7 * a + v * 4) + 0.012 * sin(13 * a);
      return point(
        cone * r * shell * sin(a),
        crown + y + (r / 0.22) * 0.008 * sin(4 * a + 1),
        0.012 + cone * r * shell * cos(a) * 0.89,
      );
    },
    (u, v) => (v > 0.41 ? 'throat' : 'cowl'),
    witness,
  );
  for (let i = -3; i <= 3; i++) {
    const a = i * 0.473;
    const lens = (r, dy) =>
      point(
        sin(a) * r * cone,
        crown + 0.129 + dy + 0.018 * sin(i * 1.76),
        0.014 + cos(a) * r * 0.91 * cone,
      );
    const rr = i === 0 ? 0.044 : abs(i) === 2 ? 0.042 : 0.028;
    round(lens(0.206, 0), [rr + 0.009, rr * 0.87, 0.023], i % 2 ? 4 : 27, witness, a);
    round(lens(0.219, 0), [rr, rr * 0.82, 0.024], 1, witness, a);
    const eye = lens(0.23, 0);
    round(eye, [rr * 0.85, rr * 0.68, 0.02], 'eye', witness, a, 15, 9);
    // Each lid rolls from under the brow over a wet lens. Its pin is
    // local to the crown, so the lids still meet when the head inclines.
    const lid = pin('lid' + (i + 3), eye, skin.listJoints()[witness]);
    grid(
      16,
      7,
      (u, v) => {
        const sweep = (u - 0.5) * PI;
        const tilt = 1.02 + v * 2.36;
        const r = (rr * 0.78 + 0.009) * cos(sweep);
        return point(rr * sin(sweep), r * sin(tilt), r * cos(tilt))
          .applyAxisAngle(up, a)
          .add(eye);
      },
      (u, v) => (v < 0.16 ? 4 : 2),
      lid,
      undefined,
      true,
    );
  }
  for (const [y, r, thick, tone] of [
    [0.196, 0.217, 0.013, 27],
    [0.216, 0.224, 0.023, 5],
    [0.248, 0.22, 0.012, 28],
    [0.281, 0.21, 0.007, 4],
    [0.019, 0.158, 0.013, 4],
  ]) {
    grid(
      54,
      7,
      (u, v) => {
        const d = cone * (r + thick * cos(v * tau));
        return point(
          d * sin(u * tau),
          crown + y - thick * sin(v * tau) + 0.007 * sin(4 * u * tau + 1),
          0.015 + 0.89 * d * cos(u * tau),
        );
      },
      tone,
      witness,
    );
  }
  // The dark mouth of the bellows has small overlapping scales.
  for (let i = -4; i <= 4; i++) {
    const a = i * 0.32;
    const d = 0.166 * cone;
    round(
      point(d * sin(a), crown + 0.013, 0.01 + d * cos(a) * 0.91),
      [0.036, 0.067 - 0.002 * abs(i), 0.022],
      3 + (abs(i) % 3),
      witness,
      a,
      8,
      5,
    );
  }
  // Nine pleated leaves, tucked under the outer layer when shut.
  const origin = point(side * w * 0.821, h - slant - 0.114, 0.024);
  const fan = [];
  for (let i = 0; i <= 9; i++) fan.push(pin('leaf' + i, origin));
  const fanStart = grid(
    18,
    12,
    (u, v) => {
      const a = -0.39 + u * 1.92,
        r = v * reach * (1 + 0.1 * sin(u * PI * 2) - 0.049 * (Math.round(u * 18) % 2));
      return origin
        .clone()
        .add(point(side * r * sin(a), -r * cos(a), 0.058 * v * (Math.round(u * 18) % 2)));
    },
    'flag',
    (u) => fan[Math.round(9 * u)],
    undefined,
    side < 0,
  );
  // The valley of a pleat follows its two ribs, even when folded.
  for (let j = 0; j <= 12; j++)
    for (let i = 1; i < 18; i += 2) {
      const o = 4 * (fanStart + j * 19 + i);
      vals.joints[o + 1] = fan[(i - 1) / 2];
      vals.weights[o] = 0.5;
      vals.weights[o + 1] = 0.5;
    }
  for (let i = 0; i <= 9; i++) {
    const u = i / 9,
      a = -0.39 + u * 1.92,
      r = reach * (1.036 + 0.1 * sin(u * tau));
    const end = origin.clone().add(point(side * r * sin(a), -r * cos(a), 0));
    tube(origin, end, 0.015, 0.01, 3, fan[i]);
    round(end, [0.021, 0.021, 0.022], 31, fan[i], 0, 7, 4);
  }
  const geom = new BufferGeometry();
  geom.setAttribute('position', new Float32BufferAttribute(vals.positions, 3));
  geom.setIndex(vals.indices);
  geom.computeVertexNormals();
  vals.normals = geom.attributes.normal.array;
  primitive(doc, mesh, doc.createMaterial('woven').setDoubleSided(true), vals);
  skin.setInverseBindMatrices(attribute(doc, 'MAT4', new Float32Array(bind)));
  const spread = doc.createAnimation('signal');
  for (let i = 0; i <= 9; i++) {
    const q = new Quaternion().setFromAxisAngle(forward, (-side * (1.92 - 0.17) * i) / 9);
    const keys = doc
      .createAnimationSampler()
      .setInput(attribute(doc, 'SCALAR', new Float32Array([0, 1])))
      .setOutput(attribute(doc, 'VEC4', new Float32Array([...q.toArray(), 0, 0, 0, 1])))
      .setInterpolation('LINEAR');
    spread
      .addSampler(keys)
      .addChannel(
        doc
          .createAnimationChannel()
          .setSampler(keys)
          .setTargetNode(skin.listJoints()[fan[i]])
          .setTargetPath('rotation'),
      );
  }
  await weave(style).toFile(out + name + '.png');
  await io.write(out + name + '.glb', doc);
}
