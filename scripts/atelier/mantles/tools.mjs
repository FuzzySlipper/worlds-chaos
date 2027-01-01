import { Quaternion } from 'three';
import { point, rotate } from './stride.mjs';
const { PI, abs, sin, cos } = Math;
const tau = 2 * PI;

// Form an iron strap from a path and its cross-sections. A bright bevel
// on each lip keeps even the blackened tools legible against the coat.
function blade(rig, anchor, bone, path, axis, shine) {
  const { grid } = rig;
  const cross = [
    [1, 0],
    [0.78, 0.76],
    [0, 1],
    [-0.79, 0.73],
    [-1, 0],
    [-0.74, -0.72],
    [0, -1],
    [0.8, -0.7],
    [1, 0],
  ];
  grid(
    8,
    path.length - 1,
    (u, v) => {
      const i = Math.round(v * (path.length - 1)),
        p = path[i];
      const a = path[Math.max(0, i - 1)],
        b = path[Math.min(path.length - 1, i + 1)];
      const along = point(b[0] - a[0], b[1] - a[1], b[2] - a[2]).normalize();
      const n = point(0, 0, 0).crossVectors(along, axis).normalize();
      const [x, y] = cross[Math.round(8 * u)];
      return anchor
        .clone()
        .add(point(...p.slice(0, 3)))
        .addScaledVector(n, p[3] * x)
        .addScaledVector(axis, p[4] * y);
    },
    (u, v) => [shine, 40, 57, 3, 29, 3, 58, 38, shine][Math.round(u * 8)],
    bone,
  );
}

function shoulder(rig, parent, s, at, side) {
  const arm = rig.pin(s + side, at, parent);
  const { round, tube } = rig;
  const root = at.clone().add(point(0, 0.12, -0.33));
  tube(root, at, 0.144, 0.116, 3, arm, 12);
  round(at, [0.169, 0.146, 0.155], 20, arm);
  round(at.clone().add(point(side * 0.113, 0, 0.04)), [0.064, 0.103, 0.082], 28, arm);
  return arm;
}

// Hinged jaws, packed into the sides of the coat. The work face of each
// scoop has three pale tooth plates and a replaceable iron lip.
function tongs(rig, parent, style, side, short = false) {
  const { tube, round, ring } = rig;
  const anchor = point(side * (style.width - 0.165), style.shoulder - 0.32, 0.215);
  const arm = shoulder(rig, parent, 'clamp', anchor, side);
  const scale = short ? 0.68 : 1;
  const offset = (x, y, z) => anchor.clone().add(point(side * x, y, z).multiplyScalar(scale));
  const end = offset(0.298, -0.043, 0.5);
  tube(anchor, end, 0.113, 0.089, 3, arm, 12);
  for (const k of [-1, 1]) {
    tube(offset(k * 0.066, 0.072, 0), offset(0.28 + k * 0.06, 0.049, 0.48), 0.026, 0.021, 31 + k, arm);
  }
  for (let i = 0; i < 4; i++) {
    const j = 0.2 + i * 0.1;
    tube(
      anchor.clone().lerp(end, j),
      anchor.clone().lerp(end, j + 0.073),
      0.137,
      0.128,
      20 + i,
      arm,
      12,
    );
  }
  round(end, [0.133, 0.152, 0.124], 3, arm);
  const fore = end.clone().add(point(0.05 * side, 0.04, 0.105));
  ring(fore, 0.066, 0.011, 49, arm);
  round(fore, [0.048, 0.052, 0.025], 31, arm);
  // A flat iron mandible. A high outer spur takes the blow and
  // three shorter unsheathed teeth hook back into the load.
  const shape = [
    [0.219, 0, 0.358, 0.068, 0.078],
    [0.256, 0, 0.577, 0.147, 0.098],
    [0.246, 0, 0.858, 0.132, 0.079],
    [0.168, 0.01, 1.093, 0.118, 0.058],
    [0.027, 0.049, 1.316, 0.074, 0.041],
    [-0.218, 0.088, 1.5, 0.029, 0.026],
    [-0.36, 0.14, 1.57, 0.005, 0.003],
  ];
  blade(
    rig,
    anchor,
    arm,
    shape.map(([x, ...rest]) => [x * side, ...rest].map((v) => v * scale)),
    point(0, 1, 0),
    42,
  );
  for (let i = 0; i < 3; i++) {
    const k = i * 0.147,
      x = 0.225 - 0.14 * i * i * 0.15;
    tube(
      offset(x, 0.015, 0.736 + k),
      offset(x - 0.188, 0.002, 0.805 + k),
      0.063 * scale,
      0.038 * scale,
      28 + i,
      arm,
    );
    tube(
      offset(x - 0.188, 0.002, 0.805 + k),
      offset(x - 0.27 - 0.046 * i, 0.031, 0.76 + k),
      0.04 * scale,
      0.004,
      31 + i,
      arm,
    );
  }
  // Faceted cuffs around the working root, away from the hot edge.
  for (const dir of [-1, 1]) {
    blade(
      rig,
      anchor,
      arm,
      [
        [0.146, 0, 0.25, 0.019, 0.021],
        [0.245, 0.103, 0.42, 0.056, 0.031],
        [0.294, 0.139, 0.59, 0.084, 0.042],
        [0.255, 0.13, 0.782, 0.086, 0.034],
        [0.185, 0.09, 0.948, 0.039, 0.023],
        [0.157, 0.059, 1.014, 0.004, 0.006],
      ].map(([x, y, ...r]) => [x * side, y * dir, ...r].map((v) => v * scale)),
      point(0, 1, 0),
      30,
    );
  }
  for (let n = 0; n < 3; n++) {
    const q = offset(0.346 - 0.02 * n, 0.084, 0.45 + n * 0.111);
    round(q, [0.045, 0.044, 0.048], 49 - n, arm, 0, 8, 5);
  }
  return ({ ready, hit, pull, crouch, pace, step }, key) => {
    const open = short
      ? 0.27 + 0.26 * ready - 0.28 * hit
      : 0.29 + 0.295 * ready - 0.672 * hit - 0.11 * pull;
    const dip = short
      ? 0.69 - 0.43 * ready + 0.15 * pull
      : 0.483 - 0.77 * ready + 0.013 * hit + 0.54 * pull + 0.085 * crouch;
    key(
      arm,
      null,
      rotate(
        dip + 0.068 * side * pace * cos(step * 6 * PI) + side * (0.144 - 0.116 * hit),
        side * open,
        -side * (0.53 - 0.35 * hit),
      ),
    );
  };
}

// A shepherd's crook adapted to pull the grate out of a hot stove. The
// jaw has a blunt return and a bronze sleeve over the working end.
function crook(rig, parent, style) {
  const { tube, round, ring } = rig;
  const anchor = point(0.47, style.shoulder - 0.37, 0.172);
  const arm = shoulder(rig, parent, 'haft', anchor, 1);
  const grip = anchor.clone().add(point(0.3, 0.004, 0.35));
  const staff = (h, d = 0, x = 0) => grip.clone().add(point(x, h, d));
  tube(anchor, grip, 0.131, 0.107, 3, arm, 12);
  for (let i = -1; i <= 1; i++) {
    const k = i * 0.084;
    tube(staff(k, 0.082, -0.051), staff(k, 0.077, 0.075), 0.034, 0.026, 30 + i, arm);
    tube(staff(k, 0.077, 0.075), staff(k, -0.025, 0.107), 0.027, 0.012, 4, arm);
  }
  tube(staff(-0.86), staff(0.99), 0.039, 0.036, 4, arm, 12);
  tube(staff(0.11, 0, -0.03), staff(0.96, 0, -0.03), 0.017, 0.011, 30, arm);
  for (let n = -3; n <= 3; n++)
    tube(staff(n * 0.073), staff(n * 0.073 + 0.071), 0.052, 0.061, 10 + abs(n), arm, 11);
  for (const y of [-0.84, -0.71, 0.29, 0.79, 0.871, 0.97])
    tube(staff(y), staff(y + 0.051), 0.055, 0.049, 49, arm, 10);
  round(staff(-0.88), [0.063, 0.092, 0.072], 27, arm);
  ring(staff(0.85), 0.093, 0.014, 31, arm);
  const path = [
    [0, 0.91, 0, 0.04, 0.048],
    [0, 1.12, 0, 0.07, 0.068],
    [0, 1.33, 0.052, 0.083, 0.074],
    [0, 1.47, 0.166, 0.1, 0.062],
    [0, 1.52, 0.343, 0.09, 0.057],
    [0, 1.45, 0.524, 0.072, 0.05],
    [0, 1.31, 0.61, 0.059, 0.033],
    [0, 1.13, 0.587, 0.043, 0.025],
    [0, 1.035, 0.52, 0.006, 0.005],
  ];
  blade(rig, grip, arm, path, point(1, 0, 0), 44);
  for (let i = 0; i < 3; i++) {
    const tip = staff(0.458 - i * 0.079, 0.027, -0.091 - i * 0.031);
    tube(staff(0.89, 0, 0.026), tip, 0.018, 0.014, 14, arm);
    round(tip, [0.035, 0.047, 0.032], 31 - i, arm);
  }
  return ({ ready, hit, pull, crouch }, key) => {
    key(
      arm,
      null,
      rotate(
        0.23 - 0.39 * ready + 1.39 * hit + 0.987 * pull + 0.19 * crouch,
        0.6 - 0.48 * ready - 0.44 * hit + 0.21 * pull,
        -0.26 + 0.067 * ready + 0.09 * hit,
      ),
    );
  };
}

// A wet, weighted screen. It opens as a single fan and tips forward
// over the fire. The handle passes through both cuffs at the centre.
function smother(rig, style) {
  const { grid, tube, round, ring, vals, pin } = rig;
  const pivot = point(0, 1.28, 0.8);
  const hand = pin('basket', pivot);
  const pins = [];
  for (let i = 0; i <= 18; i++) pins.push(pin('rib' + i, pivot, rig.skin.listJoints()[hand]));
  const at = (u, v) => {
    const a = (u - 0.5) * 2.98;
    const flute = Math.round(u * 36) % 2;
    const r = 1 + 0.21 * sin(a) ** 2 - 0.045 * flute;
    return pivot
      .clone()
      .add(point(1.11 * r * v * sin(a), -1.048 * r * v * cos(a), (0.093 * flute - 0.042) * v));
  };
  const start = grid(36, 16, at, 'flag', (u) => pins[Math.round(u * 18)]);
  for (let i = 0; i <= 18; i++) {
    const end = at(i / 18, 1);
    tube(pivot, end, 0.021, 0.016, 3, pins[i]);
    const ferrule = pivot.clone().lerp(end, 0.86);
    tube(ferrule, end, 0.032, 0.024, i % 2 ? 23 : 28, pins[i]);
    round(end, [0.038, 0.041, 0.039], 27, pins[i], 0, 8, 5);
    if (!i) continue;
    for (let j = 0; j <= 16; j++) {
      const v = 4 * (start + 37 * j + i * 2 - 1);
      vals.joints[v + 1] = pins[i - 1];
      vals.weights[v] = vals.weights[v + 1] = 0.5;
    }
  }
  round(pivot, [0.235, 0.129, 0.114], 21, hand);
  const boss = pivot.clone().add(point(0, 0, 0.095));
  ring(boss, 0.084, 0.014, 50, hand);
  round(boss, [0.063, 0.063, 0.029], 4, hand);
  const cuffs = [];
  for (const side of [-1, 1]) {
    const socket = point(side * 0.536, 1.078, 0.306);
    const grip = pivot.clone().add(point(0.167 * side, 0, -0.04));
    const bone = pin('press' + side, socket);
    const vec = grip.clone().sub(socket);
    cuffs.push({ side, socket, bone, vec });
    tube(socket, grip, 0.12, 0.088, 20, bone, 12);
    tube(socket.clone().lerp(grip, 0.7), grip.clone().lerp(socket, 0.15), 0.124, 0.099, 30, bone);
    round(grip, [0.089, 0.088, 0.118], 3, bone);
  }
  return ({ ready, hit, pull, advance, crouch }, key) => {
    // Pivot height follows the low edge through the press.
    const angle = 1.514 * hit;
    const pos = point(
      0.16 * (ready - 1),
      0.164 + (1.113 + 0.075 * (1 - ready) - 0.055 * crouch) * cos(angle),
      0.805 + style.stride * advance + 0.43 * hit - 0.09 * pull,
    );
    key(hand, pos, rotate(-angle, 0.29 * (1 - ready), -0.12 * (1 - ready)));
    for (const { side, socket, bone, vec } of cuffs) {
      const wrist = pos.clone().add(point(side * 0.167, -0.028 * hit, -0.04));
      const aimed = point(-side * 0.26, 0.12 - 0.76 * hit, 0.43).normalize();
      key(
        bone,
        wrist.addScaledVector(aimed, -vec.length()),
        new Quaternion().setFromUnitVectors(vec.clone().normalize(), aimed),
      );
    }
    for (let i = 0; i <= 18; i++) {
      const folded = 1 - ready + 0.04 * pull;
      key(pins[i], null, rotate(0, 0, (9 - i) * 0.097 * folded));
    }
  };
}

export function fitTools(rig, parent, style) {
  if (style.name === 'crook') return [crook(rig, parent, style), tongs(rig, parent, style, -1, true)];
  if (style.name === 'smother') return [smother(rig, style)];
  return [-1, 1].map((side) => tongs(rig, parent, style, side));
}
