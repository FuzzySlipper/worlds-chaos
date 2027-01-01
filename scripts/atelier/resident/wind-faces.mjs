// Wind Road. Turn the whole eye and its lid together. Extend the bridge
// and the muzzle but keep the skull under the cap, and keep the neck seam.
import { mkdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { BufferGeometry, BufferAttribute } from 'three';
import sharp from 'sharp';
import { io, rgb } from '../glb.mjs';
import { chart, forms, writePaint } from './face-chart.mjs';

const { abs, atan2, cos, sin, hypot, round, min, max } = Math;
const clamp = (x, a = 0, b = 1) => max(a, min(b, x));
function ease(a, b, v) {
  const t = clamp((v - a) / (b - a));
  return t * t * (3 - 2 * t);
}
const base = 'content/atelier/village';
const out = join(base, 'wind');
const { faces, fleeces } = JSON.parse(readFileSync(join(base, 'roster.json')));

function fit(id) {
  const [e, level, depth, nose, lip, chin] = forms[id];
  const male = faces[id].frame === 'm';
  return (px, py, pz) => {
    const x = abs(px),
      y = py - level,
      z = pz - depth;
    const centre = depth - 72;
    const arc = atan2(x, pz - centre);
    const atEye = atan2(e, 72);
    const surround = ease(-42, -15, y) * ease(59, 14, y);
    const angle = 0.39 * ease(0, atEye - 0.13, arc) * ease(1.53, atEye + 0.18, arc) * surround;
    const eye = 1 + 0.26 * surround * ease(37, 13, abs(x - e)) * ease(-37, -6, z);
    const lateral = e + (x - e) * eye;
    const radius = pz - centre;
    const crest = ease(-46, 4, z) * ease(64, 24, x);
    const snout = crest * ease(chin - 20, chin + 22, py) * ease(12, nose - level, y);
    const bridge = ease(-15, 4, z) * ease(31, 7, x) * ease(46, 8, y) * ease(nose - 6, nose + 14, py);
    const jaw = snout * ease(nose + 9, nose - 17, py) * ease(chin + 4, lip - 6, py);
    const pad = snout * ease(27, 10, x) * ease(25, 6, abs(py - nose));
    const brow = surround * ease(36, 13, abs(x - e)) * ease(-35, 5, z) * ease(11, 2, abs(y - 16));
    const u = lateral * cos(angle) + radius * sin(angle) + x * (0.13 * snout + 0.55 * pad + 0.15 * bridge);
    const v = angle > 0 ? y * eye : y;
    const w = radius * cos(angle) - lateral * sin(angle) + centre;
    return [
      (px < 0 ? -1 : 1) * u,
      level + v - 10 * snout - 4 * pad + 2 * brow,
      w + (male ? 58 : 53) * snout + bridge * 18 + 3 * brow - 2 * pad + 18 * jaw,
    ];
  };
}

// The four facial deltas are differences in bind space. Refitting both
// endpoints preserves the two blinks, open mouth and rounded lip.
function refit(doc, id) {
  const warp = fit(id);
  for (const mesh of doc.getRoot().listMeshes()) {
    if (!['face', 'eyes'].includes(mesh.getName())) continue;
    for (const p of mesh.listPrimitives()) {
      const a = p.getAttribute('POSITION').getArray();
      const deltas = p.listTargets().map((t) => t.getAttribute('POSITION').getArray());
      for (let i = 0; i < a.length; i += 3) {
        const x = a[i] * 1000,
          y = a[i + 1] * 1000,
          z = a[i + 2] * 1000;
        const q = warp(x, y, z);
        for (const d of deltas) {
          const r = warp(x + 1000 * d[i], y + 1000 * d[i + 1], z + 1000 * d[i + 2]);
          for (let k = 0; k < 3; k++) d[i + k] = 0.001 * (r[k] - q[k]);
        }
        for (let k = 0; k < 3; k++) a[i + k] = 0.001 * q[k];
      }
      const shape = new BufferGeometry();
      shape.setAttribute('position', new BufferAttribute(a, 3));
      shape.setIndex(new BufferAttribute(p.getIndices().getArray(), 1));
      shape.computeVertexNormals();
      p.getAttribute('NORMAL').setArray(shape.attributes.normal.array);
    }
  }
}
function palette(key) {
  const { shadow, skin, light, ink } = fleeces[key];
  const mix = (lo, hi, n) =>
    Array.from({ length: n }, (_, i) => rgb(lo).map((v, j) => v + ((rgb(hi)[j] - v) * i) / (n - 1)));
  return [
    ...mix(shadow, skin, 9),
    ...mix(skin, light, 6), // 0-14
    ...mix('#79604c', '#fff1c8', 8), //15-22
    ...mix('#1c161c', '#75545a', 6), //23-28
    ...mix('#211824', ink, 5), //29-33
    rgb('#150f16'),
  ].map((c) => c.map((x) => round(x * 255)));
}

// Paint in the undeformed facial chart, so the eye stripe, cream blaze and
// eye outlines run continuously over the sides and into the long muzzle.
function fleece(id) {
  const [eye, level, depth, nose, lip, chin, brow] = forms[id];
  const female = faces[id].frame === 'f';
  const broad = ['alder', 'oak', 'plum', 'lilac', 'sorrel'].includes(id);
  const dapple = female || ['ash', 'elm'].includes(id);
  return (px, py, pz, nx, ny, nz) => {
    const x = abs(px),
      y = py - level,
      z = pz - depth,
      dx = x - eye;
    const side = atan2(x, pz - depth + 85) * 85;
    const light = clamp(0.44 + 0.25 * nz + 0.34 * ny - 0.13 * nx);
    const direction = 0.052 * x + 0.18 * y;
    const lock = 0.49 * sin(direction) + 0.38 * cos(px * 0.33 - y * 0.08) + 0.21 * sin(x * 0.69 + y * 0.22);
    const down = ease(chin + 36, chin - 10, py);
    const cream = (v = 0) => clamp(round(16 + light * 5 + v + lock), 15, 22);
    const dark = (v = 0) => clamp(round(29 + light * 3 + v + lock), 29, 33);
    const normal = (v = 0) => clamp(round(1 + light * 8 + v + lock), 0, 14);
    if (z < -59 || py < chin - 5) return normal(-1.6);
    const m = py - lip,
      n = py - nose;
    if (x < 30 && z > 1) {
      // Short, dark split in the upper lip. A low bridge under a
      // broad, slightly reflective nose pad.
      const seam = m - 1.25 * (x / 25) ** 3;
      if (x < 23 && abs(seam) < 1.25) return 34;
      if (x < 1.4 && m > 0 && n < 0) return 16;
      if (x < 21 && n < 9 && n > -17) {
        const d = hypot((x - 9) / 5, (n + 6 - (x - 9) * 0.56) / 3.8);
        const r = hypot(x / 20, (n + 2 + x * 0.18) / 12);
        if (d < 0.84) return 34;
        if (d < 1.26 && r < 1.1) return n > -6 ? 28 : 23;
        if (r < 1 && z > 6) return clamp(round(24.9 + 1.4 * ny + 1.3 * nz + lock), 23, 28);
        if (r < 1.14 && z > 6) return dark(-1);
      }
      if (m < 0 && x < 17 && abs(m) < 4.5 * (1 - (x * x) / 300)) return m < -2 ? 16 : 24;
    }
    // A coal line through the eye, an ivory lower rim, and long
    // sable strokes running down each side of the muzzle.
    const socket = hypot(dx / 20, (y - 0.12 * dx) / 12);
    if (z > -37) {
      const u = dx / 17;
      const lash = 6 * (1 - u * u) + 0.14 * dx;
      if (abs(u) < 1 && y >= -1 && y < lash + 1.5) return 34;
      if (dx > 11 && dx < 26 && abs(y - 0.49 * (dx - 11)) < (1.65 * (26 - dx)) / 9) return 29;
      if (socket < 0.76) return dark(-1.5);
      if (socket < 1.06) return y < 1 ? cream(-0.2) : normal(-1);
      const arch = brow + 3 - 4 * u * u - 2.3 * u;
      if (abs(u) < 1.04 && abs(y - arch) < (female ? 1.7 : 2.7) * (1.05 - 0.29 * u)) return dark(0.7);
      if (y < -4 && n > -13) {
        const tear = dx + 10 - 0.24 * (y + 5) + 2 * sin(0.1 * y);
        if (abs(tear) < 2.1 + 1.1 * sin(y * 0.12) + lock) return n > -2 ? dark(1) : normal(-2);
        if (tear > 0 && tear < 7 + lock && n > 1) return cream(-1);
      }
      if (dx > 6 && dx < 34 && abs(y - 4 - 0.015 * dx * dx) < 3.2 + lock) return cream(-0.6);
      if (dapple && dx > 0 && y < -12) {
        const dy = y + 23 - 0.36 * dx;
        if (hypot(dx - 15, dy) < 2.5 || hypot(dx - 21, dy - 3) < 2.1 || hypot(dx - 26, dy - 8) < 2.2)
          return 22;
      }
    }
    if (side < 64) {
      const pale = hypot(x / 29, (m - 7) / 22);
      const blaze = (broad ? 10 : 5) + 0.18 * max(y, 0) + 4 * cos(0.088 * y) + lock * 1.6;
      if ((x < blaze && y < 47 && n > -9) || pale < 1 + lock * 0.06 || down > 0.72) return cream(-0.6);
      if (x < blaze + 3 && n > 0 && y < 45) return normal(3);
      if (pale < 1.26) return normal(2);
    }
    const flank = side + 0.27 * y + 3 * sin(0.13 * y);
    if (flank > 41 && flank < 67 && y < 45) return normal(-3.4 + 2 * lock);
    if (flank > 66 && y < 5) return dark(1);
    return normal(2.2 * down + 1.1 * sin(0.11 * y - 0.05 * x));
  };
}

mkdirSync(out, { recursive: true });
for (const [key, tone] of Object.entries(fleeces)) {
  const data = Buffer.alloc(24 * 24 * 3);
  for (let y = 0; y < 24; y++)
    for (let x = 0; x < 24; x++) {
      const dx = x - 11.5,
        dy = y - 11.5,
        r = hypot(dx, dy);
      let c = r > 8 ? '#72594a' : r > 6 ? '#2b1b1c' : dy < 0 ? '#935029' : tone.eye;
      if (abs(dy) < 1.7 && abs(dx) < 5) c = '#19151d';
      if (dy === 3.5 && abs(dx) < 3) c = '#ffdf8c';
      if ((x === 9 || x === 10) && y === 10) c = '#fff5e2';
      data.writeUIntBE(parseInt(c.slice(1), 16), 3 * (y * 24 + x), 3);
    }
  await sharp(data, { raw: { width: 24, height: 24, channels: 3 } }).toFile(join(out, key + '-eyes.png'));
}
for (const id of Object.keys(faces)) {
  const doc = await io.read(join(base, id + '.glb'));
  const key = Object.keys(fleeces).find((k) => fleeces[k].faces.includes(id));
  await writePaint(chart(doc, fleece(id)), palette(key), join(out, id + '.png'));
  refit(doc, id);
  await io.write(join(out, id + '.glb'), doc);
}
