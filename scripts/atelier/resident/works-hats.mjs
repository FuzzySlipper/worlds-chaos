// Cloth, binding, blackened iron, enamel or bare copper. The two parts
// made of cloth can take another issue of dye in the Reserve.
const issue = ['deddd3', 'ede9dd', '293335', 'dbcda7'];
export const worksHats = {
  index: ['30413e', '192c31', '22292d', 'dedbc6'],
  inspector: ['434d51', '314442', '27252a', 'e8e2ca'],
  'fitters-cap': ['554635', '43332d', '293639', 'b98559', '1c4a4e'],
  'clerks-cap': ['445251', '216655', '314340', 'af8656'],
  'laundry-cap': ['d5d0b4', 'b0ae94', '6c7b74', '365c58'],
  'lift-cap': ['343f46', '295657', '252529', 'cec7a0'],
  ward: ['edebd4', '46746c', '41534c', 'e1d5b6'],
  rolled: ['413c37', '655745', '333638', 'b9ad8a'],
  prefect: ['293638', '476356', '242831', 'e1d5ae'],
  'lab-cap': ['92a89c', '3c6057', '334042', 'dedac2'],
  'sou-wester': ['535642', '353d38', '303530', 'b2976e'],
  records: ['31343d', '212932', '1b2629', 'b8b8a9'],
  'station-cap': issue,
  'sapper-helm': issue,
  'reserve-cap': issue,
  'field-cap': issue,
};

const { PI, sin, cos, abs, max, min } = Math,
  turn = 2 * PI;
const uv = [0.01, 0.01, 0.98, 0.98];
const mix = (a, b, t) => a + (b - a) * t;
export function worksHat({ capBand, Sheet }, id, skull) {
  const { around, count } = capBand(skull),
    s = skull.size;
  const sheets = worksHats[id].map(() => new Sheet());
  const [wool, band, iron, tile, lens] = sheets;
  function crown(rows, lean = 0, pinch = 0) {
    wool.panel(count, rows.length - 1, uv, (u, v) => {
      const a = u * turn,
        [h, r] = rows[Math.round(v * (rows.length - 1))];
      const p = around(a, h, 0, r);
      p[1] = mix(skull.eyeY + s * (0.047 + h), p[1], min(1, r)) + s * pinch * sin(8 * a) * sin(PI * v);
      p[2] += lean * s * v;
      return [...p, 0.83 + 0.17 * v];
    });
  }
  function binding(sheet, y, height, off, lo = 0, hi = turn) {
    sheet.panel(count, 5, uv, (u, v) => around(mix(lo, hi, u), y + v * height, off + 0.002 * sin(v * PI)));
  }
  function visor(sheet, depth, drop, full = false) {
    // The brim turns down at the nape of a rain hat and flattens
    // above the sightline on the short caps.
    const brim = (u, v, h) => {
      const a = full ? u * turn : (u - 0.5) * 2.75;
      const scale = full ? 1 : max(0, sin(PI * u)) ** 0.62;
      const edge = full ? max(0, -cos(a)) : 0;
      return around(
        a,
        h + 0.004 - v * (drop * scale + 0.038 * edge) + 0.005 * cos(2 * a),
        0.005 + v * (scale * depth + 0.02 * edge),
      );
    };
    sheet.panel(count, 6, uv, (u, v) => brim(u, v, 0), true);
    sheet.panel(count, 6, uv, (u, v) => brim(u, v, -0.005));
    sheet.panel(count, 2, uv, (u, v) => brim(u, 1, -0.005 * v), true);
  }
  // A recessed black bar between two white ceramic cheeks. This is
  // the same rectangular switch as the one in the pressure gallery.
  function stamp(h, d, wide = false) {
    for (const [sheet, width, height, x, off] of [
      [iron, 0.045, 0.028, 0, 0],
      [tile, 0.031, 0.019, 0, 0.002],
      [iron, 0.009, 0.019, 0, 0.004],
    ]) {
      const w = wide ? width * 1.37 : width;
      sheet.panel(8, 4, uv, (u, v) => around(x + ((u - 0.5) * w) / 0.093, h + (v - 0.5) * height, d + off));
    }
  }
  function back(length, width) {
    const fall = (u, v, lift = 0) => {
      const a = PI + (u - 0.5) * width;
      const p = around(
        a,
        0.03 - length * v * (0.89 + 0.11 * cos(a + PI)),
        lift + 0.022 + 0.025 * v + 0.004 * sin(a * 13) * v,
        1 - 0.07 * v,
      );
      p[2] -= 0.02 * s * sin(v * PI);
      return [...p, 0.85 + 0.12 * cos(13 * a)];
    };
    wool.panel(32, 10, uv, fall);
    band.panel(32, 2, uv, (u, v) => fall(u, 0.93 + v * 0.07, 0.002));
  }
  if (id === 'fitters-cap') {
    crown(
      [
        [0, 1.05],
        [0.045, 1.13],
        [0.075, 1.02],
        [0.095, 0.74],
        [0.102, 0.39],
        [0.106, 0],
      ],
      0,
      0.003,
    );
    binding(iron, 0.023, 0.032, 0.015);
    // Smoked safety glasses sit *above* the eyes between jobs.
    for (const sign of [-1, 1]) {
      const [x, y, z] = around(sign * 0.345, 0.042, 0.017);
      for (const [p, r1, r2, t] of [
        [iron, 0.037, 0.026, 0],
        [tile, 0.033, 0.026, 0.012],
        [lens, 0.026, 0, 0.014],
      ]) {
        p.panel(20, 4, uv, (u, v) => {
          const a = u * turn,
            r = mix(r1, r2, v);
          const glint = p === lens && sin(a) - cos(a) > 0.92 && v > 0.15 && v < 0.72;
          return [
            x + s * r * cos(a),
            y + s * r * sin(a),
            z + s * (t + 0.004 * sin(v * PI) - sign * 0.19 * r * cos(a)),
            glint ? 2.8 : 0.82 + 0.18 * sin(a),
          ];
        });
      }
    }
  } else if (['ward', 'laundry-cap', 'lab-cap'].includes(id)) {
    const white = id === 'ward',
      soft = id === 'laundry-cap';
    crown(
      [
        [0, 1.055],
        [0.02, 1.14],
        [0.058, 1.16],
        [0.088, 0.96],
        [0.103, 0.72],
        [0.107, 0.38],
        [0.11, 0],
      ],
      soft ? -0.018 : -0.009,
      white ? 0.001 : 0.004,
    );
    back(soft ? 0.15 : 0.12, soft ? 3.3 : 2.75);
    binding(band, 0.002, soft ? 0.03 : 0.018, 0.019);
    if (white) {
      // Turned linen wings with a single green fold.
      const fold = (u, v, d) =>
        around(
          (u - 0.5) * (2.45 + 0.39 * v),
          0.019 + v * (0.046 + 0.023 * abs(2 * u - 1)),
          0.018 + d + 0.018 * v,
        );
      wool.panel(28, 6, uv, (u, v) => fold(u, v, 0));
      band.panel(28, 2, uv, (u, v) => fold(u, 0.69 + 0.14 * v, 0.002));
    }
    if (!soft) stamp(0.012, 0.023);
  } else if (id === 'sou-wester' || id === 'sapper-helm') {
    const rain = id === 'sou-wester';
    crown([
      [0, 1.08],
      [0.047, 1.13],
      [0.077, 1.03],
      [0.096, 0.86],
      [0.12, 0.54],
      [0.129, 0.22],
      [0.13, 0],
    ]);
    visor(wool, rain ? 0.056 : 0.028, rain ? 0.025 : 0.013, true);
    binding(band, 0.012, 0.023, 0.017);
    if (rain) back(0.188, 2.97);
    else {
      // Raised seam over the hard leather helmet.
      iron.panel(6, 22, uv, (u, v) => [
        s * (u - 0.5) * 0.021,
        skull.eyeY + s * (0.083 + 0.098 * sin(v * PI)),
        skull.centre[2] - s * 0.124 * cos(v * PI),
      ]);
      for (const side of [-1, 1])
        iron.panel(2, 22, uv, (u, v) => [
          side * s * 0.0105,
          skull.eyeY + s * (0.083 + (0.098 - u * 0.022) * sin(v * PI)),
          skull.centre[2] - s * 0.124 * cos(v * PI),
        ]);
      stamp(0.038, 0.025, true);
    }
  } else if (id === 'rolled' || id === 'clerks-cap' || id === 'lift-cap') {
    crown(
      [
        [0, 1.05],
        [0.035, 1.13],
        [0.063, 1.085],
        [0.083, 0.965],
        [0.098, 0.64],
        [0.105, 0],
      ],
      id === 'lift-cap' ? 0.024 : -0.005,
      0.0045,
    );
    if (id === 'rolled') {
      band.panel(count, 9, uv, (u, v) =>
        around(u * turn, 0.023 - 0.027 * cos(v * PI), 0.015 + 0.011 * sin(v * PI)),
      );
    } else {
      const desk = id === 'clerks-cap';
      binding(band, 0, 0.024, 0.017);
      visor(desk ? band : iron, desk ? 0.065 : 0.04, desk ? 0.025 : 0.019);
      if (!desk) stamp(0.021, 0.025);
    }
  } else {
    const senior = id === 'prefect' || id === 'station-cap';
    const round = ['index', 'records', 'field-cap'].includes(id);
    const h = senior ? 0.132 : round ? 0.097 : 0.105;
    const r = senior ? 1.21 : round ? 1.07 : 1.115;
    crown(
      [
        [0, 1.05],
        [0.034, 1.09],
        [h - 0.009, r],
        [h, r],
        [h + 0.004, r - 0.12],
        [h + 0.006, 0.63],
        [h + 0.008, 0],
      ],
      senior ? 0.012 : 0,
    );
    binding(band, 0.003, round ? 0.033 : 0.037, 0.013);
    if (!round) visor(iron, 0.044, 0.018);
    if (id === 'records') back(0.226, 3.16);
    if (id === 'field-cap') visor(iron, 0.031, 0.012);
    stamp(0.024, 0.018, senior);
    if (senior) binding(iron, 0.035, 0.007, 0.018);
  }
  return sheets.map((p, i) => [p.part('millinery'), i]).filter(([part]) => part.indices.length);
}
