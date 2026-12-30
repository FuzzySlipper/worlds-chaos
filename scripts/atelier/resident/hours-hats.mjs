// The Court's wraps follow the same forehead and pressed hair as a cap.
// Build the large individual windings first, then set the jewel over their join.
import { star } from './hours-weave.mjs';
export const hoursHats = {
  folio: ['e1d0aa', '334f70', '267576', 'd1a155'],
  astrolabe: ['efe0bd', '234270', '2c8d8d', 'd4a053'],
  bench: ['35395c', '235b61', '7a3c31', 'c19250'],
  minium: ['338582', '243563', 'a4433d', 'e2af5d'],
  'linen-veil': ['d2bb91', '297475', '4d3446', 'b68e52'],
  quill: ['293a49', '315957', '9e3a39', 'd5a657'],
  coronet: ['24305a', '278786', '953545', 'dfab57'],
  twist: ['c9813c', '873426', '195b5d', 'e1b15f'],
  almanac: ['e4c899', '632335', '277e81', 'd39e4a'],
  'herb-wrap': ['3f455b', '99394c', '2c8179', 'd4a258'],
  felt: ['444251', '295c6c', '863932', 'c8974e'],
  'rose-veil': ['75304b', 'cf9648', '238986', 'e6b969'],
  eclipse: ['ede1c8', 'f2dcb6', '2a3649', 'e2a84b'],
  'brass-helm': ['e7dfcd', 'f1e6cb', '565776', 'd3a151'],
  pennon: ['f0e3cc', 'eee2c9', '4c5568', 'e5b160'],
  brazier: ['e3dacb', 'efdfcc', '873447', 'e2ab4c'],
};
const { PI, cos, sin, abs, pow } = Math,
  tau = PI * 2;
const uv = [0.01, 0.01, 0.98, 0.98];
const mix = (a, b, t) => a + (b - a) * t;
export function headband(id, slot, x, y, base) {
  if (slot !== 1 || !['bench', 'felt', 'minium', 'linen-veil', 'rose-veil'].includes(id)) return base;
  const j = Math.min(8, Math.floor((y * 9) / 40)),
    i = Math.floor((x * 72) / 128) % 9;
  if (star[j][i] === 'p') return [243, 196, 114];
  return star[j][i] === 'a' ? [184, 130, 68] : base;
}

export function hoursHat({ Sheet, capBand }, id, skull) {
  const { around, count } = capBand(skull),
    s = skull.size;
  const gold = new Sheet(),
    band = new Sheet(),
    silk = new Sheet(),
    stone = new Sheet();
  const helm = id === 'brass-helm' || id === 'pennon';
  const starCap = id === 'coronet' || id === 'rose-veil' || id === 'brazier';
  const turban = ['astrolabe', 'almanac', 'quill', 'twist', 'folio', 'herb-wrap', 'eclipse'].includes(id);
  const veil = starCap || ['folio', 'herb-wrap', 'linen-veil', 'minium'].includes(id);
  function bead(p, [x, y, z], rx, ry = rx, rz = rx) {
    p.panel(10, 5, uv, (u, v) => [
      x + rx * s * sin(tau * u) * sin(PI * v),
      y - ry * s * cos(PI * v),
      z + rz * s * cos(tau * u) * sin(PI * v),
      0.8 + 0.2 * sin(PI * v),
    ]);
  }
  function top(p, rows, lean = 0, flutes = 0) {
    p.panel(count, rows.length - 1, uv, (u, v) => {
      const a = u * tau,
        [h, r] = rows[Math.round(v * (rows.length - 1))];
      const q = around(a, h, 0, r * (1 + flutes * cos(12 * a)));
      q[1] = mix(skull.eyeY + s * (h + 0.046), q[1], Math.min(1, r));
      q[0] += lean * v * s;
      return [...q, 0.94 + 0.06 * cos(12 * a)];
    });
  }
  function ribbon(p, lo, width, rise, curve = 0, tilt = 0) {
    p.panel(count, 4, uv, (u, v) => {
      const a = tau * u;
      return around(a, lo + v * width + curve * cos(a * 2) + tilt * sin(a), rise + 0.002 * sin(v * PI));
    });
  }
  function setting(a, h, depth, r) {
    // An eight-point gold bezel over an inset of coloured glass.
    const rim = (p, k, d, points) =>
      p.panel(32, 4, uv, (u, v) => {
        const t = tau * u,
          rad = k * r * (1 - v) * (points ? 0.83 + 0.17 * cos(8 * t) : 1);
        return around(a + 8 * rad * sin(t), h + 1.23 * rad * cos(t), depth + d + 0.003 * v);
      });
    rim(gold, 1, 0, true);
    rim(stone, 0.6, 0.003, false);
    bead(gold, around(a, h + 0.003, depth + 0.007), 0.0026, 0.006, 0.0026);
  }
  function plume(a, h, depth, light) {
    // Pin the quill low and leave a notch in each edge of the vane.
    const [x, y, z] = around(a, h, depth);
    const side = a < 0 ? -1 : 1;
    for (const [p, k] of [
      [light ? silk : band, 1],
      [gold, 0.12],
    ]) {
      p.panel(6, 18, uv, (u, v) => {
        const j = Math.round(v * 18);
        const width =
          (2 * u - 1) * 0.021 * k * pow(sin(PI * v), 0.67) * ((j + Math.round(u)) % 5 === 1 ? 0.68 : 1);
        return [
          x + side * s * (v * 0.068 + 0.009 * sin(v * PI) + width),
          y + s * (v * 0.105 + 0.025 * sin(v * PI) - width * 0.53),
          z + s * (0.008 - 0.07 * v * v + 0.005 * (1 - abs(2 * u - 1)) + (k < 1 ? 0.001 : 0)),
          0.93 - 0.19 * abs(2 * u - 1),
        ];
      });
    }
  }
  function drape(p, drop, front) {
    const angle = (u) => front + (tau - 2 * front) * u;
    const edge = (a, v, extra = 0) => {
      const back = (1 - cos(a)) * 0.5;
      const pleat = 0.006 * cos(a * 14 - 2 * v) + 0.003 * sin(27 * a + 4 * v);
      const q = around(
        a,
        0.05 - v * (drop * (0.65 + 0.35 * back) + 0.018 * cos(a * 2)),
        0.006 + 0.039 * back + 0.043 * v + pleat * (0.16 + 0.84 * v) + extra,
      );
      q[2] -= s * 0.042 * v * back;
      q[0] += 0.009 * s * v;
      return [...q, 0.84 + 0.1 * cos(a * 14 - 2 * v)];
    };
    p.panel(56, 10, uv, (u, v) => edge(angle(u), v));
    for (const side of [0, 1])
      gold.panel(2, 9, uv, (u, v) => edge(angle(mix(side, 0.5, u * 0.026)), v, 0.002), !!side);
    band.panel(56, 2, uv, (u, v) => edge(angle(u), 0.92 + 0.08 * v, 0.002));
  }
  if (veil) drape(silk, id === 'minium' ? 0.178 : 0.202, starCap ? 1.51 : 1.15);
  if (helm) {
    // Fluted skull, shallow brow, overlapping mail at the nape and a central nasal.
    const high = id === 'pennon';
    top(
      stone,
      [
        [0, 1.04],
        [0.036, 1.08],
        [0.065, 1.015],
        [0.088, 0.9],
        [0.107, 0.72],
        [0.122, 0.43],
        [0.129, 0.22],
        [0.13, 0],
      ],
      0,
      0.017,
    );
    drape(silk, 0.181, 1.23);
    ribbon(silk, 0, 0.033, 0.013);
    ribbon(band, 0.003, 0.024, 0.016);
    for (const h of [0, 0.03]) ribbon(gold, h, 0.004, 0.019);
    for (let j = 0; j < 12; j++) {
      gold.panel(2, 10, uv, (u, v) => {
        const a = ((j + u * 0.1) * tau) / 12,
          t = v * 1.46,
          h = 0.035 + 0.096 * sin(t),
          r = 1.12 * cos(t);
        const q = around(a, h, 0, r);
        q[1] = mix(skull.eyeY + s * (h + 0.046), q[1], Math.min(1, r));
        return q;
      });
    }
    const base = [0, skull.eyeY + 0.177 * s, skull.centre[2]];
    bead(gold, base, 0.024, 0.013, 0.024);
    gold.panel(12, 6, uv, (u, v) => [
      0.017 * s * sin(tau * u) * (1 - v),
      base[1] + s * (0.009 + v * (high ? 0.058 : 0.045)),
      base[2] + s * 0.017 * cos(tau * u) * (1 - v),
    ]);
    if (high) plume(1.16, 0.079, 0.009, false);
    else
      gold.panel(3, 8, uv, (u, v) =>
        around((u - 0.5) * 0.114, 0.051 - 0.124 * v, 0.022 + 0.035 * v * v + 0.002 * sin(u * PI)),
      );
    setting(0, 0.034, 0.024, 0.023);
  } else if (turban) {
    const high = id === 'quill' || id === 'eclipse' || id === 'almanac',
      tall = id === 'quill';
    const compact = id === 'folio' || id === 'herb-wrap';
    // Press the inner cap through one soft envelope. The top edge
    // sinks at the brow and the two broad bias folds cross over it.
    const peak = tall ? 0.149 : high ? 0.122 : 0.095;
    top(
      band,
      [
        [0, 1.02],
        [0.038, 1.03],
        [peak - 0.02, 0.911],
        [peak, 0.77],
        [peak + 0.006, 0.43],
        [peak + 0.007, 0],
      ],
      -0.007,
      0.004,
    );
    const full = compact ? 0.02 : tall ? 0.026 : id === 'twist' ? 0.03 : 0.041;
    const highEdge = (a) =>
      (compact ? 0.062 : tall ? 0.067 : high ? 0.114 : 0.092) +
      0.009 * sin(a + 0.5) +
      0.008 * cos(a * 2 - 0.3);
    const lowEdge = (a) => 0.001 + 0.008 * cos(a * 2 + 0.26) + 0.006 * sin(a);
    const fold = (a, v, extra = 0) => {
      const depth = 0.002 * sin(9 * a + 4 * v) + 0.001 * cos(a * 17 - 3 * v);
      const q = around(
        a,
        mix(lowEdge(a), highEdge(a), v),
        0.005 + full * pow(Math.max(0, sin(PI * v)), 0.47) + extra + depth,
        1 - 0.075 * v ** 4,
      );
      return [...q, 0.81 + 0.17 * sin(PI * v) + 0.04 * cos(a * 11 + 4 * v)];
    };
    silk.panel(64, 13, uv, (u, v) => fold(u * tau, v));
    for (let j = 0; j < 3; j++) {
      const edge = (u, v, proud = 0) => {
        const a = u * tau;
        const slope = sin(a - 0.18) * [0.255, -0.2, 0.14][j];
        const r = [0.31, 0.55, 0.69][j] + slope + 0.046 * sin(3 * a + j);
        const t = Math.max(0.018, Math.min(0.982, r + (v - 0.5) * (0.46 - 0.034 * j)));
        const q = fold(a, t, 0.0009 + 0.0033 * j + 0.0048 * sin(PI * v) + 0.002 * v + proud);
        q[3] = 0.4 + 0.57 * pow(v, 0.44) + 0.03 * cos(9 * a - 2 * v);
        return q;
      };
      silk.panel(64, 6, uv, edge);
      if (j === 2 && id !== 'twist') gold.panel(64, 1, uv, (u, v) => edge(u, 0.71 + 0.11 * v, 0.0026));
    }
    const a = id === 'astrolabe' ? -0.46 : 0.33;
    const depth = full + 0.018;
    const h = mix(lowEdge(a), highEdge(a), 0.53);
    if (['astrolabe', 'almanac', 'eclipse', 'quill'].includes(id)) plume(a, h, depth, id === 'quill');
    if (id !== 'twist') setting(a, h, depth, compact ? 0.015 : 0.023);
  } else {
    const peak = id === 'felt' ? 0.128 : 0.084;
    top(
      silk,
      [
        [0, 1.035],
        [0.036, 1.095],
        [peak - 0.02, 0.965],
        [peak, 0.8],
        [peak + 0.009, 0.53],
        [peak + 0.012, 0],
      ],
      id === 'felt' ? -0.026 : 0,
      0.006,
    );
    const t = id === 'linen-veil' ? 0.03 : 0.041;
    ribbon(band, 0.001, t, 0.014, 0.004);
    for (const h of [0, t - 0.002]) ribbon(gold, h, 0.003, 0.017, 0.004);
    if (id === 'rose-veil') {
      // The poet's gold net hangs in three low arcs over her velvet cap.
      // Reserve the tall openwork setting for the Lady of the Meridian.
      for (const side of [-1, 1]) {
        for (let k = 0; k < 11; k++) {
          const v = k / 10;
          bead(gold, around(side * (0.08 + 1.15 * v), 0.018 - 0.023 * sin(v * PI), 0.019), 0.005);
        }
        for (let i = 0; i < 4; i++)
          bead(gold, around(1.29 * side, 0.014 - 0.013 * i, 0.023), 0.005, 0.007, 0.005);
      }
      setting(0, 0.038, 0.022, 0.027);
    } else if (starCap) {
      const count = id === 'brazier' ? 5 : 7;
      for (let j = 0; j < count; j++) {
        const a = (j - (count - 1) / 2) * 0.34;
        const height =
          (id === 'coronet' ? 0.093 : 0.079) - 0.039 * abs(a) + (j === Math.floor(count / 2) ? 0.012 : 0);
        for (const [p, delta, raised] of [
          [gold, 0, 0],
          [band, 0.007, 0.002],
        ]) {
          p.panel(6, 10, uv, (u, v) => {
            const w = 0.195 * (1 - v ** 3.7) * (1 - delta * 24);
            return around(
              a + (2 * u - 1) * w,
              0.026 + delta + v * (height - 2 * delta),
              0.018 + v * 0.009 + raised + 0.008 * sin(u * PI),
            );
          });
        }
        bead(gold, around(a, height + 0.028, 0.027), 0.006, 0.008, 0.006);
        setting(a, 0.028 + height * 0.4, 0.032, j === Math.floor(count / 2) ? 0.016 : 0.01);
      }
      for (let i = -8; i <= 8; i++)
        bead(gold, around(i * 0.145, -0.004 - 0.007 * abs(sin(i * 0.8)), 0.015), 0.004, 0.005, 0.004);
    } else if (veil) setting(-0.65, 0.022, 0.022, 0.018);
  }
  return [
    [silk.part('cloth'), 0],
    [band.part('band'), 1],
    [stone.part('stone'), 2],
    [gold.part('gold'), 3],
  ].filter(([p]) => p.indices.length);
}
