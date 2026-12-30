import { ratchet } from './ratchet.mjs';
const turn = 2 * Math.PI;
export function dial(doc, { oval, patch, notions }, x, y, z) {
  const start = notions.positions.length / 3;
  const { fixed, move } = ratchet(doc, 'Hour hand', 16, x, y, z);
  function ring(p, r, width, lift, bind = fixed) {
    patch(
      p,
      32,
      3,
      (u, v) => [
        x + (r + v * width) * Math.cos(turn * u),
        y + (r + v * width) * Math.sin(turn * u),
        z + lift + Math.sin(Math.PI * v) * 2,
      ],
      true,
      bind,
    );
  }
  oval('bronze', x, y, z, 65, 65, 12, fixed);
  oval('celestial', x, y, z + 5, 59, 59, 11, fixed);
  ring('gold', 56, 7, 14);
  ring('pool', 34, 5, 18);
  for (let n = 0; n < 8; n++) {
    const a = (n * turn) / 8;
    oval(n % 2 ? 'brass' : 'linen', x + 49 * Math.sin(a), y + 49 * Math.cos(a), z + 17, 4.5, 4.5, 3, fixed);
  }
  // A bright planet and a smaller counterweight travel together.
  patch('brass', 3, 5, (u, v) => [x + (u - 0.5) * 9, y - 22 + v * 68, z + 25], false, move);
  oval('brass', x, y + 43, z + 27, 12, 12, 5, move);
  oval('pool', x, y + 43, z + 31, 8, 8, 5, move);
  oval('ruby', x, y - 22, z + 26, 8, 8, 5, move);
  oval('gold', x, y, z + 28, 10, 10, 6, move);
  // The bezel and pointer share one pivot. A larger chest can push
  // them forward, but may never bend the plate or move the pointer off axis.
  notions.rigidDial = { start, count: notions.positions.length / 3 - start };
}
