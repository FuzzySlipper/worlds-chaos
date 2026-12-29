// Paint one sample per cell on the resting surface. The UV map
// only describes where each finished sample will be stored.
export function surfaceCells(map, mm) {
  const { count, pos, nrm } = map;
  const inv = 1000 / mm;
  const index = new Map();
  const best = [],
    distance = [],
    next = [];
  const owner = new Uint32Array(count);
  for (let i = 0; i < count; i++) {
    const p = i * 3;
    const x = pos[p] * inv,
      y = pos[p + 1] * inv,
      z = pos[p + 2] * inv;
    const a = Math.floor(x),
      b = Math.floor(y),
      c = Math.floor(z);
    // One grid all the way across the UV seams. Keep the opposing sides
    // of folded cloth and eyelids separate when they meet in a cell.
    // A 12-bit stride leaves over four metres per axis even at 1 mm.
    const key = (a * 4096 + b) * 4096 + c;
    const d = (x - a - 0.5) ** 2 + (y - b - 0.5) ** 2 + (z - c - 0.5) ** 2;
    let id = index.get(key);
    while (id !== undefined) {
      const q = best[id] * 3;
      if (nrm[p] * nrm[q] + nrm[p + 1] * nrm[q + 1] + nrm[p + 2] * nrm[q + 2] > 0) break;
      id = next[id];
    }
    if (id === undefined) {
      id = best.length;
      next.push(index.get(key));
      index.set(key, id);
      best.push(i);
      distance.push(d);
    } else if (d < distance[id]) {
      distance[id] = d;
      best[id] = i;
    }
    owner[i] = id;
  }

  // Retain Studio's spatial sort so its brush contact test visits the
  // right samples. Each material stencil has exactly this same canvas.
  const ids = new Uint32Array(count);
  for (let i = 0; i < best.length; i++) ids[best[i]] = i + 1;
  const size = best.length,
    cells = new Uint32Array(map.cells.length);
  const samples = { ...map, count: size, cells };
  for (const key of ['at', 'tri', 'wa', 'wb', 'pos', 'nrm'])
    samples[key] = new map[key].constructor((key === 'pos' || key === 'nrm' ? 3 : 1) * size);
  const slot = new Uint32Array(size);
  let k = 0;
  for (let i = 0, j = 0; i < count; i++) {
    if (!ids[i]) continue;
    while (map.cells[k] <= i) cells[k++] = j;
    slot[ids[i] - 1] = j;
    samples.at[j] = map.at[i];
    samples.tri[j] = map.tri[i];
    samples.wa[j] = map.wa[i];
    samples.wb[j] = map.wb[i];
    for (let d = 0; d < 3; d++) {
      samples.pos[3 * j + d] = pos[3 * i + d];
      samples.nrm[3 * j + d] = nrm[3 * i + d];
    }
    j++;
  }
  cells.fill(size, k);
  // When a brush starts between sample points, look up its owning cell.
  // Otherwise printed cloth would show the plain ground through the ink.
  samples.lookup = new Int32Array(map.size * map.size).fill(-1);
  for (let i = 0; i < count; i++) samples.lookup[map.at[i]] = slot[owner[i]];
  function spread(canvas) {
    const rgb = new Float32Array(count * 3),
      height = new Float32Array(count);
    for (let i = 0; i < count; i++) {
      const j = slot[owner[i]];
      for (let d = 0; d < 3; d++) rgb[i * 3 + d] = canvas.rgb[j * 3 + d];
      height[i] = canvas.height[j];
    }
    return { ...canvas, rgb, height };
  }
  return { samples, spread };
}
