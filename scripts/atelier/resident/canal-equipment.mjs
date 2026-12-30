import { liftJoint } from './ratchet.mjs';
const { PI, sin } = Math;

// A small bent tin case, with raised edges and a return on each side.
// The rail, contacts, seal and moving mail all fit the same plane.
export function equipment({ doc, notions, patch, oval, anchor }, key, x, y, z) {
  const start = notions.positions.length / 3;
  let binding = anchor(x, y, z);
  function plate(id, a, h, d, w, b, t = 2, bind = binding) {
    const X = (u) => x + a + (u - 0.5) * w,
      Y = (v) => y + h + (v - 0.5) * b,
      Z = (r) => z + d - t * r;
    patch(id, 3, 2, (u, v) => [X(u), Y(v), Z(0)], false, bind);
    if (!t) return;
    patch(id, 1, 1, (u, v) => [X(u), Y(v), Z(1)], true, bind);
    for (const edge of [0, 1]) {
      patch(id, 1, 1, (u, v) => [X(edge), Y(v), Z(u)], !edge, bind);
      patch(id, 1, 1, (u, v) => [X(u), Y(edge), Z(v)], !edge, bind);
    }
  }
  function lamp(a, h, d) {
    plate('pitch', a, h, d, 28, 19, 3);
    plate('amber', a, h, d + 2, 20, 12, 2);
    plate('lit', a - 2, h + 2, d + 3, 13, 6, 0);
  }
  if (key === 'courier') {
    // The letter clears the jaws for a moment before the seal drops
    // into the sight window. It stays latched when the carrier walks.
    const { fixed, move } = liftJoint(doc, 'Letter', 'spine_03', x, y, z, function* (clip) {
      if (clip.getName() !== 'Standing-Idle') return;
      for (let i = 0; i <= 160; i++) {
        const time = i / 20;
        const t = time % 4;
        const rise =
          t < 0.65 || t >= 3.35 ? 0 : t < 1.5 ? (t - 0.65) / 0.85 : t > 2.5 ? (3.35 - t) / 0.85 : 1;
        yield [
          time,
          138 * rise * rise * (3 - 2 * rise) + (t >= 1.5 && t <= 2.5 ? 4 * sin((t - 1.5) * PI) : 0),
        ];
      }
    });
    binding = fixed;
    plate('leather', 0, 0, 2, 219, 125, 30);
    plate('pitch', 0, 3, 9, 200, 106, 8);
    for (const side of [-1, 1]) {
      plate('enamel', side * 91, 0, 33, 21, 111, 28);
      plate('nickel', side * 78, 0, 32, 6, 91, 20);
      oval('brass', x + side * 91, y + 40, z + 35, 5, 5, 3, fixed);
    }
    plate('paper', 0, 19, 21, 142, 78, 8, move);
    for (const side of [-1, 1])
      patch('crease', 5, 1, (u, v) => [x + side * 70 * u, y + 16 + 40 * u + v * 5, z + 22], side < 0, move);
    oval('wax', x, y + 18, z + 25, 17, 17, 5, move);
    oval('lacquer', x, y + 18, z + 29, 11, 11, 3, move);
    plate('enamel', 0, -31, 37, 193, 55, 10);
    plate('pitch', 0, -7, 39, 153, 5, 3);
    lamp(0, -32, 41);
    for (const side of [-1, 1])
      for (let i = 0; i < 3; i++) plate('pitch', side * 56, -42 + i * 9, 39, 39, 4, 1);
    // Keep the letter and both sides of its slot aligned as the coat fills out.
    notions.rigidDial = { start, count: notions.positions.length / 3 - start };
  } else if (key === 'gauge' || key === 'wire') {
    const signal = key === 'wire';
    plate('leather', 0, 0, 3, 98, 134, 20);
    plate('pitch', 0, 2, 13, 82, 119, 11);
    plate('enamel', 0, 3, 18, 72, 107, 6);
    if (signal) {
      for (const side of [-1, 1]) {
        plate('porcelain', side * 18, 61, 13, 13, 18, 12);
        plate('brass', side * 18, 80, 10, 6, 29, 6);
      }
      for (let j = 0; j < 4; j++) plate('pitch', 0, j * 11 + 3, 20, 48, 5);
      lamp(0, -25, 22);
    } else {
      plate('pitch', -10, 0, 21, 20, 85);
      plate('level', -10, -13, 23, 13, 53);
      plate('lit', -10, 13, 24, 13, 4);
      for (let i = 0; i <= 6; i++) plate('brass', 17, 12 * i - 36, 21, i % 2 ? 10 : 18, 4);
    }
    oval('nickel', x, y - 55, z + 13, 11, 7, 7, binding);
  } else if (key === 'locksmith' || key === 'tinner') {
    plate('leather', 0, -48, 4, 121, 118, 21);
    // Two open spanners or one pair of brazing tongs in a retaining loop.
    for (const side of [-1, 1]) {
      const a = side * 23,
        head = key === 'locksmith' ? side * 12 : 1;
      plate('steel', a, head, 9, 13, 165, 8);
      plate('nickel', a - 3, head, 11, 5, 160, 2);
      for (const edge of [-1, 1]) {
        plate('steel', a + edge * 11, head + 84, 9, 8, 28, 8);
        plate('nickel', a + edge * 11, head + 97, 11, 8, 6);
      }
      plate('steel', a, head + 74, 11, 24, 11);
    }
    plate('hide', 0, -12, 17, 116, 36, 5);
    for (const a of [-45, 45]) oval('brass', x + a, y - 12, z + 18, 5, 5, 4, binding);
  } else if (key === 'shuttle') {
    // A pale wooden shuttle and the dark bobbin inside the cutout.
    for (const side of [-1, 1]) {
      const a = side * 28;
      oval('elm', x + a, y - 19, z + 9, 22, 94, 13, binding);
      oval('ink', x + a, y - 16, z + 19, 12, 47, 5, binding);
      oval(side > 0 ? 'porcelain' : 'lacquer', x + a, y - 16, z + 23, 8, 37, 6, binding);
    }
    plate('hide', 0, -29, 34, 107, 29, 6);
    for (const a of [-43, 43]) oval('brass', x + a, y - 29, z + 35, 5, 5, 4, binding);
  } else if (key === 'sorter' || key === 'redseal') {
    plate('leather', 0, -27, 8, 76, 86, 13);
    oval('wax', x, y + 20, z + 9, 22, 16, 16, binding);
    oval('lacquer', x, y + 40, z + 9, 14, 23, 15, binding);
    plate('brass', 0, 13, 24, 47, 7, 8);
    plate('hide', 0, -5, 27, 80, 28, 5);
  } else if (key === 'quilted' || key === 'lock-rifle') {
    plate('pitch', 0, -30, 10, 96, 138, 42);
    plate('leather', 0, -31, 13, 86, 126, 6);
    plate('hide', 0, 6, 24, 91, 62, 17);
    plate('leather', 0, -31, 27, 20, 36, 6);
    oval('brass', x, y - 40, z + 29, 5, 5, 4, binding);
  }
}
