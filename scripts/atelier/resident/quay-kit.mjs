// Tools at rest. The cast can change build or coat without changing the job.
// The belt and its load move together, clear of the wrist on a stride.
export function dockKit(key, { throat, waist, face, anchor, patch, tape, oval }) {
  const { cos, sin, PI, max, abs } = Math;
  const belt = anchor(0, waist, face(0, waist)),
    chest = anchor(0, waist + 142, face(0, waist + 142));
  function block(mat, x, y, z, w, h, d, bind = belt) {
    const flat = (x0, y0, z0, a, b, c) =>
      patch(
        mat,
        1,
        1,
        (u, v) => [x0 + w * (u - 0.5) * a, y0 + h * (v - 0.5) * b, z0 + d * ((a ? v : u) - 0.5) * c],
        false,
        bind,
      );
    for (const s of [-1, 1]) {
      flat(x, y, z + (s * d) / 2, 1, 1, 0);
      flat(x + (s * w) / 2, y, z, 0, 1, 1);
      flat(x, y + (s * h) / 2, z, 1, 0, 1);
    }
  }
  function ring(mat, x, y, z, w, h, r) {
    patch(
      mat,
      28,
      6,
      (u, v) => {
        const a = 2 * PI * u,
          b = 2 * PI * v;
        return [x + (w + r * cos(b)) * sin(a), y + (h + r * cos(b)) * cos(a), z + r * sin(b)];
      },
      false,
      belt,
    );
  }
  const z = face(100, waist) + 50;
  if (key === 'quay-sentry') {
    // One iron gate key and its smaller brass wicket key.
    block('leather', 104, waist - 6, z, 34, 78, 12);
    oval('gold', 104, waist + 9, z + 9, 7, 7, 3, belt);
    ring('brass', 105, waist - 49, z + 8, 28, 27, 5);
    for (const [x, h, id] of [
      [88, 103, 'ink'],
      [120, 75, 'gold'],
    ]) {
      const y = waist - 81;
      ring(id, x, y, z + 12, 13, 16, 5);
      block(id, x, y - h / 2 - 11, z + 12, 11, h, 11);
      block(id, x + 10, y - h + 1, z + 13, 23, 18, 10);
    }
    return;
  }
  if (key === 'passage') {
    for (const side of [-1, 1]) {
      tape('facing', [side * 65, throat - 40], [side * 62, waist + 36], 16, 18, face);
      for (let i = 0; i < 4; i++) {
        const y = throat - 78 - i * 54;
        oval('brass', side * 67, y, face(side * 67, y) + 32, 8, 8, 6, chest);
      }
    }
    // Punched corners separate the ivory and red ticket books.
    block('leather', -93, waist - 43, z + 4, 140, 95, 40);
    for (let i = 0; i < 2; i++) {
      const x = -127 + i * 67;
      block(i ? 'seal' : 'linen', x, waist - 1, z, 61, 92, 13);
      block('ink', x, waist + 24, z + 9, 42, 6, 3);
    }
    block('brass', -93, waist - 36, z + 28, 23, 26, 6);
    return;
  }
  if (key === 'ferryman' || key === 'wharf' || key === 'hauler') {
    const ferry = key === 'ferryman';
    const depth = (x, y) => face(x, y) + 14;
    tape(ferry ? 'strait' : 'leather', [-116, throat - 6], [114, waist + 19], ferry ? 50 : 68, 8, depth);
    tape('facing', [-134, throat - 13], [96, waist + 12], 10, 14, depth);
    if (!ferry) {
      // Doubled hide over the shoulder taking the weight of a bale.
      for (let i = 0; i < 3; i++) {
        const y = throat - 48 - i * 34;
        tape(i === 1 ? 'weave' : 'leather', [-165, y], [-36, y - 40], 41, 29, depth);
      }
    }
    for (let k = 0; k < 4; k++)
      ring(k % 2 ? 'lamb' : 'linen', 94, waist - 94, z + 26 + k * 4, 44 - 5 * k, 85 - 5 * k, 5);
    block('leather', 94, waist - 27, z + 46, 33, 111, 11);
    oval('brass', 94, waist, z + 54, 7, 7, 4, belt);
    if (ferry) {
      block('brass', -78, waist - 23, z, 25, 128, 22);
      ring('brass', -78, waist - 103, z, 16, 21, 5);
    }
    return;
  }
  const sample = key === 'samples',
    wax = key === 'tallow',
    loft = key === 'sailcloth';
  const cloth = sample ? 'strait' : wax ? 'smoke' : loft ? 'linen' : 'leather';
  const base = waist + 202;
  const apron = (x, y) => max(face(x, y) + 18, 187 + 38 * max(0, (waist - y) / 210) - 0.00091 * x * x);
  for (const side of [-1, 1])
    tape('leather', [side * 112, throat - 4], [side * 88, base - 15], 32, 20, face);
  patch(cloth, 24, 36, (u, v) => {
    const x = (u - 0.5) * (381 - v * 174),
      y = base - (1 - v) * 409;
    return [x, y, apron(x, y) + 3 * sin(27 * u + v)];
  });
  tape('facing', [-115, base - 12], [115, base - 12], 19, 9, apron);
  tape('leather', [-164, waist], [164, waist], 43, 14, apron);
  const front = apron(0, waist) + 42;
  if (wax) {
    for (let i = -2; i <= 2; i++) {
      const x = i * 28;
      block('linen', x, waist, front, 21, 162 - i * 7, 21);
      block('ink', x, waist + 82 - i * 3.5, front, 4, 16, 4);
    }
  } else if (sample) {
    for (let i = 0; i < 5; i++)
      block(
        ['seal', 'linen', 'enamel', 'brass', 'weave'][i],
        -96 + i * 43,
        waist - 46 + i * 9,
        front + i * 2,
        54,
        102,
        7,
      );
  } else if (loft) {
    for (const x of [-30, 0, 30]) block('snow', x, waist + 22, front, 9, 165, 8);
    ring('brass', -62, waist + 34, front, 18, 26, 5);
    ring('brass', -103, waist + 34, front, 18, 26, 5);
  } else {
    block('lamb', -58, waist + 14, front, 22, 196, 22);
    block('ink', -58, waist + 86, front, 108, 54, 46);
    block('smoke', 62, waist + 25, front, 32, 186, 23);
    block('brass', 62, waist + 86, front, 44, 20, 26);
  }
  if (!sample) block(cloth, 0, waist - 56, front + 26, 255, 98, 13);
}
