// The river families. A second lid, a pair of soft gill covers and lines of
// little light organs. Paint the existing moving face on its own UV islands.
import { mkdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import sharp from 'sharp';
import { io, rgb } from '../glb.mjs';
import { chart, forms, writePaint } from './face-chart.mjs';
import { eyePixels } from './eye-paint.mjs';
import { fitFans } from './river-fans.mjs';

const { abs, cos, hypot, max, min, round, sin } = Math;
const clamp = (v, lo = 0, hi = 1) => min(hi, max(lo, v));
const village = 'content/atelier/village',
  out = join(village, 'soundings');
const { soundings, faces } = JSON.parse(readFileSync(join(village, 'roster.json')));

// Choose deep water and nacre together. Shift from violet in the hollows
// through blue-green at the temples to warm light over the bridge.
const dyes = {
  mist: [
    '#414261',
    '#779399',
    '#fff6de',
    '#925e69',
    '#e5a699',
    '#24334a',
    '#589e9f',
    '#a1dad5',
    '#fff1bc',
    '#f4baad',
  ],
  lagoon: [
    '#212a49',
    '#316975',
    '#d1ebc8',
    '#5e4159',
    '#da8871',
    '#142a3c',
    '#21687a',
    '#76d8c8',
    '#ffdf99',
    '#f8b476',
  ],
  dusk: [
    '#161e38',
    '#414069',
    '#95c8db',
    '#572e54',
    '#d2819e',
    '#191f3d',
    '#434d87',
    '#a4a1e2',
    '#ffdfce',
    '#82dfdc',
  ],
};
const mix = (a, b, t) => a.map((v, i) => v + (b[i] - v) * t);
function palette(key) {
  const [deep, cool, light, lip, flush, black, tide, sea, gold, shell] = dyes[key].map(rgb);
  const skin = rgb(soundings[key].skin);
  const gradient = (a, b, n) => Array.from({ length: n }, (_, i) => mix(a, b, i / n));
  return [
    ...gradient(deep, cool, 4),
    ...gradient(cool, skin, 6),
    ...gradient(skin, light, 5), // 0–14
    ...gradient(lip, flush, 5),
    flush,
    black, // 15–21
    ...gradient(mix(black, tide, 0.45), tide, 3),
    ...gradient(tide, sea, 4),
    sea, // 22–29
    gold,
    shell,
    light,
    mix(skin, flush, 0.19),
    mix(skin, flush, 0.35),
    mix(light, sea, 0.5), // 30–35
    mix(black, lip, 0.45),
    mix(cool, lip, 0.6),
    mix(skin, lip, 0.46),
    mix(skin, light, 0.3),
  ].map((c) => c.map((v) => round(v * 255)));
}

function painter(id) {
  const [eye, level, depth, nose, lip, chin, brow] = forms[id];
  const female = faces[id].frame === 'f';
  const pearlRows = ['lilac', 'quince', 'elm', 'ash', 'rose', 'yew'].includes(id);
  return (px, py, pz, nx, ny, nz) => {
    const x = abs(px),
      y = py - level,
      z = pz - depth;
    const dx = x - eye,
      u = dx / 19;
    const sockets = hypot(dx / 21, (y - 1) / 13);
    const along = Math.atan2(x, z + 81) * 81;
    const light = clamp(0.45 + 0.54 * ny + 0.28 * nz - 0.12 * nx);
    const wash = 0.45 * sin(0.23 * px + 0.09 * y) + 0.27 * cos(0.21 * y - 0.05 * px);
    const outer = clamp((along - 38) / 45);
    let value = 4.2 + 7.5 * light + wash - outer * 1.6;
    if (z < -67 || py < chin - 7) return clamp(round(value - 1.5), 1, 12);
    if (z > -41) {
      // The lower edge of the second lid runs back into the waterline.
      const lift = y - 0.22 * dx - 0.008 * dx * dx;
      if (
        abs(u) < 1.08 &&
        abs(y - brow - 1.8 + 3.7 * u * u - 1.35 * u) < (female ? 2 : 2.9) * (1 - 0.36 * u)
      )
        return abs(u) > 0.82 ? 24 : 22;
      const arch = 5.3 * (1 - (dx / 15) ** 2) + 0.055 * dx;
      if (abs(dx) < 16 && y > -2 && y < arch + 1.9) return 21;
      if (dx > 10 && dx < 25 && abs(y - (dx - 13) * 0.45) < (25 - dx) * 0.14) return 22;
      if (abs(dx) < 15 && y <= 0 && y > -6 + 3.7 * (dx / 15) ** 2) return 22;
      if (abs(dx) < 17 && abs(y + 9 - 4.3 * (dx / 16) ** 2) < 1.35) return dx < 0 ? 27 : 29;
      if (sockets < 1.05) return clamp(round(22 + light * 2 + sockets * 3), 22, 27);
      // Familiar mouth, with a little colour from the gills.
      const w = female ? 24 : 27,
        taper = clamp(1 - (x / w) ** 2),
        line = py - lip + 2.2 * (x / w) ** 4;
      if (x < w && z > -11) {
        if (abs(line) < 1.5 || (z < 3 && abs(line) < 3.2)) return 36;
        if (line < (female ? 7 : 5) * taper * (1 - 0.2 * cos(0.36 * x)) && line > -(female ? 7 : 5) * taper)
          return clamp(round(16.9 + ny * 1.7 + (line < 0 ? 1.6 : 0)), 15, 20);
        if (line < -6 && line > -13 && x < 16) value -= 1.5;
      }
      if (x < 15 && z > 6 && abs(py - nose + 9) < 6 && ny < -0.6)
        return ny < -0.72 && abs(x - 8) < 4 ? 36 : 37;
      if (x < 9 && py > nose && y < 3 && ny > -0.2) value += 1.6;
      if (x < 12 && abs(py - nose) < 5 && light > 0.5) return 39;
      if (dx > 8 && lift < 16 && lift > -9 && y < 24) {
        const curve = lift + 4.5 - 2.6 * sin(0.16 * dx);
        if (abs(curve) < 1.4 && dx > 17) return 29;
        if (lift > 1 && lift < 6 && dx > 19) return 25;
      }
      const blush = hypot((dx - 5) / 19, (y + 21 - 0.3 * dx) / 10);
      if (blush < 0.94 && light > 0.46) value += 0.75;
      if (blush < 0.78 && light > 0.43 && female) return blush < 0.4 ? 34 : 33;
    }
    // Recessed openings below the ear. A thin fold of pearl catches the light.
    if (along > 54 && along < 112 && y < -21 && y > -80) {
      const run = (along - 54) / 56;
      const fold = y + 62 - 33 * run + 6 * sin(run * 3.14);
      for (let i = 0; i < 3; i++) {
        if (run < i * 0.105 || run > 1 - i * 0.08) continue;
        const a = fold - 8 * i;
        if (abs(a) < 1.4) return 23;
        if (a >= 1.4 && a < 3.7) return i === 2 ? 35 : 28;
      }
    }
    // Follow the cheekbone rather than tiling the entire skin with scales.
    if (along > 27 && along < 80) {
      const t = along - 31,
        arc = y + 18 - 0.29 * t - 0.003 * t * t;
      for (let i = 0; i < (pearlRows ? 2 : 1); i++) {
        const j = round((t - i * 4) / 8);
        if (j < 0 || j > 5 - i) continue;
        const r = hypot(t - j * 8 - i * 4, arc + 8 * i + 1.7 * sin(j * 1.5));
        if (r < (j === 3 ? 2.75 : 1.95) - 0.32 * i) return i ? 35 : j % 3 === 0 ? 30 : 32;
        if (i === 0 && r < 3.15) return 27;
      }
    }
    // Feather two washes from the outer eye toward the ear.
    const stream = y + 11 - 0.31 * (along - 45) + 2 * sin(0.16 * along);
    if (along > 40 && along < 96 && nz > 0.08) {
      const width = 12 + 6 * sin(0.054 * (along - 48));
      const distance = hypot(stream / width, (along - 65) / 30);
      if (distance < 0.79 || (distance < 1 && sin(0.43 * along - 0.23 * y) > 0.48))
        return clamp(round(23 + light * 3 + 1.1 * sin(0.26 * y - 0.17 * along) + distance * 2), 23, 29);
    }
    if (y > 19 && x < 19 && y < 46 && pearlRows) {
      const ripple = abs(y - 24 - x * 0.43);
      if (ripple < 1.5 && x < 13) return 29;
      if (hypot(x, y - 34) < 2.3) return 32;
    }
    if (x > 14 && x < 43 && y < -11 && y > -19 && ny > 0.18) value += 1.8;
    if (sockets < 1.45) value -= 1.7 * (1.45 - sockets);
    return clamp(round(value), 1, 14);
  };
}

mkdirSync(out, { recursive: true });
for (const id of Object.keys(faces)) {
  const doc = await io.read(join(village, id + '.glb'));
  const pixels = chart(doc, painter(id));
  for (const key of Object.keys(soundings))
    await writePaint(pixels, palette(key), join(out, id + '-' + key + '.png'));
}
for (const [key, look] of Object.entries(soundings)) {
  const { data, raw } = eyePixels(look.eye);
  await sharp(data, { raw }).toFile(join(out, key + '-eyes.png'));
  await fitFans.texture(out, key, palette(key));
}
for (const id of ['alder', 'lilac']) await fitFans.mesh(village, out, faces[id].frame, id, forms[id][1]);
