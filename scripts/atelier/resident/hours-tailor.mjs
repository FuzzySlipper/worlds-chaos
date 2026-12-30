// The Court wears the geometry of the building. Use the arch on a yoke,
// the low tile course at the hem and a single emphatic star or instrument.
import { skirtBraid } from './braid.mjs';
import { dial } from './hours-dial.mjs';
const { PI, cos, sin, abs, min, max, hypot } = Math;
const turn = 2 * PI;
const mix = (a, b, t) => a + (b - a) * t;
const clamp = (v) => min(1, max(0, v));

export function finishHours(key, helpers) {
  const {
    doc,
    parts,
    notions,
    paints,
    female,
    uniform,
    anchor,
    throat,
    chest,
    surface,
    shoulderHeight,
    patch,
    oval,
    tape,
    button,
  } = helpers;
  const royal = ['sphere', 'calendar', 'meridian', 'verse', 'equinox', 'flame'].includes(key);
  const scholar = ['sphere', 'calendar', 'archive', 'meridian'].includes(key);
  const riding = key === 'herald' || key === 'lancer';
  const worker = ['compass', 'lens', 'wick-trimmer', 'herbal', 'mirror', 'pigment'].includes(key);
  const trim =
    {
      meridian: 'cobaltBand',
      calendar: 'emberBand',
      herald: 'gardenBand',
      herbal: 'gardenBand',
      verse: 'emberBand',
      pigment: 'emberBand',
      'wick-trimmer': 'emberBand',
      mirror: 'gardenBand',
      flame: 'emberBand',
    }[key] ?? 'cobaltBand';
  const waist = female ? 1020 : 1060;
  const arms = doc
    .getRoot()
    .listSkins()[0]
    .listJoints()
    .map((n) => n.getName());
  const pelvis = arms.indexOf('pelvis'),
    left = arms.indexOf('thigh_l'),
    right = arms.indexOf('thigh_r');
  // Let the lined skirts of the coat part over the advancing thigh.
  // Above the hips the facing follows the same cloth as the breast.
  function robeWeight(x, y, z) {
    if (y >= 970) return anchor(x, y, z);
    const load = 0.94 * clamp((970 - y) / 250),
      side = clamp(0.5 + x / 134);
    return { j: [pelvis, left, right, 0], w: [1 - load, side * load, (1 - side) * load, 0] };
  }
  const end = female ? 960 : key === 'compass' ? 906 : riding ? 756 : worker ? 833 : uniform ? 577 : 496;
  const top = throat + 14;
  function breadth(y) {
    return (
      (female ? 108 : 132) -
      49 * clamp((y - throat + 107) / 129) +
      clamp((935 - y) / 315) * (riding ? 12 : 59)
    );
  }
  function robe(x, y) {
    const w = breadth(y),
      k = x / w;
    const height = max(860, y);
    const base = surface(x, height),
      side = mix(surface(-w, height), surface(w, height), clamp(0.5 + k * 0.5));
    const normal = max(base + 4, side + 24 * max(0, 1 - k * k)) + 5;
    const drape = clamp((940 - y) / 310);
    const pleat = 7 * sin(2 * PI * (1.8 * k + 0.23 * drape)) + 5 * cos(k * 19 - 0.5 * drape);
    return mix(normal, 186 - 37 * k * k + pleat, drape);
  }
  function front(x, y) {
    if (abs(x) > breadth(y) || y < end || y > top) return surface(x, y);
    return robe(x, y);
  }
  function star(x, y, z, r, stone = 'pool') {
    // Two stepped facets at each point and a raised cabochon.
    for (const [metal, size, lift] of [
      ['bronze', 1.07, 0],
      ['gold', 1, 2],
      ['brass', 0.81, 4],
    ]) {
      patch(metal, 32, 3, (u, v) => {
        const a = u * turn,
          radius = r * size * (1 - v) * (0.82 + 0.18 * cos(8 * a));
        return [x + radius * sin(a), y + radius * cos(a), z + lift + v * 4];
      });
    }
    oval(stone, x, y, z + 8, r * 0.43, r * 0.43, r * 0.23);
    oval('gold', x - r * 0.13, y + r * 0.13, z + 9 + r * 0.21, max(2, r * 0.09), max(2, r * 0.09), 2);
  }
  // Stitched panel and two lap returns. The wrap closes at one side.
  function caftan() {
    const divide = (x, y) => x + Math.sign(x) * clamp((803 - y) / 240) ** 2 * (riding ? 21 : 26);
    for (const side of [-1, 1]) {
      patch(
        'panel',
        13,
        37,
        (u, v) => {
          const y = mix(end, top, v),
            x = side * breadth(y) * u;
          return [divide(x || side * 0.001, y), y, robe(x, y)];
        },
        side < 0,
        robeWeight,
      );
      patch(
        'panel',
        3,
        36,
        (u, v) => {
          const y = mix(end, top, v),
            x = side * breadth(y);
          return [divide(x, y) + u * side * 11, y, robe(x, y) - u * 32];
        },
        side < 0,
        robeWeight,
      );
      if (end < 801) {
        // Recess the hem binding by one nine-millimetre turn.
        for (const [material, up, w] of [
          [trim, 12, 58],
          ['brass', 76, 7],
        ]) {
          patch(
            material,
            18,
            5,
            (u, v) => {
              const y = end + up + w * v,
                x = side * u * breadth(y);
              return [divide(x || side * 0.001, y), y, robe(x, y) + 5];
            },
            side < 0,
            robeWeight,
          );
        }
        patch(
          'brass',
          2,
          21,
          (u, v) => {
            const y = mix(end + 9, waist, v),
              x = side * (3 + 8 * u);
            return [divide(x, y), y, robe(x, y) + 5];
          },
          side < 0,
          robeWeight,
        );
      }
    }
    // A folded collar set well below the chin, away from the beard.
    if (worker && key !== 'pigment' && key !== 'mirror')
      for (const side of [-1, 1]) {
        tape('facing', [side * 65, top - 11], [0, top - 53], 31, 8, front);
        tape('gold', [side * 67, top - 22], [0, top - 66], 6, 14, front);
      }
  }
  function border(id, from, to, width, lift = 9, drop = 0) {
    const [x, y] = from,
      [a, b] = to,
      length = hypot(a - x, b - y);
    const n = id.endsWith('Band') ? max(1, Math.round(length / 243)) : 1;
    for (let j = 0; j < n; j++) {
      patch(id, 21, 6, (u, v) => {
        const t = (u + j) / n,
          delta = (v - 0.5) * width;
        const px = mix(x, a, t) - ((b - y) * delta) / length,
          py = mix(y, b, t) + ((a - x) * delta) / length - drop * 4 * t * (1 - t);
        return [px, py, front(px, py) + lift + 3 * sin(v * PI)];
      });
    }
  }
  // The yoke follows the shoulder seam, then drops down the front.
  function mantle(material, radius, drop, pointed = false) {
    // Cover the high points of the underlying shoulders, then carry a
    // single plane of cloth from the back, over the crest and onto the chest.
    const columns = 80,
      rows = 14;
    const samples = Array.from({ length: columns }, (_, i) => {
      const a = (i * turn) / columns,
        dx = sin(a),
        dz = cos(a),
        f = max(0, dz);
      return Array.from({ length: rows + 1 }, (_, j) => {
        const v = j / rows;
        const x = dx * mix(82, radius, v);
        const fall = abs(dz) ** 1.5;
        const point = pointed ? max(0, 1 - abs(dx) * 2) * f : 0;
        const bottom = throat + 4 - ((dz > 0 ? drop : 90) + 3) * fall - 27 * point;
        let y = mix(throat + 36, bottom, v) + 18 * sin(PI * v);
        const zTop = dz > 0 ? 92 : 109;
        const zBottom = dz > 0 ? (female ? 205 : 186) : 172;
        let z = dz * mix(zTop, zBottom, v);
        // The back seam, shoulder and bound edge each have their own support.
        if (abs(dx) > 0.57) y = max(y, shoulderHeight(x, z) + 8);
        if (abs(dz) > 0.35) {
          let depth = 0;
          for (const p of chest) {
            const d = (p.x - x) ** 2 + (p.y - y) ** 2;
            if (d < 5500) depth = max(depth, Math.sign(dz) * p.z - 0.014 * d);
          }
          if (dz > 0 && abs(x) < 133) depth = max(depth, front(x, y) + 7);
          z = Math.sign(dz) * max(abs(z), depth + 12);
        }
        return [x, y, z];
      });
    });
    // Spread one peak across adjacent samples instead of tracing the
    // edge of a rolled collar into the woven border.
    function point(u, v, offset) {
      const i = Math.round(u * columns),
        j = v * rows,
        k = Math.floor(j);
      const a = u * turn;
      const p = [0, 0, 0];
      for (let q = -2; q <= 2; q++) {
        const col = samples[(i + q + columns) % columns];
        const w = (3 - abs(q)) / 9;
        for (let d = 0; d < 3; d++) p[d] += w * mix(col[k][d], col[min(k + 1, rows)][d], j - k);
      }
      return [p[0] + sin(a) * offset, p[1] + offset * 0.62, p[2] + cos(a) * offset];
    }
    patch(material, columns, rows, (u, v) => point(u, 1 - v, 0));
    // Return both edges into the lining. Without this, turning exposes
    // gaps behind the neck and underneath the outer edge of the mantle.
    for (const edge of [0, 1])
      patch(
        material,
        columns,
        4,
        (u, v) => {
          const [x, y, z] = point(u, edge, 0),
            inward = 1 - (edge ? 0.11 : 0.39) * v;
          return [x * inward, y - v * (edge ? 14 : 29), z * inward];
        },
        !edge,
      );
    for (let i = 0; i < 5; i++)
      patch(royal || uniform ? trim : 'tablet', 16, 6, (u, v) => point((i + u) / 5, 0.94 - 0.38 * v, 4));
    for (const h of [0.07, 0.94]) patch('brass', columns, 2, (u, v) => point(u, h + 0.05 * (1 - v), 6));
  }
  function frontStoles() {
    for (const side of [-1, 1]) {
      const w = key === 'calendar' ? 44 : 26;
      const high = [side * (female ? 85 : 98), throat - 49],
        low = [side * (female ? 64 : 74), waist + 19];
      border(royal ? 'lapis' : 'facing', low, high, w + 13, 6);
      if (key === 'calendar') border(trim, low, high, w, 15);
      for (const sign of [-1, 1]) {
        const dx = (w / 2 + 3) * sign;
        border('brass', [low[0] + dx, low[1]], [high[0] + dx, high[1]], 6, 13);
      }
    }
  }
  function belt(kind, height, knot = false) {
    const contour = Array.from({ length: 65 }, (_, i) => {
      const a = (turn * i) / 64,
        dx = sin(a),
        dz = cos(a),
        y = waist + 9 * sin(a + 0.45) - 7 * cos(2 * a);
      let r = 0;
      for (const p of chest) {
        if (abs(p.x) > 202 || abs(p.y - y) > 55) continue;
        r = max(r, dx * p.x + dz * p.z - 0.014 * ((p.z * dx - p.x * dz) ** 2 + (p.y - y) ** 2));
      }
      if (dz > 0)
        for (let x = -142; x <= 142; x += 10) {
          const z = front(x, y) + 9;
          r = max(r, dx * x + dz * z - 0.011 * (z * dx - x * dz) ** 2);
        }
      return { dx, dz, y, r: r + 7 - 8 * dx * dx };
    });
    function strip(id, lo, hi, offset) {
      for (let j = 0; j < 64; j += 16)
        patch(id, 16, 6, (u, v) => {
          const p = contour[j + Math.round(16 * u)];
          const r = p.r + offset + 2 * sin(v * 14 + u * 4);
          return [p.dx * r, p.y + height * mix(lo, hi, v), p.dz * r];
        });
    }
    strip('facing', -0.5, 0.5, 0);
    for (const side of [-1, 1])
      patch(
        'facing',
        64,
        3,
        (u, v) => {
          const t = contour[Math.round(u * 64)];
          return [t.dx * (t.r - 23 * v), t.y + side * (height * 0.5 - 13 * v), t.dz * (t.r - 23 * v)];
        },
        side < 0,
      );
    strip(kind, -0.37, 0.37, 5);
    for (const side of [-1, 1]) strip('brass', side * 0.43 - 0.035, side * 0.43 + 0.035, 7);
    const focus = contour[knot ? 5 : 0],
      x = focus.r * focus.dx,
      z = focus.r * focus.dz;
    if (knot) {
      for (const sign of [-1, 1])
        patch(
          sign === 1 ? 'facing' : 'tablet',
          8,
          18,
          (u, v) => {
            const side = x + (u - 0.5) * 41 + sign * (8 + 26 * v);
            const y = waist - (sign > 0 ? 152 : 122) * v - 12 * v * abs(2 * u - 1);
            return [side, y, max(front(side, y) + 10, z) + 14 + 9 * sin(v * PI) + 4 * sin(2 * PI * u)];
          },
          true,
          robeWeight,
        );
    }
    star(x, waist, z + 10, royal ? 38 : 28, key === 'flame' ? 'ruby' : 'pool');
    return contour[0].r;
  }
  function chain(y, wide = 99, drop = 64) {
    border('bronze', [-wide, y], [wide, y], 10, 22, drop);
    border('gold', [-wide, y], [wide, y], 5, 25, drop);
    for (const x of [-wide, wide]) button(x, y, front(x, y) + 23, 8);
  }
  function trade() {
    const ink = key === 'pigment' || key === 'herbal';
    const z = belt(ink ? 'gardenBand' : 'leather', 68);
    if (ink) {
      for (const i of [-1, 0, 1]) {
        const x = -87 + i * 32,
          shade = (key === 'herbal' ? ['amber', 'ruby', 'jet'] : ['lapis', 'ruby', 'pool'])[i + 1];
        oval(shade === 'amber' ? 'brass' : shade, x, waist - 41, z - 2, 15, 26, 14);
        oval('leather', x, waist - 18, z - 3, 10, 11, 10);
        oval('brass', x, waist - 12, z - 1, 11, 4, 11);
      }
      tape('leather', [-137, waist - 40], [-39, waist - 40], 13, 16, () => z);
    } else if (key === 'compass') {
      border('leather', [-118, throat - 87], [-65, throat - 87], 32, 11);
      const x = -88;
      tape('sandal', [x, waist - 7], [x, waist - 140], 90, 8, () => z);
      for (const side of [-1, 1])
        tape('brass', [x, waist - 7], [x + side * 36, waist - 122], 10, 15, () => z);
      button(x, waist - 7, z + 19, 10);
    } else if (key === 'lens') {
      chain(throat - 91, 79, 101);
      star(0, throat - 193, front(0, throat - 193) + 27, 39);
    } else if (key === 'wick-trimmer') {
      for (const side of [-1, 1]) border('brass', [0, waist + 32], [side * 85, throat - 18], 12, 9);
      for (let i = 0; i < 3; i++)
        oval('brass', 0, waist + 130 + i * 49, front(0, waist + 130 + i * 49) + 14, 16, 6);
    }
  }
  function gildedArmour() {
    const tall = key === 'threshold';
    const low = waist + (tall ? 52 : 127),
      high = throat - 35;
    const plate = (u, v, rise = 0) => {
      const x = (2 * u - 1) * mix(119, 152, v),
        y = mix(low, high, v) + 34 * (2 * u - 1) ** 2;
      return [x, y, front(x, y) + rise + 12 + 16 * sin(u * PI) * sin(v * PI)];
    };
    patch('blueSteel', 25, 21, plate);
    for (let i = 0; i < 5; i++) {
      const start = i / 5;
      for (let j = 0; j < 10; j++) {
        patch((i + j) % 3 ? 'blueSteel' : 'onyx', 4, 4, (u, v) => {
          const y = start + 0.2 * v - 0.052 * sin(PI * u);
          return plate((j + u) / 10, y, 6 - 5 * v);
        });
      }
      patch(i % 2 ? 'brass' : 'bronze', 33, 1, (u, v) => plate(u, start + 0.018 * v, 11));
    }
    for (const side of [-1, 1]) {
      const edge = side < 0 ? 0 : 0.967;
      patch('brass', 3, 18, (u, v) => plate(edge + 0.033 * u, v, 12));
    }
    star(0, (low + high) / 2, front(0, (low + high) / 2) + 47, tall ? 62 : 46);
  }
  caftan();
  if (uniform) {
    if (key === 'threshold' || key === 'lancer') gildedArmour();
    else if (key === 'flame') frontStoles();
    mantle(
      key === 'lancer' ? 'bronze' : 'lapis',
      key === 'threshold' ? 184 : 192,
      key === 'threshold' ? 82 : 95,
      true,
    );
    if (key === 'equinox') {
      border('facing', [-134, throat - 34], [129, waist + 19], 55, 36);
      border('tablet', [-134, throat - 34], [129, waist + 19], 25, 40);
      star(-52, throat - 133, front(-52, throat - 133) + 49, 38, 'ruby');
    } else if (key === 'flame') {
      chain(throat - 91, 99, 54);
      star(0, throat - 157, front(0, throat - 157) + 28, 50, 'ruby');
    }
    belt(key === 'threshold' ? 'leather' : trim, 77, key === 'lancer' || key === 'flame');
  } else if (scholar || key === 'verse') {
    if (key !== 'verse') frontStoles();
    mantle(key === 'meridian' ? 'pool' : 'lapis', royal ? 199 : 169, royal ? 79 : 74, true);
    if (key === 'sphere' || key === 'meridian') {
      const y = throat - (female ? 160 : 193);
      chain(throat - 86, 110, throat - 134 - y);
      const z = max(...[-60, -30, 0, 30, 60].map((x) => front(x, y))) + 40;
      dial(doc, helpers, 0, y, z);
    } else {
      chain(throat - 68, 96, 96);
      if (royal) chain(throat - 84, 113, 114);
      star(
        0,
        throat - (royal ? 195 : 164),
        front(0, throat - (royal ? 195 : 164)) + 29,
        royal ? 40 : 26,
        'ruby',
      );
    }
    belt(royal ? trim : 'tablet', royal ? 80 : 68, true);
  } else if (key === 'herald') {
    mantle('garnet', 173, 89);
    border('leather', [-103, throat - 39], [130, waist], 44, 19);
    border('brass', [-103, throat - 39], [130, waist], 6, 24);
    const z = belt('gardenBand', 79);
    for (let i = 0; i < 3; i++) oval('brass', -91 + i * 18, waist - 24, z + 2, 8, 70, 7);
  } else {
    if (key === 'mirror' || key === 'pigment') mantle('facing', 168, 83);
    else if (key === 'herbal' || key === 'compass') {
      border('facing', [93, throat - 12], [-118, waist + 8], 39, 9);
      border(key === 'compass' ? 'leather' : 'gardenBand', [93, throat - 12], [-118, waist + 8], 25, 13);
      button(72, throat - 49, front(72, throat - 49) + 16, 9);
    }
    trade();
    if (key === 'mirror') star(0, throat - 142, front(0, throat - 142) + 15, 36);
  }
  if (female) {
    const skirt = parts[key === 'herbal' || key === 'mirror' ? 2 : 3];
    skirtBraid(skirt, notions, paints, trim, royal ? 315 : 307, royal ? 90 : 72);
    if (royal || uniform) skirtBraid(skirt, notions, paints, 'tablet', 386, 20);
  }
}
