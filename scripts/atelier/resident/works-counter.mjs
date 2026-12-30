// Share one set of enamel dies between the six departments and
// the inspector's little counter. Each step is about 6 mm.
import { ratchet } from './ratchet.mjs';
const dies = ['75557', '26227', '71747', '71717', '55711', '74717', '74757', '71111', '75757', '75717'];
// Use the same short horizontal runs for both flat and moving pieces.
// Up on the plate is +Y. The counter's wheel turns clockwise.
function number(patch, value, x, y, z, step, bind, angle = 0, colour = 'pitch') {
  const c = Math.cos(angle),
    s = Math.sin(angle);
  for (const [j, row] of [...dies[value]].entries()) {
    for (let i = 0; i < 3; i++) {
      if (!(row & (4 >> i))) continue;
      const left = i;
      while (i < 2 && row & (2 >> i)) i++;
      patch(
        colour,
        1,
        1,
        (u, v) => {
          const a = step * (left + (i + 1 - left) * u - 1.5),
            b = step * (1.5 - j + v);
          return [x + c * a - s * b, y + s * a + c * b, z];
        },
        false,
        bind,
      );
    }
  }
}
function rectangle(patch, p, x, y, z, w, h, bind) {
  patch(p, 3, 2, (u, v) => [x + (u - 0.5) * w, y + (v - 0.5) * h, z], false, bind);
}
export function plate({ patch, anchor, oval }, serial, x, y, z) {
  const fixed = anchor(x, y, z),
    rect = (p, w, h, d) => rectangle(patch, p, x, y, z + d, w, h, fixed);
  rect('pitch', 65, 43, 0);
  rect('worn', 62, 40, 2);
  rect('enamel', 57, 36, 4);
  number(patch, serial, x + 7, y, z + 6, 5.5, fixed, 0, 'porcelain');
  rectangle(patch, 'pitch', x - 17, y, z + 6, 12, 26, fixed);
  rectangle(patch, 'contact', x - 17, y, z + 8, 7, 19, fixed);
  oval('tin', x + 24, y, z + 6, 2, 2, 2, fixed);
}

// A shift of ten strokes. The last digit is printed ten times around
// a wheel under the faceplate. Only the top of the wheel shows through.
export function counter({ doc, notions, oval, patch }, x, y, z) {
  const start = notions.positions.length / 3;
  const { fixed, move } = ratchet(doc, 'Stroke wheel', 10, x + 22, y, z);
  const rect = (p, a, b, w, h, d) => rectangle(patch, p, x + a, y + b, z + d, w, h, fixed);
  rect('pitch', 0, 0, 190, 160, -21);
  // Bent lip between the front and back of the casing.
  for (const side of [-1, 1]) {
    patch(
      'iron',
      4,
      8,
      (u, v) => [x + side * (95 - 2 * u), y + (v - 0.5) * (160 - 4 * u), z - 21 + 35 * u],
      side > 0,
      fixed,
    );
    patch(
      'iron',
      8,
      4,
      (u, v) => [x + (u - 0.5) * (190 - 4 * v), y + side * (80 - 2 * v), z - 21 + 35 * v],
      side > 0,
      fixed,
    );
  }
  rect('porcelain', 0, 0, 179, 146, 9);
  for (let i = 0; i < 10; i++) {
    const a = (i * Math.PI) / 5;
    number(patch, i, x + 22 - 48 * Math.sin(a), y + 48 * Math.cos(a), z + 11, 6, move, a);
  }
  // Blackened iron hides the edges of the wheel as it clicks into place.
  rect('iron', 0, 72, 186, 12, 14);
  rect('iron', 0, -25, 186, 106, 14);
  rect('iron', -43, 47, 100, 38, 14);
  rect('iron', 65, 47, 56, 38, 14);
  rect('porcelain', -27, 47, 59, 38, 15);
  number(patch, 0, x - 41, y + 47, z + 17, 6, fixed);
  number(patch, 4, x - 13, y + 47, z + 17, 6, fixed);
  for (const side of [-1, 1]) {
    for (const h of [-65, 64]) oval('worn', x + side * 80, y + h, z + 15, 4, 4, 3, fixed);
    rect('worn', side * 61, 48, 5, 35, 16);
  }
  rect('pitch', 0, -17, 124, 43, 16);
  rect('oxide', 0, -17, 113, 32, 17);
  rect('worn', 0, -39, 107, 6, 18);
  for (const u of [-1, 0, 1]) rect(u === 0 ? 'porcelain' : 'pitch', u * 27, -16, 10, 19, 20);
  notions.rigidDial = { start, count: notions.positions.length / 3 - start };
}
