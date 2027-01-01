// The Iron Counties. Paint on the resting heads, with the lids and the
// lip line on the moving mesh. The eye globes keep the village eye paint.
import { mkdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import sharp from 'sharp';
import { io, rgb } from '../glb.mjs';
import { makeCaller } from './station-caller.mjs';

const { abs, min, max, round, floor, cos, sin, hypot, atan2 } = Math;
const clamp = (v, low = 0, high = 1) => min(high, max(low, v));
const ramp = (a, b, t) => clamp((t - a) / (b - a));
const village = 'content/atelier/village',
  out = join(village, 'porcelain');
const { porcelain, faces } = JSON.parse(readFileSync(join(village, 'roster.json')));
const size = 1024;

// Millimetres in each Parahuman fitting. Half pupil spacing, eye height
// and depth, tip of the nose, meeting of the lips, chin, arch of the brow.
// Keep tiny differences in the transfer on a long or a short face.
const forms = {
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

// Pigment steps are shared. The buff clay, celadon and blue-black
// glazes each pool to a different colour along a recessed line.
const charts = {
  ivory: [
    '#62566a',
    '#fff9ec',
    '#966158',
    '#d27460',
    '#752b32',
    '#281e32',
    '#233c71',
    '#457ab1',
    '#bf7e37',
    '#ffd484',
  ],
  celadon: [
    '#29435a',
    '#ecfff1',
    '#645066',
    '#b98071',
    '#773544',
    '#22243a',
    '#194558',
    '#266f71',
    '#b77338',
    '#ffdd8f',
  ],
  ink: [
    '#20182d',
    '#8195b0',
    '#292036',
    '#984a56',
    '#ab5256',
    '#15111d',
    '#ae6a39',
    '#e5ac61',
    '#c08142',
    '#ffecaa',
  ],
  honey: [
    '#5b3442',
    '#ffe4ae',
    '#743643',
    '#c35438',
    '#7a2828',
    '#251826',
    '#265052',
    '#478572',
    '#963f33',
    '#ffe6a6',
  ],
};
function palette(key) {
  const [shade, pearl, earth, rouge, lip, black, blue, leaf, gilt, gold] = charts[key].map(rgb);
  const body = rgb(porcelain[key].skin);
  const mix = (a, b, t) => a.map((c, i) => c + (b[i] - c) * t);
  const steps = (a, b, n) => Array.from({ length: n }, (_, i) => mix(a, b, i / (n - 1)));
  // The brush numbers below address this palette. Body and highlights 0–14,
  // sockets 15–20, lip 21–25, outline and transfer inks 26–31, white 32,
  // brows 33–34, and thin washes of rouge 35–36.
  return [
    ...steps(shade, body, 11),
    ...steps(body, pearl, 5).slice(1),
    ...steps(earth, mix(rouge, body, 0.82), 6),
    ...steps(mix(lip, black, 0.35), mix(lip, rouge, 0.86), 5),
    black,
    blue,
    leaf,
    gilt,
    gold,
    mix(leaf, pearl, 0.4),
    [1, 0.99, 0.94],
    mix(black, earth, 0.36),
    mix(black, earth, 0.63),
    mix(rouge, body, 0.87),
    mix(rouge, body, 0.76),
  ].map((c) => c.map((v) => round(255 * v)));
}

// A border from a potter's pattern book. The hinge of the plate gets a
// gilt lozenge, a pair of leaves or an asymmetric branch of blue flowers.
function branch(edge, y) {
  if (edge < 4 || edge > 32 || y > 5 || y < -49) return;
  const v = y + 25;
  const vine = 7 + 0.09 * v + 0.023 * v * v;
  if (abs(v) < 18 && abs(edge - vine) < 1.05) return 27;
  for (const [u, h, slant] of [
    [13, 2, 0.87],
    [16, -7, -0.66],
    [7, -12, 0.3],
    [7, 12, -0.25],
  ]) {
    const x = edge - u;
    if (hypot((v - h - x * slant) / 2.25, x / 4) < 1) return x < 0 ? 27 : 28;
  }
  for (const [a, b] of [
    [18, 11],
    [14, -16],
  ]) {
    const r = hypot(edge - a, v - b),
      theta = atan2(v - b, edge - a);
    if (r < 1.85) return 30;
    if (r < 5.1 + 0.83 * cos(theta * 5)) return r < 3 ? 27 : 28;
  }
  if (abs(v + 20) < 1.7 && abs(edge - 23) < 1.7) return 29;
}

function outline(id) {
  const [, level, depth, , , chin] = forms[id];
  return (px, py, pz) => {
    const y = py - level,
      x = abs(px),
      arc = atan2(x, pz - depth + 80) * 80;
    const width = 64 + 3 * cos((y + 32) * 0.095);
    const top = (y - 22) / 46 + max(0, 1 - x / 19) * 0.11;
    return 65 * (1 - hypot(arc / width, max(0, top, (-y / (level - chin) - 0.39) / 0.649)));
  };
}

function porcelainPainter(id, closed) {
  const [eye, level, depth, nose, lip, chin, brow] = forms[id];
  const female = faces[id].frame === 'f';
  const distance = outline(id);
  const spray = ['lilac', 'quince', 'rose', 'yew'].includes(id);
  const plain = ['alder', 'rue', 'ash', 'oak'].includes(id);
  return (px, py, pz, nx, ny, nz) => {
    const x = abs(px),
      y = py - level,
      z = pz - depth;
    const front = z > -42;
    // Broad planes against the much smaller brush in the lash and the
    // fine exposed lip of the ceramic. A little cool body shows at the neck.
    const light = 0.5 + 0.32 * ny + 0.22 * nz - 0.12 * nx;
    const t = -y / (level - chin),
      dx = x - eye;
    const socket = hypot(dx / 21, (y - 2) / 14);
    const plane = clamp((light - 0.48) * 1.96);
    let tone = round(2 + plane * 5.2);
    if (!front || t > 1.11) return tone;
    const edge = distance(px, py, pz);
    if (edge < -5) return tone;
    if (edge < -2) return 1;
    if (edge < 0.5) return 26;
    if (edge < 2.8) return 13;
    if (edge < 4.7) return plain ? 29 : 27;
    if (edge < 6.2) return plain ? 11 : 31;
    // The fine blue line turns into a little spray under each temple,
    // with three kiln marks pressed into the clay at the hinge.
    const mark = y + 22;
    if (spray && (closed || px < 0)) {
      const bloom = branch(edge, y);
      if (bloom != null) return bloom;
    } else if (edge < 11 && abs(mark) < 13) {
      const gem = abs(edge - 7) + abs(mark) * 0.72;
      if (gem < 1.9) return 30;
      if (gem < 4.4) return 29;
      if (hypot(edge - 7, abs(mark) - 9) < 1.8) return 27;
    }
    const along = mark + 11;
    if (!plain && along > 0 && along < 20) {
      const u = edge - 8 - 0.32 * along;
      if (abs(u) < 1.1 || hypot((u - 0.6) / 2, (along - 17) / 4) < 1) return 27;
      const v = u - 0.63 * (along - 10) - 5;
      if (hypot(v / 2, (along - 10) / 4) < 1) return 28;
    }
    const ylip = py - lip;
    const lipWidth = female ? 24 : 27;
    const taper = clamp(1 - (x / lipWidth) ** 2);
    const fold = ylip + 2.4 * (x / lipWidth) ** 4;
    if (x < lipWidth && z > -11) {
      if (abs(fold) < 1.42 || (z < 3 && abs(fold) < 3.2)) return 21;
      const arch = 1 - 0.21 * cos(x * 0.36);
      if (fold < (female ? 7 : 5) * taper * arch && fold > -(female ? 7 : 5.5) * taper) {
        if (!female) return ny < 0.1 ? 16 : 17;
        return clamp(round(22.5 + ny * 1.4 + (fold < 0 ? 1.35 : 0)), 22, 25);
      }
      if (!female && abs(fold) < 6 * taper) return 18;
    }
    if (x < 17 && z > 6 && abs(py - nose + 9) < 7 && ny < -0.49) {
      if (ny < -0.77 && abs(x - 8) < 4) return 33;
      return 16;
    }
    // Narrow tapered brows and a warm wash under the upper lids.
    const u = (dx - 1) / 20;
    const arch = brow + 2.4 - (female ? 4.5 : 3.2) * u * u + 0.75 * u;
    if (abs(u) < 1.04 && abs(y - arch) < (female ? 2.04 : 2.64) * (1 - 0.43 * u)) {
      return abs(u) > 0.83 ? 15 : abs(u) < 0.58 ? 33 : 34;
    }
    // The retired plate has no globes. A thin stroke marks the closed
    // eyelid, with ivory over the part that slides down in a blink.
    if (closed && socket < 0.93) {
      if (abs(dx) < 16 && abs(y + 3 - (dx / 9) ** 2) < 1.35) return 33;
      return y > 1 ? 10 : 8;
    }
    const curve = 4.9 * (1 - (dx / 15) ** 2) + 0.04 * dx;
    if (abs(dx) < 16 && y > -2 && y < curve + 2.3) return 26;
    if (socket < 0.92 && y < 0 && y > -6 + 4 * (dx / 14) ** 2) return 15;
    if (socket < 1.02) {
      if (y < -5 && socket > 0.69) return round(6 + 3 * plane);
      return clamp(16 + round(2 * plane + 1.9 * socket - (y > 1 ? 0.65 : 0)), 16, 20);
    }
    const blush = hypot((dx - 4) / 22, (y + 26 - 0.32 * dx) / 13);
    if (female && blush < 0.91 && plane > 0.45 && edge > 13) return blush < 0.54 ? 36 : 35;
    if (!plain && !spray && x < 10 && y > 25 && y < 48) {
      const bud = abs(x) + 0.65 * abs(y - 34);
      if (bud < 2) return 30;
      if (bud < 4.8) return 27;
      if (hypot(x, y - 44) < 1.8) return 29;
    }
    if (plain && edge > 7 && edge < 9.5 && abs(mark) < 20) return 29;
    const bridge = x < 9 && py > nose && y < 4;
    const high = bridge ? 1.3 : 0;
    const hollows = 1.7 * ramp(1.6, 1, socket) + 1.5 * ramp(6, 0, abs(ylip + 11)) * ramp(24, 12, x);
    const modelling = 0.37 * sin(0.18 * px - 0.04 * py) + 0.28 * cos(0.1 * py + 0.03 * px);
    tone = round(5.7 + 5.43 * plane + high + modelling - hollows);
    if (ny > 0.26 && nz > 0.5 && ((x > 19 && x < 45 && y < -9 && y > -17) || bridge)) tone += 2;
    return clamp(tone, 1, 14);
  };
}

// Rasterise the actual bind triangles into their existing UV islands.
// The local millimetre grid continues over UV cuts and blinks with the lid.
function chart(doc, id, closed = false) {
  const pixels = new Uint8Array(size * size);
  const paint = porcelainPainter(id, closed);
  for (const mesh of doc.getRoot().listMeshes())
    for (const p of mesh.listPrimitives()) {
      if (p.getMaterial().getName() !== 'figure') continue;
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

mkdirSync(out, { recursive: true });
const picks = process.argv.slice(2);
for (const id of Object.keys(faces)) {
  if (picks.length && !picks.includes(id)) continue;
  const doc = await io.read(join(village, id + '.glb'));
  if (id === 'lilac') {
    await makeCaller(doc, out, outline(id));
    await fire(chart(doc, id, true), 'ivory', 'station-face');
  }
  const cells = chart(doc, id);
  for (const key of Object.keys(porcelain)) await fire(cells, key, id + '-' + key);
  console.log(id);
}
async function fire(cells, key, file) {
  const colours = palette(key);
  const buf = Buffer.alloc(size * size * 3);
  for (let i = 0; i < cells.length; i++) {
    const col = colours[(cells[i] || 10) - 1];
    buf[i * 3] = col[0];
    buf[i * 3 + 1] = col[1];
    buf[i * 3 + 2] = col[2];
  }
  await sharp(buf, { raw: { channels: 3, width: size, height: size } })
    .png({ palette: true, dither: 0, effort: 2 })
    .toFile(join(out, file + '.png'));
}
