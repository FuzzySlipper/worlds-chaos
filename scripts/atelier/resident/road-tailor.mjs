// The same household colours follow a person from the stall to the
// saddle. Leave the centre of the coat quiet between hem and collar.
import { cutLining, trousers } from './canal-legs.mjs';
import { skirtBraid } from './braid.mjs';
import { sailGauge, standard } from './road-signals.mjs';
import { outfit } from './road-equipment.mjs';
import { houses } from './road-weave.mjs';
const { PI, sin, cos, max, min, abs, asin } = Math,
  turn = 2 * PI;
const clamp = (x) => max(0, min(1, x));
const mix = (a, b, t) => a + (b - a) * t;

// Dye lot, standing hem in millimetres, and the outermost layer at
// the shoulder. A broad collar covers the join of front and back.
const cuts = {
  swifts: [1, 803, 'silk'],
  wayfinder: [0, 530, 'fleece'],
  spokes: [2, 751, 'shirt'],
  loft: [3, 672, 'scarf'],
  'three-ears': [3, 816, 'wool'],
  remount: [1, 628, 'short'],
  windward: [0, 669, 'scarf'],
  saddler: [2, 733, 'shirt'],
  'nine-wagons': [0, 438, 'fleece'],
  skeins: [1, 828, 'short'],
  drover: [2, 575, 'fleece'],
  knotwork: [2, 790, 'silk'],
  'trail-captain': [0, 479, 'command'],
  'iron-rider': [2, 604, 'iron'],
  advance: [1, 651, 'short'],
  'wind-banner': [3, 555, 'iron'],
};
export function finishRoad(key, tools) {
  const [lot, hem, collar] = cuts[key];
  const {
    female,
    uniform,
    boundLegs,
    parts,
    patch,
    doc,
    notions,
    paints,
    oval,
    surface,
    shoulderHeight,
    anchor,
    throat,
  } = tools;
  const design = houses[lot],
    band = design + 'Band';
  const waist = female ? 1008 : 1055;
  const boss = key === 'nine-wagons' || key === 'trail-captain';
  const work = collar === 'shirt';
  const split = boundLegs && hem < 700;
  const silk = collar === 'silk';
  const warm = collar === 'fleece' || collar === 'command';
  const mantle = silk || warm || collar === 'scarf' || key === 'advance';
  const bones = doc
    .getRoot()
    .listSkins()[0]
    .listJoints()
    .map((n) => n.getName());
  const legs = ['pelvis', 'thigh_l', 'thigh_r'].map((name) => bones.indexOf(name));
  function drape(x, y, z) {
    if (y > waist - 57) return anchor(x, y, z);
    const bend = clamp((waist - 101 - y) / 211) * 0.94,
      side = clamp(0.5 + x / 172);
    return { j: [...legs, 0], w: [1 - bend, side * bend, (1 - side) * bend, 0] };
  }
  cutLining(tools);
  if (boundLegs)
    trousers(key, tools, (wrap, bind, side) => {
      const boot = (u, v, r) => {
        const [x, y, z] = wrap(u, v, r + 5 + 9 * v ** 4);
        return [x, y + v ** 5 * (21 * cos(turn * u) + 9), z];
      };
      patch('sole', 32, 14, (u, v) => boot(u, v, 0), false, bind);
      patch('leather', 32, 7, (u, v) => boot(u, 0.23 + 0.51 * v, 3), false, bind);
      for (let i = 0; i < 2; i++)
        patch(uniform ? 'facing' : band, 16, 5, (u, v) => boot((u + i) / 2, 0.8 + v * 0.147, 4), false, bind);
      for (const y of [0.16, 0.74, 0.955])
        patch('hide', 32, 2, (u, v) => boot(u, y + v * 0.045, 6), false, bind);
      patch('brass', 4, 2, (u, v) => boot(side * (0.092 + u * 0.047), 0.168 + v * 0.03, 8), side < 0, bind);
    });

  const neck = throat - 71;
  const width = (y) => {
    const hip = clamp((waist - y) / 158),
      chest = clamp((y - waist) / 203);
    return (
      (female ? 156 : 179) +
      (female ? 21 : 27) * chest +
      hip * (female ? 66 : 56) +
      clamp((844 - y) / 345) * (boss ? 56 : 29)
    );
  };
  function depth(x, y, sign = 1) {
    const hip = clamp((waist - y) / 142);
    const high = clamp((y - waist) / 244);
    const k = clamp(abs(x) / width(y));
    const p = 2 + 0.65 * hip;
    const r = (female ? 169 : 177) + hip * (boundLegs ? 22 : 42) - high * 24 - (sign < 0 ? 16 : 0);
    const edge = clamp(5 * (1 - k));
    const inner = y > waist - 82 ? abs(surface(x, y, sign)) * clamp((y - waist + 82) / 58) : 0;
    const fold = sin(x * 0.065 + y * 0.014) + 0.7 * cos(x / 28 - y / 31);
    const below = clamp((855 - y) / 276);
    const flare = (6 + below * 8) * fold + 6 * sin(x / 58 + y / 37);
    return sign * (max(r * (1 - k ** p) ** (1 / p), inner * edge) + edge * (9 + flare * 0.69));
  }
  const front = (x, y) => depth(x, y);
  function seam(u, y, lift = 0) {
    const a = turn * (u - 0.5),
      dx = sin(a),
      dz = cos(a);
    const x = dx * width(y);
    const slit = split ? clamp((817 - y) / 290) ** 2 * 35 : 0;
    return [
      x + dx * lift + Math.sign(dx) * slit,
      y + abs(dx) ** 8 * slit * 2,
      depth(x, y, dz < 0 ? -1 : 1) + dz * lift,
    ];
  }
  // Two separate skirts in front and at the back. The returns and
  // coloured lining follow the same weights as the outer cloth.
  function lower(id, lo, hi, lift, repeat = 2) {
    for (let i = 0; i < repeat; i++)
      patch(
        id,
        64 / repeat,
        7,
        (u, v) => {
          const t = (i + u) / repeat;
          const y = mix(lo, hi, v);
          const p = seam(t, y, lift);
          if (t === 0.5 && split) p[0] = (i < repeat / 2 ? -1 : 1) * clamp((817 - y) / 290) ** 2 * 35;
          return p;
        },
        false,
        drape,
      );
  }
  function shoulders(u, v, lift = 0) {
    const a = (u - 0.5) * turn,
      dx = sin(a),
      dz = cos(a);
    const [sx, , sz] = seam(u, neck);
    const x = mix(sx, dx * (female ? 75 : 89), v);
    let z = mix(sz, (female ? 94 : 113) * dz - 11, v);
    let y = mix(neck, throat + 27, v) + 16 * sin(PI * v);
    const support = clamp((abs(dx) - 0.44) * 5) * clamp(v * 3) * clamp((1 - v) * 4);
    y += support * max(0, shoulderHeight(x, z) + 9 - y);
    if (abs(dz) > 0.38)
      z = Math.sign(dz) * mix(abs(z), max(abs(z), abs(surface(x, y, Math.sign(dz))) + 10), clamp(v * 4));
    return [x + dx * lift, y + lift * 0.53, z + dz * lift];
  }
  for (let side = 0; side < 2; side++) {
    patch(
      'panel',
      32,
      52,
      (u, v) => {
        const t = (side + u) / 2;
        if (v >= 0.75) return shoulders(t, (v - 0.75) * 4);
        const y = mix(hem, neck, v / 0.75),
          point = seam(t, y);
        if (t === 0.5 && split) point[0] = (side ? 1 : -1) * clamp((817 - y) / 290) ** 2 * 35;
        return point;
      },
      false,
      drape,
    );
    if (split)
      patch(
        'facing',
        3,
        17,
        (u, v) => {
          const y = mix(hem, waist, v);
          const x = (side ? 1 : -1) * (clamp((817 - y) / 290) ** 2 * 35 + 10 * u);
          return [x, y, front(0, y) + 5];
        },
        !side,
        drape,
      );
  }
  const border = work ? 38 : boss ? 103 : uniform ? 55 : 72;
  lower('facing', hem, hem + border + 12, 4);
  lower(band, hem + 8, hem + border, 9, 8);
  if (boss) lower('gold', hem + border + 21, hem + border + 28, 6);

  // The robe crosses high under one arm, and is caught for riding at
  // the waist. A narrow braid follows both turns without stretching.
  function strip(id, a, b, w, lift, n = 1) {
    const dx = b[0] - a[0],
      dy = b[1] - a[1],
      l = Math.hypot(dx, dy);
    for (let i = 0; i < n; i++)
      patch(
        id,
        18,
        5,
        (u, v) => {
          const t = (u + i) / n,
            k = (v - 0.5) * w;
          const x = mix(a[0], b[0], t) - (dy * k) / l,
            y = mix(a[1], b[1], t) + (dx * k) / l;
          return [x, y, front(x, y) + lift + 2 * sin(PI * v)];
        },
        false,
        drape,
      );
  }
  // A shoulder strap is continuous from the belt across the seam
  // and over the shoulder. Fix its far end beside the back hanging.
  function sling(id, top, end, startY, w, lift, repeat = 1) {
    const sign = Math.sign(top),
      radius = width(neck) + lift;
    const arc = (u, v) => {
      const x = abs(top) + (u - 0.5) * w;
      const start = asin(clamp(x / radius)),
        a = mix(start, PI - start, v);
      const t = clamp((radius - x / sin(a)) / (width(neck) - (female ? 75 : 89)));
      return shoulders(0.5 + (sign * a) / turn, t, lift);
    };
    // Under a heavy roll the strap enters the lining below the seam.
    // Keep the far shoulder clear of loose ribbon on the way back out.
    if (!mantle) patch(id, 8, 32, arc, sign < 0);
    for (let i = 0; i < repeat; i++)
      patch(
        id,
        13,
        6,
        (u, v) => {
          const t = (u + i) / repeat;
          const x = mix(end, top, t) + sign * (0.5 - v) * w,
            y = mix(startY, neck, t);
          if (mantle) {
            const tuck = clamp((neck - y - 5) / (warm ? 85 : 54));
            return [x, y, front(x, y) + mix(-6, lift, tuck)];
          }
          const join = arc(1 - v, 0);
          const q = clamp((t - 0.83) / 0.17);
          return [x, mix(y, join[1], q), mix(front(x, y) + lift, join[2], q)];
        },
        sign < 0,
      );
    if (mantle) return;
    patch(
      id,
      6,
      21,
      (u, v) => {
        const x = sign * (mix(160, abs(top), v) + (u - 0.5) * w * (0.4 + 0.6 * v ** 4));
        const y = mix(waist - 3, neck, v),
          join = arc(u, 1);
        const q = clamp((v - 0.83) / 0.17);
        return [x, mix(y, join[1], q), mix(depth(x, y, -1) - lift * 0.48, join[2], q)];
      },
      sign > 0,
    );
  }
  if (!uniform && !work) {
    const corner = [105, neck - 118],
      high = [-22, neck + 3],
      end = [91, waist];
    for (const [a, b] of [
      [high, corner],
      [corner, end],
    ]) {
      strip('facing', a, b, 48, 8);
      strip(band, a, b, 29, 12, 2);
    }
    for (const y of [corner[1] - 2, corner[1] - 61]) {
      const z = front(102, y);
      oval('leather', 102, y, z + 16, 24, 12, 5);
      oval('brass', 102, y, z + 21, 10, 10, 5);
    }
    patch('facing', 6, 12, (u, v) => {
      const t = mix(-0.019, 0, v);
      const [x, y, z] = shoulders(0.5 + t, v, 11);
      return [x + 44 * (u - 0.5), y, z + 8];
    });
  }
  if (!boundLegs) {
    skirtBraid(parts[3], notions, paints, band, 297, silk ? 101 : 78);
    skirtBraid(parts[3], notions, paints, ['lapis', 'madder', 'saffron', 'moss'][lot], 363, 18);
  }
  const fur = warm ? 'fleece' : collar === 'scarf' ? 'madder' : silk ? 'facing' : work ? 'leather' : 'panel';
  // Stand the neck up inside the turned collar. On winter coats turn a
  // thick fleece roll back across the shoulders and into the front opening.
  function stand(u, v, r = 0) {
    const a = turn * (u - 0.5),
      dx = sin(a),
      dz = cos(a);
    const [px, y, pz] = shoulders(u, 1);
    return [
      mix(px, dx * (female ? 72 : 85), v) + r * dx,
      y + v * (mantle ? 34 : 49),
      mix(pz, dz * (female ? 77 : 95) - 13, v) + r * dz,
    ];
  }
  patch(fur, 64, 6, (u, v) => stand(u, v, 5));
  patch('facing', 64, 3, (u, v) => stand(u, 0.69 + 0.31 * v, 8));
  if (!mantle) {
    patch(band, 64, 4, (u, v) => stand(u, 0.83 - 0.47 * v, 11), true);
    const [, h, z] = stand(0.5, 0.5, 16);
    oval('brass', 0, h, z, 12, 12, 6);
  }
  patch('panel', 64, 2, (u, v) => {
    const [x, y, z] = stand(u, 1);
    return [x * (1 - 0.31 * v), y - 20 * v, z * (1 - 0.31 * v)];
  });
  if (mantle) {
    const edge = (u, v, lift) => {
      const a = turn * (u - 0.5),
        c = cos(a),
        dx = sin(a);
      const rise = Math.sin(PI * v),
        frontDrop = clamp((c - 0.32) / 0.68) ** 2;
      const [x, y, z] = shoulders(u, 1 - v, 0);
      const h = y + rise * 28 + lift * 0.48 + 7 - (warm ? 91 : 42) * v * v * frontDrop;
      const w = x + dx * (28 * v + 17 * rise + lift);
      let d = z + c * (16 * rise + 10 + lift);
      if (c > 0.46 && abs(w) < 172) d = max(d, front(w, h) + 23 + lift);
      return [w, h, d];
    };
    patch(key === 'advance' ? 'facing' : fur, 72, 13, (u, v) => edge(u, 1 - v, 2));
    // Turn the loose hem back against the jacket under the lining.
    patch(fur, 72, 3, (u, v) => {
      const [x, h, d] = edge(u, 1, 1);
      return [x * (1 - 0.16 * v), h - 5 * v, d * (1 - 0.18 * v)];
    });
    for (let i = 0; i < 6; i++)
      patch(warm ? 'hide' : band, 12, 5, (u, v) => edge((u + i) / 6, 0.98 - (warm ? 0.084 : 0.31) * v, 7));
    patch('gold', 72, 2, (u, v) => edge(u, 0.99 - v * 0.038, 9));
    if (silk || boss) {
      for (let i = 0; i < 11; i++) {
        const u = 0.5 + (i - 5) * 0.015;
        const [x, y, z] = edge(u, 0.99, 8);
        oval('brass', x, y - 10, z, 9, 15, 6);
        if (i % 2 === 1) oval('verdigris', x, y - 20, z + 2, 6, 8, 5);
      }
    }
  }
  // The sash is pulled up on one side. Individual turns of cloth catch
  // the light, with a flat border crossing them at the knot.
  function sash() {
    const height = uniform ? 81 : work ? 73 : 112;
    const wrap = (u, v, r) => {
      const a = (u - 0.5) * turn;
      const y = waist + (v - 0.5) * height + 13 * sin(a) - 12 * cos(2 * a);
      return seam(u, y, r + 17 + 5 * sin(4 * PI * v + 0.9 * sin(2 * a)));
    };
    patch('facing', 64, 11, (u, v) => wrap(u, v, 4));
    for (let side of [-1, 1]) patch('deep', 64, 3, (u, v) => wrap(u, (side < 0 ? 0 : 0.92) + v * 0.08, 5));
    for (let i = 0; i < 4; i++)
      patch(work ? 'leather' : uniform ? 'sole' : band, 16, 6, (u, v) =>
        wrap((u + i) / 4, 0.23 + v * 0.49, 12),
      );
    if (!work) {
      for (const side of [-1, 1]) {
        const sideX = uniform ? -110 : 131;
        const extra = uniform ? 33 : 44;
        patch(
          side === 1 ? 'facing' : band,
          18,
          6,
          (u, v) => {
            const x = sideX + side * (14 + 13 * u) + extra * (v - 0.5) + (uniform ? 0 : 26 * u);
            const y = waist + 15 - u * (side === 1 ? 176 : 231);
            return [x, y, front(x, y) + 49 + 7 * sin(2 * PI * v + 1.3 * u)];
          },
          false,
          drape,
        );
      }
    }
    const x = uniform ? 0 : 91,
      y = waist - 4,
      z = front(x, y) + 45;
    oval('sole', x, y, z, uniform ? 41 : 32, 28, 7);
    oval('brass', x, y, z + 6, uniform ? 36 : 29, 25, 7);
    oval('ink', x, y, z + 11, 21, 18, 6);
    oval('gold', x, y, z + 14, 13, 12, 5);
  }
  outfit(key, { ...tools, waist, neck, front, depth, shoulders, design, band, strip, drape, sling });
  sash();
  if (key === 'windward') sailGauge(tools);
  if (key === 'wind-banner') standard(tools);
}
