// Paint on the articulated surfaces in bind space. A stroke keeps its
// position in a pose. No gradient, noise or tint is added at screen size.
import { Vector3 } from 'three';
import sharp from 'sharp';
const { min, max, round, abs, sin, cos, PI, sqrt, floor } = Math;
const clamp = (t) => min(1, max(0, t));
const dot = (a, b) => a.dot(b);
const diff = (a, b) => a.clone().sub(b);
const cross = (a, b) => new Vector3().crossVectors(a, b);

function surface(parts) {
  const vertices = [],
    triangles = [];
  for (const { kind, verts, index, id, bone } of parts) {
    const points = verts.map((p) => ({ p, bone, n: new Vector3(), light: 0, total: 0 }));
    vertices.push(...points);
    for (let i = 0; i < index.length; i += 3) {
      const a = points[index[i]],
        b = points[index[i + 1]],
        c = points[index[i + 2]];
      const area = cross(diff(b.p, a.p), diff(c.p, a.p));
      if (area.lengthSq() < 1e-6) continue;
      for (const v of [a, b, c]) v.n.add(area);
      triangles.push({ a, b, c, normal: area.normalize(), kind, id });
    }
  }
  for (const v of vertices) v.n.normalize();
  return { vertices, triangles };
}

// Depth samples from the whole sphere put dark, cool values between
// teeth, inside the orbits and under the arch of the cheekbone.
function occlusion({ vertices, triangles }) {
  const size = 512,
    depth = new Float32Array(size * size),
    views = 84;
  const centre = vertices.reduce((p, v) => p.add(v.p), new Vector3()).multiplyScalar(1 / vertices.length);
  const scale = (size / 2 - 6) / max(...vertices.map((v) => v.p.distanceTo(centre)));
  for (let i = 0; i < views; i++) {
    const y = ((i + 0.5) * 2) / views - 1,
      r = sqrt(1 - y * y),
      angle = i * PI * (3 - sqrt(5));
    const w = new Vector3(r * cos(angle), y, r * sin(angle)),
      u = cross(w, new Vector3(0, 1, 0)).normalize(),
      v = cross(w, u);
    depth.fill(-1e5);
    const cx = size / 2 - dot(centre, u) * scale,
      cy = size / 2 - dot(centre, v) * scale;
    for (const a of vertices) {
      a.u = dot(a.p, u) * scale + cx;
      a.v = dot(a.p, v) * scale + cy;
      a.z = dot(a.p, w);
    }
    for (const { a, b, c } of triangles) {
      const bx = b.u - a.u,
        by = b.v - a.v,
        cx = c.u - a.u,
        cy = c.v - a.v,
        d = bx * cy - by * cx;
      if (d < 0.001) continue;
      const x0 = Math.ceil(min(a.u, b.u, c.u)),
        x1 = max(a.u, b.u, c.u);
      const y0 = Math.ceil(min(a.v, b.v, c.v)),
        y1 = max(a.v, b.v, c.v);
      for (let py = y0; py <= y1; py++)
        for (let px = x0; px <= x1; px++) {
          const p = (px - a.u) * cy - (py - a.v) * cx,
            q = bx * (py - a.v) - by * (px - a.u);
          if (p < 0 || q < 0 || p + q > d) continue;
          const t = py * size + px;
          depth[t] = max(depth[t], a.z + (p * (b.z - a.z) + q * (c.z - a.z)) / d);
        }
    }
    for (const a of vertices) {
      const weight = max(0, dot(w, a.n)) * (1 + 0.45 * w.y);
      a.total += weight;
      if (depth[round(a.v) * size + round(a.u)] < a.z + 1.1) a.light += weight;
    }
  }
  for (const a of vertices) a.light /= a.total || 1;
}

// The deep values share the iron and green of the works. Keep the
// warmest paint to the thin bone at the edges and the tooth enamel.
const ramp = [
  [26, 27, 33],
  [37, 39, 41],
  [52, 55, 52],
  [70, 70, 61],
  [88, 84, 68],
  [104, 94, 73],
  [126, 109, 81],
  [149, 132, 98],
  [172, 157, 121],
  [194, 179, 143],
  [214, 202, 166],
  [229, 218, 188],
  [238, 230, 203],
];
function pigment(t, p, n, light) {
  const [x, y, z] = p.map(round);
  const tooth = t.kind === 'lower' || t.kind === 'upper';
  const warm =
    sin(x * 0.091 + y * 0.071 + z * 0.027) +
    0.72 * cos(y * 0.146 - z * 0.113) +
    0.6 * sin(0.245 * x - 0.122 * z);
  const mark = sin(0.56 * x + 0.22 * y - 0.33 * z) + 0.65 * cos(0.34 * x - 0.45 * z + 0.53 * y);
  let value = light * 0.71 + 0.065 + n.y * 0.12 + n.z * 0.018 + warm * 0.041 + mark * 0.034;
  if (tooth) {
    const root = t.kind === 'lower' ? 1519 - y : y - 1534;
    value += 0.084 - 0.27 * clamp((root + 4) / 7);
    if (t.id === 1266 || t.id === 1272) value -= 0.084;
  } else if (t.kind === 'skull') {
    // Let the arches cast into the sockets. Keep a few dark brush
    // strokes at the temples, in the nasal cavity and along the bite.
    const hollow = (x0, y0, rx, ry) => clamp(1 - ((abs(x) - x0) / rx) ** 2 - ((y - y0) / ry) ** 2);
    value -= hollow(32, 1590, 30, 27) * clamp((87 - z) / 17) * 0.38;
    value -= hollow(0, 1565, 18, 34) * clamp((101 - z) / 17) * 0.35;
    value -= hollow(62, 1591, 23, 48) * clamp((53 - z) / 28) * 0.12;
    value -= clamp(1 - abs(y - 1526) / 20) * 0.14;
    value -= clamp((1642 - y) / 20) * clamp((abs(x) - 46) / 25) * 0.056;
    // A softened plane of old ivory on the fronts of the brow and chin.
    value += 0.068 * hollow(34, 1612, 30, 12) + 0.06 * hollow(13, 1500, 24, 13);
    value -= 0.1 * hollow(23, 1542, 32, 16) + 0.07 * hollow(50, 1638, 18, 23);
    value -= 0.11 * clamp((y - 1627) / 32);
  } else if (t.kind === 'hand') {
    value -= 0.09;
  } else if (t.kind === 'neck') value -= 0.17;
  const ink = ramp[round(clamp(value) * (ramp.length - 1))];
  const stain = round(1.26 * warm) * 3 + round(4 * sin(y * 0.057 + x * 0.041));
  return [ink[0] + stain, ink[1] + round(0.28 * stain), ink[2] - stain];
}

// Lay each triangle on its broadest plane. Adjacent triangles sample
// the same millimetre grid, even where a seam splits the atlas. Only
// the covered rectangle is packed. The runtime uses point sampling.
function project(t) {
  const n = t.normal.toArray().map(abs);
  const z = n.indexOf(max(...n)),
    x = (z + 1) % 3,
    y = (z + 2) % 3;
  const pitch = t.kind === 'skull' ? 3.15 : t.kind === 'hand' ? 2.6 : t.kind === 'neck' ? 3 : 1.65;
  const uv = [t.a, t.b, t.c].map(({ p }) => [p.getComponent(x) / pitch, p.getComponent(y) / pitch]);
  const [i, j] = [0, 1].map((k) => floor(min(...uv.map((a) => a[k])) - 0.01));
  const [w, h] = [0, 1].map((k) => floor(max(...uv.map((a) => a[k])) + 0.01) + 1 - [i, j][k]);
  return { t, uv: uv.map(([u, v]) => [u - i, v - j]), w, h };
}
function sample({ t, uv }, u, v) {
  const [[x, y], [s, r], [a, b]] = uv;
  const d = (s - x) * (b - y) - (r - y) * (a - x);
  const f = clamp(((u - x) * (b - y) - (v - y) * (a - x)) / d);
  const g = clamp(((v - y) * (s - x) - (u - x) * (r - y)) / d);
  const norm = max(1, f + g);
  const factors = [1 - (f + g) / norm, f / norm, g / norm];
  const p = new Vector3(),
    n = new Vector3();
  let light = 0;
  for (const [i, vertex] of [t.a, t.b, t.c].entries()) {
    p.addScaledVector(vertex.p, factors[i]);
    n.addScaledVector(vertex.n, factors[i]);
    light += vertex.light * factors[i];
  }
  return pigment(t, p.toArray(), n.normalize(), light);
}
export async function paint(parts, path) {
  const head = surface(parts.filter((p) => p.kind !== 'hand'));
  const arms = [false, true].map((left) =>
    surface(parts.filter((p) => p.kind === 'hand' && p.verts[0].x > 0 === left)),
  );
  const tiles = [];
  for (const group of [head, ...arms]) {
    occlusion(group);
    for (const t of group.triangles) tiles.push(project(t));
  }
  tiles.sort((a, b) => b.h - a.h);
  let x = 0,
    y = 0,
    row = 0;
  const width = 1024;
  for (const tile of tiles) {
    if (x + tile.w > width) {
      x = 0;
      y += row;
      row = 0;
    }
    tile.x = x;
    tile.y = y;
    row = max(row, tile.h);
    x += tile.w;
  }
  const height = Math.ceil((y + row) / 8) * 8;
  const data = Buffer.alloc(width * height * 3);
  const out = { positions: [], normals: [], uv: [], colors: [], indices: [], weights: [], joints: [] };
  for (const tile of tiles) {
    const { x, y, w, h, t, uv } = tile;
    for (let j = 0; j < h; j++)
      for (let i = 0; i < w; i++) data.set(sample(tile, i + 0.5, j + 0.5), ((y + j) * width + x + i) * 3);
    for (const [i, a] of [t.a, t.b, t.c].entries()) {
      out.indices.push(out.indices.length);
      out.positions.push(...a.p.toArray().map((v) => v / 1000));
      out.normals.push(...a.n.toArray());
      out.uv.push((x + uv[i][0]) / width, (y + uv[i][1]) / height);
      out.colors.push(1, 1, 1);
      out.joints.push(a.bone, 0, 0, 0);
      out.weights.push(1, 0, 0, 0);
    }
  }
  await sharp(data, { raw: { width, height, channels: 3 } })
    .png()
    .toFile(path);
  return out;
}
