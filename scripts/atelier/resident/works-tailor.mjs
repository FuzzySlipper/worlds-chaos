// The living staff of the Green Register. A closed wool front, one
// porcelain check and the same square latch as the pressure cupboard.
import { counter, plate } from './works-counter.mjs';
import { skirtBraid } from './braid.mjs';
export const worksDyes = {
  pitch: '#1e2528',
  oxide: '#417973',
  porcelain: '#ece4ce',
  iron: '#354044',
  worn: '#b4794c',
  hide: '#694537',
  canvas: '#b5ae93',
  rubber: '#302e2c',
  tin: '#a2a999',
  enamel: '#274845',
  contact: '#8dcbb9',
};
const { max, min, abs, sin, cos, PI } = Math,
  tau = PI * 2;
const mix = (a, b, t) => a + (b - a) * t;
const clamp = (t) => min(1, max(0, t));
// The number belongs to the department, not the person on its books.
const department = {
  register: 1,
  'archive-black': 1,
  commissioner: 1,
  winch: 2,
  rain: 2,
  tally: 3,
  fitter: 3,
  fireman: 3,
  docket: 4,
  laundry: 5,
  attendant: 5,
  assay: 5,
  'warden-major': 6,
  conscript: 6,
  sapper: 6,
  orderly: 5,
};
export function finishWorks(key, tools) {
  const {
    doc,
    parts,
    paints,
    notions,
    patch,
    oval,
    tape,
    anchor,
    chest,
    surface,
    shoulderHeight,
    throat,
    female,
    uniform,
  } = tools;
  const waist = female ? 1014 : 1056,
    neck = throat + 21;
  const broad = key === 'warden-major' || key === 'commissioner';
  const oil = key === 'fitter' || key === 'fireman';
  const linen = key === 'laundry' || key === 'assay' || key === 'attendant' || key === 'orderly';
  const caped = key === 'rain' || key === 'archive-black' || broad;
  const bib = oil || key === 'laundry' || key === 'assay';
  const skirt = female && ['docket', 'assay', 'laundry'].includes(key) ? 2 : 3;
  const colour = key === 'fireman' ? 'rubber' : oil ? 'hide' : key === 'assay' ? 'canvas' : 'panel';
  const joints = doc
    .getRoot()
    .listSkins()[0]
    .listJoints()
    .map((n) => n.getName());
  const pelvis = joints.indexOf('pelvis'),
    left = joints.indexOf('thigh_l'),
    right = joints.indexOf('thigh_r');
  function hang(x, y, z) {
    if (y > 960) return anchor(x, y, z);
    const shift = 0.84 * clamp((955 - y) / 270),
      side = clamp(0.5 + x / 142);
    return { j: [pelvis, left, right, 0], w: [1 - shift, side * shift, (1 - side) * shift, 0] };
  }
  function stud(x, y, z, r = 6, metal = 'tin') {
    const b = anchor(x, y, z);
    oval('pitch', x, y, z, r + 1, r + 1, 3, b);
    oval(metal, x, y, z + 3, r, r, 3, b);
  }
  function rect(id, x, y, w, h, z) {
    patch(id, 6, 6, (u, v) => [x + (u - 0.5) * w, y + (v - 0.5) * h, z + sin(v * PI)]);
  }
  // The flap covers the edge of the shirt. Broaden it over the chest
  // and ease it down from the waistband in two separate leaves.
  const width = (y) =>
    (female ? 113 : 128) - 44 * clamp((y - neck + 99) / 108) + clamp((951 - y) / 255) * (female ? 48 : 28);
  const below = oil ? 530 : broad ? 608 : key === 'winch' ? 781 : female ? 912 : 819;
  const part = (x, y) => Math.sign(x) * clamp((837 - y) / 290) ** 2 * (oil ? 14 : 29);
  function front(x, y) {
    const h = max(811, y),
      w = width(y),
      u = clamp(0.5 + x / (2 * w));
    const across = mix(surface(-w, h), surface(w, h), u) + 87 * u * (1 - u);
    const depth = max(surface(x, h), across) + 7;
    const skirt = clamp((899 - y) / 215);
    return mix(depth, 190 - 36 * (x / w) ** 2 + 6 * sin(x / 27 + y / 31), skirt);
  }
  function body() {
    // A straight seam, with an inset placket on the opposite side to the tally.
    const seam =
      key === 'attendant' || key === 'register' || key === 'conscript' || key === 'orderly' ? -72 : 0;
    for (const side of [-1, 1]) {
      patch(
        'panel',
        13,
        30,
        (u, v) => {
          const y = mix(bib ? 860 : below, neck, v),
            x = side * width(y) * u;
          return [x + part(x || side * 0.01, y), y, front(x, y)];
        },
        side < 0,
        hang,
      );
      patch(
        'panel',
        3,
        30,
        (u, v) => {
          const y = mix(bib ? 860 : below, neck, v),
            x = side * width(y);
          return [x + part(x, y) + u * side * 15, y, front(x, y) - u * 39];
        },
        side < 0,
        hang,
      );
    }
    if (!bib) {
      tape('panel', [seam, waist - 73], [seam, neck - 12], 35, 5, front);
      tape('facing', [seam - 14, waist - 72], [seam - 14, neck - 12], 5, 8, front);
      if (key !== 'tally')
        for (const x of broad ? [-68, 68] : [seam])
          for (let y = neck - 53; y > waist - 58; y -= 65) {
            if ((caped && y > throat - 116) || abs(y - waist) < 32) continue;
            stud(x, y, front(x, y) + 10, 7, broad ? 'iron' : linen ? 'porcelain' : 'rubber');
          }
    }
    // Tall turned collar with a small gap under the chin.
    const h = key === 'attendant' || key === 'docket' ? 31 : 45;
    const collar = (u, v, lift) => {
      const a = 0.032 + u * (tau - 0.064),
        x = (female ? 76 : 82) * sin(a),
        c = cos(a);
      const base = neck - 28 + 9 * (1 - c);
      const z0 = c >= 0 ? max(c * 87, front(x, base) * c) : c * 111;
      return [
        x * (1 - 0.08 * v) + lift * sin(a),
        base + v * (h + 4 * (1 - c)),
        mix(z0, c * (female ? 83 : 92), v) + c * lift,
      ];
    };
    patch('facing', 54, 8, (u, v) => collar(u, v, 4));
    patch('panel', 54, 6, (u, v) => collar(u, 0.12 + 0.73 * v, 7));
    if (!bib && !caped)
      for (const side of [-1, 1]) {
        tape('facing', [side * 9, neck - 23], [side * 69, neck - 14], 22, 12, front);
        if (uniform)
          for (const x of [32, 49])
            tape('porcelain', [side * x, neck - 30], [side * x, neck - 15], 7, 16, front);
      }
  }
  function apron() {
    const top = throat - (female ? 60 : 72);
    const low = oil ? below : 927;
    function spread(y) {
      return mix(99, oil ? 161 : 144, clamp((top - y) / 293));
    }
    for (const side of [-1, 1]) {
      tape(colour, [side * 83, top - 40], [side * 74, neck - 19], 32, 15, front);
      patch(
        colour,
        13,
        32,
        (u, v) => {
          const y = mix(low, top, v),
            x = side * u * spread(y);
          return [x + part(x || side * 0.05, y), y, front(x, y) + 15 + 4 * sin(x / 25)];
        },
        side < 0,
        hang,
      );
      stud(side * 81, top - 20, front(side * 81, top - 20) + 19, 8, 'worn');
    }
    if (oil) {
      // Tool pocket and a slotted spanner in the leather loop.
      const y = waist - 48,
        z = front(0, y) + 35;
      rect('rubber', -38, y - 52, 163, 127, z - 1);
      rect(colour, -38, y - 47, 155, 121, z + 2);
      rect('rubber', -38, y + 7, 155, 11, z + 4);
      const x = 90;
      rect('iron', x, y, 21, 225, z + 5);
      rect('tin', x - 6, y, 8, 211, z + 7);
      for (const side of [-1, 1]) {
        tape('iron', [x, y + 90], [x + side * 24, y + 112], 18, 8, () => z);
        rect('iron', x + side * 24, y + 123, 18, 32, z + 9);
        rect('tin', x + side * 24, y + 136, 16, 6, z + 11);
      }
      rect('hide', x, y + 22, 63, 39, z + 19);
      stud(x + 23, y + 21, z + 22, 5, 'worn');
    }
  }
  function yoke() {
    const radius = broad ? 215 : 213,
      drop = key === 'rain' ? 201 : broad ? 112 : 137;
    const point = (u, v, raised) => {
      const a = u * tau,
        dx = sin(a),
        dz = cos(a);
      const x = mix(78, radius, v) * dx;
      const y = neck + 5 - v * drop * (0.66 + 0.34 * abs(dz)) + 0.018 * x;
      const z = mix(96, female ? 195 : 188, v) * dz;
      const lift = max(0, shoulderHeight(x, z) - y + 10) * clamp((abs(dx) - 0.38) * 3);
      const surfaceY = y + lift * (1 - 0.34 * v * v);
      let depth = z;
      if (abs(dz) > 0.38)
        depth = Math.sign(dz) * max(abs(z), abs(surface(x, surfaceY, Math.sign(dz))) + 14);
      return [x + raised * dx, surfaceY + raised * 0.48, depth + raised * dz];
    };
    patch('panel', 56, 12, (u, v) => point(u, 1 - v, 0));
    patch('facing', 56, 2, (u, v) => point(u, 1 - 0.11 * v, 4));
    patch('panel', 56, 3, (u, v) => {
      const [x, y, z] = point(u, 1, 0);
      return [x * (1 - 0.12 * v), y - 12 * v, z * (1 - 0.12 * v)];
    });
  }
  function belt() {
    const leather = linen ? 'facing' : oil ? 'rubber' : 'pitch';
    const half = linen ? 24 : uniform ? 34 : 25;
    const line = Array.from({ length: 65 }, (_, i) => {
      const a = (tau * i) / 64,
        dx = sin(a),
        dz = cos(a);
      let r = 0;
      for (const p of chest) {
        if (abs(p.y - waist) > 45 || abs(p.x) > 213) continue;
        r = max(r, p.x * dx + p.z * dz - 0.015 * ((p.x * dz - p.z * dx) ** 2 + (p.y - waist) ** 2));
      }
      if (dz > 0)
        for (let x = -134; x <= 134; x += 12) {
          const z = front(x, waist) + (bib ? 25 : 3);
          r = max(r, dx * x + dz * z - 0.012 * (x * dz - z * dx) ** 2);
        }
      return [dx, dz, r + 9];
    });
    patch(leather, 64, 6, (u, v) => {
      const [dx, dz, r] = line[Math.round(u * 64)];
      return [dx * r, waist + half * (v * 2 - 1), dz * r];
    });
    for (const side of [-1, 1])
      patch(
        leather,
        64,
        2,
        (u, v) => {
          const [dx, dz, r] = line[Math.round(u * 64)];
          return [dx * (r - v * 20), waist + side * (half - v * 7), dz * (r - v * 20)];
        },
        side < 0,
      );
    const z = line[0][2];
    rect(linen ? 'porcelain' : 'tin', 0, waist, 75, half * 1.66, z + 8);
    rect(leather, 0, waist, 61, half * 1.28, z + 11);
    rect('iron', -14, waist, 33, 8, z + 14);
    return z;
  }
  function casework(z, side, lid) {
    const x = side * 108,
      y = waist - 45;
    rect('pitch', x, y, 93, 113, z + 8);
    rect('rubber', x, y, 88, 108, z + 12);
    for (const sign of [-1, 1])
      patch('rubber', 3, 5, (u, v) => [x + sign * 45, y + (v - 0.5) * 110, z - 57 + u * 70], sign > 0);
    rect(lid, x, y + 21, 92, 61, z + 17);
    stud(x, y, z + 21, 7, 'worn');
  }
  body();
  if (caped) yoke();
  if (bib) apron();
  const cross = key === 'winch' || key === 'conscript' || key === 'orderly' || key === 'archive-black';
  if (cross)
    tape(
      key === 'orderly' ? 'canvas' : 'rubber',
      [-126, throat - 27],
      [110, waist - 41],
      key === 'orderly' ? 59 : 43,
      29,
      front,
    );
  const z = belt();
  if (cross || uniform) casework(z, 1, key === 'orderly' ? 'canvas' : 'hide');
  if (key === 'conscript') casework(z, -1, 'hide');
  if (female) {
    if (linen || key === 'docket') skirtBraid(parts[skirt], notions, paints, 'facing', 318, 36);
    if (key === 'archive-black' || key === 'register')
      skirtBraid(parts[skirt], notions, paints, 'pitch', 298, 49);
  }
  if (key === 'archive-black') {
    // The dispatch strap covers the breast. Seal the records pouch itself.
    plate(tools, department[key], 108, waist - 20, z + 22);
  } else {
    const x = bib || broad ? 0 : 73;
    const y = throat - (caped ? (key === 'rain' ? 228 : 168) : bib ? 114 : 94);
    const lift = max(...[-35, 0, 35].map((dx) => front(x + dx, y))) + (bib ? 24 : 18);
    plate(tools, department[key], x, y, lift);
  }
  if (key === 'tally') {
    const y = waist + 133;
    for (const side of [-1, 1])
      tape('rubber', [side * 71, y + 40], [side * 94, throat - 13], 22, 13, front);
    counter(tools, 0, y, max(...[-83, 0, 83].map((x) => front(x, y))) + 37);
  }
  if (key === 'sapper') {
    for (let i = 0; i < 3; i++) {
      const y = waist + 77 + i * 54;
      patch('iron', 18, 3, (u, v) => {
        const x = (u - 0.5) * (306 - i * 18),
          h = y + v * 53 + 12 * abs(u - 0.5);
        return [x, h, front(x, h) + 32];
      });
      tape('pitch', [-134, y], [134, y], 9, 36, front);
      for (const side of [-1, 1]) stud(side * 124, y + 27, front(side * 124, y + 27) + 38, 6, 'worn');
    }
  }
  if (key === 'register' || key === 'docket' || key === 'winch') {
    const x = key === 'register' ? -36 : -74,
      y = waist + 110;
    for (const [i, c] of ['tin', 'hide', 'porcelain'].entries()) {
      const u = x + i * 17;
      tape(c, [u, y - 35], [u - 8, y + 58 + i * 9], 11, 26, front);
    }
    tape('panel', [x - 24, y - 43], [x + 43, y - 43], 86, 34, front);
    tape('facing', [x - 26, y], [x + 45, y], 12, 36, front);
  }
}
