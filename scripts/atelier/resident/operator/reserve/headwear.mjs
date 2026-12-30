// Shape around the temples and occiput of the exposed skull. No hair
// or hat compression layer. Keep all fittings rigid on the head joint.
const { sin, cos, abs, PI } = Math,
  turn = 2 * PI;
const mix = (a, b, t) => a + (b - a) * t;
export function headwear({ panel, stud, box }, { name, rank }) {
  const helmet = name === 'engineer' || name === 'major';
  const officer = rank === 'officers',
    tall = name === 'sergeant' || name === 'colonel';
  const peak = name === 'private',
    corporal = name === 'corporal';
  const h = tall ? 187 : officer ? 127 : corporal ? 92 : 101;
  const around = (a, y, r = 1) => [r * 85 * sin(a), 1632 + 16 * cos(a) + y, -7 + r * 105 * cos(a)];
  const head = 'head';
  function band(id, y, height, r, lo = 0, hi = turn) {
    panel(id, 48, 4, (u, v) => around(mix(lo, hi, u), y + height * v, r + 0.013 * sin(PI * v)), head);
  }
  const rows = helmet
    ? [
        [0, 1.06],
        [50, 1.08],
        [79, 1],
        [114, 0.78],
        [134, 0.45],
        [140, 0],
      ]
    : [
        [0, 1.0],
        [40, 1.08],
        [h - 13, peak ? 1.17 : 1.11],
        [h, peak ? 1.18 : 1.13],
        [h + 5, 0.94],
        [h + 8, 0.36],
        [h + 7, 0],
      ];
  const cover = (u, v) => {
    const a = turn * u,
      [y, r] = rows[Math.round(v * (rows.length - 1))];
    const p = around(a, y, r);
    p[1] -= 16 * cos(a) * (1 - r);
    if (!helmet) {
      p[1] += v * (officer ? 11 : peak ? -10 : -5) * cos(a) * r + 2 * sin(a * 9) * r;
      p[2] += v * (peak ? 32 : officer ? 17 : 6);
    }
    return p;
  };
  panel('panel', 48, rows.length - 1, cover, head, (u, v) => 0.8 + 0.2 * v);
  const wide = helmet,
    depth = helmet ? 34 : officer ? 54 : 46;
  if (!corporal) {
    const brim = (u, v, drop) => {
      const a = wide ? u * turn : (u - 0.5) * 2.82;
      const d = wide ? 1 : sin(PI * u) ** 0.55;
      const p = around(a, 5 + drop, 1.02);
      p[0] += sin(a) * d * v * depth;
      p[2] += cos(a) * d * v * depth;
      p[1] -= v * d * (wide ? 22 - 11 * cos(a) : 14);
      return p;
    };
    for (const offset of [0, -6])
      panel(helmet ? 'panel' : 'rubber', 40, 5, (u, v) => brim(u, v, offset), head);
    panel('rubber', 40, 2, (u, v) => brim(u, 1, -6 * v), head);
  }
  band('facing', 4, 34, 1.105);
  band('pitch', 2, 6, 1.12);
  if (helmet) {
    // A turned comb on the municipal helmet, and a flap at the nape.
    panel(
      'panel',
      28,
      6,
      (u, v) => around(1.37 + u * (turn - 2.74), 18 - v * (name === 'major' ? 138 : 94), 1.06 + 0.16 * v),
      head,
    );
    for (const side of [-1, 1])
      panel(
        'iron',
        3,
        22,
        (u, v) => {
          const a = PI * v;
          return [side * 11, 1660 + (119 - 22 * u) * sin(a), -7 - 115 * cos(a)];
        },
        head,
      );
    panel(
      name === 'major' ? 'worn' : 'iron',
      4,
      22,
      (u, v) => [22 * (u - 0.5), 1660 + 119 * sin(v * PI), -7 - 115 * cos(v * PI)],
      head,
    );
  } else {
    band('pitch', 40, 6, 1.115);
    if (tall) band('facing', h - 15, 12, 1.15);
    if (peak) band('panel', 46, 24, 1.15);
  }
  const grade = { lieutenant: 1, captain: 2, major: 2, colonel: 3 }[name] ?? 0;
  for (let k = 0; k < grade; k++) band('worn', 8 + 10 * k, 5, 1.135);
  if (name === 'sergeant') band('porcelain', 21, 7, 1.134);
  if (!peak) {
    for (const side of [-1, 1]) stud('worn', around(side * 1.36, 20, 1.14), [6, 8, 8], head);
    panel(
      officer ? 'leather' : 'pitch',
      30,
      3,
      (u, v) => {
        const a = (u - 0.5) * 2.7;
        return around(a, 20 + v * 9 - 17 * cos(1.12 * a), 1.15);
      },
      head,
    );
  }
  // One bar between two pale porcelain contacts, as on the factory cap.
  const y = tall ? 1741 : 1704,
    z = helmet ? 108 : peak ? 126 : 116;
  box('pitch', [0, y, z - 11], [48, 31, 21], head);
  box('pitch', [0, y, z], [51, 40, 9], head);
  box(officer ? 'worn' : 'tin', [0, y, z + 5], [46, 33, 6], head);
  box('enamel', [0, y, z + 9], [38, 26, 5], head);
  for (const side of [-1, 1]) box('porcelain', [side * 8, y, z + 13], [9, 17, 4], head);
  if (name === 'colonel' || name === 'sergeant') {
    for (const side of [-1, 1])
      panel(
        name === 'colonel' ? 'worn' : 'pitch',
        18,
        3,
        (u, v) => {
          const a = side * (0.13 + u * 1.3);
          return around(a, 99 + v * 9 - 41 * sin(u * PI), 1.165);
        },
        head,
      );
  }
}
