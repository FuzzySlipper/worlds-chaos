// The four dark corners belong to the ground. A second, stepped square
// through the first makes the eight-pointed star above the meridian arch.
export const star = [
  '....a....',
  '.a..a..a.',
  '..aiiia..',
  '..iippi..',
  'aaiipiiaa',
  '..ippii..',
  '..aiiia..',
  '.a..a..a.',
  '....a....',
];
export const hoursDyes = {
  lapis: '#283b67',
  pool: '#249496',
  ruby: '#8d334c',
  bronze: '#835131',
  blueSteel: '#53627a',
  garnet: '#632536',
  onyx: '#17253c',
  cobaltBand: '#222e58',
  gardenBand: '#235756',
  emberBand: '#652338',
  tablet: '#d5ab67',
  celestial: '#192444',
  sandal: '#a5663b',
};
const gold = [224, 168, 76],
  light = [255, 224, 147],
  teal = [59, 168, 169],
  coal = [37, 33, 52];
export function courtWeave(id, x, y, base) {
  // Leave the carrier at the existing atlas resolution. Lay down whole
  // stitches, including relief and shadow. The 2% gutter belongs to the edge.
  const cell = (t, n) => Math.max(0, Math.min(n - 1, Math.floor(((t - 0.8) * n) / 62.4)));
  const i = cell(x, 27),
    j = cell(y, 9);
  if (id.endsWith('Band')) {
    const d = Math.abs(i - 13);
    const c = star[j][d - 2];
    if (c === 'a') return [196, 141, 72];
    if (c === 'p') return light;
    if (c === 'i') return id === 'emberBand' ? [202, 92, 69] : teal;
    if (j === 0 || j === 8) return [145, 100, 49];
    if (d === 0 && j === 4) return gold;
    return base;
  }
  if (id === 'panel' || id === 'facing') {
    const a = cell(x, 28),
      b = cell(y, 31);
    const light = Math.round(1.6 * Math.sin(0.8 * a + 0.19 * b) + Math.cos(0.72 * b - 0.36 * a));
    return base.map((c) => c + 6 * light);
  }
  if (id === 'tablet') {
    const v = cell(y, 7);
    if (v === 0 || v === 6) return coal;
    if (v === 1 || v === 5) return gold;
    return (i + v) % 3 === 0 ? light : [112, 64, 37];
  }
  return base;
}
