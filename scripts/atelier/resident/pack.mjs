// Keep the whole dressed figure on one animated skeleton for the room study.
import { readFileSync as read, writeFileSync as write } from 'node:fs';
import { join, resolve } from 'node:path';
import { createRequire } from 'node:module';
import { fileURLToPath } from 'node:url';
import { NodeIO } from '@gltf-transform/core';
import sharp from 'sharp';
import { shapeBeard } from './beard.mjs';
import { relax, spectacles } from './fit.mjs';

const [studio, game] = process.argv.slice(2).map((v) => resolve(v));
const src = join(studio, 'packages/parahuman/src');
const donor = join(game, 'authoring/tools/people');
const { build } = createRequire(join(studio, 'package.json'))('esbuild');
const bundle = await build({
  stdin: {
    contents:
      "export {makeLightCopy} from './light/index'; export {encodePng,decodePng} from './skin/png';",
    resolveDir: src,
    loader: 'ts',
  },
  plugins: [
    {
      name: 'point-pack',
      setup(b) {
        b.onResolve({ filter: /^[.]\/pixels$/ }, ({ importer }) =>
          importer === join(src, 'light/atlas.ts')
            ? { path: fileURLToPath(new URL('point.mjs', import.meta.url)) }
            : undefined,
        );
      },
    },
  ],
  nodePaths: [join(studio, 'packages/parahuman/node_modules')],
  bundle: true,
  platform: 'node',
  format: 'esm',
  write: false,
});
const { makeLightCopy, encodePng, decodePng } = await import(
  'data:text/javascript;base64,' + Buffer.from(bundle.outputFiles[0].contents).toString('base64')
);
const { open } = await import(join(donor, 'fit-glb.mjs'));
const recipe = JSON.parse(read(new URL('ivar.json', import.meta.url)));
const dir = 'local/resident/bake/ivar';
const source = open(dir + '/atelier.glb');
const { j } = source;
// The painter already draws the brow onto the skin. Drop the stock
// brow strips before the light copy folds them into the face.
const brows = source.mesh('hair.eyebrows').node;
delete brows.mesh;
delete brows.skin;
const frame = JSON.parse(read(dir + '/frame.json'));
delete source.mesh('hair.main').mat.normalTexture;
// Studio's demo eyeballs use vertex colour. Give the intact globes a
// frontal projection and hazel paint before the copy packs its atlas.
// Centre the pupil in one unbroken cell on the 25 mm globe.
const steps = 1 + 2 * Math.round(((2000 * frame.eyeRadius) / recipe.pitchMm - 1) * 0.5);
// An exact multiple of 3, 5 and 7 keeps the centre and the edges aligned
// across the study's eye sizes and holds the packed UV footprint steady.
const size = 105;
const pixels = new Uint8Array(size * size * 4);
const mid = (steps - 1) / 2;
for (let y = 0; y < size; y++)
  for (let x = 0; x < size; x++) {
    const dx = Math.floor((x * steps) / size) - mid,
      dy = Math.floor((y * steps) / size) - mid;
    const r = Math.hypot(dx, dy) / steps;
    const rgb =
      dx === -1 && dy === -1
        ? [136, 117, 85]
        : r < 0.12
          ? [34, 25, 22]
          : r < 0.24
            ? [73, 62, 43]
            : [169, 157, 136];
    pixels.set([...rgb, 255], (y * size + x) * 4);
  }
const iris = encodePng({ width: size, height: size, channels: 4, data: pixels });
const picture = j.images.push({ mimeType: 'image/png', bufferView: source.add(iris) }) - 1;
const eyeTexture = j.textures.push({ source: picture }) - 1;
for (const side of ['Left', 'Right']) {
  const eye = source.mesh('eye' + side + '_lod0_mesh'),
    pos = eye.POSITION;
  const uv = new Float32Array((pos.length / 3) * 2);
  for (let axis = 0; axis < 2; axis++) {
    const coords = pos.filter((_, i) => i % 3 === axis),
      lo = Math.min(...coords),
      hi = Math.max(...coords);
    for (let i = 0; i < coords.length; i++) {
      const t = (coords[i] - lo) / (hi - lo);
      uv[2 * i + axis] = axis ? 1 - t : t;
    }
  }
  delete eye.p.attributes.COLOR_0;
  eye.p.attributes.TEXCOORD_0 =
    j.accessors.push({
      bufferView: source.add(uv),
      componentType: 5126,
      type: 'VEC2',
      count: uv.length / 2,
    }) - 1;
  eye.mat.pbrMetallicRoughness = {
    baseColorTexture: { index: eyeTexture },
    metallicFactor: 0,
    roughnessFactor: 0.68,
  };
}
const pictures = new Map();
for (let i = 0; i < j.images.length; i++) {
  if (j.images[i].mimeType !== 'image/jpeg') continue;
  const { data, info } = await sharp(source.image(i))
    .ensureAlpha()
    .raw()
    .toBuffer({ resolveWithObject: true });
  pictures.set(i, { width: info.width, height: info.height, data, channels: 4 });
}
const { glb, report } = await makeLightCopy(source.save(), {
  triangles: 46000,
  cleanFace: false,
  picture: 4096,
  pictures,
  decode: decodePng,
  keepCovered: ['garment.trousers'],
});
console.log(report);
const io = new NodeIO();
const doc = await io.readBinary(glb),
  root = doc.getRoot();
const pigment = root.listMaterials()[0],
  atlas = pigment.getBaseColorTexture();
write('content/atelier/ivar.png', atlas.getImage());
pigment.setBaseColorTexture(null);
atlas.dispose();
const face = pigment.clone().setName('complexion');
root
  .listMeshes()
  .find((mesh) => mesh.getName() === 'face')
  .listPrimitives()[0]
  .setMaterial(face);
// The neck seam crosses the split between the morphing head and body.
for (const name of ['figure', 'face']) {
  const mesh = root.listMeshes().find((m) => m.getName() === name);
  shapeBeard(mesh.listPrimitives()[0].getAttribute('POSITION').getArray(), frame);
}
// Fade the scalp with its vertex colours. Reuse the stepped locks across
// both materials, with the same point sampling as the rest of the figure.
write('content/atelier/ivar-dry.png', read(dir + '/dry.png'));
for (const name of ['main', 'scalp']) {
  const mat = root
    .listMeshes()
    .find((m) => m.getName() === 'hair.' + name)
    .listPrimitives()[0]
    .getMaterial();
  const map = mat.getBaseColorTexture();
  mat.setBaseColorTexture(null);
  map.dispose();
}
relax(root);
spectacles(doc);
await io.write('content/atelier/ivar.glb', doc);
