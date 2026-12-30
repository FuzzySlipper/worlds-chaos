// The dye house hangs a red length with a white stepped diamond over
// the vats. Use the same count for the selvedge, headbands and sashes.
export const terraceDyes = {
  wool: '#eee0bd',
  flint: '#272330',
  pool: '#28978e',
  maize: '#ecaa3e',
  scarlet: '#b72e26',
  wine: '#732537',
  river: '#225064',
  indigo: '#232d47',
  silver: '#ded9c6',
  pewter: '#777b75',
  bark: '#834329',
  emberBand: '#922a2d',
  waterBand: '#194555',
  dayBand: '#dd9941',
  loomBand: '#652244',
  steps: '#2d2332',
  bars: '#a32729',
  checks: '#242330',
};
const pigment = (id) => [1, 3, 5].map((p) => parseInt(terraceDyes[id].slice(p, p + 2), 16));
const { wool, flint, pool, maize, scarlet, indigo, wine } = Object.fromEntries(
  ['wool', 'flint', 'pool', 'maize', 'scarlet', 'indigo', 'wine'].map((id) => [id, pigment(id)]),
);
export const woven = (id) =>
  id.endsWith('Band') || ['steps', 'bars', 'checks', 'panel', 'facing'].includes(id);
const cell = (p, n) => Math.min(n - 1, Math.max(0, Math.floor(((p - 0.8) * n) / 62.4)));
export function terraceWeave(id, x, y, base) {
  const i = cell(x, 24),
    j = cell(y, 11);
  if (id === 'panel' || id === 'facing') {
    const k = cell(y, 33);
    const shade = Math.round(1.3 * Math.sin(0.72 * i - 0.45 * k) + Math.cos(0.45 * i + 0.8 * k));
    return base.map((c) => c + 6 * shade);
  }
  if (id === 'checks') return (cell(x, 6) + cell(y, 2)) % 2 ? wool : flint;
  if (id === 'loomBand') {
    // Two interlocking weft colours. Pick out the turn every six
    // stitches, where the weaver changes direction.
    const p = i % 12;
    const edge = 2 + Math.min(p, 11 - p);
    if (j === 0 || j === 10) return flint;
    if (j === edge || j === edge + 1) return wool;
    if (j < edge) return p === 5 || p === 6 ? pool : base;
    return p === 0 || p === 11 ? scarlet : maize;
  }
  if (id === 'bars') return [flint, maize, wine, scarlet, wool, wool, wool, scarlet, wine, maize, flint][j];
  if (id === 'steps') {
    // Opposed stairs from the plaster frieze of the dye works.
    const step = Math.floor((i % 12) / 3);
    const k = i < 12 ? j : 10 - j;
    if (k === 0 || k === 10) return maize;
    if (k <= 2 + step * 2) return k + 2 > 2 + step * 2 ? wool : pool;
    return k > 4 + step * 2 ? scarlet : flint;
  }
  if (id.endsWith('Band')) {
    const d = Math.abs((i % 12) - 5.5) + Math.abs(5 - j);
    const dark = id === 'dayBand' ? wine : indigo;
    if (!j || j === 10) return dark;
    if (d < 1) return wool;
    if (d < 3) return i < 12 ? pool : scarlet;
    if (d < 4) return dark;
    if (d < 5) return i < 12 || id === 'dayBand' ? wool : maize;
    return base;
  }
  return base;
}
