import { selvedge } from './road-weave.mjs';

// Crown cloth, folded lining, shearling or iron, hardware, and the
// narrow woven strip. The escort keeps its household's strip on duty.
const helm = ['e6dac6', 'fff0cf', '414354', 'c99552', 'ffffff'];
export const roadHats = {
  'swift-cap': ['8e1e42', '187b7a', '3f2732', 'f0b05a', 'ffffff'],
  'pass-cap': ['b33730', 'daa338', '52372b', 'dca551', 'ffffff'],
  'axle-cap': ['283967', 'b5522e', '71422d', 'ce9452', 'ffffff'],
  'sail-cap': ['1c7678', 'e64f2f', '302649', 'f6bc58', 'ffffff'],
  'mill-wrap': ['cb6b25', '942137', 'eac58d', 'b67839', 'ffffff'],
  'saddle-cap': ['243e70', 'd84529', '42302e', 'e1b059', 'ffffff'],
  'vane-cap': ['28345d', 'cd4040', '2a2631', 'e3b46a', 'ffffff'],
  'tack-cap': ['872c37', 'e49c3b', '593827', 'c98944', 'ffffff'],
  'ring-cap': ['761c36', 'c03931', 'dfbd83', 'f5c773', 'ffffff'],
  'dye-cap': ['13615e', 'b8263b', '3d2241', 'f4af5b', 'ffffff'],
  'way-cap': ['967049', 'bd3b35', '45261f', 'c5843f', 'ffffff'],
  'weft-wrap': ['382b63', '268981', '602337', 'f2c573', 'ffffff'],
  'command-helm': helm,
  'scale-helm': helm,
  'banner-helm': helm,
  'scout-cap': ['ece3d0', 'ffefcf', '4d3231', 'cc9756', 'ffffff'],
};
const lot = (id) =>
  ['pass-cap', 'ring-cap', 'command-helm', 'saddle-cap'].includes(id)
    ? 0
    : ['swift-cap', 'dye-cap', 'scout-cap'].includes(id)
      ? 1
      : ['axle-cap', 'way-cap', 'tack-cap', 'weft-wrap', 'scale-helm'].includes(id)
        ? 2
        : 3;
// These four high bands already leave the sides of the head uncovered.
export const hornSeat = (id) =>
  Object.hasOwn(roadHats, id) && !['vane-cap', 'axle-cap', 'tack-cap', 'ring-cap'].includes(id);

export function roadBinding(id, x, y) {
  const c = selvedge(lot(id), Math.floor((x * 72) / 128), Math.floor((y * 11) / 32));
  return [c >> 16, (c >> 8) & 255, c & 255];
}

const { sin, cos, min, max, PI, abs } = Math,
  turn = 2 * PI;
const uv = [0.01, 0.01, 0.98, 0.98];
export function roadHat({ Sheet, capBand }, id, skull) {
  const wind = skull.hornSeat;
  const { around, count } = capBand(skull),
    s = skull.size;
  const sheets = roadHats[id].map(() => new Sheet());
  const [felt, lining, edge, metal, border] = sheets;
  const helmet = roadHats[id] === helm;
  const command = id === 'command-helm',
    senior = command || id === 'ring-cap';
  const silks = id === 'swift-cap' || id === 'dye-cap';
  const scarf = id.endsWith('wrap') || id === 'sail-cap';
  const low = id === 'tack-cap' || id === 'axle-cap' || id === 'vane-cap';
  const ear = id === 'saddle-cap' || id === 'scout-cap' || id === 'pass-cap';
  const wide = id === 'way-cap';
  const height = senior ? 0.161 : silks ? 0.131 : helmet ? 0.133 : low ? 0.101 : ear ? 0.137 : 0.112;
  const crest = height + 0.044;
  function bead(sheet, x, y, z, w, h, d) {
    sheet.panel(12, 6, uv, (u, v) => {
      const a = u * turn,
        r = sin(PI * v);
      return [x + w * r * s * sin(a), y - s * h * cos(PI * v), z + d * r * s * cos(a), 0.83 + 0.17 * v];
    });
  }
  function ring(sheet, level, height, extra, bias = 0) {
    sheet.panel(count, 6, uv, (u, v) =>
      around(u * turn, level + v * height + bias * sin(u * turn), extra + 0.002 * sin(v * PI)),
    );
  }
  const rows = helmet
    ? [
        [0, 1.055],
        [0.046, 1.094],
        [0.079, 1.025],
        [0.11, 0.8],
        [0.144, 0.46],
        [0.17, 0.2],
        [0.19, 0],
      ]
    : scarf || low
      ? [
          [0, 1.05],
          [0.045, 1.14],
          [0.072, 1.01],
          [0.095, 0.74],
          [0.104, 0.47],
          [height, 0],
        ]
      : silks
        ? [
            [0, 1.06],
            [0.053, 1.09],
            [0.081, 1.05],
            [0.105, 0.95],
            [0.116, 0.75],
            [0.127, 0.47],
            [height, 0],
          ]
        : [
            [0, 1.02],
            [0.039, 1.1],
            [0.073, 0.98],
            [height * 0.82, 0.7],
            [height - 0.005, 0.32],
            [height, 0],
          ];
  function dome(a, i, lift = 0) {
    const [h, r] = rows[i];
    const peak = helmet ? (h * height) / 0.19 : h;
    const p = around(a, peak, 0, r);
    const fold = sin((PI * i) / (rows.length - 1));
    const drape = sin(8 * a) * fold * (helmet ? 0.001 : 0.004);
    p[0] += s * (lift + drape) * sin(a);
    p[2] += s * ((lift + drape) * cos(a) - (ear ? 0.029 : 0.012) * (1 - min(1, r)));
    p[1] += (1 - min(1, r)) * (skull.eyeY + s * (0.044 + peak) - p[1]) + s * lift;
    return [...p, 0.88 + 0.12 * cos(a * 8) * fold];
  }
  const top = helmet ? edge : felt;
  top.panel(count, rows.length - 1, uv, (u, v) => dome(u * turn, Math.round(v * (rows.length - 1))));
  if (!scarf && !low) {
    const rails = helmet ? 8 : 6;
    for (let i = 0; i < rails; i++) {
      const rib = helmet ? metal : lining;
      rib.panel(3, rows.length - 2, uv, (u, v) =>
        dome(
          ((i + 0.5) * turn) / rails + (u - 0.5) * (helmet ? 0.037 : 0.063),
          1 + Math.round(v * (rows.length - 2)),
          0.002,
        ),
      );
    }
  }
  if (helmet || wide) {
    const rim = (u, v, h) => {
      const a = turn * u,
        r = wide ? 0.082 : 0.03 + 0.022 * max(0, cos(a));
      return around(
        a,
        0.012 + v * ((wide ? 0.026 : 0.009) * sin(a) ** 2 - 0.017 * cos(a)) - h,
        0.005 + v * r * (wind ? 1 - 0.88 * sin(a) ** 2 : 1),
      );
    };
    top.panel(count, 6, uv, (u, v) => rim(u, v, 0), true);
    felt.panel(count, 6, uv, (u, v) => rim(u, v, 0.007));
    (wide ? edge : metal).panel(count, 2, uv, (u, v) => rim(u, 1, 0.007 * (1 - v)));
    ring(helmet ? felt : lining, 0.016, 0.04, 0.013);
    ring(border, 0.026, 0.026, 0.017);
  } else if (ear || senior) {
    // Turn the front flap up and cut a small V into the fleece.
    const flap = (u, v, r) => {
      const a = turn * u;
      const height = 0.043 + 0.048 * max(0, cos(a)) - 0.041 * max(0, 1 - abs(sin(a)) * 4);
      return around(a, -0.003 + v * height, r + 0.015 + 0.012 * v + 0.004 * sin(v * PI));
    };
    edge.panel(count, 8, uv, (u, v) => flap(u, v, 0));
    lining.panel(count, 4, uv, (u, v) => flap(u, 0.86 + 0.14 * v, 0.002));
    if (senior) ring(border, 0.004, 0.032, 0.031);
  } else if (scarf) {
    for (let n = 0; n < 3; n++)
      ring(n === 1 ? lining : felt, 0.023 * n, 0.035, 0.012 + 0.003 * n, 0.012 * (n - 1));
    ring(border, 0.008, 0.042, 0.024, -0.012);
  } else {
    ring(edge, 0.002, 0.054, 0.014);
    ring(border, 0.013, 0.033, 0.019);
    if (silks) ring(lining, 0.052, 0.008, 0.014);
  }
  if (helmet || silks || ear || senior) {
    const r = helmet ? 0.024 : 0.019;
    const [x, y, z] = around(0, helmet ? 0.047 : 0.032, ear || senior ? 0.029 : 0.021);
    bead(metal, x, y, z, r, r, 0.007);
    bead(helmet ? felt : lining, x, y, z + s * 0.006, r * 0.72, r * 0.72, 0.005);
    bead(metal, x, y, z + s * 0.01, r * 0.33, r * 0.36, 0.004);
    const capY = skull.eyeY + crest * s,
      capZ = skull.centre[2] - s * (ear ? 0.029 : 0.012);
    bead(metal, 0, capY, capZ, 0.02, 0.011, 0.02);
    bead(lining, 0, capY + 0.013 * s, capZ, 0.013, senior ? 0.022 : 0.014, 0.013);
    if (command || id === 'saddle-cap' || id === 'scout-cap') {
      // Wool tied down over a short leather toggle on the crown.
      for (let k = -2; k <= 2; k++)
        lining.panel(8, 14, uv, (u, v) => {
          const drop = k * 0.007;
          const r = 0.008 + 0.004 * sin(v * PI);
          return [
            s * (drop * (0.3 + v * 1.5) + r * sin(u * turn)),
            capY + s * (0.018 + 0.055 * sin(v * PI) - 0.13 * v * v + abs(drop) + r * cos(u * turn)),
            capZ - s * v * (0.165 + drop),
          ];
        });
    }
  }
  if (helmet || ear || silks || scarf) {
    const length = helmet ? 0.159 : silks ? 0.209 : ear ? 0.119 : 0.171;
    const width = wind ? 2.03 : helmet ? 3.91 : ear ? 3.64 : silks ? 3.95 : 2.68;
    const flap = (u, v, lift) => {
      // A high opening at the temples leaves the horn base and ear free.
      // The loose hem behind the ear spreads back out over the collar.
      const a = PI + (u - 0.5) * (width + (wind ? 0.97 * v ** 2 : 0));
      const h = length * v * (0.97 + 0.065 * cos(4 * a));
      const p = around(a, 0.029 - h, 0.014 + v * (silks ? 0.037 : 0.024) + lift + v * 0.006 * cos(12 * a));
      return [...p, 0.85 + 0.13 * cos(12 * a)];
    };
    felt.panel(42, 10, uv, (u, v) => flap(u, 1 - v, 0));
    lining.panel(42, 2, uv, (u, v) => flap(u, 1 - v * 0.14, 0.003));
    if (helmet || silks) border.panel(42, 5, uv, (u, v) => flap(u, 0.91 - v * 0.19, 0.005));
    if (helmet)
      for (const side of [-1, 1]) {
        const p = (u, v, d) =>
          around(
            side * ((wind ? 1.88 : 1.07) + u * 0.38),
            -v * (0.092 + 0.033 * sin(PI * u)),
            0.018 + d + 0.012 * v,
          );
        edge.panel(8, 10, uv, (u, v) => p(u, v, 0), side > 0);
        metal.panel(8, 2, uv, (u, v) => p(u, 1 - v * 0.08, 0.002), side < 0);
      }
    if (silks)
      for (const side of [-1, 1]) {
        const [x, y, z] = around(side * (wind ? 2.21 : 0.965), 0.025, wind ? 0.041 : 0.028);
        for (let i = 0; i <= 9; i++) {
          const t = i / 9;
          bead(
            i % 3 === 0 ? metal : lining,
            x + s * side * 0.022 * t,
            y - 0.153 * s * t,
            z + s * (wind ? -0.022 : 0.02) * t,
            0.009,
            0.01,
            0.009,
          );
        }
        bead(
          metal,
          x + s * side * 0.022,
          y - 0.173 * s,
          z + s * (wind ? -0.022 : 0.02),
          0.012,
          0.019,
          0.008,
        );
      }
  }
  return sheets.map((sheet, i) => [sheet.part('millinery'), i]).filter(([p]) => p.indices.length);
}
