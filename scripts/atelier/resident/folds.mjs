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

// The glove and sleeve use broad planes with a few broken changes of
// value. Keep the dye unbroken between folds. The room supplies the light.
export function paintFolds(surface, relief, cells, canvas, pieces) {
  const { index, color, slot } = surface;
  const { weld, fine, broad, near, mid } = relief;
  const contact = pieces && underFacing(relief, pieces);
  const linen = slot === 'top',
    facing = surface.id.endsWith('.pieces');
  const shadow = linen
    ? [0.3, 0.294, 0.266]
    : slot === 'waistcoat'
      ? [0.131, 0.149, 0.104]
      : [0.145, 0.14, 0.11];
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
    for (let d = 0; d < 3; d++) {
      canvas.rgb[3 * i + d] = color[d] + (facing ? 0.024 : 0) - shadow[d] * depth + light[d] * lift;
    }
  }
}
