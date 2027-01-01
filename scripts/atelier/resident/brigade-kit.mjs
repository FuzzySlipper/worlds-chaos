// Shared pump company equipment. All measurements in mm on the bind frame.
const { PI, cos, sin } = Math,
  turn = PI * 2;
export function topBoot({ patch }) {
  return (wrap, bind) => {
    patch('pitch', 32, 16, (u, v) => wrap(u, v, 2), false, bind);
    patch('leather', 32, 4, (u, v) => wrap(u, 0.81 + 0.19 * v, 6), false, bind);
    for (const y of [0.11, 0.81, 0.96])
      patch('hide', 32, 2, (u, v) => wrap(u, y + 0.038 * v, 8), false, bind);
  };
}

export function pumpKit({ throat, patch, button, oval, tape, anchor }, waist, face, depthAt) {
  const yoke = throat - 71;
  // A double storm front, brass buttons and a turned wool collar.
  tape('facing', [-67, waist + 38], [-98, yoke], 10, 10, face);
  tape('facing', [-98, yoke], [0, throat - 20], 10, 12, face);
  for (const side of [-1, 1]) {
    for (let i = 0; i < 5; i++) {
      const x = side * (86 - i * 7),
        y = yoke - 16 - (i * (yoke - waist - 70)) / 4;
      button(x, y, face(x, y) + 15, 10);
    }
    for (const y of [waist - 86, waist - 94])
      tape('panel', [side * 49, y], [side * 145, y + 25], 16, 16, face);
  }
  // Lay-flat riveted hose. The rolled edge and the canvas follow the
  // same thoracic joint so the brass coupling stays round on a stride.
  const cy = waist + 162,
    cz = depthAt(0, cy, true) - 62;
  const pin = anchor(0, cy, cz);
  const point = (u, r, z) => [r * cos(turn * u), cy + r * sin(turn * u), cz + z];
  patch('hide', 64, 3, (u, v) => point(u, 146, -39 + 90 * v), false, pin);
  patch('pitch', 64, 2, (u, v) => point(u, v * 147, -38), true, pin);
  // Wind a continuous length. The outside end straightens and opens
  // from folded canvas into a circular brass union at the shoulder.
  const turns = 6,
    radius = (u) => 24 + turns * 18 * u;
  patch(
    'reed',
    64 * turns,
    5,
    (u, v) => point(u * turns, radius(u) + 16 * v, -40 - 4 * sin(PI * v)),
    true,
    pin,
  );
  patch('linen', 64 * turns, 2, (u, v) => point(u * turns, radius(u) + 6 + 5 * v, -44), true, pin);
  patch(
    'reed',
    24,
    9,
    (u, v) => [140 + (10 + 17 * v) * cos(turn * u), cy + v * 91, cz + (44 - 17 * v) * sin(turn * u)],
    false,
    pin,
  );
  const pipeRows = [
    [81, 29],
    [89, 36],
    [98, 36],
    [100, 30],
    [130, 30],
    [132, 37],
    [146, 37],
    [146, 24],
    [117, 24],
  ];
  patch(
    'brass',
    20,
    pipeRows.length - 1,
    (u, v) => {
      const [h, r] = pipeRows[Math.round(v * (pipeRows.length - 1))];
      return [140 + r * cos(turn * u), cy + h, cz + r * sin(turn * u)];
    },
    false,
    pin,
  );
  oval('pitch', 140, cy + 124, cz, 25, 4, 25, pin);
  for (const h of [91, 137])
    patch(
      'gold',
      20,
      1,
      (u, v) => [140 + 38 * cos(turn * u), cy + h + 3 * v, cz + 38 * sin(turn * u)],
      false,
      pin,
    );
  for (const a of [0.25, 0.59, 0.91]) {
    patch('pitch', 5, 6, (u, v) => point(a + (u - 0.5) * 0.039, 16 + 142 * v, -46), false, pin);
    patch(
      'leather',
      6,
      6,
      (u, v) => point(a + (u - 0.5) * 0.038, 158 - (v - 0.5) ** 2 * 9, -46 + 92 * v),
      false,
      pin,
    );
    oval('brass', ...point(a, 125, -49), 7, 7, 4, pin);
  }
  // A length of braided rescue line at one hip.
  const x = 114,
    y = waist - 88,
    z = face(x, y) + 52,
    hip = anchor(x, waist, z);
  for (let k = 0; k < 4; k++) {
    patch(
      k % 2 ? 'paper' : 'reed',
      36,
      6,
      (u, v) => {
        const a = u * turn,
          b = v * turn,
          r = 40 + k * 8 + 5 * cos(b);
        return [x + r * sin(a), y + (r + 38) * cos(a), z + 5 * sin(b) + k * 2];
      },
      false,
      hip,
    );
  }
  patch(
    'leather',
    3,
    6,
    (u, v) => [x + 27 * (u - 0.5), waist + 32 - 86 * v, z + 18 - 7 * cos(PI * v)],
    false,
    hip,
  );
  oval('brass', x, waist - 28, z + 23, 7, 7, 4, hip);
  // A short, hollow branch pipe rides in a second loop.
  const pipe = face(-104, y) + 56;
  const rows = [
    [-128, 15],
    [-125, 21],
    [-109, 21],
    [-106, 15],
    [1, 31],
    [21, 32],
    [24, 42],
    [48, 42],
    [51, 34],
    [57, 34],
    [57, 24],
    [26, 21],
  ];
  patch(
    'brass',
    24,
    rows.length - 1,
    (u, v) => {
      const [h, r] = rows[Math.round(v * (rows.length - 1))];
      return [-110 + h * 0.22 + r * sin(turn * u), waist + h, pipe + r * cos(turn * u)];
    },
    false,
    hip,
  );
  oval('pitch', -100, waist + 39, pipe, 22, 3, 22, hip);
  patch(
    'leather',
    24,
    3,
    (u, v) => [-115 + 34 * sin(turn * u), waist - 42 + 36 * v, pipe + 34 * cos(turn * u)],
    false,
    hip,
  );
  oval('gold', -115, waist - 25, pipe + 35, 7, 7, 4, hip);
  for (const x of [-117, 117])
    for (const h of [156, 180]) tape('brass', [x - 21, waist + h], [x + 21, waist + h], 7, 26, face);
}
