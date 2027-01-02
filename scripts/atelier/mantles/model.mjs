import { Quaternion, Vector3 } from 'three';
import { attribute } from '../glb.mjs';
import { makeRig } from './rig.mjs';
import { addCrown } from './crown.mjs';
const { PI, cos, sin, pow, abs, min, max, floor, sign } = Math;
const tau = 2 * PI;
const point = (x, y, z) => new Vector3(x, y, z);
const flat = (v, k) => sign(v) * pow(abs(v), k);
const step = (t) => max(0, min(1, t));
const smooth = (t) => step(t) ** 2 * (3 - 2 * step(t));
const forward = point(0, 0, 1);

// Independently weighted spreaders let a single fold fan out and close
// under the wrap again. The feet are fixed under the moving fabric.
export async function make(out, style) {
  const { name, width: w, height: h, side, reach, slant, neck, pleats, fall } = style;
  const rig = makeRig(name);
  const { doc, skin, vals, pin, grid, tube, round, ring } = rig;
  const witness = pin('crown', point(0, h + neck, 0.012));
  const tail = pin('hem', point(0, h, 0));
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
  addCrown(rig, crown, style.head, witness);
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
  rig.finish();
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
  await rig.save(out, style);
}
