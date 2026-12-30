// Clothe the dye court, the exchange and the high batteries. Leave
// a large area of plain cloth between woven edges and fastenings.
import { clothBand, skirtBraid } from './braid.mjs';
import { toolsAtWaist } from './terrace-tools.mjs';

const { PI, sin, cos, abs, max, min } = Math,
  turn = 2 * PI;
const mix = (a, b, t) => a + (b - a) * t;
const clamp = (v) => min(1, max(0, v));

// The first cloth belongs to the loom. The second one, when present,
// is a separate rectangle of wool worn over the fitted sleeves.
const lengths = {
  dyer: ['waterBand', 'panel'],
  cords: ['dayBand'],
  sluice: ['bars'],
  hanks: ['emberBand'],
  scales: ['waterBand'],
  runner: ['steps'],
  waterline: ['steps', 'facing'],
  vats: ['bars'],
  exchange: ['dayBand', 'panel'],
  semaphore: ['bars'],
  haul: ['emberBand'],
  brocade: ['loomBand', 'wine'],
  bastion: ['checks', 'panel'],
  gunner: ['checks'],
  wallguard: ['checks'],
  beacon: ['checks', 'panel'],
};

export function finishTerrace(key, tools) {
  const {
    anchor,
    chest,
    doc,
    female,
    uniform,
    parts,
    notions,
    paints,
    patch,
    surface,
    tape,
    oval,
    shoulderHeight,
    throat,
  } = tools;
  const [braid, shawl] = lengths[key];
  const waist = female ? 1013 : 1052;
  const top = throat + 23;
  const hem = female
    ? 924
    : key === 'bastion' || key === 'exchange'
      ? 639
      : key === 'runner' || key === 'haul'
        ? 841
        : 774;
  const joints = doc
    .getRoot()
    .listSkins()[0]
    .listJoints()
    .map((j) => j.getName());
  const legs = [joints.indexOf('pelvis'), joints.indexOf('thigh_l'), joints.indexOf('thigh_r'), 0];
  function hang(x, y, z) {
    if (y >= 970) return anchor(x, y, z);
    const side = clamp(0.5 + x / 145),
      weight = 0.89 * clamp((967 - y) / 280);
    return { j: legs, w: [1 - weight, weight * side, weight * (1 - side), 0] };
  }

  // The neck is cut into a single broad panel. The bottom edge clears
  // the long stride, opening only on the two knee-length coats.
  const width = (y) => (female ? 117 : 139) - 49 * clamp((y - top + 132) / 132) + clamp((950 - y) / 312) * 43;
  function face(x, y) {
    const w = width(y),
      h = max(y, 830),
      u = clamp(0.5 + x / (2 * w));
    const bridge = mix(surface(-w, h), surface(w, h), u) + 98 * u * (1 - u);
    const depth = max(surface(x, h), bridge) + 9;
    return mix(depth, 190 - 36 * (x / w) ** 2 + 6 * sin(x / 23 + y / 54), clamp((895 - y) / 195));
  }
  function front() {
    const divide = (side, y) => side * 30 * clamp((814 - y) / 177) ** 2;
    for (const sign of [-1, 1]) {
      const point = (u, y, off) => {
        const x = sign * u * width(y);
        return [x + divide(sign, y), y, face(x, y) + off];
      };
      patch('panel', 14, 35, (u, v) => point(u, mix(hem, top, v), 0), sign < 0, hang);
      patch(
        'panel',
        3,
        35,
        (u, v) => {
          const y = mix(hem, top, v);
          const [x, , z] = point(1, y, 0);
          return [x + sign * u * 14, y, z - 39 * u];
        },
        sign < 0,
        hang,
      );
      if (!female) {
        const broad = key === 'exchange' || key === 'runner' || key === 'bastion';
        const binding = broad || key === 'cords' ? braid : 'facing';
        patch(
          binding,
          14,
          5,
          (u, v) => point(sign > 0 ? u : 1 - u, hem + 8 + v * (broad ? 71 : 32), 5),
          false,
          hang,
        );
        if (broad)
          patch('facing', 14, 2, (u, v) => point(sign > 0 ? u : 1 - u, hem + 84 + v * 9, 5), false, hang);
      }
    }
    if (female) {
      // Fold the long edge over to the left before closing the sash.
      const from = [-74, waist - 11],
        to = [63, throat - 21];
      tape('facing', from, to, 54, 5, face);
      if (!shawl) {
        for (let i = 0; i < 3; i++) {
          const p = (u) => from.map((x, d) => mix(x, to[d], u / 3));
          tape(braid, p(i), p(i + 1), 39, 9, face);
        }
        for (const side of [-1, 1]) pin(72 * side, throat - 36, face(72 * side, throat - 36) + 20, 20, side);
      }
      const skirt = parts[['hanks', 'scales', 'semaphore'].includes(key) ? 2 : 3];
      const level = key === 'brocade' ? 344 : 304;
      const band = key === 'scales' || key === 'semaphore' ? 62 : 111;
      skirtBraid(skirt, notions, paints, braid, level, band);
      if (shawl) skirtBraid(skirt, notions, paints, 'bars', level + band / 2 + 26, 29);
      if (key === 'scales' || key === 'semaphore') {
        // The tucked edge of the wrap runs down the front pleats,
        // ending at the top of the hem braid.
        clothBand(skirt, notions, paints, 'bars', 0.34, 0.96, ([x, y, z]) => ({
          inside: z < 0,
          u: (0.96 - y) / 0.62,
          v: (x + 0.088 + (0.96 - y) * 0.11) / 0.038,
        }));
      }
    }
    if (uniform && !shawl) {
      // The check is issued as a wide, replaceable breast wool.
      for (const [id, bottom, span] of [
        ['facing', 52, 123],
        ['checks', 63, 101],
      ])
        patch(id, 24, 9, (u, v) => {
          const x = (u - 0.5) * 279,
            y = waist + bottom + v * span;
          return [x, y, face(x, y) + (id === 'checks' ? 12 : 7)];
        });
    }
    if (key === 'runner' || key === 'haul')
      tape('leather', [-125, throat - 31], [91, waist + 11], 45, 21, face);
  }

  // Darkened rim, planished disc and long shaft. Sew the pin as one
  // rigid piece, so the light catches the edge as the wearer turns.
  function pin(x, y, z, r, side) {
    const fixed = anchor(x, y, z);
    patch(
      'silver',
      3,
      5,
      (u, v) => [x + (u - 0.5) * 7 + side * v * r * 0.9, y - v * 3 * r, z + 3 + 0.88 * r * v],
      true,
      fixed,
    );
    for (const [id, m, d] of [
      ['flint', 1.08, 1],
      ['silver', 1, 4],
      ['pewter', 0.77, 7],
      ['silver', 0.66, 9],
    ])
      oval(id, x, y, z + d, r * m, r * m, 3, fixed);
    oval('pool', x, y, z + 12, r * 0.32, r * 0.32, 4, fixed);
    oval('wool', x - r * 0.09, y + r * 0.11, z + 16, 3, 3, 2, fixed);
  }

  // The woven rectangle is folded over both shoulders, pinched together
  // at the breast and left long at the back. Preserve the two corners.
  function shoulderCloth() {
    const cloth = shawl ?? (female ? 'panel' : 'facing');
    // A tunic keeps the same continuous piece across the shoulders,
    // narrowing to a deep V below the slit. The short wrap dresses
    // fold back over the two pins instead.
    const depth = female ? 64 : key === 'cords' || uniform ? 204 : key === 'runner' ? 166 : 129;
    const neck = uniform ? 68 : female ? 31 : 53;
    const half = female ? 237 : 261,
      long = key === 'exchange' || key === 'bastion' || key === 'brocade';
    const drop = long ? 221 : key === 'waterline' ? 170 : 142;
    const clasp = key === 'dyer' ? -39 : key === 'waterline' ? 34 : 0;
    const columns = 80,
      rows = 18;
    const grid = Array.from({ length: columns }, (_, i) => {
      const a = (turn * i) / columns,
        dx = sin(a),
        dz = cos(a);
      // Round the square only near the seam. The lower edge still
      // turns at a pronounced angle in front of each sleeve.
      const scale = 1 / Math.pow(dx ** 6 + dz ** 6, 1 / 6);
      const fall = abs(dz) * scale;
      const reach = dz > 0 ? drop : drop + 68;
      return Array.from({ length: rows + 1 }, (_, j) => {
        const v = j / rows;

        const side = clamp((abs(dx) - 0.36) * 2.2);
        const x = shawl ? dx * mix(79, half * scale, v) : dx * mix(female ? 68 : 88, female ? 131 : 185, v);
        const low = dz > 0 ? depth * (1 - abs(dx)) : 90 * abs(dz);
        let y = shawl
          ? throat + 38 + sin(v * PI) * 39 - v * (36 + reach * (0.34 + 0.66 * fall) - 19 * dx)
          : throat + mix(neck, -low, v) + 12 * sin(v * PI);
        let z = shawl
          ? dz * mix(dz > 0 ? 101 : 114, (dz > 0 ? 195 : 170) * scale, v)
          : dz * mix(female ? 86 : 107, dz > 0 ? 123 : 132, v) - 11;
        if (side > 0) y = max(y, shoulderHeight(x, z) + 9 - 36 * (1 - side));
        if (fall > (shawl ? 0.47 : 0.32)) {
          const depth = abs(surface(x, y, Math.sign(dz)));
          const over = dz > 0 && abs(x) < 142 ? max(depth, face(x, y) + 4) : depth;
          z = Math.sign(dz) * max(abs(z), over + 11);
        }
        return [x, y, z];
      });
    });
    function fold(u, v, lift) {
      const a = turn * u,
        i = Math.round(u * columns);
      const t = clamp(v) * rows,
        j = Math.floor(t);
      const p = [0, 0, 0];
      for (let q = -2; q <= 2; q++) {
        const col = grid[(i + q + columns) % columns];
        for (let d = 0; d < 3; d++)
          p[d] += (mix(col[j][d], col[min(j + 1, rows)][d], t - j) * (3 - abs(q))) / 9;
      }
      return [p[0] + lift * sin(a), p[1] + lift * 0.64, p[2] + lift * cos(a)];
    }
    patch(cloth, columns, rows, (u, v) => fold(u, 1 - v, 0));
    for (const edge of [0, 1])
      patch(
        cloth,
        columns,
        3,
        (u, v) => {
          const [x, y, z] = fold(u, edge, 0);
          const r = 1 - v * (edge ? 0.08 : 0.36);
          return [x * r, y - 20 * v, z * r];
        },
        !edge,
      );

    if (!shawl) {
      patch(female ? braid : 'panel', columns, 4, (u, v) => fold(u, 0.117 - 0.106 * v, 5));
      if (!female) {
        patch(key === 'runner' ? 'bars' : 'flint', columns, 4, (u, v) => fold(u, 0.99 - v * 0.086, 5));
        for (const side of [-1, 0, 1]) {
          patch(side ? 'wool' : 'ink', 3, 16, (u, v) => {
            const [, h, z] = fold(0, 0.69 - v * 0.59, 10);
            return [side * 10 + (u - 0.5) * (side ? 8 : 13), h, z];
          });
        }
        if (key === 'cords' || key === 'runner') {
          const [, h, z] = fold(0, 0.66, 15);
          pin(0, h, z, 15, 1);
        }
      }
      return;
    }
    for (let j = 0; j < 8; j++)
      patch(braid, 10, 7, (u, v) => fold((u + j) / 8, 0.944 - v * (long ? 0.28 : 0.38), 5));
    for (const line of [0.08, 0.95])
      patch(uniform ? 'facing' : 'bars', columns, 4, (u, v) => fold(u, line - 0.075 * v, 7));
    const [, y, z] = fold(0, 0.47, 9);
    pin(clasp, y, z, uniform || long ? 36 : 29, clasp < 0 ? -1 : 1);
  }

  function girdle() {
    const high = key === 'brocade' || key === 'waterline' || key === 'runner';
    const height = high ? 106 : uniform ? 71 : 82;
    const contour = Array.from({ length: 65 }, (_, i) => {
      const a = (turn * (i - 8)) / 64,
        dx = sin(a),
        dz = cos(a);
      let r = 0;
      for (const p of chest) {
        if (abs(p.x) > 204 || abs(p.y - waist) > 60) continue;
        r = max(r, p.x * dx + p.z * dz - 0.012 * ((p.x * dz - p.z * dx) ** 2 + (p.y - waist) ** 2));
      }
      if (dz > 0)
        for (let x = -138; x <= 138; x += 12) {
          const z = face(x, waist) + 14;
          r = max(r, x * dx + z * dz - 0.013 * (x * dz - z * dx) ** 2);
        }
      return { dx, dz, r: r + 8, y: waist + dx * 7 };
    });
    function course(id, h, lift) {
      for (let n = 0; n < 4; n++)
        patch(id, 16, 8, (u, v) => {
          const { dx, dz, r, y } = contour[16 * n + Math.round(u * 16)];
          const a = r + lift + 2 * sin(3 * PI * v);
          return [dx * a, y + h * (v - 0.5), dz * a];
        });
    }
    course('facing', height, 0);
    course(uniform ? 'flint' : key === 'cords' ? 'bars' : braid, height - 16, 5);
    for (const side of [-1, 1])
      patch(
        'facing',
        64,
        2,
        (u, v) => {
          const { dx, dz, r, y } = contour[Math.round(64 * u)];
          return [(r - 24 * v) * dx, y + side * (height * 0.5 - 12 * v), (r - 24 * v) * dz];
        },
        side < 0,
      );
    const z = contour[8].r + 11;
    if (uniform) {
      oval('brass', 0, waist, z, 42, 28, 6);
      oval('ink', 0, waist, z + 5, 31, 19, 4);
      for (const x of [-14, 0, 14]) oval('gold', x, waist, z + 9, 4, 13, 3);
    }
    if (['brocade', 'waterline', 'scales', 'exchange', 'bastion'].includes(key)) {
      // Leave two unequal ends out of the tucked fold.
      for (const side of [-1, 1])
        patch(
          side < 0 ? 'facing' : braid,
          19,
          7,
          (u, v) => {
            const x = 66 + side * (23 + u * 29) + 39 * (v - 0.5);
            const y = waist + 17 - u * (side < 0 ? 156 : 212);
            return [x, y, max(z, face(x, y) + 12) + 8 + 6 * sin(v * turn + u * PI)];
          },
          false,
          hang,
        );
    }
    return z;
  }
  // On the two riding patterns a remnant of the calf pokes through
  // the trousers just above the boot when the knee bends. The lower
  // leg is fully clothed. Keep the exposed hand and wrist geometry.
  if (key === 'runner' || key === 'wallguard' || key === 'vats') {
    const skin = parts[4];
    const indices = skin.getIndices(),
      pos = skin.getAttribute('POSITION');
    const triangles = indices.getArray(),
      keep = [];
    for (let i = 0; i < triangles.length; i += 3) {
      const tri = triangles.subarray(i, i + 3);
      if (tri.some((v) => pos.getElement(v, [])[1] > 0.6)) keep.push(...tri);
    }
    indices.setArray(new triangles.constructor(keep));
  }
  front();
  shoulderCloth();
  toolsAtWaist(key, tools, waist, girdle());
}
