// Cloth and binding accept the company's dyes. The dark leather peak,
// metal and little porcelain contacts stay the same in all three issues.
const service = ['e7e1d4', 'f1e6d3', '28252a', 'c5a162', 'e2d8bf'];
export const canalHats = {
  'willow-comb': ['4b2a20', '813421', '282420', 'dab072', '97c8a7'],
  'red-knot': ['292633', '161924', '2a2021', '84241c', 'e0d7c4'],
  'works-cloth': ['334353', '263343', '272529', '986843'],
  'reed-wrap': ['aa4d32', '663028'],
  'folded-band': ['2c4250', '22313f', '251f22', 'ae774d', 'abcfc6'],
  'post-peak': ['263c4c', '172331', '382421', 'b76837', 'e0d4b3'],
  'water-cap': ['426360', '253c43', '393333', 'bc905d', 'd3d7c4'],
  'canal-roll': ['434044', '585454', '29272b', '99613b'],
  'felt-brim': ['403537', '241f24', '291d21', 'a78253'],
  'tea-wrap': ['d7c3a1', '96462e'],
  'rush-brim': ['c99d61', '81542e', '5b3b24', 'aa6c32'],
  'silk-comb': ['272432', '42406e', '191725', 'd4b581', 'ede1ba'],
  'padded-peak': service,
  'storm-peak': service,
  'button-brim': service,
  'rail-brim': service,
};
const { PI, cos, sin, max, min, abs } = Math,
  turn = 2 * PI;
const uv = [0.01, 0.01, 0.98, 0.98];
const mix = (a, b, t) => a + (b - a) * t;
export function canalHat({ Sheet, capBand }, id, skull, locks) {
  const sheets = canalHats[id].map(() => new Sheet());
  const [cloth, band, hide, brass, enamel] = sheets;
  const { around, count } = capBand(skull),
    s = skull.size;
  function bead(sheet, at, w, h, d) {
    sheet.panel(16, 8, uv, (u, v) => {
      const r = sin(v * PI),
        a = u * turn;
      return [
        at[0] + s * w * r * sin(a),
        at[1] - s * h * cos(PI * v),
        at[2] + s * d * r * cos(a),
        0.82 + 0.18 * v,
      ];
    });
  }
  function crown(rows, pull = 0) {
    cloth.panel(count, rows.length - 1, uv, (u, v) => {
      const a = u * turn;
      const [h, r] = rows[Math.round(v * (rows.length - 1))];
      const p = around(a, h, 0, r);
      p[1] = mix(skull.eyeY + (h + 0.044) * s, p[1], min(1, r));
      p[2] += s * pull * v;
      return [...p, 0.79 + 0.21 * v];
    });
  }
  function hem(sheet, y, h, lift, tilt = 0) {
    sheet.panel(count, 6, uv, (u, v) =>
      around(u * turn, y + h * v + tilt * sin(u * turn), lift + 0.0016 * sin(PI * v)),
    );
  }
  function brim(radius, soft) {
    const rim = (u, v, below) => {
      const a = u * turn;
      const curl = soft ? 0.013 * v * v * cos(2 * a) : 0;
      const edge = around(a, 0.006 + curl - below, radius * v + 0.006);
      // The flat guards' brims are nearly level over both ears.
      edge[1] = mix(edge[1], skull.eyeY + s * (0.042 + curl - below), 0.92 * v);
      return [...edge, below ? 0.66 : 1];
    };
    cloth.panel(count, 7, uv, (u, v) => rim(u, v, 0), true);
    cloth.panel(count, 7, uv, (u, v) => rim(u, v, 0.007));
    band.panel(count, 2, uv, (u, v) => rim(u, 1, 0.007 * (1 - v)));
  }
  function bill(length) {
    const tip = (u, v, below) => {
      const a = (u - 0.5) * 2.98;
      const width = max(0, sin(u * PI)) ** 0.73;
      return around(a, 0.001 - below - v * (0.01 + 0.012 * width), 0.003 + v * length * width);
    };
    hide.panel(32, 7, uv, (u, v) => tip(u, v, 0), true);
    hide.panel(32, 7, uv, (u, v) => tip(u, v, 0.006));
    hide.panel(32, 2, uv, (u, v) => tip(u, 1, 0.006 * (1 - v)));
  }
  function badge(radius, lift, office = false) {
    const y = 0.037;
    for (const [sheet, r, d] of [
      [hide, radius + 0.003, 0],
      [brass, radius, 0.002],
      [hide, radius * 0.7, 0.004],
    ]) {
      sheet.panel(20, 3, uv, (u, v) => {
        const a = u * turn;
        return around((r * (1 - v) * sin(a)) / 0.094, y + r * (1 - v) * cos(a), lift + d + v * 0.003);
      });
    }
    // The same white bar and amber pilot as on the shop boxes.
    enamel.panel(4, 3, uv, (u, v) =>
      around((u - 0.5) * radius * 10, y + radius * (v - 0.5) * (office ? 0.62 : 0.87), lift + 0.008),
    );
    if (office) bead(brass, around(0, y, lift + 0.011), 0.0038, 0.0038, 0.003);
  }
  if (id.endsWith('-comb')) {
    // Set the pin into the dressed hair. A band around the head would
    // crush the bun, so fit each comb against the actual locks.
    const dark = id === 'silk-comb',
      a = dark ? -1.14 : 1.18;
    const at = around(a, 0.039, 0);
    const dx = sin(a),
      dz = cos(a);
    let reach = 0;
    for (const [x, y, z] of locks) {
      const cross = (x - at[0]) * dz - (z - at[2]) * dx;
      if (abs(y - at[1]) > 0.027 * s || abs(cross) > 0.036 * s) continue;
      reach = max(reach, (x - at[0]) * dx + (z - at[2]) * dz);
    }
    const point = (w, h, d) => [
      at[0] + (d * s + reach) * dx + w * s * dz,
      at[1] + h * s,
      at[2] + (d * s + reach) * dz - w * s * dx,
    ];
    const rim = (t) => 0.018 * (1 - t * t) + 0.016 * t;
    for (const [sheet, lift, h] of [
      [cloth, 0.003, 0.022],
      [band, 0.005, 0.008],
    ]) {
      sheet.panel(16, 5, uv, (u, v) => point(0.047 * (2 * u - 1), rim(2 * u - 1) - (1 - v) * h, lift));
    }
    for (let i = -2; i <= 2; i++)
      cloth.panel(2, 2, uv, (u, v) =>
        point(0.016 * i + 0.005 * (u - 0.5), rim(i / 3) - 0.02 - 0.03 * v, -0.026 * v),
      );
    bead(brass, point(0.011, 0.008, 0.006), 0.015, 0.014, 0.008);
    bead(enamel, point(0.011, 0.009, 0.011), 0.011, 0.01, 0.008);
  } else if (id === 'rush-brim') {
    // Overlapping courses of plaited reed keep the hat low at the crown.
    crown([
      [0, 1.03],
      [0.042, 1.06],
      [0.078, 0.83],
      [0.094, 0.51],
      [0.096, 0],
    ]);
    for (let i = 0; i < 7; i++) {
      const ring = (u, v) => {
        const t = (i + v) / 7;
        const p = around(u * turn, 0.002, 0.118 * t, 0.99);
        p[1] = mix(p[1], skull.eyeY + 0.105 * s, 1 - t) - 0.009 * s * t;
        return [...p, 0.83 + 0.14 * v];
      };
      cloth.panel(count, 4, uv, ring, true);
      if (i === 6) band.panel(count, 2, uv, (u, v) => ring(u, 0.5 + 0.5 * v), true);
    }
    hem(hide, 0.059, 0.014, 0.001);
  } else if (id === 'button-brim' || id === 'rail-brim' || id === 'felt-brim') {
    const felt = id === 'felt-brim',
      captain = id === 'button-brim';
    const h = felt ? 0.103 : captain ? 0.091 : 0.078;
    crown([
      [0, 1.02],
      [0.054, 1.025],
      [h - 0.009, 0.99],
      [h, 0.953],
      [h + 0.004, 0.84],
      [h + 0.003, 0.42],
      [h + 0.002, 0],
    ]);
    brim(felt ? 0.074 : captain ? 0.065 : 0.083, felt);
    hem(band, 0.009, 0.043, 0.006);
    if (!felt) {
      badge(captain ? 0.025 : 0.018, 0.012);
      if (captain) hem(brass, 0.014, 0.004, 0.009);
    }
  } else if (id.endsWith('-peak') || id === 'water-cap') {
    const winter = id === 'storm-peak' || id === 'padded-peak';
    const r = winter ? 1.22 : 1.12;
    crown(
      [
        [0, 1.02],
        [0.043, 1.05],
        [0.054, r],
        [0.073, r + 0.01],
        [0.088, r - 0.12],
        [0.094, 0.6],
        [0.096, 0],
      ],
      0.014,
    );
    hem(band, 0.001, 0.044, 0.009);
    bill(winter ? 0.054 : 0.046);
    if (winter) {
      for (const side of [-1, 1]) {
        const a = side * 1.37;
        bead(brass, around(a, 0.017, 0.015), 0.006, 0.007, 0.007);
      }
      hide.panel(32, 3, uv, (u, v) =>
        around((u - 0.5) * 2.71, 0.011 + 0.008 * v + 0.009 * sin(PI * u), 0.014),
      );
      if (id === 'storm-peak') {
        for (const side of [-1, 1])
          band.panel(
            20,
            6,
            uv,
            (u, v) =>
              around(side * (1.06 + u * 1.76), 0.024 - v * (0.039 + 0.026 * sin(PI * u)), 0.012 + 0.006 * v),
            side > 0,
          );
      } else badge(0.014, 0.018);
    } else badge(0.017, 0.014, true);
  } else {
    crown([
      [0, 1.02],
      [0.031, 1.04],
      [0.055, 0.99],
      [0.077, 0.89],
      [0.093, 0.68],
      [0.101, 0.41],
      [0.105, 0],
    ]);
    if (id === 'red-knot') {
      hem(band, 0, 0.024, 0.004);
      for (let i = 0; i < 6; i++)
        hide.panel(2, 10, uv, (u, v) => {
          const a = ((i + 0.5) * turn) / 6 + (u - 0.5) * 0.044;
          const r = cos((v * PI) / 2),
            h = 0.106 * sin((v * PI) / 2);
          const p = around(a, h, 0.006 * r, r);
          p[1] = mix(skull.eyeY + (h + 0.044) * s, p[1], r);
          return p;
        });
      bead(brass, [0, skull.eyeY + 0.151 * s, skull.centre[2]], 0.012, 0.01, 0.012);
    } else if (id === 'folded-band') {
      hem(band, 0, 0.023, 0.008, 0.004);
      bead(brass, around(-1.1, 0.011, 0.011), 0.013, 0.013, 0.007);
      bead(enamel, around(-1.1, 0.011, 0.017), 0.008, 0.008, 0.007);
    } else {
      for (let i = 0; i < 3; i++)
        hem(i === 1 ? band : cloth, 0.016 * i - 0.004, 0.022, 0.005 + 0.003 * i, (i - 1) * 0.004);
    }
  }
  return sheets.map((sheet, i) => [sheet.part('millinery'), i]).filter(([p]) => p.indices.length);
}
