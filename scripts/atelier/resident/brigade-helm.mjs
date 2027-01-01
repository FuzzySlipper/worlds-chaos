// The same leather shell, rear peak and central comb from nine workshops.
// Metal, comb height, brim, neck curtain and the stamped plate vary.
const foundries = {
  quay: ['d6a259', '28463e', 52, 42, 82, 'diamond'],
  station: ['e3b560', '243043', 68, 32, 52, 'rails'],
  mill: ['b66d44', '71382b', 26, 52, 0, 'apple'],
  river: ['d99a51', '78312c', 37, 70, 110, 'compass'],
  star: ['edbd62', '29486e', 66, 39, 68, 'star'],
  mains: ['7aaf99', '203c34', 35, 34, 92, 'six'],
  rain: ['c98048', '8e3634', 47, 43, 54, 'steps'],
  sluice: ['adb4b4', '263742', 29, 56, 75, 'water'],
  wind: ['cd8d41', '294b65', 41, 61, 94, 'swifts'],
};
export const brigadeHats = {};
for (const [key, [metal, plate]] of Object.entries(foundries))
  for (const frame of ['m', 'f'])
    brigadeHats['fire-' + key + '-' + frame] = ['ebe6d6', 'eee9dd', '352529', metal, plate];

const { cos, sin, PI, abs, max } = Math,
  tau = 2 * PI;
const works = (id) => foundries[id.split('-')[1]];
export function badge(id, i, j, base) {
  const x = Math.round((i - 63.5) / 6),
    y = Math.round((j - 15.5) / 1.6),
    a = abs(x);
  const r = x * x + y * y;
  const mark = {
    diamond: abs(a + abs(y) - 7) <= 1 || (a < 2 && abs(y) <= 3),
    rails: (a === 4 && abs(y) < 8) || (a < 7 && abs(y) < 7 && y % 4 === 0),
    apple: (a - 2) ** 2 + (y - 2) ** 2 < 20 || (abs(x) < 1 && y < -2) || (x - 3) ** 2 + (y + 5) ** 2 <= 4,
    compass: (r > 20 && r < 36) || (abs(y) < 8 && a === 0) || (a <= 8 && y === 0),
    star: ((a <= 5 && abs(y) <= 5) || a + abs(y) <= 7) && r > 5,
    six:
      (x + 3) ** 2 + (y + 1) ** 2 <= 2 ||
      (x + 1) ** 2 + (y + 4) ** 2 <= 3 ||
      (a <= 3 && y === -6) ||
      (r <= 65 && x <= -4 && abs(y) < 4) ||
      (x * x + (y - 3) ** 2 >= 6 && x * x + (y - 3) ** 2 < 24),
    steps: (y === 5 && a <= 7) || (y === 1 && a <= 5) || (y === -3 && a < 3) || (a <= 1 && y === -6),
    water: abs(y) < 7 && a < 8 && (y + 9 + Math.round(1.2 * sin(x * 0.65))) % 4 === 0,
    swifts: a <= 7 && (y === a - 4 || y === a - 3 || y === a + 1 || y === a + 2),
  }[works(id)[5]];
  return mark || (r > 78 && r < 95) ? [255, 221, 147] : base;
}
export function brigadeHelm({ Sheet, capBand }, id, skull) {
  const [, , height, peak, fall, mark] = works(id);
  const { around, count } = capBand(skull),
    s = skull.size / 1000;
  const pieces = [],
    uv = [0.01, 0.01, 0.98, 0.98];
  function sheet(slot) {
    const p = new Sheet();
    pieces.push([p, slot]);
    return p;
  }
  const shell = sheet(0),
    band = sheet(1),
    hide = sheet(2),
    metal = sheet(3),
    shield = sheet(4);
  const mill = mark === 'apple',
    straw = mark === 'compass' || mark === 'swifts';
  const at = (a, h, r = 0, k = 1) => around(a, h / 1000, r / 1000, k);
  function dome(u, v) {
    const a = u * tau,
      arc = (v * PI) / 2;
    const p = at(a, 15 + 97 * sin(arc), 4 * cos(arc), cos(arc));
    p[1] = p[1] * cos(arc) + (skull.eyeY + 154 * s) * (1 - cos(arc));
    return [...p, 0.78 + 0.2 * sin(arc) + 0.05 * cos(8 * a)];
  }
  const crown = mill || straw || mark === 'six' || mark === 'water' ? shell : metal;
  crown.panel(count, 18, uv, dome);
  function brim(u, v, h = 0) {
    const a = u * tau,
      back = max(0, -cos(a));
    const spread = peak + back * 30 - 12 * sin(a) ** 2;
    return at(a, 1 + h - v * (12 + 36 * back ** 3) + 8 * sin(a) ** 2 * v, 3 + spread * v);
  }
  const outer = straw ? shell : hide;
  outer.panel(count, 7, uv, brim);
  // A dyed underbrim gives the brass-shell variants the same three
  // material bindings as the leather helmets.
  shell.panel(count, 6, uv, (u, v) => brim(u, v, -5), true);
  metal.panel(count, 2, uv, (u, v) => brim(u, 1, v * 7 - 6));
  metal.panel(count, 2, uv, (u, v) => brim(u, 0.91 + 0.09 * v, 1));
  band.panel(count, 4, uv, (u, v) => at(u * tau, -1 + v * 23, 6));
  for (const h of [0, 19]) metal.panel(count, 2, uv, (u, v) => at(u * tau, h + v * 4, 8));
  if (fall) {
    const flap = (u, v, lift) =>
      at(
        PI + 2.52 * (u - 0.5),
        -4 - v * fall * (0.77 + 0.23 * sin(PI * u)),
        16 + 20 * v + lift + 3 * sin(39 * u),
      );
    hide.panel(32, 10, uv, (u, v) => flap(u, v, 0));
    band.panel(32, 2, uv, (u, v) => flap(u, 0.87 + 0.1 * v, 2));
  }
  // Brass spine over the leather. The thin fin falls away astern.
  function comb(u, v, side) {
    const a = PI * u,
      profile = mark === 'steps' ? Math.round(4 * sin(a)) / 4 : sin(a);
    return [
      s * side * (9 + 3 * v),
      skull.eyeY + s * (65 + (83 + v * height) * profile),
      skull.centre[2] + s * (108 * cos(a) - 9),
    ];
  }
  for (const sign of [-1, 1]) {
    metal.panel(32, 6, uv, (u, v) => comb(u, v, sign), sign < 0);
    hide.panel(32, 2, uv, (u, v) => {
      const p = comb(u, 0.19 + v * 0.11, sign);
      p[0] += s * sign;
      return p;
    });
  }
  metal.panel(32, 3, uv, (u, v) => comb(u, 1, 2 * v - 1));
  // Front shield with a broad rolled rim. Its centre follows the brow.
  const [x, y, z] = at(0, 38, 15);
  const disk = (u, v, r, h, depth) => [
    x + r * s * sin(u * tau) * v,
    y + h * s * cos(u * tau) * v,
    z + s * (depth - 2 * v * v),
  ];
  metal.panel(28, 4, uv, (u, v) => disk(u, v, 46, 47, 1));
  shield.panel(10, 10, uv, (u, v) => [x + 76 * s * (u - 0.5), y + 76 * s * (0.5 - v), z + s * 3], true);
  for (const sign of [-1, 1]) {
    const q = at(sign * 1.36, 13, 10);
    metal.panel(12, 6, uv, (u, v) => [
      q[0] + 8 * s * sin(v * PI) * sin(u * tau),
      q[1] - s * 13 * cos(v * PI),
      q[2] + 13 * s * sin(v * PI) * cos(u * tau),
    ]);
  }
  return pieces.map(([p, slot]) => [p.part('fire helm'), slot]);
}
