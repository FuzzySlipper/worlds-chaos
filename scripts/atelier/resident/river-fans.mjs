// A folded fan just behind each cheek. Reuse the head joint and walking
// clips of each fitted frame. Keep the high ray tucked below hat level.
import { join } from 'node:path';
import { prune } from '@gltf-transform/functions';
import { BufferGeometry, Float32BufferAttribute } from 'three';
import sharp from 'sharp';
import { io, primitive } from '../glb.mjs';

const { round, sin, PI, abs, min } = Math;
const spans = 5;
async function texture(out, key, palette) {
  const width = 64,
    height = 16 * spans + 1;
  const buf = Buffer.alloc(width * height * 4);
  for (let y = 0; y < height; y++)
    for (let x = 0; x < width; x++) {
      const t = x / (width - 1),
        rib = abs(y - 16 * round(y / 16));
      let colour = round(23 + 3.4 * t + 0.21 * rib + 0.6 * sin(0.23 * x + 0.04 * y));
      let alpha = round(235 - 93 * t - 5 * rib);
      if (x > 57) {
        colour = 31;
        alpha = 146;
      }
      if (rib < 2) {
        colour = t < 0.29 ? 25 : t < 0.68 ? 29 : 35;
        alpha = 242;
      }
      if (rib === 0) {
        colour = t < 0.32 ? 29 : t < 0.6 ? 35 : 30;
        alpha = 246;
      }
      if ((x - 50) ** 2 + (rib - 6) ** 2 < 5 || x > 61) {
        colour = 32;
        alpha = 242;
      }
      buf.set([...palette[colour], alpha], 4 * (x + y * width));
    }
  await sharp(buf, { raw: { width, height, channels: 4 } }).toFile(join(out, key + '-fans.png'));
}
async function mesh(village, out, frame, id, level) {
  const doc = await io.read(join(village, id + '.glb')),
    root = doc.getRoot();
  const skin = root.listSkins()[0],
    joint = skin.listJoints().findIndex((j) => j.getName() === 'head');
  // Some fittings put the body and the skeleton on the same parent.
  for (const node of root.listNodes())
    if (node.getMesh()) {
      if (node.listChildren().length) node.setMesh(null).setSkin(null);
      else node.dispose();
    }
  const fan = doc.createMesh('river-fans');
  root.listScenes()[0].addChild(doc.createNode('river-fans').setMesh(fan).setSkin(skin));
  const positions = [],
    colors = [],
    joints = [],
    weights = [],
    uv = [],
    indices = [];
  const ends = [
    [44, 18, -86],
    [66, 9, -105],
    [73, -11, -100],
    [67, -40, -93],
    [57, -80, -90],
    [36, -105, -56],
  ];
  const steps = 19,
    rows = spans * 8;
  for (const side of [-1, 1]) {
    for (let j = 0; j <= rows; j++) {
      const k = min(spans - 1, Math.floor(j / 8)),
        v = j / 8 - k;
      const [dx, dy, dz] = ends[k].map((a, i) => a + (ends[k + 1][i] - a) * v);
      const pleat = sin(PI * v),
        h = j / rows;
      for (let i = 0; i <= steps; i++) {
        const t = i / steps,
          s = t - (0.125 + 0.12 * h) * pleat * t ** 4;
        const x = (frame === 'm' ? 78 : 69) + dx * s + (8 + 9 * h) * sin(PI * s) - 3 * pleat * sin(PI * s);
        const y = level + (-6 - 36 * h) * (1 - s) + dy * s + sin(PI * s) * (-5 + 24 * h);
        const z = 7 + dz * s + 3 * sin(PI * s) * pleat;
        const a = positions.length / 3,
          b = a + steps + 1;
        positions.push((side * x) / 1000, y / 1000, z / 1000);
        colors.push(1, 1, 1);
        joints.push(joint, 0, 0, 0);
        weights.push(1, 0, 0, 0);
        uv.push((0.5 + t * 63) / 64, (0.5 + h * 80) / 81);
        if (j < rows && i < steps)
          indices.push(...(side > 0 ? [a, b, a + 1, b, b + 1, a + 1] : [a, a + 1, b, b, a + 1, b + 1]));
      }
    }
  }
  const shape = new BufferGeometry();
  shape.setAttribute('position', new Float32BufferAttribute(positions, 3));
  shape.setIndex(indices);
  shape.computeVertexNormals();
  primitive(doc, fan, doc.createMaterial('fans').setDoubleSided(true).setAlphaMode('BLEND'), {
    positions,
    colors,
    uv,
    joints,
    weights,
    indices,
    normals: shape.attributes.normal.array,
  });
  await doc.transform(prune({ keepAttributes: true, keepLeaves: true }));
  await io.write(join(out, 'fans-' + frame + '.glb'), doc);
}
export const fitFans = { texture, mesh };
