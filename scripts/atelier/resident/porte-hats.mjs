// The diamond on the customs pediment is also the mark on an issued cap.
// Slots 0 and 1 take the two livery dyes. Pile, tassels and metal stay fixed.
export const porteHats = {
  fez: ['913029', '5d211e', '29242c', 'ba8746'],
  karakul: ['342d29', '4f4140', '3c3536', 'aa7d50'],
  pilot: ['303947', '253038', '281f21', 'b28a52'],
  highland: ['663027', '553433', '48332a', 'bb904c'],
  sable: ['532437', '875445', '3f322e', 'd7a758'],
  marten: ['492a36', '883a32', '563e35', 'd6ae6e'],
  'river-wrap': ['963f3e', 'bf793d', '63353c', 'd2a658'],
  'baths-wrap': ['d2bea0', '557275', '837767', 'd4a35a'],
  'silk-cap': ['81323b', '342e37', '4e2733', 'd9ac63'],
  'pearl-cap': ['275151', '713637', 'dfc59f', 'ddb672'],
  admiralty: ['efe8d5', 'e9ddc9', '30242a', 'd6ab5f'],
  'watch-fez': ['e9e3d6', 'f4e7d4', '24232a', 'd4a55a'],
  'gate-fez': ['e9e3d6', 'f4e7d4', '24232a', 'd4a55a'],
  'ice-cap': ['e9e3d6', 'f4e7d4', '32282a', 'd4a55a'],
  'lantern-cap': ['efdfc8', 'f4e7d4', '4c3630', 'ddb770'],
};

const { PI, sin, cos, abs } = Math,
  turn = 2 * PI;
const uv = [0.01, 0.01, 0.98, 0.98];
const mix = (a, b, t) => a + (b - a) * t;
export function porteMark(id, slot, x, y) {
  if (slot === 2) {
    const pile = sin(x * 1.73 + Math.floor(y / 2)) + 0.7 * cos(x * 2.89 + y * 0.18);
    return Math.round(pile) * 8 + (y < 2 ? 9 : y > 9 ? -10 : 0);
  }
  if (id === 'pilot' && slot === 1) return x % 5 === 0 ? -12 : 0;
  if (!id.endsWith('wrap') && id !== 'silk-cap' && id !== 'pearl-cap') return 0;
  const line = abs((x % 16) - 8) + abs((y % 16) - 8);
  if (slot === 1) return line === 6 ? 46 : line <= 2 ? -30 : 0;
  if (slot === 0 && id === 'river-wrap' && (line === 7 || line === 8)) return -13;
  return 0;
}

export function porteHat({ Sheet, capBand, cap }, id, skull) {
  const { around, count } = capBand(skull),
    s = skull.size;
  const pieces = [];
  function piece(name, slot) {
    const p = new Sheet();
    pieces.push([p, name, slot]);
    return p;
  }
  function stud(p, [x, y, z], width, height, depth, facets = 10) {
    p.panel(facets, 5, uv, (u, v) => [
      x + width * s * sin(PI * v) * sin(turn * u),
      y - height * s * cos(v * PI),
      z + depth * s * sin(PI * v) * cos(turn * u),
      0.8 + 0.2 * sin(PI * v),
    ]);
  }
  // A sloped band sits on the brow. The last radial panel closes to a
  // single point above the skull even on a cap with a displaced crown.
  function crown(p, rows, lean = 0, wave = 0) {
    p.panel(count, rows.length - 1, uv, (u, v) => {
      const a = turn * u,
        [h, r] = rows[Math.round(v * (rows.length - 1))];
      const q = around(a, h, 0, r);
      q[0] += s * lean * v;
      q[1] =
        mix(skull.eyeY + (h + 0.047) * s, q[1], r) +
        wave * s * r * (sin(7 * a + 0.5 * v) + 0.45 * cos(13 * a));
      return [...q, 1 - 0.12 * r * (1 - v)];
    });
  }
  function binding(p, y, h, depth, wave = 0, slope = 0) {
    p.panel(count, 5, uv, (u, v) => {
      const a = u * turn;
      return around(a, y + h * v + wave * sin(a + 0.9) + slope * cos(a), depth + 0.002 * sin(v * PI));
    });
  }
  function seal(height, rise, width) {
    const brass = piece('lozenge', 3);
    const [x, y, z] = around(0, height, rise);
    brass.panel(4, 4, uv, (u, v) => [
      x + s * width * (u - v),
      y + s * width * 1.24 * (u + v - 1),
      z + 0.004 * s * sin(u * PI) * sin(v * PI),
    ]);
    stud(brass, [x, y, z + 0.003 * s], width * 0.29, width * 0.82, 0.004, 6);
  }
  if (id === 'pilot' || id === 'admiralty') {
    const admiral = id === 'admiralty';
    const peak = cap(skull, { style: 'mariner', brim: admiral ? 0.059 : 0.042, drop: 0.021 });
    if (admiral) {
      const braid = piece('gold cords', 3);
      for (let k = 0; k < 2; k++)
        braid.panel(22, 2, uv, (u, v) =>
          around((u - 0.5) * 2.6, 0.004 + k * 0.006 + v * 0.004 + 0.012 * (2 * u - 1) ** 2, 0.0075),
        );
    }
    seal(0.037, 0.016, admiral ? 0.018 : 0.011);
    return [...peak.map((p, i) => [p, i]), ...pieces.map(([p, name, slot]) => [p.part(name), slot])];
  }
  if (id.endsWith('wrap')) {
    // A folded square tied at the nape, with a second layer turned back
    // above each ear. The ends part around the roll of hair at the back.
    const linen = id === 'baths-wrap';
    const fabric = piece('square', 0),
      border = piece('woven stripe', 1);
    crown(
      fabric,
      [
        [0, 1.07],
        [0.022, 1.12],
        [0.054, 1.09],
        [0.079, 0.95],
        [0.099, 0.65],
        [0.105, 0.3],
        [0.109, 0],
      ],
      -0.011,
      0.002,
    );
    const fall = (a, t, lift = 0) => {
      const front = cos(a),
        back = (1 - front) / 2;
      const radius =
        0.009 +
        0.02 * back +
        0.023 * t * back +
        0.016 * back ** 3 * t +
        0.005 * t * cos(13 * a + 3 * t) +
        lift;
      const drop = (0.023 + 0.168 * back ** 1.35) * (linen ? 0.74 : 1);
      const q = around(a, 0.047 - (0.047 + drop) * t, radius);
      q[1] += s * t * (0.019 * front + 0.017 * sin(3 * a + 0.5));
      q[0] += s * 0.009 * t;
      q[2] -= s * 0.045 * t * back;
      return [...q, 0.82 + 0.13 * t * sin(13 * a + 3 * t) + 0.08 * sin(t * PI)];
    };
    const limit = linen ? 1.27 : 1.11;
    const arc = (u) => limit + u * (turn - 2 * limit);
    fabric.panel(40, 14, uv, (u, v) => fall(arc(u), v));
    for (const t of [0.86, 0.968])
      border.panel(40, 2, uv, (u, v) => fall(arc(u), t + (t > 0.9 ? 0.027 : 0.069) * v, 0.002));
    for (const side of [0, 1])
      border.panel(3, 14, uv, (u, v) => fall(arc(mix(side, 0.5, u * 0.068)), v, 0.002), !!side);
    for (let j = 0; j < (linen ? 3 : 1); j++) {
      const band = linen && j !== 1 ? fabric : border;
      binding(
        band,
        0.004 + j * 0.015,
        linen ? 0.022 : 0.028,
        0.016 + j * 0.003,
        j === 2 ? 0.009 : -0.008,
        0.002,
      );
    }
    if (!linen) {
      const pin = piece('pin', 3);
      stud(pin, around(0.94, 0.006, 0.022), 0.009, 0.015, 0.009);
    }
  } else if (id === 'fez' || id === 'watch-fez' || id === 'gate-fez') {
    const watch = id !== 'fez';
    const felt = piece('felt', watch ? 1 : 0),
      band = piece('cord', watch ? 0 : 1),
      tassel = piece('tassel', 2);
    const height = watch ? 0.121 : 0.109;
    crown(
      felt,
      [
        [0, 1.02],
        [0.028, 1.012],
        [height - 0.018, 0.86],
        [height - 0.004, 0.849],
        [height, 0.81],
        [height, 0.42],
        [height, 0],
      ],
      -0.005,
    );
    binding(band, 0.001, watch ? 0.02 : 0.005, 0.003);
    if (watch) {
      binding(piece('line', 3), 0.016, 0.003, 0.005);
      seal(0.045, 0.003, 0.014);
    }
    // Two laid cords on the crown, held by a low button. The silk
    // bundle hangs from the wearer's left, just clear of the temple.
    const z = skull.centre[2],
      y = skull.eyeY + (height + 0.047) * s;
    const q = around(1.28, height - 0.003, 0.012, 0.89);
    stud(tassel, [-0.005 * s, y + 0.004 * s, z], 0.012, 0.007, 0.012);
    tassel.panel(13, 4, uv, (u, v) => [
      mix(-0.005 * s, q[0], u),
      mix(y + 0.003 * s, q[1], u) + s * 0.007 * sin(PI * u),
      mix(z, q[2], u) + s * 0.012 * (v - 0.5),
    ]);
    const bx = around(1.28, 0.025, 0.014);
    tassel.panel(14, 11, uv, (u, v) => {
      const r = 0.004 + v * 0.01 + 0.0015 * sin(turn * u * 5);
      return [
        mix(q[0], bx[0], v) + s * (r * sin(turn * u) + 0.005 * sin(PI * v)),
        q[1] - s * v * (height + 0.013 + 0.004 * cos(6 * turn * u)),
        mix(q[2], bx[2], v) + s * (r * cos(turn * u) - 0.018 * v),
        0.78 + 0.19 * sin(6 * turn * u),
      ];
    });
    stud(piece('ferrule', 3), [q[0], q[1] - 0.009 * s, q[2]], 0.007, 0.009, 0.007);
  } else if (id === 'pearl-cap' || id === 'silk-cap') {
    const pearls = id === 'pearl-cap',
      velvet = piece('velvet', 0),
      ribbon = piece('brocade', 1),
      gold = piece('coins', 3);
    crown(
      velvet,
      [
        [0, 1.03],
        [0.04, 1.075],
        [0.073, 1.06],
        [0.083, 0.93],
        [0.087, 0.64],
        [0.092, 0.26],
        [0.095, 0],
      ],
      -0.012,
      0.001,
    );
    binding(ribbon, 0.003, 0.036, 0.012, 0.007);
    binding(gold, 0.035, 0.004, 0.014, 0.007);
    binding(gold, 0.002, 0.003, 0.014, 0.007);
    seal(0.029, 0.018, 0.014);
    if (pearls) {
      const beads = piece('pearls', 2);
      for (let side of [-1, 1]) {
        for (let k = 0; k < 11; k++) {
          const v = k / 10,
            a = side * (0.09 + 1.17 * v);
          stud(beads, around(a, 0.015 - 0.024 * sin(v * PI), 0.015), 0.005, 0.006, 0.005);
        }
        for (let k = 0; k < 3; k++)
          stud(beads, around(1.27 * side, 0.003 - 0.013 * k, 0.017), 0.006, 0.008, 0.008);
      }
    } else {
      for (let k = -4; k <= 4; k++)
        stud(gold, around(k * 0.245, -0.002 + 0.006 * sin(0.9 + k * 0.245), 0.015), 0.008, 0.012, 0.005);
      // Scarlet tails emerge behind the band.
      for (const side of [-1, 1])
        velvet.panel(6, 12, uv, (u, v) =>
          around(
            side * (2.28 - 0.4 * v) + (u - 0.5) * 0.62,
            0.036 - 0.197 * v + 0.019 * u,
            0.004 + 0.05 * v + 0.006 * sin(8 * u + v),
          ),
        );
    }
  } else {
    const military = id === 'ice-cap' || id === 'lantern-cap',
      high = id === 'highland' || id === 'ice-cap';
    const soft = id === 'marten' || id === 'lantern-cap';
    const crownHeight = high ? 0.131 : soft ? 0.098 : id === 'sable' ? 0.11 : 0.091;
    const rise = high ? 0.093 : soft ? 0.056 : id === 'sable' ? 0.071 : 0.079;
    const wool = piece('top', 0),
      pile = piece('pile', 2);
    crown(
      wool,
      [
        [0, 1.04],
        [rise * 0.68, 1.06],
        [rise, 1.02],
        [crownHeight - 0.012, 0.88],
        [crownHeight, 0.52],
        [crownHeight + 0.004, 0],
      ],
      high ? -0.022 : 0.004,
      0.002,
    );
    const ring = (a, v) => {
      const tufts = 0.002 * cos(a * 23 + v * 4) + 0.0016 * sin(a * 13 - 2 * v);
      const up = -0.01 + (rise + 0.01) * v + tufts + 0.007 * cos(a) - 0.006 * sin(2 * a);
      const width = (soft ? 0.02 : 0.016) + tufts + 0.009 * sin(PI * v) + 0.007 * v;
      return [...around(a, up, width), 0.9 + 0.09 * sin(PI * v) + 0.05 * cos(a * 9 + v * 4)];
    };
    pile.panel(72, 10, uv, (u, v) => ring(turn * u, v));
    for (const t of [0, 1])
      pile.panel(
        72,
        3,
        uv,
        (u, v) => {
          const a = u * turn,
            q = ring(a, t);
          q[0] *= 1 - v * 0.32;
          q[2] = mix(q[2], skull.centre[2], v * 0.32);
          q[1] += (t ? 1 : -1) * s * 0.005 * sin(PI * v);
          return q;
        },
        !t,
      );
    if (military || soft || id === 'sable') {
      const band = piece('silk', 1);
      band.panel(count, 2, uv, (u, v) =>
        around(u * turn, rise + 0.007 * v + 0.006 * cos(u * turn) - 0.006 * sin(u * turn * 2), 0.019),
      );
      seal(rise * 0.48, 0.037, high ? 0.021 : 0.016);
      if (military) binding(band, -0.007, 0.009, 0.027, 0, 0.007);
    }
  }
  return pieces.map(([p, name, slot]) => [p.part(name), slot]);
}
