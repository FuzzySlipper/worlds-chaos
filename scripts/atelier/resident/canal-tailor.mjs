// Reedbank. The cut and the fall of the jacket do most of the work.
// Save the sharpest light for porcelain and the switch in its case.
import { skirtBraid } from './braid.mjs';
import { cutLining, trousers } from './canal-legs.mjs';
import { equipment } from './canal-equipment.mjs';
import { pumpKit, topBoot } from './brigade-kit.mjs';

export const canalDyes = {
  legs: '#e3dcd2',
  gaiter: '#292832',
  binding: '#322e30',
  hide: '#69402d',
  pitch: '#211f26',
  steel: '#666861',
  nickel: '#b8b8ab',
  enamel: '#31545a',
  porcelain: '#dddcc6',
  amber: '#e98a32',
  lit: '#ffefb1',
  level: '#71bdc3',
  paper: '#ffebc5',
  crease: '#b89571',
  wax: '#932620',
  lacquer: '#ce4126',
  cord: '#333039',
  elm: '#bd7943',
  reed: '#c69766',
  tea: '#783c2d',
  darkblue: '#243449',
  washed: '#607c83',
  selvedge: '#31466d',
};
const { PI, sin, cos, max, min, abs } = Math,
  turn = 2 * PI;
const mix = (a, b, t) => a + (b - a) * t;
const clamp = (t) => min(1, max(0, t));

export function canalWeave(id, x, y, base) {
  if (id === 'selvedge') {
    // Repeat the window lattice only at the weaver's hem.
    const i = Math.floor((x * 27) / 64) % 9,
      j = Math.floor((y * 9) / 64);
    if (!j || j === 8) return [28, 40, 59];
    if (abs(4 - i) + abs(4 - j) === 3 || (j === 4 && i === 4)) return [165, 187, 193];
    return base;
  }
  if (id !== 'legs' && id !== 'panel') return base;
  const i = Math.floor((x * 42) / 64),
    j = Math.floor((y * 57) / 64);
  const fall = sin(i * 0.89 + j * 0.19) + 0.65 * sin(j * 0.47 - i * 0.44) + 0.81 * sin(i * 0.4 + j * 0.11);
  const shadow = id === 'legs' ? max(0, 1 - abs(29 - j) / 10) * sin(j * 1.41 + i * 0.29) : 0;
  const q = Math.round(1.36 * fall + 2.2 * shadow) * 7;
  return base.map((c) => c + q);
}

export function finishCanal(key, tools) {
  const {
    female,
    uniform,
    boundLegs,
    parts,
    doc,
    paints,
    notions,
    patch,
    tape,
    oval,
    anchor,
    throat,
    shoulderHeight,
    surface,
  } = tools;
  if (boundLegs || key === 'willow') cutLining(tools);
  const fire = key === 'pump-f' || key === 'pump-m';
  if (boundLegs) trousers(key, tools, fire ? topBoot(tools) : undefined);
  const padded = key === 'quilted' || key === 'lock-rifle';
  const senior = key === 'canal-captain' || key === 'wire';
  const robe = key === 'broker' || key === 'redseal';
  const carrier = key === 'courier';
  const harness = fire || carrier || key === 'wire' || key === 'gauge';
  const wrap = female && !uniform && key !== 'gauge';
  const sideClosure = wrap || key === 'redseal';
  const waist = female ? 1001 : 1053;
  const hem = {
    'pump-m': 736,
    'pump-f': 695,
    broker: 584,
    redseal: 519,
    willow: 818,
    tea: 849,
    loom: 850,
    sorter: 862,
    gauge: 711,
    shuttle: 731,
    boatman: 756,
    locksmith: 792,
    tinner: 799,
    courier: 771,
    quilted: 818,
    'lock-rifle': 807,
    'canal-captain': 745,
    wire: 710,
  }[key];
  const joint = doc
    .getRoot()
    .listSkins()[0]
    .listJoints()
    .map((j) => j.getName());
  const legs = ['pelvis', 'thigh_l', 'thigh_r'].map((name) => joint.indexOf(name));
  function hang(x, y, z) {
    if (y > waist - 62) return anchor(x, y, z);
    const bend = clamp((waist - 105 - y) / 217) * 0.97,
      left = clamp(0.5 + x / 196);
    return { j: [...legs, 0], w: [1 - bend, left * bend, (1 - left) * bend, 0] };
  }
  // A light ease at the waist and a little more room at the hips.
  // Below the belt the coat must clear both moving thighs.
  const paddedEase = padded ? 15 : 0;
  const seam = throat - 64;
  const girth = (y) => {
    const shoulder = clamp((y - waist) / 235),
      hip = clamp((waist - y) / 156);
    const width =
      (female ? 160 : 182) + shoulder * (female ? 14 : 24) + hip * (female ? 59 : 43) + paddedEase;
    const depth = (female ? 171 : 179) + hip * 13 - shoulder * (female ? 28 : 26) + paddedEase;
    return [width + clamp((790 - y) / 260) * 22, depth];
  };
  function quilt(x, y) {
    if (!padded) return 0;
    const t = (y - hem + (x * x) / 2560) / 72;
    return 7 * abs(sin(PI * t)) + 2.6 * sin(x / 22 + 3 * t);
  }
  function depthAt(x, y, back = false) {
    const [r, d] = girth(y);
    const k = min(1, abs(x) / r),
      edge = clamp((1 - k) * 5);
    const sign = back ? -1 : 1;
    const ease = clamp((y - waist + 70) / 60);
    const sample = ease ? sign * surface(x, y, sign) : 0;
    const fold = 3 * sin(x / 18 + y / 40) + 3 * cos(x / 35 - y / 62);
    const power = 2 + 0.7 * clamp((waist - y + 35) / 165);
    const radius = (d - (back ? 20 : 0)) * (1 - k ** power) ** (1 / power);
    const coat = max(radius, (sample + 8) * edge * ease);
    return sign * (coat + edge * (5 + fold + quilt(x, y)));
  }
  const face = (x, y) => depthAt(x, y);
  function body() {
    // The two side slits follow the hips independently. Keep the
    // fastening down the centre unbroken, even on a long coat.
    function point(u, y, lift = 0) {
      const a = (u - 0.5) * turn,
        dx = sin(a),
        dz = cos(a);
      const x = dx * girth(y)[0];
      const slit = clamp((837 - y) / (robe ? 199 : 129)) * abs(dx) ** 8;
      const z = depthAt(x, y, dz < 0);
      return [x + dx * lift, y + slit * (robe ? 91 : 42), z + dz * lift];
    }
    patch(
      wrap || robe ? 'facing' : 'panel',
      64,
      3,
      (u, v) => point(u, hem + v * (wrap ? 19 : 10), 4),
      false,
      hang,
    );
    patch(
      'panel',
      64,
      2,
      (u, v) => {
        const [x, y, z] = point(u, hem);
        return [x * (1 - 0.08 * v), y + 9 * v, z * (1 - 0.1 * v)];
      },
      true,
      hang,
    );

    // Form the shoulders and high neck as one return over the
    // finished jacket, including its stand and pale inner collar.
    const h = uniform ? 59 : robe ? 62 : key === 'shuttle' || key === 'tinner' ? 26 : 45;
    const neckRadius = female ? 72 : 84;
    function neck(u, v, lift = 0) {
      const a = turn * (u - 0.5),
        dx = sin(a),
        dz = cos(a);
      const [x0, , z0] = point(u, seam);
      const x = mix(x0, dx * neckRadius, v);
      let z = mix(z0, (female ? 92 : 104) * dz - 13, v);
      let y = mix(seam, throat + 15, v) + 11 * sin(PI * v);
      if (abs(dx) > 0.48) {
        const support = clamp((abs(dx) - 0.48) * 4) * clamp(v * 3) * clamp((1 - v) * 3.6);
        y += support * max(0, shoulderHeight(x, z) + 7 - y);
      }
      if (abs(dz) > 0.37) {
        const s = Math.sign(dz);
        z = s * mix(abs(z), max(abs(z), abs(surface(x, y, s)) + 10), clamp(v * 4));
      }
      return [x + dx * lift, y, z + dz * lift];
    }
    // Share the row between the shoulder and body so the light
    // rolls across the seam without a horizontal ridge.
    patch(
      'panel',
      64,
      50,
      (u, v) => (v < 0.8 ? point(u, mix(hem, seam, v / 0.8)) : neck(u, (v - 0.8) * 5)),
      false,
      hang,
    );
    if (key === 'broker') {
      // Sleeveless indigo wool over the brown coat. Follow the whole
      // coat round the back and turn up the lower edge over each hip.
      patch(
        'darkblue',
        64,
        36,
        (u, v) => {
          const lo = waist - 154 + 42 * sin(turn * u) ** 4;
          return v < 0.75 ? point(u, mix(lo, seam, v / 0.75), 10) : neck(u, (v - 0.75) * 4, 10);
        },
        false,
        hang,
      );
      patch(
        'ink',
        64,
        3,
        (u, v) => point(u, waist - 154 + 42 * sin(turn * u) ** 4 + 14 * v, 12),
        false,
        hang,
      );
    }
    if (harness)
      for (const side of carrier || fire ? [-1, 1] : [-1]) {
        // Follow the same samples as the shoulder seam so a loaded strap
        // can't disappear behind the top of the jacket.
        const strap = (u, v) => {
          const x = 127 + 34 * (u - 0.5);
          const start = Math.asin(x / (girth(seam)[0] + 17));
          const a = mix(start, PI - start, v);
          const t = clamp((girth(seam)[0] + 17 - x / sin(a)) / (girth(seam)[0] - neckRadius));
          return neck(0.5 + (side * a) / turn, t, 17);
        };
        patch('leather', 6, 36, (u, v) => strap(u, v), side < 0);
        patch(
          'leather',
          6,
          23,
          (u, v) => {
            const x = side * (mix(carrier ? 71 : 105, 127, v) + 34 * (u - 0.5)),
              y = mix(waist + 6, seam, v);
            return [x, y, face(x, y) + 20];
          },
          side < 0,
        );
        patch(
          'leather',
          6,
          25,
          (u, v) => {
            const x = side * (mix(10, 127, v) + 34 * (u - 0.5)),
              y = mix(waist + 8, seam, v);
            return [x, y, depthAt(x, y, true) - 18];
          },
          side > 0,
        );
        const x = side * 120,
          y = seam - 42;
        oval('brass', x, y, face(x, y) + 26, 5, 5, 3);
      }
    function stand(u, v, lift = 0) {
      const a = turn * (u - 0.5),
        dx = sin(a),
        dz = cos(a);
      const [x, y, z] = neck(u, 1);
      return [
        mix(x, dx * (neckRadius - 7), v) + lift * dx,
        y + v * (h - 8 + 7 * (1 - dz)),
        mix(z, (female ? 79 : 89) * dz - 15, v) + lift * dz,
      ];
    }
    patch('facing', 64, 7, (u, v) => stand(u, v, 1));
    patch(robe || senior || key === 'willow' ? 'porcelain' : 'panel', 64, 2, (u, v) =>
      stand(u, 0.81 + 0.19 * v, 4),
    );
    patch('panel', 64, 2, (u, v) => {
      const [x, y, z] = stand(u, 1);
      return [x * (1 - 0.3 * v), y - v * 16, z * (1 - 0.3 * v)];
    });
    const top = stand(0.5, 0.77, 7);
    const n = sideClosure ? 0.56 : 0.5;
    patch('facing', 4, 14, (u, v) => {
      const [x, y, z] = neck(mix(n, 0.5, v), v, 6);
      return [x + 23 * (u - 0.5), y, z];
    });
    patch('ink', 3, 5, (u, v) => {
      const [, y, z] = stand(0.5, v, 7);
      return [(u - 0.5) * 6, y, z];
    });
    if (senior || robe) oval('nickel', 0, top[1] - 11, top[2] + 2, 6, 6, 3);
  }
  function closure() {
    const line = sideClosure ? min(76, girth(seam)[0] * 0.365) : 0;
    const bottom = hem + 13;
    const end = seam + 1;
    for (const [id, ox, w, lift] of [
      ['facing', 0, sideClosure ? 21 : 16, 6],
      ['ink', -6, 4, 9],
    ]) {
      patch(
        id,
        3,
        47,
        (u, v) => {
          const x = line + ox + (u - 0.5) * w,
            y = mix(bottom, end, v);
          return [x, y, face(x, y) + lift];
        },
        false,
        hang,
      );
    }
    // On service jackets leave an interval for the belt. The fifth
    // loop sits below it, between the mouths of the pockets.
    const count = uniform || sideClosure ? 4 : key === 'courier' ? 3 : 5;
    const low = waist + (key === 'courier' ? 212 : uniform ? 57 : 23);
    for (let i = 0; i < count; i++) {
      clasp(line, mix(end - 16, low, i / (count - 1)), uniform ? 62 : sideClosure ? 40 : 51);
    }
    if (uniform) clasp(line, waist - 112, 62);
  }
  function vest() {
    // Two narrow bound edges with hard toggles on pairs of loops.
    for (const side of [-1, 1]) {
      tape('ink', [side * 8, waist - 148], [side * 8, seam], 14, 15, face);
      for (const y of [seam - 45, waist + 162, waist + 45, waist - 83]) {
        tape('hide', [0, y], [side * 57, y], 14, 19, face);
        oval('brass', side * 22, y, face(side * 22, y) + 23, 7, 7, 4);
      }
    }
  }
  function clasp(x, y, w) {
    // Cloth frogs, a doubled loop on one side with a hard toggle
    // at the throat of the other. Catch only its top edge in light.
    const weight = uniform ? 15 : 10;
    for (const side of [-1, 1]) {
      const to = x + side * w;
      for (const edge of [-1, 1])
        tape(
          'cord',
          [x, y + edge * weight * 0.32],
          [to, y + edge * weight * 0.19],
          weight * 0.56,
          10,
          face,
        );
      const z = face(to, y);
      oval('cord', to, y, z + 12, weight * 0.69, weight * 0.68, 5);
      oval('facing', to, y + 1, z + 15, weight * 0.45, weight * 0.42, 3);
    }
    const z = face(x, y) + 15;
    oval('pitch', x, y, z, 9, weight * 0.91, 6);
    oval(
      senior ? 'nickel' : key === 'willow' || key === 'loom' ? 'porcelain' : 'hide',
      x - 1,
      y + 1,
      z + 5,
      6,
      weight * 0.69,
      4,
    );
  }
  function pockets() {
    const place = (side, y, size) => {
      const tile = (id, width, height, lip, lift) =>
        patch(
          id,
          10,
          6,
          (u, v) => {
            const x = side * 102 + (u - 0.5) * width;
            const h = y + height * v + lip + side * (u - 0.5) * 12;
            return [x, h, face(x, h) + lift + 2 * sin(PI * v)];
          },
          false,
          hang,
        );
      tile('panel', size, 91, -97, 10);
      tile('cord', size + 6, 31, -24, 13);
      tile('panel', size + 5, 26, -14, 16);
    };
    for (const side of [-1, 1]) place(side, waist - 66, uniform ? 106 : 97);
  }
  function belt() {
    const width = padded ? 69 : 54;
    const wrap = (u, v, lift) => {
      const a = (u - 0.5) * turn,
        dx = sin(a),
        dz = cos(a);
      const y = waist + (v - 0.5) * width + 8 * dx;
      const x = girth(y)[0] * dx;
      return [x + dx * lift, y, depthAt(x, y, dz < 0) + lift * dz];
    };
    patch('pitch', 64, 6, (u, v) => wrap(u, v, 19));
    patch('leather', 64, 6, (u, v) => wrap(u, 0.08 + v * 0.82, 21));
    for (const sign of [-1, 1])
      patch('hide', 64, 2, (u, v) => wrap(u, (sign > 0 ? 0.86 : 0.07) + 0.06 * v, 24));
    const z = face(0, waist) + 26;
    const square = (mat, w, h, d) =>
      patch(mat, 3, 3, (u, v) => [(u - 0.5) * w, waist + (v - 0.5) * h, z + d]);
    square('pitch', 85, 57, 0);
    square(senior ? 'nickel' : 'brass', 77, 52, 3);
    if (senior) {
      oval('ink', 0, waist, z + 5, 19, 19, 4);
      oval('brass', 0, waist, z + 8, 11, 11, 4);
    } else {
      square('hide', 56, 32, 5);
      square('brass', 9, 36, 7);
    }
    if (padded)
      for (const side of [-1, 1])
        equipment(tools, key, side * 108, waist + 5, face(side * 108, waist) + 43);
  }
  function apron() {
    patch(
      'washed',
      20,
      20,
      (u, v) => {
        const x = (u - 0.5) * (342 - 109 * v),
          y = mix(538, waist + 70, v);
        return [x, y, max(face(x, y), 223 - 29 * (x / 165) ** 2) + 18 + 6 * cos(16 * u)];
      },
      false,
      hang,
    );
    tape('porcelain', [-156, waist + 42], [155, waist + 43], 31, 14, face);
  }
  body();
  if (fire) {
    belt();
    pumpKit(tools, waist, face, depthAt);
    return;
  }
  if (key === 'broker') vest();
  else closure();
  if (senior || ['boatman', 'gauge', 'locksmith'].includes(key)) pockets();
  if (uniform) belt();
  if (harness) {
    const x = carrier ? 0 : -104,
      y = carrier ? waist + 37 : seam - 102;
    equipment(tools, key, x, y, face(x, y) + 45);
  }
  if (key === 'sorter') {
    patch('darkblue', 64, 6, (u, v) => {
      const a = turn * u,
        x = sin(a) * (girth(waist)[0] + 28);
      return [x, waist - 9 + 54 * v, cos(a) * 199];
    });
  }
  if (key === 'willow') {
    const y = throat - 116;
    tape('tea', [17, y], [95, y + 11], 5, 15, face, 47);
    oval('brass', 48, y - 47, face(48, y - 47) + 20, 14, 18, 7);
    oval('enamel', 48, y - 47, face(48, y - 47) + 26, 10, 14, 5);
  }
  if (['tinner', 'shuttle', 'locksmith', 'redseal', 'sorter'].includes(key)) {
    const x = key === 'sorter' || key === 'redseal' ? -107 : 89;
    equipment(tools, key, x, waist - 41, face(x, waist - 41) + 23);
  }
  if (key === 'tea') apron();
  if (key === 'loom' || key === 'willow') {
    skirtBraid(
      parts[3],
      notions,
      paints,
      key === 'loom' ? 'selvedge' : 'darkblue',
      254,
      key === 'loom' ? 77 : 38,
    );
    skirtBraid(parts[3], notions, paints, 'washed', 310, 10);
  }
}
