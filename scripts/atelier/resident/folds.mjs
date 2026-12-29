// The lapels, button strip and pocket flaps turn out over the front of
// the waistcoat. Find the cloth directly under them in the settled fit.
// Distances are in metres. Leave the reverse of each panel alone.
function underFacing(panel, facing) {
  const reach = 0.018;
  const shade = new Float32Array(panel.count);
  for (let i = 0; i < panel.count; i++) {
    const p = 3 * i;
    let nearest = reach ** 2;
    for (let q = 0; q < facing.pos.length; q += 3) {
      const y = facing.pos[q + 1] - panel.pos[p + 1];
      if (Math.abs(y) > reach) continue;
      const x = facing.pos[q] - panel.pos[p],
        z = facing.pos[q + 2] - panel.pos[p + 2];
      const d = x * x + y * y + z * z;
      if (d < nearest && x * panel.nrm[p] + y * panel.nrm[p + 1] + z * panel.nrm[p + 2] > 0) nearest = d;
    }
    shade[i] = 0.72 * (1 - Math.sqrt(nearest) / reach);
  }
  return shade;
}

// Interpolate between dye colours in the resting garment, across UV seams.
// The lattice is several brush cells wide, so each change of colour holds
// for a group of marks. It stays on the cloth when the figure moves.
function wash(x, y, z) {
  const a = Math.floor(x),
    b = Math.floor(y),
    c = Math.floor(z);
  const pigment = (i, j, k) => {
    let h = Math.imul(a + i, 374761393) + Math.imul(b + j, 668265263) + Math.imul(c + k, 1274126177);
    h = Math.imul(h ^ (h >>> 13), 1274126177);
    return ((h ^ (h >>> 16)) >>> 0) / 2147483648 - 1;
  };
  const mix = (u, v, t) => u + (v - u) * t;
  const row = (j, k) => mix(pigment(0, j, k), pigment(1, j, k), x - a);
  const plane = (k) => mix(row(0, k), row(1, k), y - b);
  return mix(plane(0), plane(1), z - c);
}

// The linen warms towards cream, the wool towards sage. Keep more blue
// in the shadows. These are sRGB increments above and below the local dye.
// Middle is the height in metres of the neutral band on this fitting.
const linenDye = {
  middle: 1.21,
  rise: 4,
  hollow: [0.3, 0.294, 0.266],
  sun: [0.032, 0.026, 0.012],
  shade: [0.034, 0.03, 0.019],
  warm: [0.016, -0.002, -0.021],
};
const woolDye = {
  middle: 1.18,
  rise: 4,
  hollow: [0.131, 0.149, 0.104],
  sun: [0.033, 0.036, 0.019],
  shade: [0.023, 0.027, 0.012],
  warm: [0.015, 0.006, -0.021],
};
const trouserDye = {
  middle: 0.64,
  rise: 2.6,
  hollow: [0.145, 0.14, 0.11],
  sun: [0.026, 0.023, 0.018],
  shade: [0.023, 0.019, 0.01],
  warm: [0.017, -0.003, -0.014],
};

export function paintFolds(surface, relief, cells, canvas, pieces, halfSteps = false) {
  const { index, color, slot } = surface;
  const { weld, fine, broad, near, mid } = relief;
  const contact = pieces && underFacing(relief, pieces);
  const linen = slot === 'top',
    wool = slot === 'waistcoat',
    facing = surface.id.endsWith('.pieces');
  const dye = linen ? linenDye : wool ? woolDye : trouserDye;
  // The old linen shadow was mixed for a cream shirt. Keep saturated
  // blue and sage shirts from going black inside the same crease.
  const strength = linen ? Math.min(1, ((color[0] + color[1] + color[2]) / 2.13) ** 2) : 1;
  const light = linen ? [0.088, 0.078, 0.045] : [0.095, 0.101, 0.068];
  for (let i = 0; i < cells.count; i++) {
    const tri = cells.tri[i] * 3;
    const a = weld[index[tri]],
      b = weld[index[tri + 1]],
      c = weld[index[tri + 2]];
    const u = cells.wa[i],
      v = cells.wb[i];
    const sample = (field) => u * field[a] + v * field[b] + (1 - u - v) * field[c];

    // Studio reports signed curvature per metre. Linen folds more
    // tightly than wool. Paint the hollow before picking out its crest.
    const bend = (sample(fine) + sample(broad)) / (linen ? 3.1 : 2);
    const shelter = Math.max(0, 0.95 - 0.76 * sample(near) - 0.24 * sample(mid));
    const hollow = Math.max(0, -bend - 2.4) * 0.048 + shelter * (linen ? 0.94 : 0.42);
    const dark = Math.min(1, Math.max(hollow, contact ? sample(contact) : 0));
    const crest = Math.max(0, Math.min(1, (bend - 10) * 0.098)) * (facing ? 0.24 : 1);
    const depth = Math.round(dark * 5) / 5,
      lift = Math.round(crest * 3) / 3;

    // Let the material turn gradually from cool to warm beneath the
    // fold shadows. Quantise hue and value separately before adding them.
    const o = 3 * i,
      x = cells.pos[o],
      y = cells.pos[o + 1],
      z = cells.pos[o + 2];
    const ny = cells.nrm[o + 1],
      nz = cells.nrm[o + 2],
      sky = sample(relief.sky);
    // Vary warmth over roughly a handspan. The smaller fields break
    // the edges of the steps into brush marks without a repeating weave.
    const patch = wash(x * 25 + y * 4, y * 16, z * 23);
    const warmth = wash(x * 10, y * 10 + 12, z * 10);
    const brush = wash(x * 50 + z * 17, y * 30, z * 46);
    const upper = Math.min(1, Math.max(-1, (y - dye.middle) * dye.rise));
    const value = 1.45 * ny + 1.75 * (sky - 0.68) + 0.65 * (Math.abs(nz) - 0.5) + upper * 0.82;
    // Half steps give the open panels an extra wash of colour, using
    // the existing cloth grid and preserving the shadows at the seams.
    const lay = halfSteps ? wash(x * 16 + y * 5, y * 9, z * 14) : 0;
    const brightness = halfSteps
      ? value + 1.08 * patch + brush * 0.65 + lay * 0.86
      : value + 1.1 * patch + brush * 0.77;
    const hue = halfSteps
      ? warmth * 1.42 + patch * 0.65 + upper * 0.48 + 0.34 * brush + lay * 0.66
      : warmth * 1.25 + patch * 0.44 + upper * 0.48 + 0.44 * brush;
    const step = halfSteps ? 0.5 : 1;
    const tone = Math.max(-3, Math.min(3, step * Math.round(brightness / step))) * (halfSteps ? 1.1 : 1);
    const cast = step * Math.round(hue / step);
    const ramp = tone < 0 ? dye.shade : dye.sun;
    for (let d = 0; d < 3; d++) {
      const ground = color[d] + (facing ? 0.024 : 0) - dye.hollow[d] * depth * strength + light[d] * lift;
      canvas.rgb[o + d] = ground + tone * ramp[d] + cast * dye.warm[d];
    }
  }
}
