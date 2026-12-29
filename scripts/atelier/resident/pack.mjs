// Keep the whole dressed figure on one animated skeleton for the room study.
import { readFileSync as read, writeFileSync as write } from 'node:fs';
import { join, resolve } from 'node:path';
import { createRequire } from 'node:module';
import { attribute } from '../glb.mjs';
import { NodeIO } from '@gltf-transform/core';
import sharp from 'sharp';
import { relax, spectacles } from './fit.mjs';

const [studio, game] = process.argv.slice(2).map((v) => resolve(v));
const src = join(studio, 'packages/parahuman/src');
const donor = join(game, 'authoring/tools/people');
const { build } = createRequire(join(studio, 'package.json'))('esbuild');
const bundle = await build({
  stdin: {
    contents:
      "export {whiskers} from 'gear/whiskers.js'; export {open} from 'gear/part.js'; export {makeLightCopy} from './light/index'; export {encodePng,decodePng} from './skin/png';",
    resolveDir: src,
    loader: 'ts',
  },
  alias: { gear: join(donor, 'gear'), '@studio': src },
  nodePaths: [join(studio, 'packages/parahuman/node_modules')],
  bundle: true,
  platform: 'node',
  format: 'esm',
  write: false,
});
const {
  makeLightCopy,
  encodePng,
  decodePng,
  whiskers,
  open: openRig,
} = await import(
  'data:text/javascript;base64,' + Buffer.from(bundle.outputFiles[0].contents).toString('base64')
);
const { open } = await import(join(donor, 'fit-glb.mjs'));
const { eyePaint } = await import(join(donor, 'irises.mjs'));
const dir = 'local/resident/bake/ivar';
const source = open(dir + '/atelier.glb');
const { j } = source;
// Apply the dry strokes to the locks while retaining the cut of each strand.
const hair = source.mesh('hair.main').mat;
const imageId = j.textures[hair.pbrMetallicRoughness.baseColorTexture.index].source;
const mask = decodePng(source.image(imageId)),
  dry = decodePng(read(dir + '/dry.png'));
for (let i = 3; i < dry.data.length; i += 4) dry.data[i] = mask.data[i];
j.images[imageId].bufferView = source.add(encodePng(dry));
delete hair.normalTexture;
// Studio's demo eyeballs use vertex colour. Give the intact globes a
// frontal projection and hazel paint before the copy packs its atlas.
const iris = eyePaint(dir, encodePng);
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
// Grow short whiskers on the actual upper lip in place of the smooth
// placeholder. Use the full head for surface samples before reduction.
const frame = JSON.parse(read(dir + '/frame.json'));
const stubble = whiskers(
  openRig(dir + '/atelier.glb'),
  {
    ...frame,
    eyes: frame.eyeL[1],
    seed: 93113,
    lipDepth: 0.131,
    tint: [0.095, 0.071, 0.052],
    silver: 0.23,
  },
  'trim',
  read(dir + '/dry.png'),
);
const shape = stubble.shape;
const part = root
  .listMeshes()
  .find((mesh) => mesh.getName() === 'hair.moustache')
  .listPrimitives()[0];
const old = [part.getIndices(), ...part.listAttributes()];
for (const [id, name, type] of [
  ['POSITION', 'position', 'VEC3'],
  ['NORMAL', 'normal', 'VEC3'],
  ['TEXCOORD_0', 'uv', 'VEC2'],
  ['COLOR_0', 'color', 'VEC3'],
  ['JOINTS_0', 'bones', 'VEC4'],
  ['WEIGHTS_0', 'weights', 'VEC4'],
])
  part.setAttribute(id, attribute(doc, type, shape.getAttribute(name).array));
part.setIndices(attribute(doc, 'SCALAR', shape.index.array));
for (const a of old) a.dispose();
write('content/atelier/ivar-dry.png', stubble.picture.bytes);
part.getMaterial().setBaseColorFactor([1, 1, 1, 1]).setRoughnessFactor(0.94).setDoubleSided(true);
relax(root);
spectacles(doc);
await io.write('content/atelier/ivar.glb', doc);
