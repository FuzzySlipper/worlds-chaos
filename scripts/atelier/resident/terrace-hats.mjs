import { terraceWeave } from './terrace-weave.mjs';

// Crown and binding take the issue dyes. Keep the woven braid in its
// workshop colours, even on the bleached high pass issue.
const issue = ['ede4cc', 'ffeecc', '2d2733', 'e3aa59', 'a12722'];
export const terraceHats = {
  'dye-wrap': ['b62828', 'd3812c', '412434', 'f3d592', '702335'],
  'knot-cap': ['303041', '932b22', '231e2b', 'e5b15c', 'a22d21'],
  canal: ['c38535', '225554', '383139', 'cbb999', '993635'],
  'hank-wrap': ['d98c24', '833132', '452232', 'fad286', '154447'],
  'scale-band': ['e2c7a2', 'b33027', '602532', 'dee0d4', '862a28'],
  'road-band': ['87252d', 'db4624', '231c2e', 'eeba59', '463242'],
  'rain-fold': ['16535a', '23817a', '2d2932', 'e2d9b9', '1f3c59'],
  'vat-band': ['283040', '4f6671', '31252e', 'cb873d', '81392c'],
  'factor-cap': ['6e1a2d', 'b32f21', '2b2530', 'e4af51', '932935'],
  'chart-cap': ['307779', 'e9aa38', '30263a', 'dccea5', '503049'],
  'wind-brim': ['474353', 'ac4029', '2d242b', 'b27b46', '92312e'],
  'loom-cap': ['652244', 'b23a2e', '1f2434', 'e9c493', '205361'],
  'wall-crown': issue,
  'gun-helm': issue,
  'wall-cap': issue,
  'beacon-cap': issue,
};

export function capWeave(id, x, y) {
  const colour = terraceHats[id][4];
  const field = [0, 2, 4].map((i) => parseInt(colour.slice(i, i + 2), 16));
  const pattern = ['rain-fold', 'road-band', 'beacon-cap'].includes(id) ? 'steps' : 'emberBand';
  return terraceWeave(pattern, (x % 32) * 2, y * 2, field);
}

const { PI, sin, cos, abs, max, min } = Math,
  turn = 2 * PI;
const uv = [0.01, 0.01, 0.98, 0.98];
export function terraceHat({ capBand, Sheet }, id, skull) {
  const { around, count } = capBand(skull),
    s = skull.size;
  const sheets = terraceHats[id].map(() => new Sheet());
  const [cloth, facing, hide, metal, woven] = sheets;
  const guard = terraceHats[id] === issue;
  const folded = ['dye-wrap', 'rain-fold', 'loom-cap', 'beacon-cap'].includes(id);
  const square = folded || ['factor-cap', 'wall-crown', 'wall-cap', 'knot-cap'].includes(id);
  const wrapped = ['scale-band', 'canal', 'road-band', 'hank-wrap', 'vat-band'].includes(id);
  const formal = id === 'factor-cap' || id === 'wall-crown';
  const helm = id === 'gun-helm';
  const tall = formal ? 0.126 : square ? 0.094 : 0.083;

  // Press four planes into the flared crown. Ease the corners back
  // into the round headband and close the top on a single point.
  const corner = (a) => (square ? (1 - cos(4 * a)) * 0.092 : 0);
  const rows = square
    ? [
        [0, 1.03],
        [0.04, 1.07],
        [tall - 0.007, 1.12],
        [tall, 1.12],
        [tall + 0.004, 1.06],
        [tall + 0.005, 0.65],
        [tall + 0.006, 0],
      ]
    : [
        [0, 1.02],
        [0.038, 1.1],
        [0.06, 1.03],
        [tall, 0.83],
        [tall + 0.013, 0.57],
        [tall + 0.02, 0],
      ];
  cloth.panel(count, rows.length - 1, uv, (u, v) => {
    const a = u * turn;
    const [h, radius] = rows[Math.round(v * (rows.length - 1))];
    const r = radius * (1 + corner(a) * min(1, h / tall));
    const p = around(a, h, 0, r);
    p[1] += (skull.eyeY + s * (0.047 + h) - p[1]) * (1 - min(1, r));
    if (folded) p[1] += s * r * sin(a) * 0.019 * v;
    if (wrapped) p[1] += s * r * cos(a * 8) * 0.004 * v;
    return [...p, 0.84 + 0.16 * v];
  });
  function band(sheet, bottom, depth, width, tilt = 0) {
    sheet.panel(count, 5, uv, (u, v) => {
      const a = turn * u,
        h = bottom + v * depth + sin(a) * tilt;
      return around(a, h, width + 0.003 * sin(v * PI), 1 + corner(a) * max(0, h / tall));
    });
  }
  if (wrapped) {
    for (let i = 0; i < 3; i++)
      band(i === 1 ? facing : cloth, 0.019 * i, 0.026, 0.014 + i * 0.003, (i - 1) * 0.015);
    if (id !== 'vat-band' && id !== 'canal') band(woven, 0.014, 0.039, 0.026, 0.012);
    else band(hide, 0.024, 0.008, 0.024, -0.013);
  } else {
    band(facing, 0.002, 0.049, 0.012);
    band(hide, 0, 0.007, 0.016);
    if (!helm && id !== 'wind-brim') band(woven, 0.01, 0.035, 0.018);
    if (formal) {
      band(metal, tall - 0.012, 0.007, 0.017);
      band(facing, tall - 0.05, 0.031, 0.017);
    }
  }
  // A folded headcloth stands out in two stiff shelves above the
  // temples. Its loose back corners end just above the mantle.
  if (folded || id === 'hank-wrap') {
    const wide = id === 'dye-wrap' || id === 'rain-fold';
    const length = wide ? 0.204 : 0.145;
    const fold = (u, v, lift) => {
      const a = PI + (u - 0.5) * (wide ? 3.92 : 3.38);
      const flare = (wide ? 0.078 : 0.055) * (0.24 + 0.76 * v);
      const p = around(a, 0.072 - v * length, flare + lift + 0.006 * cos(10 * a) * v);
      p[1] += s * (0.016 * sin(a) + 0.026 * cos(4 * a) * v);
      return [...p, 0.9 + 0.1 * cos(10 * a)];
    };
    cloth.panel(40, 12, uv, (u, v) => fold(u, 1 - v, 0));
    facing.panel(40, 5, uv, (u, v) => fold(u, 1 - 0.21 * v, 0.003));
    hide.panel(40, 2, uv, (u, v) => fold(u, 0.95 - 0.04 * v, 0.005));
  }
  if (helm || id === 'chart-cap' || id === 'wind-brim') {
    const reach = helm ? 0.035 : id === 'chart-cap' ? 0.051 : 0.083;
    const brim = (u, v, drop) => {
      const a = u * turn;
      return around(
        a,
        0.008 - drop + 0.011 * cos(2 * a) * v - v * (0.019 + 0.014 * max(0, -cos(a))),
        0.004 + v * reach,
      );
    };
    cloth.panel(count, 7, uv, (u, v) => brim(u, v, 0), true);
    hide.panel(count, 7, uv, (u, v) => brim(u, v, 0.005));
    facing.panel(count, 2, uv, (u, v) => brim(u, 1, 0.005 * (1 - v)));
  }
  if (formal || guard || id === 'road-band') {
    // The signal plate has one, two or three rectangular apertures.
    const slots = formal ? 3 : helm || id === 'beacon-cap' ? 2 : 1;
    const plate = (sheet, x, w, h, z) =>
      sheet.panel(10, 4, uv, (u, v) => around(x + (u - 0.5) * w, 0.041 + (v - 0.5) * h, z));
    plate(hide, 0, 0.43 + 0.1 * slots, 0.055, 0.032);
    plate(metal, 0, 0.36 + 0.1 * slots, 0.048, 0.034);
    for (let i = 0; i < slots; i++) plate(hide, (i - (slots - 1) / 2) * 0.146, 0.073, 0.029, 0.036);
  }
  return sheets.map((p, i) => [p.part('millinery'), i]).filter(([part]) => part.indices.length);
}
