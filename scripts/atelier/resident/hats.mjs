// Hat cloth, ribbon, binding and hardware. Each island has a small,
// point-sampled dye ramp. Keep the contrast in the edges and trimmings.
import sharp from 'sharp';
import { brigadeHats, brigadeHelm, badge } from './brigade-helm.mjs';
import { porteHats, porteHat, porteMark } from './porte-hats.mjs';
import { hoursHats, hoursHat, headband } from './hours-hats.mjs';
import { worksHats, worksHat } from './works-hats.mjs';
import { terraceHats, terraceHat, capWeave } from './terrace-hats.mjs';
import { canalHats, canalHat } from './canal-hats.mjs';
import { roadHats, roadHat, roadBinding } from './road-hats.mjs';
import { strandHats, strandHat, strawTone } from './strand-hats.mjs';
const palette = {
  ...strandHats,
  ...brigadeHats,
  ...roadHats,
  ...canalHats,
  ...terraceHats,
  ...worksHats,
  ...hoursHats,
  ...porteHats,
  slouch: ['80604a', '4c3327', '3d3029', 'c89b57'],
  flat: ['515b61', '3a4148', '40352d', 'a59073'],
  kepi: ['394957', '6d302b', '352c2a', 'ce9d53'],
  harvest: ['d4ab68', '824730', '9c703c', 'eac47e'],
  silk: ['37353e', '1e1f27', '2b2830', '98653f'],
  derby: ['594038', '34252a', '302127', 'be8846'],
  riding: ['395856', '732f40', '28403f', 'd5a452', '984431'],
  sun: ['efdbac', '717d54', 'ac724d', 'dfb55e'],
  coif: ['d7d1b6', '657f88', 'e9dcb8', 'ab8249'],
  poke: ['774653', 'c68b72', 'd5a376', 'e2b876'],
  kerchief: ['9f4531', '602f31', 'deb16b', 'e5c488'],
  boater: ['dcbb80', '346164', '9d733d', 'c17a44'],
};
// Light wool and grosgrain receive the regiment's two dyes. The visor
// and the fittings keep the same polish in every livery.
const services = ['shako', 'officer', 'forage', 'signals-cap'];
for (const cap of services) palette[cap] = ['eee9df', 'f3ebdc', '2e2425', 'cf9b4c'];
const stripes = [
  [0, 128],
  [128, 40],
  [168, 12],
  [180, 12],
  [192, 32],
];
const { PI, sin, cos, abs } = Math,
  turn = 2 * PI;
const mix = (a, b, t) => a + (b - a) * t;
const ramp = (a, b, v) => Math.min(1, Math.max(0, (v - a) / (b - a)));
const uv = [0.01, 0.01, 0.98, 0.98];

export async function paintHat(id, path) {
  const width = 128,
    height = 224,
    data = Buffer.alloc(width * height * 3);
  for (const [slot, [first, rows]] of stripes.slice(0, palette[id].length).entries()) {
    const pigment = palette[id][slot];
    const base = [0, 2, 4].map((i) => parseInt(pigment.slice(i, i + 2), 16));
    for (let y = 0; y < rows; y++)
      for (let x = 0; x < width; x++) {
        const v = y / rows,
          angle = (turn * x) / width;
        const wash =
          sin(x * 0.19 + y * 0.071) + 0.85 * cos(y * 0.24 - x * 0.17) + 0.58 * sin(0.057 * x - 0.17 * y);
        let tone = 5 * Math.round(wash * 0.85);
        if (porteHats[id]) tone += porteMark(id, slot, x, y);
        if (strandHats[id]) tone += strawTone(id, slot, x, y);
        if (slot === 0) {
          if (id === 'silk') tone += Math.round(1.45 * sin(4 * angle + 0.55) + 0.5 * wash) * 7;
          if (id === 'flat') tone += Math.round(1.35 * cos(8 * angle + 0.04 * y)) * 6;
          if (id === 'harvest' || id === 'boater') {
            // A few runs of the straw braid catch light. Keep the intervening rows quiet.
            const stitch = (Math.floor(x / 3) + y) % 5;
            tone += y % 4 === 0 ? (stitch === 2 ? 4 : -13) : y % 4 === 1 && stitch < 2 ? 11 : 0;
          }
          if (['poke', 'sun', 'coif'].includes(id) && v < 0.42)
            tone += Math.round(sin(angle * 10 + v) * 1.5) * 7;
          if (id === 'kerchief') {
            const line = (x + Math.round(4 * sin(y * 0.05))) % 24;
            if (line === 5 || line === 8) tone += 14;
            if ((line === 14 || line === 15) && y % 20 === 7) tone += 60;
          }
        } else if (slot === 1) {
          tone += Math.round(cos(angle * 6 + 0.15 * y)) * 7;
          if (y === 1 || y === rows - 2) tone += 18;
          if (id === 'boater' && y > 14 && y < 21) tone += 42;
        } else if (slot === 3) tone += y < 3 ? 30 : y > 8 ? -28 : 2;
        if (slot === 4 && id === 'riding') {
          // A pair of barred quills, with a dull gold shaft and a dark tip.
          const quill = abs(x - 64) / 64;
          const bar = Math.floor(y + quill * 3) % 7;
          const dye =
            quill < 0.06
              ? [211, 160, 91]
              : y > 28
                ? [66, 45, 40]
                : bar < 2
                  ? [71, 45, 36]
                  : bar === 2
                    ? [202, 146, 78]
                    : base;
          data.set(dye, ((y + first) * width + x) * 3);
          continue;
        }
        if (roadHats[id] && slot === 4) {
          data.set(roadBinding(id, x, y), ((y + first) * width + x) * 3);
          continue;
        }
        if (terraceHats[id] && slot === 4) {
          data.set(capWeave(id, x, y), ((y + first) * width + x) * 3);
          continue;
        }
        const dye =
          brigadeHats[id] && slot === 4
            ? badge(id, x, y, base)
            : hoursHats[id]
              ? headband(id, slot, x, y, base)
              : base;
        const rgb = dye.map((c, i) =>
          Math.max(0, Math.min(255, c + tone + (i === 0 ? 3 : -2) * Math.round(wash))),
        );
        data.set(rgb, ((y + first) * width + x) * 3);
      }
  }
  await sharp(data, { raw: { width, height, channels: 3 } })
    .png()
    .toFile(path);
}

// A narrow piece of folded ribbon and a slip of feather over the hat band.
// The quill starts under the brass pin. The tip curves away from the hair.
function pin({ Sheet, capBand }, skull, plume) {
  const { around } = capBand(skull),
    s = skull.size;
  const [x, y, z] = around(plume ? 1.12 : 0, plume ? 0.024 : 0.016, 0.008);
  const metal = new Sheet();
  metal.panel(18, 5, uv, (u, v) => {
    const r = (plume ? 0.009 : 0.012) * sin(v * PI) * s;
    const d = (v - 0.5) * 0.012 * s;
    return [
      x + (plume ? d : r * sin(turn * u)),
      y + r * cos(turn * u),
      z + (plume ? r * sin(turn * u) : d),
      0.68 + 0.32 * cos(turn * u),
    ];
  });
  const parts = [[metal.part('pin'), 3]];
  if (!plume) return parts;
  const fan = new Sheet();
  for (const k of [0, 1]) {
    fan.panel(8, 20, uv, (u, t) => {
      const a = 2 * u - 1,
        barb = Math.round(t * 20);
      const nick = abs(a) > 0.9 && (barb + Math.sign(a)) % 6 === 0 ? 0.56 : 1;
      const w = 0.019 * nick * a * sin(t * PI) ** 0.72;
      const reach = t * (k ? 0.72 : 1);
      return [
        x + s * (0.014 * sin(t * 3) + (k ? 0.031 : 0.055) * t + 0.005 * (1 - abs(a)) + 0.7 * w),
        y + s * (reach * (k ? 0.143 : 0.108) + 0.036 * sin(t * 2.65) + 0.86 * w),
        z + s * (-reach * (k ? 0.087 : 0.168) + 0.56 * w),
        1 - 0.2 * abs(a) + 0.08 * cos(barb * 2),
      ];
    });
  }
  parts.push([fan.part('plume'), 4]);
  return parts;
}

// A low, flat-topped straw crown and a stiff double brim with a bound edge.
function boater({ Sheet, capBand }, skull) {
  const { around, count } = capBand(skull),
    s = skull.size;
  const straw = new Sheet(),
    ribbon = new Sheet(),
    edge = new Sheet();
  const ring = (u, v) => around(turn * u, 0.081 * v, 0, 1 - v * 0.028);
  straw.panel(count, 6, [0.01, 0.01, 0.98, 0.32], ring);
  straw.panel(count, 7, [0.01, 0.345, 0.98, 0.18], (u, v) => {
    // The band slopes down at the nape. All radial panels must still
    // meet at a single height at the centre of the flat crown.
    const p = around(turn * u, 0.081, 0, 0.972 * (1 - v));
    p[1] = mix(p[1], skull.eyeY + 0.13 * s, v);
    return p;
  });
  for (const below of [0, 1])
    straw.panel(
      count,
      8,
      [0.01, 0.54 + 0.22 * below, 0.98, 0.21],
      (u, v) => {
        const p = around(turn * u, 0.004 * v * v - 0.004 * below, 0.067 * v);
        p[1] -= 0.014 * v * cos(turn * u) * s;
        return [...p, below ? 0.69 : 1];
      },
      !below,
    );
  edge.panel(count, 1, uv, (u, v) => {
    const p = around(turn * u, -0.001 + v * 0.006, 0.0675);
    p[1] -= 0.014 * cos(turn * u) * s;
    return p;
  });
  ribbon.panel(count, 4, uv, (u, v) => around(turn * u, 0.006 + 0.029 * v, 0.0025));
  // A folded bow, slightly forward of the ear.
  for (const sign of [-1, 1])
    ribbon.panel(
      7,
      4,
      uv,
      (u, v) =>
        around(
          1.1 + sign * 0.42 * u,
          0.021 + (v - 0.5) * (0.011 + 0.023 * u) + sign * 0.004 * u,
          0.004 + 0.012 * sin(u * PI),
        ),
      sign < 0,
    );
  return [
    [straw.part('straw'), 0],
    [ribbon.part('silk'), 1],
    [edge.part('edge'), 2],
  ];
}

// The eight cloth sections spill forward over the short leather peak.
// Fold them onto the peak at the centre and leave the back high.
function workCap({ cap, Sheet, capBand }, skull) {
  const [, band, peak] = cap(skull, { style: 'mariner', brim: 0.052, drop: 0.016 });
  const s = skull.size,
    { around, count } = capBand(skull);
  const main = new Sheet(),
    stitch = new Sheet(),
    button = new Sheet();
  const rows = [
    [0, 1],
    [0.013, 1.018],
    [0.021, 1.14],
    [0.037, 1.182],
    [0.055, 1.15],
    [0.069, 1.04],
    [0.077, 0.86],
    [0.079, 0.61],
    [0.079, 0.32],
    [0.08, 0],
  ];
  function capPoint(a, i, proud = 0) {
    const [y, r] = rows[i],
      front = Math.max(0, cos(a)),
      open = ramp(0, 3, i);
    const seam = Math.pow((1 + cos(a * 8)) * 0.5, 3);
    const q = around(a, y, proud + (1 - seam) * 0.003 * open * r, r);
    q[1] = mix(skull.eyeY + 0.132 * s, q[1], r);
    q[1] += s * r * open * (0.004 * cos(3 * a + 0.35) - 0.042 * front ** 3 - 0.004 * seam);
    q[2] += s * (0.022 * front * open * r - 0.016 * (1 - r));
    return q;
  }
  main.panel(count, rows.length - 1, uv, (u, v) => capPoint(turn * u, Math.round(v * (rows.length - 1))));
  for (let j = 0; j < 8; j++)
    stitch.panel(1, rows.length - 1, uv, (u, v) =>
      capPoint((j * PI) / 4 + (u - 0.5) * 0.017, Math.round(v * (rows.length - 1)), 0.0008),
    );
  const [x, y, z] = capPoint(0, rows.length - 1);
  button.panel(16, 5, uv, (u, v) => [
    x + s * 0.009 * cos(turn * u) * sin(v * PI),
    y - 0.003 * s + v * 0.009 * s,
    z + s * 0.009 * sin(turn * u) * sin(v * PI),
  ]);
  return [
    [main.part('wool'), 0],
    [band, 1],
    [peak, 2],
    [stitch.part('welt'), 1],
    [button.part('button'), 1],
  ];
}

// Fold the square of printed cotton around the temples. The last two
// corners emerge from the knot behind the left ear.
function kerchief({ Sheet, capBand }, skull) {
  const s = skull.size,
    { around, count } = capBand(skull);
  const panel = new Sheet(),
    hem = new Sheet(),
    ends = new Sheet();
  function wrap(a, v, lift = 0) {
    const front = (1 + cos(a)) * 0.5;
    const drop = (1 - front) ** 1.1 * 0.058;
    const r = Math.cos((PI / 2) * v);
    const fold = 0.004 * sin(17 * a + 3 * v) * (1 - front) + 0.002 * cos(17 * v + 3 * a);
    const q = around(a, 0, 0, 1);
    // Leave room at the nape for the roll above a pair of plaits.
    const ease = 0.124 * (1 - front) ** 2 * (1 - ramp(0.2, 0.65, v));
    const width = 1.048 + ease + 0.048 * sin(PI * v) + (fold + lift) * 9;
    q[0] = q[0] * width * r;
    q[1] = mix(q[1] - drop * s + 0.007 * s * sin(a * 2 - 0.3), skull.eyeY + 0.134 * s, sin((PI / 2) * v));
    q[2] = mix(skull.centre[2] - 0.026 * s, q[2] - 0.005 * s, width * r);
    return q;
  }
  panel.panel(count, 15, uv, (u, v) => wrap(turn * u, v));
  hem.panel(count, 2, uv, (u, v) => wrap(turn * u, 0.008 + v * 0.064, 0.0026));
  const knot = wrap(2.22, 0.03);
  for (const side of [-1, 1])
    ends.panel(6, 9, uv, (u, v) => {
      const w = (u - 0.5) * (0.048 - 0.011 * v);
      return [
        knot[0] + s * (0.01 + 0.034 * v + 0.01 * sin(PI * u + 0.7 * v)),
        knot[1] -
          s *
            (v * (side > 0 ? 0.105 : 0.088) - 0.014 * (1 - abs(u - 0.5) * 2) * v + 0.008 * sin(PI * u * 2)),
        knot[2] + s * (side * 0.041 * v + w - 0.02 * sin(v * PI)),
      ];
    });
  ends.panel(20, 8, uv, (u, v) => [
    knot[0] + s * 0.021 * cos(turn * u) * sin(v * PI),
    knot[1] + s * 0.019 * cos(v * PI),
    knot[2] + s * 0.029 * sin(turn * u) * sin(v * PI),
  ]);
  return [
    [panel.part('cotton'), 0],
    [ends.part('ends'), 0],
    [hem.part('hem'), 2],
  ];
}

// A soft gathered cap with blue binding. Use the fitted bonnet's back
// and let a few pairs of tiny flutes break the folded linen rim.
function coif({ bonnet, Sheet }, skull, points) {
  const s = skull.size;
  const [cloth, ribbon] = bonnet(skull, points, { style: 'poke', brim: 0.099 });
  const p = cloth.positions,
    arch = [];
  const edge = new Sheet();
  for (let i = 0; i < p.length; i += 3) {
    const j = i / 3,
      v = cloth.uvs[j * 2 + 1];
    if (v < 0.45 || v > 0.81) continue;
    const u = (cloth.uvs[j * 2] - 0.015) / 0.97,
      f = (v - 0.46) / 0.34;
    const lift = 0.004 * cos(PI * u * 14) * s * f;
    p[i + 1] += lift * sin(u * PI);
    p[i] -= lift * cos(u * PI);
    p[i + 2] += s * f * (0.008 + 0.003 * sin(u * PI * 16));
    if (f > 0.99) arch.push([p[i], p[i + 1], p[i + 2]]);
  }
  edge.panel(
    arch.length - 1,
    3,
    uv,
    (u, v) => {
      const [x, y, z] = arch[Math.round(u * (arch.length - 1))];
      return [
        x + (u - 0.5) * 0.008 * s,
        y + sin(u * PI) * 0.003 * s,
        z + (0.19 - v) * 0.019 * s,
        1 - 0.23 * v,
      ];
    },
    true,
  );
  return [
    [cloth, 0],
    [edge.part('binding'), 1],
    [ribbon, 1],
  ];
}

// Silk ties curve from the two ends of the brim to a loose knot under
// the chin. The tails stop high enough to turn with the jaw.
function pokeTies({ Sheet }, skull, fabric) {
  const s = skull.size,
    ribbons = new Sheet();
  const p = fabric.positions;
  const knot = [0.018 * s, skull.eyeY - 0.119 * s, skull.centre[2] + 0.092 * s];
  for (const side of [-1, 1]) {
    // The hood island's lower corners sit just in front of the ears.
    const corner = side === 1 ? 0.985 : 0.015;
    const start =
      fabric.uvs.findIndex(
        (u, i) => i % 2 === 0 && abs(u - corner) < 0.001 && abs(fabric.uvs[i + 1] - 0.46) < 0.001,
      ) / 2;
    const root = p.subarray(start * 3, start * 3 + 3);
    ribbons.panel(
      4,
      14,
      uv,
      (u, v) => {
        const w = (u - 0.5) * 0.014 * s,
          t = v ** 1.09;
        return [
          mix(root[0], knot[0], t) + side * (s * 0.004 * sin(v * PI) + w * 0.48),
          mix(root[1] + s * 0.012, knot[1], 1 - (1 - v) ** 1.46) - w * 0.86 * v,
          mix(root[2] + 0.017 * s, knot[2], v) +
            s * 0.009 * sin(v * PI) +
            w * (1 - 0.84 * v) +
            s * 0.003 * sin(u * PI),
        ];
      },
      side < 0,
    );
    ribbons.panel(5, 10, uv, (u, t) => [
      knot[0] + s * side * (0.044 * t + (u - 0.5) * 0.013),
      knot[1] + s * (0.013 * sin(PI * t) + 0.006 * (2 * u - 1) - 0.01 * t),
      knot[2] + s * (0.011 * sin(t * PI) - 0.012 * t),
    ]);
    ribbons.panel(5, 7, uv, (u, v) => [
      knot[0] + s * (side * 0.026 * v + (u - 0.5) * 0.017),
      knot[1] - s * (v * (side > 0 ? 0.047 : 0.06) - 0.007 * v * (1 - abs(u - 0.5) * 2)),
      knot[2] + s * (0.023 * v + 0.005 * sin(u * PI)),
    ]);
  }
  ribbons.panel(12, 5, uv, (u, v) => [
    knot[0] + 0.01 * s * sin(v * PI) * cos(turn * u),
    knot[1] + 0.008 * s * cos(v * PI),
    knot[2] + 0.009 * s * sin(v * PI) * sin(turn * u),
  ]);
  return [ribbons.part('ties'), 1];
}

function serviceCap(tools, id, skull) {
  const { cap, capBand, Sheet } = tools;
  const staff = id === 'officer',
    line = id === 'shako';
  const { around, count } = capBand(skull),
    s = skull.size;
  const parts = cap(skull, { style: staff ? 'mariner' : 'kepi', brim: line ? 0.067 : 0.052, drop: 0.017 });
  if (line) {
    // Keep the band against the head as the crown rises to a leather bound rim.
    const p = parts[0].positions;
    for (let i = 0; i < p.length; i += 3) {
      const lift = ramp(0.075, 0.14, (p[i + 1] - skull.eyeY) / s);
      p[i + 1] += lift * 0.051 * s;
      p[i] *= 1 + lift * 0.16;
    }
  }
  const plate = new Sheet(),
    button = new Sheet();
  const height = line ? 0.067 : staff ? 0.021 : 0.025;
  const length = line ? 0.029 : 0.013;
  const proud = line ? 0.01 : 0.008;
  // A fluted brass sunburst with a recessed cloth centre.
  plate.panel(40, 5, uv, (u, v) => {
    const a = turn * u,
      r = (1 - v) * length * (line ? 0.76 + 0.24 * cos(4 * a) : 0.94 + 0.06 * cos(12 * a));
    return [...around(11 * r * sin(a), height + r * cos(a), proud + 0.004 * v), 0.84 + 0.16 * cos(10 * a)];
  });
  button.panel(24, 4, uv, (u, v) =>
    around(
      0.063 * (1 - v) * sin(turn * u),
      height + 0.006 * (1 - v) * cos(turn * u),
      proud + 0.005 + 0.003 * v,
    ),
  );
  if (line || staff) {
    const braid = line ? 0.024 : 0.011;
    for (const up of [0, 0.004]) {
      plate.panel(count, 2, uv, (u, v) =>
        around((u - 0.5) * 2.82, 0.009 + up + 0.003 * v + braid * (2 * u - 1) ** 2, 0.011),
      );
    }
  }
  return [...parts.map((p, i) => [p, i]), [plate.part('badge'), 3], [button.part('roundel'), 1]];
}

function panels(tools, id, skull, locks) {
  const { buildHat, bonnet, cap } = tools;
  if (worksHats[id]) return worksHat(tools, id, skull);
  if (terraceHats[id]) return terraceHat(tools, id, skull);
  if (id === 'tea-wrap' || id === 'reed-wrap') return kerchief(tools, skull);
  if (canalHats[id]) return canalHat(tools, id, skull, locks);
  if (roadHats[id]) return roadHat(tools, id, skull);
  if (strandHats[id]) return strandHat(tools, id, skull, locks);
  if (hoursHats[id]) return hoursHat(tools, id, skull);
  if (brigadeHats[id]) return brigadeHelm(tools, id, skull);
  if (porteHats[id]) return porteHat(tools, id, skull);
  if (services.includes(id)) return serviceCap(tools, id, skull);
  if (id === 'flat') return workCap(tools, skull);
  if (id === 'kepi')
    return [
      ...cap(skull, { style: 'kepi', brim: 0.056, drop: 0.014 }).map((p, i) => [p, i]),
      ...pin(tools, skull, false),
    ];
  if (id === 'boater') return boater(tools, skull);
  if (id === 'kerchief') return kerchief(tools, skull);
  if (id === 'coif') return coif(tools, skull, locks);
  if (id === 'sun' || id === 'poke') {
    const set = bonnet(
      skull,
      locks,
      id === 'sun' ? { style: 'sun', brim: 0.16 } : { style: 'poke', brim: 0.165 },
    );
    const pieces = set.map((p, i) => [p, i]);
    if (id === 'poke') pieces.push(pokeTies(tools, skull, set[0]));
    return pieces;
  }
  const options = {
    slouch: { style: 'slouch', crown: 0.94, brim: 0.86 },
    harvest: { style: 'wide-brim', crown: 0.76, brim: 1.18 },
    silk: { style: 'top-hat', crown: 0.88, brim: 0.95 },
    derby: { style: 'bowler', crown: 0.92, brim: 0.97 },
    riding: { style: 'bowler', crown: 0.76, brim: 1.37 },
  };
  const parts = buildHat(skull, options[id]).map((p, i) => [p, i]);
  if (id === 'riding') parts.push(...pin(tools, skull, true));
  return parts;
}

export function makeHat(tools, id, skull, locks, zone) {
  const result = { positions: [], normals: [], colors: [], uvs: [], indices: [] };
  for (const [part, slot] of panels(tools, id, skull, locks)) {
    if (zone != null && Math.min(slot, 2) !== zone) continue;
    const base = result.positions.length / 3;
    const [first, rows] = stripes[slot];
    result.positions.push(...part.positions);
    result.normals.push(...part.normals);
    result.colors.push(...part.colors);
    for (let i = 0; i < part.uvs.length; i += 2) {
      const u = part.uvs[i],
        v = part.uvs[i + 1];
      result.uvs.push((0.5 + 127 * u) / 128, (first + 0.5 + (rows - 1) * v) / 224);
    }
    for (const index of part.indices) result.indices.push(index + base);
  }
  return result;
}
