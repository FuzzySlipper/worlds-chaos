import sharp from 'sharp';

const { abs, min, max, round, floor } = Math;
const size = 1024;

// Millimetres in each Parahuman fitting. Half pupil spacing, eye height
// and depth, tip of the nose, meeting of the lips, chin, arch of the brow.
// Keep tiny differences in the transfer on a long or a short face.
export const forms = {
  alder: [32, 1621, 87, 1575, 1545, 1501, 14],
  ash: [33, 1630, 93, 1584, 1549, 1506, 16],
  birch: [35, 1629, 91, 1590, 1552, 1504, 17],
  elm: [32, 1611, 82, 1579, 1540, 1494, 13],
  oak: [31, 1613, 84, 1575, 1538, 1493, 15],
  yew: [33, 1624, 95, 1586, 1553, 1510, 17],
  lilac: [29, 1488, 72, 1455, 1422, 1384, 17],
  plum: [31, 1494, 83, 1456, 1423, 1383, 15],
  quince: [30, 1491, 83, 1455, 1425, 1387, 16],
  rose: [30, 1491, 84, 1458, 1422, 1387, 19],
  rue: [32, 1492, 81, 1455, 1425, 1386, 16],
  sorrel: [30, 1489, 80, 1452, 1417, 1382, 18],
};

// Rasterise the actual bind triangles into their existing UV islands.
// The local millimetre grid continues over UV cuts and blinks with the lid.
export function chart(doc, paint, closed = false, material = 'figure') {
  const pixels = new Uint8Array(size * size);
  for (const mesh of doc.getRoot().listMeshes())
    for (const p of mesh.listPrimitives()) {
      if (p.getMaterial().getName() !== material) continue;
      const get = (k) => p.getAttribute(k).getArray();
      const pos = get('POSITION').slice(),
        n = get('NORMAL'),
        uv = get('TEXCOORD_0');
      if (closed && mesh.getName() === 'face')
        for (const name of ['blink_L', 'blink_R']) {
          const delta = p
            .listTargets()
            [mesh.getExtras().targetNames.indexOf(name)].getAttribute('POSITION')
            .getArray();
          for (let i = 0; i < pos.length; i++) pos[i] += delta[i];
        }
      const idx = p.getIndices().getArray();
      for (let i = 0; i < idx.length; i += 3) {
        const a = idx[i],
          b = idx[i + 1],
          c = idx[i + 2];
        const X = (k) => uv[k * 2] * size - 0.5,
          Y = (k) => uv[k * 2 + 1] * size - 0.5;
        const ax = X(a),
          ay = Y(a),
          bx = X(b) - ax,
          by = Y(b) - ay,
          cx = X(c) - ax,
          cy = Y(c) - ay;
        const det = bx * cy - cx * by;
        if (abs(det) < 0.0001) continue;
        const x0 = Math.ceil(ax + min(0, bx, cx)),
          x1 = floor(ax + max(0, bx, cx));
        const y0 = Math.ceil(ay + min(0, by, cy)),
          y1 = floor(ay + max(0, by, cy));
        for (let y = y0; y <= y1; y++)
          for (let x = x0; x <= x1; x++) {
            const j = ((x - ax) * cy - (y - ay) * cx) / det,
              k = ((y - ay) * bx - (x - ax) * by) / det;
            if (j < 0 || k < 0 || j + k > 1) continue;
            const sample = (array, l) =>
              array[3 * a + l] * (1 - j - k) + array[3 * b + l] * j + array[3 * c + l] * k;
            const grid = (v) => round(sample(pos, v) * 500) * 2;
            pixels[y * size + x] =
              1 + paint(grid(0), grid(1), grid(2), sample(n, 0), sample(n, 1), sample(n, 2));
          }
      }
    }
  for (let pass = 0; pass < 3; pass++) {
    const prev = pixels.slice();
    for (let i = 0; i < prev.length; i++)
      if (!prev[i]) pixels[i] = prev[i - 1] || prev[i + 1] || prev[i - size] || prev[i + size] || 0;
  }
  return pixels;
}

export async function writePaint(cells, colours, file) {
  const buf = Buffer.alloc(size * size * 3);
  for (let i = 0; i < cells.length; i++) {
    const col = colours[(cells[i] || 10) - 1];
    buf[i * 3] = col[0];
    buf[i * 3 + 1] = col[1];
    buf[i * 3 + 2] = col[2];
  }
  await sharp(buf, { raw: { channels: 3, width: size, height: size } })
    .png({ palette: true, dither: 0, effort: 2 })
    .toFile(file);
}
