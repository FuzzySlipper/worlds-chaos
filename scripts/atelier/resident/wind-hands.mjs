// Paint only the exposed skin of the fitted cut. The islands for shirt,
// sleeves and the wearer's two hands differ from pattern to pattern.
import { mkdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { Vector3 } from 'three';
import sharp from 'sharp';
import { io } from '../glb.mjs';
import { chart, writePaint } from './face-chart.mjs';
import { fleecePalette } from './fleece.mjs';

const base = 'content/atelier/village',
  out = join(base, 'wind', 'hands');
const { cuts, fleeces } = JSON.parse(readFileSync(join(base, 'roster.json')));
const { abs, round, sin, cos, hypot, max, min } = Math;
const clamp = (v, lo, hi) => max(lo, min(hi, v));
function handChart(doc) {
  const rig = doc.getRoot().listSkins()[0].listJoints();
  const bone = (name) =>
    new Vector3(
      ...rig
        .find((j) => j.getName() === name + '_l')
        .getWorldMatrix()
        .slice(12, 15),
    ).multiplyScalar(1000);
  const wrist = bone('hand');
  const axis = bone('middle_01').sub(wrist),
    scale = axis.length() / 80;
  axis.normalize();
  const across = bone('index_01').sub(bone('pinky_01'));
  const back = new Vector3().crossVectors(across, axis).normalize();
  across.crossVectors(axis, back);
  const offset = new Vector3();
  const fingers = ['index', 'middle', 'ring', 'pinky', 'thumb'].map((f) => {
    const a = bone(f + '_01'),
      b = bone(f + '_03');
    const d = b.clone().sub(a),
      len = d.length();
    return { a, len, d: d.normalize() };
  });
  return chart(
    doc,
    (px, y, z, nx, ny, nz) => {
      const x = abs(px);
      const light = clamp(0.5 + 0.21 * nz + 0.26 * ny + 0.26 * nx * Math.sign(px), 0, 1);
      const p = offset.set(x, y, z).sub(wrist);
      const u = p.dot(across) / scale,
        t = p.dot(axis) / scale;
      const tufts = 0.53 * cos(u * 0.53 + t * 0.03) + 0.36 * sin(0.81 * u - 0.12 * t);
      const palm = p.dot(back) / scale < -9;
      const shade = round(1.5 + 7 * light + tufts - (palm ? 1.4 : 0));
      if (x < 275 || y < 600) return clamp(shade, 1, 12);
      let distance = Infinity,
        along = 0,
        tip = 0,
        index = 0;
      for (const [i, { a, len, d }] of fingers.entries()) {
        const local = offset.set(x, y, z).sub(a);
        const v = local.dot(d),
          r = local.addScaledVector(d, -clamp(v, 0, len + 20)).length();
        if (r < distance) {
          index = i;
          distance = r;
          along = v / scale;
          tip = (v - len) / scale;
        }
      }
      // Taper a cream blaze into the centre of the hand. Dark lines on
      // either side echo the stripe between the eye and the muzzle.
      const mid = u + 4 * sin(t * 0.042),
        edge = abs(mid) - clamp(6 + t * 0.135, 4, 16) + tufts;
      const pale = clamp(round(15 + 4 * light + tufts), 15, 22);
      const dark = clamp(round(29 + light * 3 + tufts), 29, 33);
      if (distance < 24 && along > -6) {
        if (tip > 4) return clamp(24 + round(2 * light + tufts), 23, 28);
        if (tip > 0) return dark;
        if (along > 16 && along < 20) return clamp(shade + 1, 1, 12);
        if (along > 7) return clamp(shade - 1, 1, 12);
        if (index % 2 === 0) return pale;
      }
      if (t > -80 && !palm) {
        if (edge < 0 && t > -60 + abs(mid) * 1.5) return pale;
        if (edge < 5 && edge >= 0 && t > -51 + abs(mid)) return dark;
        if (hypot(abs(u) - 25, t - 51) < 4 || hypot(abs(u) - 29, t - 41) < 3.3) return 22;
      }
      return clamp(shade + (palm ? 1 : 0), 1, 12);
    },
    false,
    'skin',
  );
}

// The old shoes are sewn into the same material as buckles and belts.
// Keep the upper details on their original UVs, cutting away the shoe
// texels below the gaiter. This opens the cleft between the two new toes.
async function upperDetails(doc, id) {
  const visible = chart(doc, (_x, y) => (y > 111 ? 1 : 0), false, 'details');
  const original = await sharp(join(base, id + '.png'))
    .resize(1024, 1024, { kernel: 'nearest' })
    .ensureAlpha()
    .raw()
    .toBuffer();
  for (let i = 0; i < visible.length; i++) if (visible[i] !== 2) original.writeUInt32BE(0, i * 4);
  await sharp(original, { raw: { width: 1024, height: 1024, channels: 4 } })
    .png()
    .toFile(join(out, id + '-upper.png'));
}
mkdirSync(out, { recursive: true });
const patterns = new Map();
for (const [key, cut] of Object.entries(cuts)) {
  const id = cut.pattern ?? key;
  // Use the untrimmed source when it exists. A knee coat may hide
  // lower skin that is still visible with a different outfit.
  if (!patterns.has(id) || id === key) patterns.set(id, key);
}
for (const [id, key] of patterns) {
  const doc = await io.read(join(base, key + '.glb'));
  const cells = handChart(doc);
  for (const [finish, palette] of Object.entries(fleeces))
    await writePaint(cells, fleecePalette(palette), join(out, id + '-' + finish + '.png'));
  await upperDetails(doc, id);
}
