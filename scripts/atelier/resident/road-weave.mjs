// Use the household dye lots from the camp, but draw small separate
// cartoons for travelling cloth. A saddle flap has room for 31 picks.
import { lots } from '../caravan-loom.mjs';
const { abs, round, min, max, floor, sin, cos, PI } = Math;
export const houses = ['pass', 'swift', 'wheel', 'ear'];
export const roadDyes = {
  legs: '#d6c7b2',
  hide: '#83422c',
  sole: '#36262a',
  ash: '#c58845',
  ivory: '#f6e4b7',
  fleece: '#e7cda1',
  braid: '#d49136',
  madder: '#b42530',
  saffron: '#f4a32d',
  poppy: '#e4502e',
  berry: '#822444',
  plum: '#50253e',
  lake: '#208d8c',
  verdigris: '#5abcd0',
  lapis: '#294071',
  deep: '#1e263e',
  moss: '#275051',
  iron: '#404050',
  rim: '#9b9078',
  scales: '#383845',
  passBand: '#762432',
  swiftBand: '#174255',
  wheelBand: '#203358',
  earBand: '#a04c23',
  passCloth: '#762432',
  swiftCloth: '#174255',
  wheelCloth: '#203358',
  earCloth: '#a04c23',
};
const rgb = (c) => [c >> 16, (c >> 8) & 255, c & 255];
const shift = (base, n) => base.map((c) => c + n);
const cell = (v, n) => min(n - 1, max(0, floor(((v - 0.8) * n) / 62.4)));

// One border per loom. Keep the dark seam, two bright returns and a
// narrow line of ground colour visible where the sash is tied.
export function selvedge(lot, i, j) {
  const [ground, light, edge, milk, accent, deep] = lots[lot];
  if (j === 0 || j === 10) return deep;
  if (j === 1 || j === 9) return edge;
  const x = i % 12,
    y = j - 5,
    d = abs(x - 5.5);
  if (lot === 0) {
    const k = abs(y) + d;
    if (k < 1) return milk;
    if (k < 3) return accent;
    if (k < 4) return edge;
    return d > 4 && y === 0 ? milk : ground;
  }
  if (lot === 1) {
    const t = y + round(d) - 3;
    return t === 0 || t === 1 ? milk : t === 2 ? accent : t < 0 ? deep : light;
  }
  if (lot === 2) {
    const k = (x + floor(y / 2) * 2 + 12) % 12;
    const lock = abs(y) < 2 ? k >= 3 && k < 9 : k < 3 || k >= 9;
    return lock ? (d < 1 && abs(y) < 2 ? accent : edge) : abs(y) === 3 ? light : ground;
  }
  const k = x % 6;
  if (k === 0) return deep;
  return k === 4 - abs(y) ? milk : k === 5 - abs(y) ? light : ground;
}

// Small stories are hand plotted with the same square-ended strokes
// as the room hangings. Work from the bottom of the mounted cloth.
function hanging(lot) {
  const [ground, light, edge, milk, accent, deep] = lots[lot];
  const p = Array.from({ length: 31 }, () => Array(31).fill(ground));
  function dot(x, y, c) {
    p[round(y)][round(x)] = c;
  }
  function line(x, y, u, v, c) {
    const n = max(1, abs(x - u), abs(y - v));
    for (let i = 0; i <= n; i++) dot(x + ((u - x) * i) / n, y + ((v - y) * i) / n, c);
  }
  function disc(x, y, r, c) {
    for (let i = -r; i <= r; i++)
      for (let j = -r; j <= r; j++) if (i * i + j * j <= r * r + 0.5) dot(x + i, y + j, c);
  }
  if (lot === 0) {
    // One wagon on the pass. Leave air between the wheels and the sun.
    disc(18, 21, 5, edge);
    disc(18, 21, 4, milk);
    for (let i = 3; i <= 27; i++) {
      const h = max(22 - abs(i - 9), 19 - abs(i - 24));
      line(i, 4, i, h, deep);
      line(i, h, i, h - (i % 3 ? 1 : 2), accent);
    }
    line(4, 6, 26, 6, 0x258483);
    disc(15, 11, 5, milk);
    line(8, 9, 22, 9, edge);
    line(14, 10, 14, 13, light);
    line(15, 10, 15, 13, ground);
    for (const x of [11, 19]) {
      disc(x, 7, 2, deep);
      disc(x, 7, 1, edge);
      dot(x, 7, ground);
    }
  } else if (lot === 1) {
    // A forked tail and a drawn-back wing on each swift.
    disc(22, 23, 3, accent);
    for (const [x, y, k, c] of [
      [14, 20, 1, milk],
      [16, 10, -1, edge],
    ]) {
      const stroke = (a, b, d, e) => line(x + k * a, y + k * b, x + k * d, y + k * e, c);
      stroke(-4, -1, 6, 1);
      stroke(-3, 0, 4, 1);
      stroke(-3, 0, -9, 4);
      stroke(-3, -1, -10, -3);
      stroke(0, 0, -5, 6);
      stroke(1, 0, -3, 5);
      stroke(0, 0, 7, -5);
      stroke(2, 0, 6, -3);
      dot(x + 7 * k, y + k, accent);
    }
  } else if (lot === 2) {
    disc(15, 15, 11, accent);
    disc(15, 15, 10, light);
    disc(15, 15, 9, ground);
    for (let i = 0; i < 12; i++) {
      const a = (i * PI) / 6,
        x = round(9 * sin(a)),
        y = round(9 * cos(a));
      line(15, 15, 15 + x, 15 + y, milk);
      disc(15 + round(x * 0.79), 15 + round(y * 0.79), 1, 0xcf4736);
    }
    disc(15, 15, 3, deep);
    disc(15, 15, 2, edge);
    dot(15, 15, ground);
  } else {
    disc(15, 16, 11, 0x782b48);
    for (const x of [8, 15, 22]) {
      const head = x === 15 ? 25 : 21;
      line(15, 6, x, 10, 0x29928d);
      line(x, 10, x, head, light);
      for (const side of [-1, 1])
        for (let k = 0; k < 4; k++) {
          const y = head - 3 * k;
          line(x, y - 2, x + side * 2, y, k % 2 ? light : milk);
          dot(x + side * 2, y - 1, edge);
        }
    }
  }
  for (let i = 0; i < 31; i++)
    for (let j = 0; j < 31; j++) {
      const r = min(i, 30 - i, j, 30 - j);
      if (r === 0) p[j][i] = deep;
      if (r === 1) p[j][i] = edge;
      if (r === 2) p[j][i] = (i + j) % 4 === 0 ? milk : light;
    }
  return p;
}
const stories = lots.map((_, i) => hanging(i));
export function roadWeave(id, x, y, base) {
  if (id.endsWith('Band')) return rgb(selvedge(houses.indexOf(id.slice(0, -4)), cell(x, 24), cell(y, 11)));
  if (id.endsWith('Cloth')) return rgb(stories[houses.indexOf(id.slice(0, -5))][cell(y, 31)][cell(x, 31)]);
  const i = cell(x, 40),
    j = cell(y, 45);
  if (id === 'scales') {
    const h = cell(y, 18) % 9,
      k = cell(x, 56) % 8;
    if (h === 0 || k === 0) return [37, 30, 37];
    if (h === 8 || k === 1) return [116, 102, 89];
    if (h === 6 && (k === 3 || k === 6)) return [210, 152, 77];
    return shift(base, h < 3 ? -10 : 6 * (k % 3));
  }
  if (id === 'fleece')
    return shift(base, 10 * round(1.7 * cos(i * 2.2 + j * 0.26) + sin(j * 0.67 + i * 0.9)));
  if (['panel', 'facing', 'legs', 'iron'].includes(id)) {
    const light = round(1.6 * sin(i * 0.81 + j * 0.24) + cos(i * 0.53 - j * 0.54) + 0.51 * cos(j * 0.9));
    return shift(base, 6 * light + (id === 'iron' ? (j > 24 ? 17 : -7) : 0));
  }
  return base;
}
