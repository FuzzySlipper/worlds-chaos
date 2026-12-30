// Survey Strand. Pale drill on the street, blue and white china on the
// verandas, and a field specimen that has become a block print.
import { cutLining, trousers } from './canal-legs.mjs';
import { skirtBraid } from './braid.mjs';
import { handwork } from './strand-hand.mjs';
import { strandKit } from './strand-kit.mjs';
const { PI, abs, min, max, sin, cos, asin } = Math,
  turn = 2 * PI;
const mix = (a, b, t) => a + (b - a) * t;
const clamp = (t) => min(1, max(0, t));

export function finishStrand(key, tools) {
  const {
    doc,
    parts,
    notions,
    paints,
    throat,
    female,
    uniform,
    boundLegs,
    grip,
    anchor,
    surface,
    shoulderHeight,
    patch,
    oval,
    tape,
  } = tools;
  const sailor = key === 'pilot-blouse';
  const open = key === 'collector' || key === 'packet-master' || key === 'seals';
  const engine = key === 'stoker-bib',
    apron = key === 'nursery' || key === 'larder';
  const waist = female ? 1012 : 1051,
    neck = throat - 61;
  const long = uniform || key === 'transit' || open;
  const hem = boundLegs ? (long ? 759 : 895) : key === 'garden' || key === 'seals' ? 876 : 960;
  if (!apron) cutLining(tools);
  if (boundLegs) trousers(key, tools);

  const bones = doc
    .getRoot()
    .listSkins()[0]
    .listJoints()
    .map((b) => b.getName());
  if (female && !apron) {
    // Keep the original sleeve down to its wrist. Remove the rest of
    // the old riding coat below the armhole, including its wide tails.
    const old = parts[1],
      p = old.getAttribute('POSITION'),
      j = old.getAttribute('JOINTS_0');
    const ix = old.getIndices(),
      list = ix.getArray(),
      kept = [];
    for (let i = 0; i < list.length; i += 3) {
      const tri = list.subarray(i, i + 3);
      if (tri.every((v) => p.getElement(v, [])[1] > 1.13 || bones[j.getElement(v, [])[0]].includes('arm')))
        kept.push(...tri);
    }
    ix.setArray(new list.constructor(kept));
  }
  const legs = ['pelvis', 'thigh_l', 'thigh_r'].map((n) => bones.indexOf(n));
  function hang(x, y, z) {
    if (y >= waist - 60) return anchor(max(-126, min(126, x)), y, z);
    const s = clamp(0.5 + x / 157),
      bend = clamp((waist - 93 - y) / 250);
    return { j: [...legs, 0], w: [1 - bend, s * bend, (1 - s) * bend, 0] };
  }
  function width(y) {
    const chest = clamp((y - waist) / 218),
      hip = clamp((waist - y) / 157);
    return (female ? 151 : 175) + chest * (female ? 18 : 28) + hip * (female ? 69 : 54);
  }
  function depth(x, y, sign = 1) {
    const k = clamp(abs(x) / width(y)),
      edge = clamp((1 - k) * 5.5);
    const hip = clamp((waist - y) / 157);
    const base =
      (female ? 164 : 172) +
      (boundLegs ? 23 : 42) * hip -
      22 * clamp((y - waist) / 245) -
      (sign < 0 ? 14 : 0);
    const p = 2 + 0.72 * hip;
    const skin = abs(surface(x, y, sign)) * clamp((y - waist + 69) / 56);
    const drape = (2 + hip * 2.5) * sin(x / 18 + y / 42) + 2 * cos(x / 24 - y / 46);
    return sign * (max(base * (1 - k ** p) ** (1 / p), skin * edge) + edge * (9 + drape));
  }
  const front = (x, y) => depth(x, y);
  function panel(u, y, lift = 0) {
    const a = (u - 0.5) * turn,
      dx = sin(a),
      dz = cos(a),
      x = dx * width(y);
    return [x + dx * lift, y, depth(x, y, dz < 0 ? -1 : 1) + lift * dz];
  }
  function shoulder(u, v, lift = 0) {
    const a = turn * (u - 0.5),
      dx = sin(a),
      dz = cos(a);
    const [x0, , z0] = panel(u, neck);
    const x = mix(x0, dx * (female ? 68 : 85), v);
    let z = mix(z0, (female ? 81 : 107) * dz - 12, v);
    let y = mix(neck, throat + 18, v) + 12 * sin(PI * v);
    const k = clamp((abs(dx) - 0.43) * 5) * clamp(v * 3) * clamp((1 - v) * 4);
    y += k * max(0, shoulderHeight(x, z) + 7 - y);
    if (abs(dz) > 0.36)
      z = Math.sign(dz) * mix(abs(z), max(abs(z), abs(surface(x, y, Math.sign(dz))) + 8), clamp(v * 4));
    return [x + dx * lift, y + lift * 0.55, z + dz * lift];
  }
  // Join the field jacket to its sleeves. Keep the centre of the blouse
  // slightly proud of the skirt, tucking only the bottom edge into the sash.
  patch(
    'panel',
    64,
    48,
    (u, v) => (v < 0.75 ? panel(u, mix(hem, neck, v / 0.75)) : shoulder(u, (v - 0.75) * 4)),
    false,
    hang,
  );
  patch(
    'panel',
    64,
    3,
    (u, v) => {
      const [x, y, z] = panel(u, hem);
      return [x * (1 - 0.1 * v), y + 11 * v, z * (1 - 0.12 * v)];
    },
    true,
    hang,
  );

  function stand(id, h) {
    const at = (u, v, r) => {
      const a = turn * (u - 0.5);
      const [x, y, z] = shoulder(u, 1);
      return [
        mix(x, sin(a) * (female ? 62 : 76), v) + sin(a) * r,
        y + v * h,
        mix(z, (female ? 77 : 92) * cos(a) - 13, v) + cos(a) * r,
      ];
    };
    patch(id, 56, 6, (u, v) => at(u, v, 6));
    patch('paperIvory', 56, 2, (u, v) => at(u, 0.83 + 0.17 * v, 9));
    patch('panel', 56, 3, (u, v) => {
      const [x, y, z] = at(u, 1, 5);
      return [x * (1 - 0.3 * v), y - 23 * v, z * (1 - 0.31 * v)];
    });
  }
  stand(uniform || key === 'seals' || key === 'packet-master' ? 'facing' : 'chalk', uniform ? 51 : 27);

  // A folded sun collar with two narrow rows of piping. The sailor's
  // front comes to a point. Its long square back shades the nape.
  function collar(id, border, drop, spread) {
    const path = (u, v, r) => {
      const a = (u - 0.5) * turn,
        dx = sin(a),
        dz = cos(a);
      const [x, y, z] = shoulder(u, 1 - v);
      const h =
        dz >= 0 ? drop * (sailor ? (1 - abs(dx)) ** 2 : 0.6 + 0.4 * dz) : (sailor ? 148 : 49) * dz ** 2;
      const px = x + dx * (r + v * spread);
      const py = y + 13 + 11 * sin(PI * v) - h * v * v + r * 0.5;
      const sign = dz < 0 ? -1 : 1;
      let pz = abs(z) + abs(dz) * (13 + r + 9 * sin(PI * v));
      if (abs(dz) > 0.38) pz = max(pz, abs(depth(px, py, sign)) + 11 + r);
      return [px, py, pz * sign];
    };
    patch(id, 72, 16, (u, v) => path(u, 1 - v, 3));
    for (const d of sailor ? [0.05, 0.18] : [0.08])
      patch(border, 72, 3, (u, v) => path(u, 1 - d - 0.063 * v, 8));
    patch(id, 72, 4, (u, v) => {
      const [x, y, z] = path(u, 1, 2);
      return [x * (1 - 0.08 * v), y - 12 * v, z * (1 - 0.12 * v)];
    });
  }
  // Gather the lawn at the neck in narrow stitched tucks. A small
  // enamel pin holds the two ends together above the vertical pleats.
  function tucks() {
    const painter = key === 'rose-fan';
    for (let k = -4; k <= 4; k++) {
      const x = k * 18;
      patch(k % 2 === 0 ? 'chalk' : 'duck', 3, 16, (u, v) => {
        const px = x + (u - 0.5) * 16;
        const y = mix(waist + 23, neck + 3, v);
        return [px, y, front(px, y) + 12 + 3 * sin(u * PI)];
      });
    }
    for (const side of [-1, 1]) {
      tape('facing', [side * 79, waist + 28], [side * 84, neck + 2], 12, 17, front);
      tape(painter ? 'inkblue' : 'green', [side * 83, neck], [side * 9, neck - 31], 20, 19, front);
    }
    const y = neck - 32,
      z = front(0, y);
    oval('brass', 0, y, z + 22, 24, 22, 4);
    oval(painter ? 'cobalt' : 'sea', 0, y, z + 26, 17, 15, 5);
    oval('chalk', -4, y + 4, z + 30, 6, 4, 2);
  }
  function bow(id, y, len) {
    const z = front(0, y) + 33;
    const bind = anchor(0, y, z);
    for (const side of [-1, 1]) {
      patch(
        id,
        8,
        5,
        (u, v) => [side * (6 + 38 * u), y + (v - 0.5) * (27 + 29 * u) + side * u * 10, z + 8 * sin(u * PI)],
        side < 0,
        bind,
      );
      patch(
        id,
        6,
        10,
        (u, v) => {
          const x = side * (10 + v * 28) + (u - 0.5) * 23,
            h = y - len * v + side * 6 * u;
          return [x, h, front(x, h) + 29 + 6 * sin(v * PI)];
        },
        true,
      );
    }
    oval(id, 0, y, z + 4, 18, 19, 14, bind);
  }
  function lapels() {
    const fall = key === 'collector' ? 267 : 186;
    patch('chalk', 14, 17, (u, v) => {
      const y = neck - fall * (1 - v),
        x = (u - 0.5) * (19 + 161 * v);
      return [x, y, front(x, y) + 10];
    });
    for (const side of [-1, 1]) {
      const top = [side * 92, neck + 7],
        low = [side * 7, neck - fall];
      tape(key === 'packet-master' ? 'inkblue' : 'panel', low, top, 64, 17, front);
      tape(
        key === 'seals' ? 'cane' : 'chalk',
        [side * 36, neck - fall + 5],
        [side * 118, neck - 5],
        6,
        23,
        front,
      );
      patch(
        'panel',
        9,
        9,
        (u, v) => {
          const x = side * (63 + u * (75 - 41 * v)),
            y = neck - 15 + 46 * v - 49 * u;
          return [x, y, front(x, min(neck, y)) + 24];
        },
        side > 0,
      );
    }
    bow(key === 'seals' ? 'inkblue' : 'facing', neck - 29, key === 'collector' ? 118 : 70);
  }
  function button(x, y, r = 9) {
    const z = front(x, y) + 15,
      f = hang(x, y, z);
    oval('cord', x, y, z, r + 1, r + 1, 2, f);
    oval('brass', x, y, z + 2, r, r, 5, f);
    oval('gold', x - 2, y + 3, z + 6, 4, 3, 2, f);
  }
  function pocket(x, y, w, h) {
    const box = (id, wide, high, offset, depth, point = 0) => {
      patch(
        id,
        10,
        10,
        (u, v) => {
          const px = x + wide * (u - 0.5),
            py = y + offset - high * (1 - v) - point * (1 - abs(u * 2 - 1));
          return [px, py, front(px, py) + depth + 3 * sin(u * PI)];
        },
        false,
        hang,
      );
    };
    box('panel', w, h, 0, 7);
    box('panel', 19, h, 0, 11);
    box('smoke', w, 27, 5, 10, 11);
    box('panel', w + 3, 26, 9, 14, 11);
    const z = front(x, y - 18) + 21;
    oval('brass', x, y - 18, z, 6, 6, 4, hang(x, y - 18, z));
  }
  function tabs() {
    for (const side of [-1, 1]) {
      for (const [id, width, off] of [
        ['facing', 54, 13],
        ['brass', 8, 16],
      ]) {
        patch(
          id,
          12,
          5,
          (u, v) => {
            const x = side * (92 + 100 * u),
              z = 5 + (v - 0.5) * width;
            return [x, max(throat - 7, shoulderHeight(x, z) + off), z];
          },
          side > 0,
        );
      }
      oval('brass', side * 114, shoulderHeight(side * 114, 5) + 19, 5, 10, 5, 10);
    }
  }
  const full = key === 'river-major' || key === 'packet-master' || key === 'collector';
  if (open) lapels();
  else if (sailor) {
    collar('inkblue', 'chalk', 135, 16);
    bow('lacquer', neck - 138, 110);
  } else if (key === 'garden') {
    collar('facing', 'chalk', 67, 53);
    oval('brass', 0, neck - 55, front(0, neck - 55) + 29, 17, 17, 6);
  } else if (grip) {
    tucks();
  } else if (key === 'larder') {
    collar('chalk', 'sea', 45, 20);
  } else if (key === 'sounding' || engine) {
    bow('facing', neck - 22, engine ? 62 : 107);
  } else if (key === 'transit') {
    bow('green', neck - 4, 61);
  }
  if (!apron && !engine && !sailor) {
    if (!open) tape('panel', [0, waist - 5], [0, neck + 5], 36, 5, front);
    for (const side of full ? [-1, 1] : [0]) {
      const rows = full ? 4 : long ? 6 : 3;
      for (let k = 0; k < rows; k++) {
        const y = mix(open ? neck - 113 : neck - 34, long ? waist - 137 : waist + 28, k / (rows - 1));
        if ((!long && y > neck - 133) || (uniform && abs(y - waist) < 41) || abs(y - waist) < 27 || grip)
          continue;
        button(side * (61 + 15 * (1 - k / rows)), y, full ? 10 : 8);
      }
    }
  }
  if (key === 'packet-master') tabs();
  if (uniform || key === 'transit') {
    tabs();
    for (const s of [-1, 1]) {
      if (!full) pocket(s * 87, neck - 51, 108, 99);
      pocket(s * 110, waist - 67, 119, 120);
    }
  }
  // Both the specimen case and the field kit use a continuous strap
  // that runs over the padded shoulder and down the back to the belt.
  function strap(id, x, low, level, w, r) {
    const side = Math.sign(x);
    const over = (u, v) => {
      const radius = width(neck) + r,
        px = abs(x) + (u - 0.5) * w;
      const start = asin(clamp(px / radius)),
        a = mix(start, PI - start, v);
      const t = clamp((radius - px / sin(a)) / (width(neck) - (female ? 68 : 85)));
      return shoulder(0.5 + (side * a) / turn, t, r);
    };
    if (key !== 'garden') patch(id, 6, 28, over, side < 0);
    for (const back of [false, true]) {
      patch(
        id,
        6,
        25,
        (u, v) => {
          const px = mix(back ? side * 122 : low, x, v) + side * (u - 0.5) * w;
          const y = mix(level, neck, v),
            q = clamp((v - 0.88) / 0.12);
          // Turn the specimen strap under the shoulder cape as it
          // reaches the piping. Above this seam the lining covers it.
          if (key === 'garden') {
            const s = back ? -1 : 1;
            return [px,y,depth(px,y,s) + s * mix(-7,r,clamp((neck-y)/54))];
          }
          const top = over(u, back ? 1 : 0);
          return [px, mix(y, top[1], q), mix(depth(px, y, back ? -1 : 1) + (back ? -r : r), top[2], q)];
        },
        back ? side > 0 : side < 0,
        hang,
      );
    }
  }
  function belt(id, height) {
    patch(id, 64, 6, (u, v) => panel(u, waist + height * (v - 0.5), uniform ? 36 : 19));
    if (uniform || key === 'transit') {
      for (const d of [-1, 1])
        patch('wood', 64, 2, (u, v) =>
          panel(u, waist + height * (v - 0.5) * 0.09 + height * 0.45 * d, uniform ? 38 : 21),
        );
    }
  }
  if (uniform || key === 'transit') belt(uniform ? 'leather' : 'wood', 61);
  else if (!open) belt(engine ? 'deep' : 'facing', apron ? 56 : 65);
  if (engine || apron) {
    const id = engine ? 'deep' : key === 'larder' ? 'paperIvory' : 'duck';
    const low = engine ? waist - 78 : 473;
    patch(
      id,
      24,
      27,
      (u, v) => {
        const y = mix(low, waist + 187, v);
        const width = engine ? 272 : 246 + 194 * clamp((waist - y) / 494);
        const x = width * (u - 0.5);
        return [
          x,
          y,
          max(
            front(x, y) + 12,
            (female ? 236 : 180) - 37 * (2 * u - 1) ** 2 - clamp((y - waist) / 145) * 64,
          ) +
            4 * sin(26 * u),
        ];
      },
      false,
      hang,
    );
    for (const side of [-1, 1]) {
      strap(id, side * 112, side * 94, waist + 118, 43, 16);
      button(side * 104, waist + 151);
    }
  }
  if (!boundLegs) {
    const skirt = parts[apron ? 2 : 3];
    const band = {
      garden: 'bluePrint',
      parasol: 'lightPrint',
      'rose-fan': 'rimPrint',
      nursery: 'bluePrint',
      seals: 'saltPrint',
      larder: 'stripePrint',
    }[key];
    skirtBraid(skirt, notions, paints, band, 308, key === 'garden' || key === 'parasol' ? 136 : 73);
    skirtBraid(skirt, notions, paints, band === 'saltPrint' ? 'inkblue' : 'paperIvory', 397, 18);
    if (key === 'parasol' || key === 'rose-fan') {
      skirtBraid(skirt, notions, paints, key === 'parasol' ? 'rimPrint' : 'saltPrint', 435, 42);
      skirtBraid(skirt, notions, paints, 'rimPrint', 667, 29);
    }
  }
  strandKit(key, { ...tools, front, strap, waist, neck });
  if (grip) handwork(tools, key);
}
