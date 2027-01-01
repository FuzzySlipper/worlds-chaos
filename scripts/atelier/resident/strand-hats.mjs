// A dark underside shades the eyes. Carry the colour of the
// survey office shutters under the crown and out to its bound edge.
const corps = ['f5eddf', 'f2ead9', '254337', 'd2a657', '38292b'];
export const strandHats = {
  'garden-brim': ['e8cb92', '1d4150', '406248', 'fbb24d', 'd5422c'],
  'solar-hat': ['efdfb9', 'd9cbaa', '28493d', 'b18a4e', '754836'],
  sennet: ['dfbb75', '182c42', '916039', 'c59349', '5a4035'],
  'shell-hat': ['f1cea3', '995353', '673a3a', 'edc492', 'fff0ca'],
  'house-cap': ['efe7d3', '45717b', 'd8c9a7', 'e0a553', 'f6e4ba'],
  'river-straw': ['c39153', '80402c', '624829', 'dd924d', 'bb3b26'],
  'inspector-straw': ['e7d19c', '1c3f40', '37504a', 'bc9156', 'f9f3d7'],
  'engine-cap': ['465261', '223142', '252532', 'a26b38', '8a5b3b'],
  panama: ['f0dfba', '3a322f', 'ae966b', 'dbab5b', '3d2830'],
  'press-hat': ['d9ac6c', '7b392f', '997752', 'e4a54c', 'fff0cc'],
  'packet-peak': ['f3edd9', '1b2d42', '22212b', 'd2a657', '644639'],
  'enamel-comb': ['1d354e', '2f5c83', '233345', 'c59145', 'ffebd4'],
  'sun-spike': corps,
  'river-helm': corps,
  'curtain-cap': corps,
  sounder: ['f7eddd', 'eee7d4', '24212a', 'd2a657', '684431'],
};

const { sin, cos, PI, abs, min, max } = Math,
  turn = PI * 2;
const uv = [0.01, 0.01, 0.98, 0.98];
export function strawTone(id, slot, x, y) {
  if (
    slot !== 0 ||
    !['garden-brim', 'sennet', 'river-straw', 'inspector-straw', 'press-hat', 'shell-hat'].includes(id)
  )
    return 0;
  const row = Math.floor(y / 3);
  return [8, 1, -9, 0][row % 4] + ((Math.floor(x / 4) + row) % 3) * 2;
}

export function strandHat({ Sheet, capBand }, id, skull, locks) {
  const pieces = strandHats[id].map(() => new Sheet());
  const [linen, band, shade, gold, trim] = pieces;
  const { around, count } = capBand(skull),
    s = skull.size;
  const cork = ['solar-hat', 'sun-spike', 'river-helm'].includes(id);
  const peak = ['curtain-cap', 'engine-cap', 'packet-peak', 'sounder'].includes(id);
  function ball(sheet, [x, y, z], w, h, d) {
    sheet.panel(12, 6, uv, (u, v) => [
      x + w * s * sin(u * turn) * sin(PI * v),
      y - h * s * cos(PI * v),
      z + d * s * cos(u * turn) * sin(PI * v),
      0.82 + 0.18 * v,
    ]);
  }
  const offset = ([x, y, z], a, b, c) => [x + a * s, y + b * s, z + c * s];
  function ring(sheet, low, h, r) {
    sheet.panel(count, 5, uv, (u, v) => around(turn * u, low + h * v, r + 0.002 * sin(v * PI)));
  }
  function crown(rows, pinch = 0, tilt = 0) {
    const cap = (a, k, lift = 0) => {
      const [h, r] = rows[k];
      const ridge = pinch * (0.5 - 0.5 * cos(2 * a)) * min(1, k / 3);
      const p = around(a, h, 0, r * (1 - ridge));
      p[1] += (skull.eyeY + s * (h + 0.046) - p[1]) * (1 - min(1, r));
      p[1] += s * tilt * sin(a) * r;
      p[0] += s * lift * sin(a);
      p[2] += s * lift * cos(a);
      return [...p, 0.88 + (0.12 * k) / (rows.length - 1)];
    };
    linen.panel(count, rows.length - 1, uv, (u, v) => cap(turn * u, Math.round(v * (rows.length - 1))));
    if (cork)
      for (let j = 0; j < 6; j++)
        linen.panel(2, rows.length - 1, uv, (u, v) => {
          const p = cap((turn * (j + 0.5)) / 6 + (u - 0.5) * 0.038, Math.round(v * (rows.length - 1)), 0.002);
          p[3] = 0.8;
          return p;
        });
  }
  function brim(reach, drop, curl, tip = 0) {
    const shape = (u, v, d) => {
      const a = turn * u;
      const rear = max(0, -cos(a));
      const r = 0.005 + v * (reach + (cork ? 0.031 * rear : 0));
      const p = around(a, 0.007, r);
      // Pin the broad garden brim up over the eyes. Keep the drop
      // over the nape and the curved shade at both ears.
      const brow = id === 'garden-brim' ? 0.043 * max(0, cos(a)) ** 2 : 0;
      const edge = 0.048 - drop + curl * sin(a) ** 2 + tip * sin(a) + brow - (cork ? 0.037 * rear : 0);
      p[1] += (skull.eyeY + s * edge - p[1]) * v - d * s;
      return [...p, d ? 0.75 : 1];
    };
    linen.panel(count, 9, uv, (u, v) => shape(u, v, 0), true);
    shade.panel(count, 9, uv, (u, v) => shape(u, v, 0.005));
    band.panel(count, 2, uv, (u, v) => shape(u, 1, 0.005 * (1 - v)));
    band.panel(count, 2, uv, (u, v) => shape(u, 1 - v * 0.05, -0.001));
  }
  function knot(a, length) {
    const root = around(a, 0.029, 0.018);
    for (const side of [-1, 1]) {
      band.panel(
        10,
        5,
        uv,
        (u, v) =>
          around(a + side * u * 0.365, 0.028 + (v - 0.5) * (0.013 + 0.038 * u), 0.014 + 0.016 * sin(PI * u)),
        side < 0,
      );
      band.panel(
        6,
        14,
        uv,
        (u, v) => {
          const t = v * (side > 0 ? 1 : 0.77);
          return offset(
            root,
            0.038 * side * t + (u - 0.5) * 0.031,
            -t * length,
            -0.09 * t - 0.018 * sin(PI * t),
          );
        },
        true,
      );
    }
    ball(band, root, 0.022, 0.017, 0.014);
  }
  function flower(at, r) {
    for (let i = 0; i < 6; i++) {
      const a = (i * PI) / 3;
      trim.panel(6, 8, uv, (u, v) => {
        const w = (u - 0.5) * 0.82 * sin(v * PI) ** 0.6;
        const p = offset(
          at,
          r * (v * cos(a) - w * sin(a)),
          r * (v * sin(a) + w * cos(a)),
          r * (0.23 * sin(PI * v) + 0.3 * v),
        );
        return [...p, 0.69 + 0.36 * v];
      });
    }
    ball(gold, offset(at, 0, 0, r * 0.19), r * 0.26, r * 0.26, r * 0.17);
  }
  function rose(y, reach, r) {
    const at = around(0, y, reach);
    ball(shade, at, r * 1.2, r * 1.2, 0.007);
    ball(gold, offset(at, 0, 0, 0.006), r, r, 0.005);
    ball(shade, offset(at, 0, 0, 0.01), r * 0.82, r * 0.82, 0.004);
    gold.panel(16, 2, uv, (u, v) => {
      const a = u * turn,
        d = (Math.round(u * 16) % 2 ? 0.28 : 0.9) * r * (1 - v);
      return offset(at, d * sin(a), d * cos(a), 0.014 + 0.003 * v);
    });
  }
  if (cork) {
    const h = id === 'sun-spike' ? 0.15 : 0.127;
    crown([
      [0, 1.09],
      [0.034, 1.12],
      [h * 0.54, 1.064],
      [h * 0.77, 0.87],
      [h * 0.93, 0.54],
      [h, 0.25],
      [h, 0],
    ]);
    brim(id === 'river-helm' ? 0.066 : 0.059, 0.028, 0.022);
    for (let n = 0; n < 3; n++) ring(band, 0.012 + n * 0.013, 0.016, 0.017 - 0.001 * n);
    const cap = [0, skull.eyeY + s * (0.046 + h), skull.centre[2]];
    ball(linen, cap, 0.025, 0.012, 0.025);
    if (id === 'sun-spike') {
      ball(gold, offset(cap, 0, 0.009, 0), 0.017, 0.011, 0.017);
      gold.panel(16, 7, uv, (u, v) =>
        offset(cap, 0.014 * (1 - v) * sin(turn * u), 0.011 + 0.044 * v, 0.014 * (1 - v) * cos(turn * u)),
      );
    }
    if (id !== 'solar-hat') rose(0.051, 0.022, 0.022);
    for (const side of [-1, 1])
      for (const a of [0.97, 1.24]) {
        const at = around(side * a, 0.077, 0.007);
        ball(gold, at, 0.006, 0.006, 0.006);
        ball(shade, offset(at, side * 0.003, 0, 0.002), 0.004, 0.004, 0.004);
      }
    trim.panel(count, 3, uv, (u, v) =>
      around((u - 0.5) * 3.1, 0.011 + v * 0.009 + 0.009 * cos(PI * u * 2), 0.023),
    );
  } else if (peak) {
    const tall = id === 'curtain-cap',
      engine = id === 'engine-cap';
    const h = tall ? 0.105 : 0.088,
      r = tall ? 0.98 : 1.23;
    crown([
      [0, 1.04],
      [0.038, 1.065],
      [h - 0.02, r],
      [h - 0.01, r + 0.01],
      [h, r - 0.12],
      [h + 0.003, 0.54],
      [h + 0.004, 0],
    ]);
    ring(band, 0.002, 0.042, 0.012);
    const peakPoint = (u, v, d) => {
      const a = (u - 0.5) * 3,
        rise = max(0, sin(PI * u));
      return around(a, -0.022 * rise * v - d, 0.01 + v * 0.055 * rise);
    };
    for (const i of [0, 1]) shade.panel(24, 5, uv, (u, v) => peakPoint(u, v, i * 0.006), !i);
    shade.panel(24, 2, uv, (u, v) => peakPoint(u, 1, v * 0.006), true);
    if (!engine) rose(0.047, 0.024, 0.019);
    (engine ? trim : gold).panel(28, 2, uv, (u, v) =>
      around((u - 0.5) * 3.05, 0.005 + 0.008 * v + 0.013 * abs(2 * u - 1), 0.018),
    );
  } else if (id === 'enamel-comb') {
    const at = around(1.04, 0.046, 0);
    let maxR = 0;
    for (const [x, y, z] of locks)
      if (z > at[2] - s * 0.03 && Math.abs(y - at[1]) < s * 0.023)
        maxR = max(maxR, (x - at[0]) * 0.87 + (z - at[2]) * 0.49);
    const p = offset(at, (maxR / s) * 0.87, 0, (maxR / s) * 0.49);
    linen.panel(12, 4, uv, (u, v) =>
      offset(p, 0.053 * (u - 0.5) - v * 0.011, 0.024 * (v - 1) - 0.031 * (u - 0.5), -0.03 * u),
    );
    flower(offset(p, 0, 0, 0.006), 0.026);
    flower(offset(p, 0.023, -0.018, -0.006), 0.017);
  } else if (id === 'house-cap') {
    crown([
      [0, 1.03],
      [0.044, 1.12],
      [0.078, 1.05],
      [0.108, 0.77],
      [0.113, 0],
    ]);
    ring(band, 0, 0.015, 0.008);
    linen.panel(72, 4, uv, (u, v) =>
      around(turn * u, 0.014 + 0.022 * v, 0.011 + v * 0.009 * (1 + cos(18 * turn * u))),
    );
    knot(PI, 0.103);
  } else {
    const lady = ['press-hat', 'garden-brim', 'inspector-straw', 'shell-hat'].includes(id);
    const low = id === 'sennet' || id === 'shell-hat';
    const h = low ? 0.069 : id === 'panama' ? 0.111 : 0.087;
    const tilt = id === 'shell-hat' ? -0.024 : id === 'inspector-straw' ? 0.017 : 0;
    crown(
      [
        [0, 1.03],
        [0.046, 1.05],
        [h - 0.009, 1.015],
        [h, 0.96],
        [h + 0.009, 0.78],
        [h + 0.013, 0.45],
        [h + 0.014, 0],
      ],
      id === 'panama' ? 0.08 : 0,
      tilt,
    );
    brim(
      {
        sennet: 0.065,
        'shell-hat': 0.046,
        panama: 0.078,
        'garden-brim': 0.128,
        'press-hat': 0.117,
        'river-straw': 0.097,
      }[id] ?? 0.081,
      id === 'garden-brim' ? 0.023 : low ? 0.002 : 0.015,
      id === 'sennet' ? 0.004 : 0.021,
      tilt * 2,
    );
    ring(band, 0.012, low ? 0.034 : 0.042, 0.012);
    if (lady) {
      knot(PI - 0.27, id === 'shell-hat' ? 0.157 : 0.228);
      const at = around(-0.79, 0.054, 0.025);
      flower(at, id === 'garden-brim' ? 0.042 : 0.031);
      if (id !== 'shell-hat') flower(offset(at, -0.027, -0.014, -0.017), 0.022);
    }
    if (id === 'sennet') knot(PI, 0.138);
  }
  if (id === 'curtain-cap' || id === 'river-helm') {
    const fall = (u, v, d) => {
      const a = PI + (u - 0.5) * 3.83;
      return around(
        a,
        0.02 - v * (0.212 - 0.012 * cos(a * 5)),
        0.018 + 0.052 * v + d + v * 0.011 * cos(13 * a),
      );
    };
    linen.panel(42, 16, uv, (u, v) => fall(u, 1 - v, 0));
    band.panel(42, 2, uv, (u, v) => fall(u, 0.945 - 0.038 * v, 0.002));
  }
  return pieces.map((sheet, i) => [sheet.part('millinery'), i]).filter(([p]) => p.indices.length);
}
