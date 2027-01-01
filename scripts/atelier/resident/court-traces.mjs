// A second map on the human UVs. Black leaves the underlying paint intact.
// Red is the strength of the mark, green the hour, blue the kind of light.
import { mkdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { Vector3 } from 'three';
import { io } from '../glb.mjs';
import { chart, forms, writePaint } from './face-chart.mjs';
import { wanderer } from './wanderer.mjs';

const base = 'content/atelier/village',
  out = join(base, 'hours');
const book = JSON.parse(readFileSync(join(base, 'roster.json')));
const { abs, max, min, round, hypot, atan2 } = Math;
const clamp = (n) => min(1, max(0, n));

// One sequence crosses the cheek and finishes on the back of the hand.
// Keep a warm ray on one of the points even when the light moves on.
const colours = [[0, 0, 0]];
for (let step = 0; step < 32; step++)
  for (const [strength, kind] of [
    [27, 20],
    [62, 20],
    [125, 20],
    [155, 84],
    [204, 166],
    [255, 166],
    [255, 228],
  ])
    colours.push([strength, step * 8, kind]);
const mark = (tick, level) => 1 + 7 * (round(tick) % 32) + level;
function figure(points, start, end) {
  const count = points.length - 1;
  const step = (i) => start + ((end - start) * i) / count;
  return (x, y) => {
    let line = 0,
      glow = 0;
    for (let i = 0; i <= count; i++) {
      const [a, b, size] = points[i],
        dx = x - a,
        dy = y - b,
        d = hypot(dx, dy);
      if (size > 3 && (abs(dx) + abs(dy) < size || (min(abs(dx), abs(dy)) < 1.12 && d < size * 1.55)))
        return mark(step(i), d < size * 0.57 ? 6 : 5);
      if (d < size) return mark(step(i), size > 1.8 ? 5 : 4);
      if (d < size * 2.8) glow = mark(step(i), d < size * 1.55 ? 2 : d < size * 2 ? 1 : 0);
      if (i === count) continue;
      const ax = points[i + 1][0] - a,
        ay = points[i + 1][1] - b;
      const t = clamp((dx * ax + dy * ay) / (ax * ax + ay * ay));
      if (hypot(dx - t * ax, dy - t * ay) < 1.0) line = mark(step(i + t), 3);
    }
    return line || glow;
  };
}
function face(id, kind, horned = false) {
  const [eye, level, depth] = forms[id];
  // Turn the small chart around the high plane of the cheek, clear of
  // the moving lid. Small shifts follow the skull, not the hat.
  // On the Two-Sighted read towards the ear from the bridge, clear
  // of the dark eye stripe. The human UV islands stretch over the muzzle.
  const chain = figure(
    horned
      ? [
          [-66, -36, 2.9],
          [-55, -24, 5.4],
          [-46, -33, 2.8],
          [-33, -22, 3.1],
          [-18, -29, 4.8],
          [-4, -21, 2.5],
          [13, -26, 3.3],
        ]
      : [
          [-12, -18, 2.1],
          [1, -23, 2.3],
          [12, -17, 1.9],
          [20, -29, 4.2],
          [31, -18, 2.1],
          [28, -6, 2.0],
          [41, 5, 3.0],
        ],
    0,
    14,
  );
  return (x, y, z) => {
    if (x < 0 || z < depth - 59 || abs(y - level) > 47) return 0;
    if (horned && x < 20) return 0;
    const u = horned ? atan2(x, z - depth + 46) * 80 - 99 : atan2(x, z - depth + 82) * 82 - eye;
    const v = y - level;
    if (kind === 'stars') return chain(u, v);
    // The lower broken limb of the eclipse. A soft afterimage in the
    // skin, with a single bead in the middle of the shadow.
    const a = atan2(u, -v),
      r = hypot(u, v);
    if (abs(a) > 0.96 || v > -9) return 0;
    if (abs(u) + abs(v + 24) < 3.1) return mark(16, 6);
    if (r < 15 || r > 23) return 0;
    if (abs(r - 18) < 1.15) return mark(16 + a * 12, 3);
    if (abs(a * 5 - round(a * 5)) < 0.15 && r < 21 && r > 16) return mark(16 + a * 12, 5);
    return 0;
  };
}
function hand(doc) {
  const joints = doc.getRoot().listSkins()[0].listJoints();
  const at = (name) =>
    new Vector3(
      ...joints
        .find((j) => j.getName() === name + '_l')
        .getWorldMatrix()
        .slice(12, 15),
    ).multiplyScalar(1000);
  const wrist = at('hand'),
    along = at('middle_01').sub(wrist),
    scale = along.length() / 80;
  along.normalize();
  const back = at('index_01').sub(at('pinky_01')).cross(along).normalize();
  const cross = along.clone().cross(back);
  const d = new Vector3();
  const line = figure(
    [
      [-8, -44, 2.6],
      [4, -25, 3.3],
      [-2, -7, 2.4],
      [9, 14, 4.8],
      [-8, 22, 2.1],
      [-17, 43, 3.1],
      [0, 57, 2.9],
      [14, 44, 5.4],
      [26, 59, 2.6],
    ],
    15,
    31,
  );
  return (x, y, z, nx, ny, nz) => {
    if (x < 250 || y < 600 || nx * back.x + ny * back.y + nz * back.z < 0.15) return 0;
    d.set(x, y, z).sub(wrist);
    const u = d.dot(cross) / scale,
      v = d.dot(along) / scale;
    return v < -62 || v > 78 || abs(u) > 45 ? 0 : line(u, v);
  };
}
mkdirSync(out, { recursive: true });
async function save(doc, paint, slot, name) {
  const cells = chart(doc, paint, false, slot);
  // Paint charts normally extend a skin midtone outside the UV islands.
  // The blank space of a light mask must instead stay unlit.
  for (let i = 0; i < cells.length; i++) if (!cells[i]) cells[i] = 1;
  await writePaint(cells, colours, join(out, name + '.png'));
}
for (const id of Object.keys(book.faces)) {
  const doc = await io.read(join(base, id + '.glb'));
  const wind = await io.read(join(base, 'wind', id + '.glb'));
  for (const kind of ['stars', 'eclipse']) {
    await save(doc, face(id, kind), 'figure', kind + '-' + id);
    await save(wind, face(id, kind, true), 'figure', kind + '-wind-' + id);
  }
}
const patterns = new Set();
for (const [id, cut] of Object.entries(book.cuts)) {
  const name = cut.pattern ?? id;
  if (patterns.has(name)) continue;
  patterns.add(name);
  const doc = await io.read(join(base, id + '.glb'));
  await save(doc, hand(doc), 'skin', 'hand-' + name);
}
await wanderer(base, out);
