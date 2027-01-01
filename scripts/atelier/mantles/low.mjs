// The standing animal gathers its coat up in three skirts to run. The two
// leading feet take the load on impact. The third pushes from far behind.
import { makeRig } from './rig.mjs';
import { addCrown } from './crown.mjs';
import { point, rotate, strike } from './stride.mjs';
import { fitTools } from './tools.mjs';

const { sin, cos, abs, PI, max, pow, sign } = Math,
  tau = PI * 2;
const flat = (x, p) => sign(x) * abs(x) ** p;
const down = point(0, -1, 0);

function legs(rig, style) {
  const { hip, spread, weight } = style;
  const { tube, round, pin } = rig;
  const result = [];
  for (const [i, side] of [-1, 0, 1].entries()) {
    const start = point(0.245 * side, hip, side ? 0.072 : -0.209);
    const foot = point(spread * 0.74 * side, 0.1, side ? 0.44 : -0.87 * spread);
    const knee = point(spread * 1.08 * side, hip + 0.22, side ? 0.2 : -1.12 * spread);
    const thigh = pin('root' + i, start),
      shin = pin('knee' + i, knee),
      ankle = pin('foot' + i, foot);
    const upper = start.distanceTo(knee),
      lower = knee.distanceTo(foot);
    const pole = knee.clone().sub(start.clone().lerp(foot, 0.5));
    result.push({ start, knee, foot, upper, lower, pole, thigh, shin, ankle });
    const at = (t) => start.clone().lerp(knee, t);
    const below = (t) => knee.clone().lerp(foot, t);
    const w = weight * (side ? 1 : 1.14);
    tube(start, at(0.65), 0.14 * w, 0.106 * w, 3, thigh, 12);
    tube(at(0.61), knee, 0.106 * w, 0.068 * w, 6, thigh, 12);
    // The guards are wrapped in felt. Between them the hollow paired
    // spars have the same polish as the ones visible at the throat.
    for (let n = 0; n < 6; n++) {
      const t = 0.27 + n * 0.093;
      tube(
        at(t),
        at(t + 0.094),
        (0.167 - 0.043 * t) * w,
        (0.162 - 0.044 * t) * w,
        11 + (n % 3),
        thigh,
        12,
      );
    }
    tube(at(0.8), at(0.837), 0.112 * w, 0.106 * w, 31, thigh, 12);
    round(knee, [0.116 * w, 0.132 * w, 0.12 * w], 3, shin);
    round(knee.clone().add(point(0, 0.022, 0.06 * w)), [0.108 * w, 0.116 * w, 0.078 * w], 21, shin);
    round(knee.clone().add(point(0, 0.022, 0.13 * w)), [0.049 * w, 0.05 * w, 0.022 * w], 48, shin);
    round(knee.clone().add(point(0, 0.022, 0.144 * w)), [0.031 * w, 0.032 * w, 0.019 * w], 33, shin);
    const cross = point(side ? 0.038 : 0, 0, side ? 0 : 0.04).multiplyScalar(w);
    for (const s of [-1, 1]) {
      tube(
        below(0.08).addScaledVector(cross, s),
        below(0.77).addScaledVector(cross, s * 0.52),
        0.033 * w,
        0.023 * w,
        s > 0 ? 30 : 28,
        shin,
      );
    }
    tube(below(0.27), below(0.36), 0.101 * w, 0.09 * w, 27, shin);
    tube(below(0.31), below(0.342), 0.104 * w, 0.096 * w, 33, shin);
    tube(below(0.46), below(0.55), 0.092 * w, 0.104 * w, 5, shin);
    tube(below(0.55), below(0.86), 0.104 * w, 0.054 * w, 3, shin);
    tube(below(0.86), foot, 0.054 * w, 0.046 * w, 2, shin);
    for (let n = 0; n < 3; n++) {
      tube(
        below(0.53 + n * 0.05),
        below(0.566 + n * 0.05),
        (0.11 - n * 0.008) * w,
        (0.108 - n * 0.008) * w,
        n === 0 ? 30 : 21,
        shin,
      );
    }
    round(foot, [0.1 * w, 0.084, 0.113 * w], 4, ankle);
    for (const k of [-1, 0, 1]) {
      const angle = (side ? side * 0.34 : PI) + k * 0.84;
      const dir = point(sin(angle), 0, cos(angle));
      const base = foot.clone().addScaledVector(dir, 0.094).addScaledVector(down, 0.019);
      const joint = foot
        .clone()
        .addScaledVector(dir, k ? 0.2 : 0.248)
        .addScaledVector(down, 0.06);
      const tip = joint.clone().addScaledVector(dir, 0.079).addScaledVector(down, 0.035);
      tube(foot, base, 0.046 * w, 0.054 * w, 5, ankle);
      tube(base, joint, 0.054 * w, 0.037 * w, 3, ankle);
      round(joint, [0.036, 0.037, 0.038], 2, ankle, 0, 8, 5);
      tube(joint, tip, 0.027, 0.003, 29, ankle);
    }
  }
  return result;
}

function gather(rig, style, body) {
  const { grid, round, tube, ring } = rig;
  const { width: w, shoulder: h, hip, depth, high, name } = style;
  const long = name === 'crook',
    wide = name === 'smother';
  const yoke = (layer, u, v) => {
    const a = tau * u,
      x = sin(a),
      z = cos(a),
      edge = abs(x),
      rear = max(-z, 0);
    const sag = 0.072 * sin(a * 3 + 0.4) + 0.014 * cos(9 * a);
    const fall =
      layer === 1
        ? 0.346 + 0.112 * abs(z) + 0.065 * x
        : h - hip + 0.13 + (long ? 0.51 : 0.27) * rear + 0.17 * max(0, z) - 0.125 * edge;
    const t = (v * fall) / (h - hip + 0.25);
    const fold =
      (0.023 * sin(a * 15 + v * 0.72) + 0.012 * cos(a * 19 + 2 * v) + 0.012 * sin(7 * a - v)) *
      (0.52 + v);
    const r = 1 - 0.39 * t;
    const X = flat(x, 0.68) * (w * r + fold + (layer === 1 ? 0.084 : 0));
    const Z =
      flat(z, 0.78) *
      (depth + 0.22 * rear + fold + (layer === 1 ? 0.097 : 0.035) - 0.038 * v + 0.066 * sin(t * PI));
    const Y =
      h -
      fall * v -
      (0.15 - 0.13 * v) * edge ** 3 +
      v * sag +
      rear * high * (1 - v) +
      (layer === 1 ? 0.09 : 0);
    return point(X, Y, Z);
  };
  round(point(0, hip + 0.13, -0.052), [w * 0.62, 0.34, depth * 0.93], 'inner', body, 0, 28, 12);
  grid(108, 24, (u, v) => yoke(0, u, v), 'wrap', body);
  grid(104, 16, (u, v) => yoke(1, u, v), 'cape', body);
  grid(
    104,
    10,
    (u, v) => {
      const p = yoke(1, u, 0).lerp(point(0, h + 0.105, -0.04), v);
      p.y += sin(v * PI) * 0.103;
      return p;
    },
    'inner',
    body,
    undefined,
    true,
  );
  // Gathered pleats tucked high behind the head. Seen side on they
  // explain where a floor-length mantle has gone during the descent.
  for (let i = 0; i < 3; i++) {
    const y = h + 0.043 + i * 0.109;
    const radius = w * (0.91 - 0.13 * i);
    grid(
      48,
      12,
      (u, v) => {
        const a = (u - 0.5) * PI,
          t = v * tau;
        return point(
          radius * sin(a),
          y + cos(a) * high + 0.084 * sin(t),
          -0.11 - (0.38 + 0.045 * i + 0.079 * cos(t)) * cos(a) + 0.02 * sin(14 * a),
        );
      },
      (u, v) => (v < 0.12 ? 4 : 9 + (i + 2)),
      body,
    );
  }
  // Tie a long tab from the collar down to the low hem.
  grid(
    9,
    24,
    (u, v) => {
      const a = 0.926 + (u - 0.5) * 0.059 + 0.011 * sin(4 * v);
      const p = yoke(0, a, v);
      p.z += 0.053;
      return p;
    },
    'strip',
    body,
  );
  const buckle = yoke(1, 0.025, 0.35);
  buckle.z += 0.029;
  tube(buckle.clone().add(point(0, 0, -0.16)), buckle, 0.083, 0.06, 4, body, 12);
  ring(buckle, 0.069, 0.013, 49, body);
  ring(buckle, 0.055, 0.007, 32, body);
  round(buckle, [0.04, 0.04, 0.015], 58, body);
  for (let i = 0; i < 60; i++) {
    const p = yoke(1, i / 60, 0.98);
    tube(
      p,
      p.clone().add(point(-0.009, -0.064 - 0.032 * cos(i * 15), p.z * 0.064)),
      0.012,
      0.006,
      i % 5 === 0 ? 28 : 4,
      body,
      5,
    );
  }
  // The narrow hinge of the throat projects over the collar.
  const lower = point(0, h + 0.06, depth * 0.57);
  const skull = point(0, h + style.neck, style.nose);
  for (let n = -3; n <= 3; n++) {
    const a = n * 0.409;
    const base = lower.clone().add(point(0.17 * sin(a), 0, 0.135 * cos(a)));
    const tip = skull.clone().add(point(0.132 * sin(a), 0.042, 0.088 * cos(a)));
    tube(base, tip, 0.018, 0.013, 31 + (n % 3), body);
    tube(base.clone().lerp(tip, 0.18), base.clone().lerp(tip, 0.27), 0.019, 0.018, 47, body);
  }
  tube(lower, skull, 0.087, 0.076, 2, body, 14);
  round(lower, [0.269, 0.17, 0.227], 'throat', body);
  if (wide) ring(buckle, 0.111, 0.008, 28, body);
}

export async function defender(out, style) {
  const rig = makeRig(style.name);
  const body = rig.pin('back', point(0, style.hip, 0));
  const parent = rig.skin.listJoints()[body];
  const crown = style.shoulder + style.neck;
  const head = rig.pin('crown', point(0, crown, style.nose), parent);
  gather(rig, style, body);
  addCrown(rig, crown, style.head, head, style.nose);
  const tripod = legs(rig, style);
  const implementsBySide = fitTools(rig, parent, style);
  rig.finish();
  strike(rig, body, tripod, style, implementsBySide);
  await rig.save(out, style);
}
