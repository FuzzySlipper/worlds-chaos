// Recut the bungalow's second specimen for a small wooden printing
// block. The larger blossom and its bud lean in opposite directions.
const { abs, min, max, floor, round, sin, cos, PI } = Math;
export const strandDyes = {
  paperIvory: '#fff0cf',
  nickel: '#b9c1bb',
  gaiter: '#716149',
  binding: '#c4ab7b',
  pitch: '#35262a',
  legs: '#ebe6d8',
  chalk: '#fff3d9',
  duck: '#eddec3',
  cane: '#bf8648',
  cord: '#322d31',
  green: '#2f5346',
  deep: '#17293d',
  cobalt: '#255181',
  inkblue: '#223654',
  sea: '#438281',
  lacquer: '#ab3528',
  plum: '#793047',
  wood: '#7c4529',
  smoke: '#49403a',
  twine: '#c29254',
  bluePrint: '#233953',
  lightPrint: '#ffeccf',
  canopyPrint: '#f8e4bc',
  rimPrint: '#eee4c5',
  saltPrint: '#263f5a',
  stripePrint: '#efe4ce',
  fanPrint: '#f4e6c7',
  scalePrint: '#eee3c4',
};
const rgb = (n) => [n >> 16, (n >> 8) & 255, n & 255];
const indigo = 0x233953,
  ochre = 0xae7c3f,
  red = 0xa6342e,
  poppy = 0xe77041,
  paper = 0xffedc9,
  verdure = 0x32614f;
const cell = (p, n) => min(n - 1, max(0, floor(((p - 0.8) * n) / 62.4)));
function sprig(x, y, pale) {
  for (const [cx, cy, r] of [
    [10, 12, 4],
    [4, 10, 2],
  ]) {
    const dx = x - cx,
      dy = y - cy,
      d = dx * dx + dy * dy;
    if (d <= (r === 4 ? 2 : 0)) return 0xffc34d;
    if (d <= r * r && (abs(dx) !== abs(dy) || d < 6)) return pale ? paper : dy > 0 ? poppy : red;
  }
  if (y <= 8 && x === 7 + round(y / 4)) return pale ? paper : verdure;
  for (let i = 0; i < 4; i++) {
    const v = y - 1 - i * 2,
      u = (x - 7 - round(y / 4)) * (i % 2 ? 1 : -1);
    if (u >= 1 && u < 6 && abs(v - 0.52 * u) < (u > 4 ? 0.54 : 1.2))
      return pale ? 0xb4ceac : v > 1 ? 0x688447 : verdure;
  }
}
export function strandPrint(id, x, y, base) {
  const i = cell(x, 36),
    j = cell(y, 21);
  if (id === 'legs' || id === 'facing' || id === 'panel') {
    const a = cell(x, 57),
      b = cell(y, 47);
    const q =
      6 * round(sin(a * 0.57 + b * 0.37) + 1.4 * cos(a * 0.61 - b * 0.22) + 0.64 * sin(0.55 * b + 0.3 * a));
    return base.map((c) => c + q);
  }
  if (id === 'bluePrint' || id === 'lightPrint' || id === 'canopyPrint') {
    const dark = id === 'bluePrint',
      band = id !== 'canopyPrint';
    if (j === 0 || (band && j === 20)) return rgb(indigo);
    if (j === 1 || (band && j === 19)) return rgb(dark ? paper : 0x386971);
    if (band && (j === 3 || j === 17)) return rgb(dark ? 0x4c8281 : 0xcf9c72);
    const px = band ? (i < 18 ? i : 35 - i) : cell(x, 24) - 4;
    const col = sprig(px, band ? round((j - 4) * 1.18) : j - 2, dark && i >= 18);
    if (col) return rgb(col);
  } else if (id === 'stripePrint') {
    return rgb([indigo, paper, paper, 0x528089, paper, paper][i % 6]);
  } else if (id === 'saltPrint' || id === 'rimPrint') {
    const dark = id === 'saltPrint';
    const zig = Math.abs((i % 6) - 2.5);
    const line = [1, 4, 16, 19].includes(j) || ((j === 8 || j === 12) && zig < 2) || (j === 10 && zig > 1);
    if (line) return rgb(dark ? paper : indigo);
  } else if (id === 'fanPrint') {
    // A compass rose spreads over the folds of the hand fan. Draw in
    // polar coordinates so each pair of ribs opens a single blue point.
    const k = cell(x, 56),
      r = cell(y, 32);
    if (r === 30 || r === 31) return rgb(ochre);
    if (r === 27 || r === 25 || r === 5) return rgb(indigo);
    const tooth = abs((k % 8) - 3.5);
    if (r >= 7 && r <= (k < 24 || k > 31 ? 19 : 23) - tooth * 2) return rgb(k % 8 < 4 ? 0x3a6996 : indigo);
    if (r === 21 && tooth < 1) return rgb(0x3a6996);
  } else if (id === 'scalePrint') {
    const k = cell(y, 24);
    if (k % 6 < 3) return rgb(red);
    if (i < 8 && k % 2 === 0) return rgb(indigo);
  }
  return base;
}
