import { sculpt, pt, rot, turn, pulse, up, forward } from './form.mjs';
import { head } from './voices.mjs';
import { pool, sedge } from './bowl.mjs';

const { sin, cos, abs, PI, max, sqrt } = Math;
const between = (a, b, v) => a.clone().lerp(b, v);
const aim = (p, q) => rot().setFromUnitVectors(p.clone().normalize(), q.clone().normalize());
const across = (p, q) => aim(up, p.clone().sub(q));

// A bent pair of hollow sections can change their angle without stretching
// the surface marks. The centre of the elbow follows the load.
function hinge(p, q, pole, a, b) {
  const d = q.clone().sub(p),
    L = d.length();
  d.normalize();
  const n = pole.clone().addScaledVector(d, -pole.dot(d)).normalize();
  const x = (a * a - b * b + L * L) / (2 * L);
  return p
    .clone()
    .addScaledVector(d, x)
    .addScaledVector(n, sqrt(max(0, a * a - x * x)));
}
function barrel(g, id, a, b, width, taper, pattern = 'limb') {
  const length = a.distanceTo(b),
    axis = across(a, b);
  g.egg(id, between(a, b, 0.5), [width, length * 0.643, width * 0.962], pattern, axis, 56, 36, 0.76, 0.875);
  const p = between(a, b, 0.613),
    q = between(a, b, 0.838);
  g.tube(id, p, q, taper * 1.16, taper, 'cuff', 38, 15);
  g.tube(id, between(p, q, 0.71), between(p, q, 0.83), taper * 1.072, taper * 1.059, 32, 36);
}
function pair(g, name, a, b, axis, l1, l2, w1, w2, arm) {
  const place = hinge(a, b, axis, l1, l2);
  const upper = g.pin(name + '-upper', a),
    lower = g.pin(name + '-lower', place);
  barrel(g, upper, a, place, w1, 0.765 * w1, arm ? 'pan' : 'limb');
  barrel(g, lower, place, b, w2, 0.758 * w2);
  g.egg(lower, place, [0.87 * w1, 0.81 * w1, 0.856 * w1], 'pan', rot(), 42, 24, 0.7);
  const cap = place.clone().addScaledVector(axis.clone().normalize(), 0.76 * w1);
  const r = rot().setFromUnitVectors(forward, axis.clone().normalize());
  g.egg(lower, cap, [0.53 * w1, 0.53 * w1, 0.153 * w1], 11, r);
  g.ring(lower, cap, 0.514 * w1, 0.514 * w1, 0.012, 28, r);
  g.ring(
    lower,
    cap.clone().addScaledVector(axis.clone().normalize(), 0.027),
    0.27 * w1,
    0.27 * w1,
    0.012,
    9,
    r,
  );
  g.egg(
    lower,
    cap.clone().addScaledVector(axis.clone().normalize(), 0.034),
    [0.025, 0.025, 0.021],
    16,
    r,
    14,
    9,
  );
  const first = place.clone().sub(a),
    second = b.clone().sub(place);
  return (start, end, key) => {
    const m = hinge(start, end, axis, l1, l2);
    key(upper, start, aim(first, m.clone().sub(start)));
    key(lower, m, aim(second, end.clone().sub(m)));
  };
}
function foot(g, p, side, w) {
  const { egg, tube } = g;
  egg(
    0,
    p.clone().add(pt(0.033 * side, -0.044, 0.029)),
    [w, 0.113, 0.254],
    'pan',
    rot(0, 0.14 * side),
    43,
    24,
    0.44,
  );
  for (let j = -1; j <= 1; j++) {
    const at = p.clone().add(pt(w * 0.62 * j + 0.065 * side, -0.089, 0.207 - 0.052 * abs(j)));
    egg(0, at, [w * 0.41, 0.065, 0.104], 11, rot(0, j * 0.21), 14, 8);
    egg(0, at.clone().add(pt(j * 0.013, 0, 0.067)), [w * 0.32, 0.052, 0.056], 16, rot(0, j * 0.21), 14, 7);
  }
}
function hand(g, bone, p, k, sounder) {
  const { egg, ring, tube } = g;
  const r = sounder ? 0.192 : 0.138;
  // A glazed listening pad with a bare central patch wears down against
  // river stones. The digits are curled around its edge.
  egg(bone, p, [r, 0.135, r * 0.913], 'pan', rot(), 42, 25, 0.75, 0.75);
  const disc = p.clone().add(pt(0, -0.116, 0));
  ring(bone, disc, 0.7 * r, 0.66 * r, 0.022, 23, rot(PI * 0.5));
  egg(bone, disc, [0.69 * r, 0.033, 0.66 * r], 11);
  for (let i = -1; i <= 1; i++) {
    const q = disc.clone().add(pt(i * r * 0.601, 0.066, r * 0.94 - 0.025 * abs(i)));
    tube(bone, p, q, 0.065, 0.051, 8);
    const fade = sounder ? 1 : 1.65;
    const digit = q.clone().add(pt(0.027 * i, 0.02, 0.101 * fade));
    egg(bone, q, [r * 0.3, 0.092, 0.094], 'mask', rot(0.31, 0, i * 0.14), 18, 12, 0.17);
    if (!sounder) {
      tube(bone, q, digit, 0.045, 0.037, 10, 12);
      egg(bone, digit, [0.044, 0.045, 0.052], 41);
    }
    egg(bone, q.clone().add(pt(0, -0.053, 0.057)), [r * 0.277, 0.045, 0.068], 14);
  }
  egg(bone, p.clone().add(pt(-k * r * 0.94, -0.027, 0.028)), [0.057, 0.076, 0.092], 8);
}

function standing(g, style) {
  const { pin, grid, vessel, egg, tube, animate, ring } = g;
  const listening = style.id === 'sounder';
  const hipY = listening ? 0.841 : 1.108,
    shoulderY = listening ? 1.427 : 1.886;
  const hip = pt(0, hipY, 0);
  const torso = pin('vessel', hip);
  const neck = pt(0, shoulderY + (listening ? 0.437 : 0.515), 0.061);
  const tilt = (t) => pulse(t, 0.12, 1.89, 3.45, 5.22);
  const ringOut = (t) => pulse(t, 3.2, 5.37, 6.52, 8.36);
  const beat = (t) => pulse(t, 1.21, 1.44, 1.53, 1.94) + pulse(t, 2.55, 2.83, 2.9, 3.32);
  function stance(t) {
    const bow = tilt(t),
      reply = ringOut(t),
      wave = sin((t * turn) / 10);
    const centre = hip
      .clone()
      .add(
        listening
          ? pt(-0.136 * bow, -0.228 * bow - 0.018 * beat(t), 0.114 * bow)
          : pt(-0.119 * wave, -0.106 * (1 - reply), 0.053 * wave),
      );
    const q = listening
      ? rot(0.589 * bow + 0.019 * wave, -0.25 * bow, 0.11 * bow)
      : rot(0.135 - 0.203 * reply + 0.054 * wave, 0.273 * wave - 0.156, 0.125 * wave);
    const lift = 1 + 0.032 * (listening ? beat(t) : reply);
    return {
      centre,
      q,
      lift,
      at: (p) =>
        p
          .clone()
          .sub(hip)
          .multiply(pt(lift, 1, lift))
          .applyQuaternion(q)
          .add(centre),
    };
  }
  animate((t, key) => {
    const { centre, q, lift } = stance(t);
    key(torso, centre, q, pt(lift, 1, lift));
  });
  // Keep a narrow waist under the pitched shoulder. The grooves widen on
  // the chest where the sound carries and crowd together over the hips.
  const h = shoulderY,
    wide = listening ? 0.548 : 0.458;
  vessel(
    torso,
    [
      [h + 0.172, 0.105, 0.092],
      [h + 0.13, 0.328, 0.22],
      [h + 0.071, wide, 0.281],
      [h - 0.059, wide * 1.054, 0.291],
      [h - 0.165, wide * 0.887, 0.272],
      [h - 0.23, listening ? 0.344 : 0.286, 0.251],
      [(h + hipY) * 0.5, listening ? 0.332 : 0.193, listening ? 0.254 : 0.21],
      [hipY + 0.153, listening ? 0.319 : 0.166, listening ? 0.269 : 0.182],
      [hipY + 0.041, 0.403, 0.284],
      [hipY - 0.067, 0.372, 0.212],
      [hipY - 0.143, 0.25, 0.16],
      [hipY - 0.173, 0.03, 0.021],
    ],
    'breast',
    142,
    94,
  );
  // A vibrating reed between two annular seals.
  tube(torso, pt(0, h + 0.095, 0), neck, 0.21, listening ? 0.227 : 0.129, 'throat', 54, 22);
  for (let i = 0; i < 3; i++) {
    const y = h + 0.129 + 0.076 * i,
      r = listening ? 0.236 : 0.2 - i * 0.016;
    ring(torso, pt(0, y, i * 0.012), r, r * 0.969, 0.026, i === 1 ? 26 : 30, rot(PI / 2), 58);
  }
  for (let side of [-1, 1]) {
    if (side === 1 && listening) sedge(g, torso, pt(0.48, shoulderY + 0.145, -0.104), 0.167, 13, 0.47);
    const joint = pt(0.185 * side, hipY - 0.028, 0),
      ankle = pt((listening ? 0.455 : 0.454) * side, 0.16, side === -1 ? 0.135 : -0.131);
    const leg = pair(
      g,
      'step' + side,
      joint,
      ankle,
      pt(0.76 * side, 0.24, 0.63),
      listening ? 0.451 : 0.594,
      listening ? 0.451 : 0.612,
      listening ? 0.245 : 0.191,
      listening ? 0.221 : 0.19,
      false,
    );
    foot(g, ankle, side, listening ? 0.216 : 0.198);
    animate((t, key) => leg(stance(t).at(joint), ankle, key));

    const shoulder = pt(wide * 0.91 * side, shoulderY - 0.027, 0.01);
    egg(torso, shoulder, [listening ? 0.248 : 0.213, 0.2, 0.21], 'pan', rot(0, 0.47 * side), 58, 32, 0.93);
    function wrist(t) {
      const bend = tilt(t),
        reply = ringOut(t),
        wave = sin((turn * t) / 10);
      if (listening) {
        if (side < 0) {
          const weight = pulse(t, 0.4, 1.45, 3.75, 4.85);
          return pt(-0.787 - 0.104 * weight, 0.671 - 0.515 * weight, 0.289 + 0.549 * weight);
        }
        const knock = pulse(t, 1.8, 2.33, 2.38, 2.833);
        return pt(
          0.779 + 0.032 * bend - 0.261 * knock,
          0.478 - 0.322 * bend + 0.449 * knock,
          0.402 + 0.491 * bend - 0.017 * knock,
        );
      }
      // One hand cups the resonance under the chin, the other trails
      // behind the turning shoulder. Keep a quiet asymmetric rest pose.
      return side < 0
        ? pt(-0.585 + 0.373 * reply, 0.779 + 0.641 * reply, 0.414 + 0.31 * reply)
        : pt(0.699 + 0.34 * reply, 0.719 + 0.282 * reply + 0.039 * wave, 0.105 + 0.279 * reply);
    }
    const palm = pin('pad' + side, wrist(0));
    const reach = pair(
      g,
      'arm' + side,
      shoulder,
      wrist(0),
      listening ? pt(0.81 * side, -0.33, -0.36) : pt(0.62 * side, -0.48, -0.62),
      listening ? 0.611 : 0.605,
      listening ? 0.619 : 0.617,
      listening ? 0.199 : 0.147,
      listening ? 0.191 : 0.143,
      true,
    );
    hand(g, palm, wrist(0), side, listening);
    animate((t, key) => {
      const w = wrist(t);
      reach(stance(t).at(shoulder), w, key);
      const lift = listening ? 1 - tilt(t) : 0.63 + 0.42 * sin((turn * t) / 10 + side);
      key(
        palm,
        w,
        listening
          ? rot(-0.43 * lift, side * 0.112, side * 0.57 * lift)
          : rot(0.85 - 0.69 * ringOut(t), -side * 0.41, side * 0.41),
      );
    });
  }
  head(g, torso, neck, style);
}

function drumback(g, style) {
  const { pin, egg, ring, tube, animate, pipe, vessel } = g;
  const base = pt(0, 0.62, -0.07),
    shell = pin('sounding-board', base);
  egg(shell, base, [0.585, 0.407, 0.849], 'breast', rot(), 118, 60, 1.06, 0.92);
  const beat = (t) => pulse(t, 6.7, 7.22, 7.26, 7.54) + pulse(t, 7.55, 7.92, 8, 8.28);
  const listen = (t) => pulse(t, 5.64, 6.74, 7.39, 9.42);
  function frame(t) {
    const b = beat(t),
      l = listen(t);
    const centre = base.clone().add(pt(0.051 * sin((turn * t) / 10), -0.036 * l + 0.081 * b, -0.117 * l));
    const q = rot(0.138 * l - 0.09 * b, 0.105 * sin((turn * t) / 10), 0.058 * sin((turn * t) / 5));
    return { centre, q, at: (p) => p.clone().sub(base).applyQuaternion(q).add(centre) };
  }
  animate((t, key) => {
    const { centre, q } = frame(t);
    key(shell, centre, q);
  });
  // An open soundbox shaped by the back plates. See through the two
  // handles when the animal turns side-on.
  vessel(
    shell,
    [
      [1.31, 0.327, 0.282, 0, -0.259],
      [1.271, 0.409, 0.346, 0, -0.267],
      [1.173, 0.322, 0.29, 0, -0.275],
      [1.079, 0.446, 0.399, 0, -0.249],
      [0.924, 0.506, 0.463, 0, -0.258],
      [0.754, 0.36, 0.317, 0, -0.235],
    ],
    'pan',
    92,
    54,
    0.7,
  );
  const drum = pt(0, 1.291, -0.259);
  ring(shell, drum, 0.37, 0.313, 0.039, 28, rot(PI / 2), 65);
  egg(shell, drum.clone().add(pt(0, -0.101, 0)), [0.361, 0.043, 0.326], 53);
  pool(g, shell, drum, frame, beat);
  for (let n = 0; n < 26; n++) {
    const a = (turn * n) / 26;
    egg(
      shell,
      drum.clone().add(pt(0.37 * sin(a), 0.037, 0.31 * cos(a))),
      [0.019, 0.018, 0.019],
      n % 2 ? 8 : 54,
      rot(),
      9,
      7,
    );
  }
  for (let side of [-1, 1]) {
    const q = rot(0, side * PI * 0.5);
    const boss = pt(0.57 * side, 0.766, -0.29);
    egg(shell, boss, [0.294, 0.295, 0.097], 'spiral', q, 64, 40);
    ring(shell, boss.clone().add(pt(side * 0.016, 0, 0)), 0.279, 0.269, 0.036, 32, q);
    pipe(
      shell,
      (t) => pt(side * (0.309 + 0.254 * sin(t * PI)), 1.187 + 0.22 * sin(t * PI), -0.061 - 0.429 * t),
      0.054,
      'cuff',
      16,
      44,
      forward,
    );
    for (const rear of [false, true]) {
      const root = pt(side * 0.348, 0.596, rear ? -0.527 : 0.439);
      const ankle = pt(side * 0.501, 0.157, rear ? -0.643 : 0.601);
      const footJoint = pair(
        g,
        'hoof' + side + rear,
        root,
        ankle,
        pt(0.531 * side, 0.31, rear ? 1 : -1),
        0.313,
        0.367,
        0.182,
        0.156,
        false,
      );
      foot(g, ankle, side, 0.159);
      animate((t, key) => footJoint(frame(t).at(root), ankle, key));
    }
  }
  tube(shell, pt(0, 0.629, 0.446), pt(0, 0.755, 0.781), 0.228, 0.2, 'cuff', 52, 20);
  head(g, shell, pt(0, 0.794, 0.895), style);
}
export async function figure(style) {
  const g = sculpt(style);
  if (style.id === 'drumback') drumback(g, style);
  else standing(g, style);
  await g.save();
}
