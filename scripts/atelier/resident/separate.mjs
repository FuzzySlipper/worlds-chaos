// Studio bakes one clothed person. Export interchangeable pieces on the
// same bind frame as Wandering's fitted wardrobe. Use our grouped paint,
// matched eye slot and relaxed idle on each of the two village frames.
import { mkdirSync, readFileSync as read, writeFileSync as write } from 'node:fs';
import { join, resolve } from 'node:path';
import { compactPrimitive, prune, resample } from '@gltf-transform/functions';
import { io, attribute } from '../glb.mjs';
import { light, jpegMaps } from './light.mjs';
import { fitting, neighbours, townCuts } from './neighbours.mjs';
import { relax } from './fit.mjs';
import { fitEyes } from './eyes.mjs';
import { clearEyes } from './fringe.mjs';
import { skirtFold, straps } from './trades.mjs';

const [studio, game] = process.argv.slice(2, 4).map((v) => resolve(v));
const donor = join(game, 'authoring/tools/people');
const { open, index } = await import(join(donor, 'fit-glb.mjs'));
const { coveredThighs, fitSkirt, fitApron, fitHem, updateBounds } = await import(join(donor, 'skirt.mjs'));
const { fitOuter } = await import(join(donor, 'coat.mjs'));
const { makeLightCopy, decodePng } = await light(studio);
const tailor = join(game, 'authoring/assets/parahuman-work/metahuman-tailoring');
const out = 'content/atelier/village';
mkdirSync(out, { recursive: true });
const slots = ['details', 'outer', 'shirt', 'legs', 'skin'];
const plain = process.argv.includes('--plain');
const key = (p, i) => p.subarray(i * 3, i * 3 + 3).join(',');
const faceTile = (body, tri) => tri.reduce((sum, i) => sum + body.TEXCOORD_0[2 * i], 0) / 3 < 0.505;

function keep(src, match) {
  for (const node of src.j.nodes)
    if (node.mesh != null && !match(node.name)) {
      delete node.skin;
      delete node.mesh;
      delete node.weights;
    }
  src.j.animations = src.j.animations.filter((a) => a.name === 'Standing-Idle' || a.name === 'Walk');
}
async function reduce(src, triangles, keepCovered = []) {
  const { glb, report } = await makeLightCopy(src.save(), {
    triangles,
    pictures: await jpegMaps(src),
    cleanFace: false,
    picture: 2048,
    decode: decodePng,
    keepCovered,
  });
  console.log(report.triangles, report.pieces.map((p) => p.name + '=' + p.after).join(' '));
  return Buffer.from(glb);
}
const exportPiece = async (doc, name, female) => {
  relax(doc.getRoot(), female);
  for (const tex of doc.getRoot().listTextures()) tex.dispose();
  await doc.transform(
    resample({ tolerance: 0.000001, cleanup: false }),
    prune({ keepAttributes: true, keepLeaves: true }),
  );
  const path =
    townCuts[name] || plain ? join('local/resident/village', name, 'plain.glb') : join(out, name + '.glb');
  if (plain) mkdirSync(join('local/resident/village', name), { recursive: true });
  await io.write(path, doc);
};
function saveAtlas(doc, name) {
  const material = doc.getRoot().listMaterials()[0];
  // A second fitting of a village pattern shares the original paint.
  if (!plain) write(join(out, name + '.png'), material.getBaseColorTexture().getImage());
  material.setBaseColorTexture(null);
}

for (const id of process.argv.slice(4).filter((v) => !v.startsWith('--'))) {
  const recipe = fitting(id);
  const dir = join('local/resident/village', id, id);
  const cut = recipe.outfit.split('/').pop();
  const plan = JSON.parse(read(join(tailor, recipe.outfit, '../frame.json')));
  const female = neighbours[townCuts[id]?.[0] ?? id].frame === 'f';
  const fit = plan.fits.find((f) => f.cut === cut);
  const { apron } = fit;
  // Give the whole skirt weight across both legs. Its partner coat
  // must spread over the same folds when the wearer changes stride.
  const skirt = fit.skirt && { ...fit.skirt, follow: 0.56, crossWidth: 0.19, flareX: 0.14, flareZ: 0.22 };
  const outerFit =
    fit.outerFit ??
    (female && fit.dyeParts?.outer?.includes('coat') ? { waist: 1.025, room: 0.025, knee: 0.012 } : null);
  const zones = fit.dyeParts ?? { outer: ['coat', 'waistcoat'], shirt: ['shirt'], legs: ['trousers'] };
  const nameAt = new Map();
  for (const zone of slots)
    for (const garment of zones[zone] ?? []) nameAt.set('garment.' + garment, slots.indexOf(zone));

  // All cuts on the frame supply their own exposed skin below this
  // reference collar. The triangles above the boundary stay on the head.
  const collar = open(
    join(tailor, female ? 'fitted-botanist/prepared/dress.glb' : 'fitted-eight/prepared/victor.glb'),
  ).mesh('Character');
  const seam = new Set();
  for (let t = 0; t < collar.tris.length; t += 3) {
    const tri = collar.tris.subarray(t, t + 3);
    if (faceTile(collar, tri)) seam.add(tri.join());
  }
  const input = join(dir, 'atelier.glb');
  function split(head) {
    const src = open(input);
    const body = src.mesh('Character'),
      part = head ? collar : body;
    const hide = skirt && !head ? coveredThighs(src, body, skirt) : null;
    const kept = [];
    for (let t = 0; t < part.tris.length; t += 3) {
      const tri = part.tris.subarray(t, t + 3);
      if (hide && tri.every(hide)) continue;
      if (seam.has(tri.join()) === head) kept.push(...tri);
    }
    body.p.indices = index(src, body, kept);
    if (!head) {
      delete body.p.targets;
      delete src.j.meshes[body.node.mesh].weights;
      for (const clip of src.j.animations)
        clip.channels = clip.channels.filter((c) => c.target.path !== 'weights');
    }
    keep(src, (n) => n === 'Character' || (head ? /^(eye|teeth)/.test(n) : n.startsWith('garment.')));
    return src;
  }

  if (!townCuts[id] && !plain && !process.argv.includes('--cut')) {
    const head = split(true);
    const face = await io.readBinary(await reduce(head, 14800, ['Character']));
    saveAtlas(face, id);
    fitEyes(face, head, recipe.irisDropMm);
    await exportPiece(face, id, female);
    if (process.argv.includes('--head')) continue;
    write(join(out, id + '-dry.png'), read(join(dir, 'dry.png')));
    for (const style of ['atelier', 'alternate']) {
      const src = open(join(dir, style + '.glb'));
      keep(src, (n) => n === 'hair.main' || n === 'hair.scalp');
      for (const a of src.j.animations) a.channels = a.channels.filter((c) => c.target.path !== 'weights');
      for (const name of ['hair.main', 'hair.scalp']) {
        const m = src.mesh(name).mat;
        delete m.normalTexture;
        delete m.pbrMetallicRoughness.baseColorTexture;
      }
      const hair = await io.readBinary(await reduce(src, 5500));
      clearEyes(hair, JSON.parse(read(join(dir, 'frame.json'))));
      await exportPiece(
        hair,
        id + '-' + fitting(id, style === 'alternate').params['style.hairStyle'],
        female,
      );
    }
  }
  const clothes = open(split(false).save()),
    byPosition = new Map();
  for (const n of clothes.j.nodes)
    if (n.mesh != null) {
      const name = n.name.replace(/\.(lining|pieces)$/, '');
      const positions = clothes.mesh(n.name).POSITION;
      for (let i = 0; i < positions.length / 3; i++) byPosition.set(key(positions, i), name);
    }
  const packed = open(
    await reduce(clothes, 22500, ['garment.trousers', 'garment.skirt', 'garment.apron', 'garment.robe']),
  );
  const body = packed.mesh('Character');
  const batches = slots.map(() => []);
  for (let t = 0; t < body.tris.length; t += 3) {
    const tri = body.tris.subarray(t, t + 3);
    const name = byPosition.get(key(body.POSITION, tri[0]));
    const zone = name === 'Character' ? 4 : (nameAt.get(name) ?? 0);
    batches[zone].push(...tri);
  }
  const panel = skirt ? batches[nameAt.get('garment.' + skirt.garment)] : null;
  if (skirt) {
    if (cut === 'market') skirtFold(body, panel);
    fitSkirt(packed, body, panel, batches[nameAt.get('garment.belt')], skirt);
  }
  if (apron) {
    const bib = clothes.mesh('garment.apron');
    const lift = straps(body, bib, batches[1]);
    fitApron(bib, packed, body, batches, { ...plan.apron, ...apron }, skirt);
    lift();
  }
  if (outerFit) fitOuter(packed, body, batches, outerFit, skirt);
  if (cut === 'trade') {
    // The settled waistcoat catches a fold of the right sleeve. Bring
    // that side seam back against the ribs before fitting wider arms.
    const p = body.POSITION;
    for (const i of new Set(batches[1])) {
      const x = -p[3 * i],
        y = p[3 * i + 1],
        z = p[3 * i + 2];
      const side = Math.max(0, 1 - ((y - 1.185) / 0.135) ** 2 - ((z - 0.032) / 0.128) ** 2);
      if (x > 0.174) p[3 * i] += (x - 0.174) * side * side;
    }
  }
  if (skirt?.hemClearance) fitHem(body, panel, skirt);
  updateBounds(packed, body);
  const doc = await io.readBinary(packed.save());
  const pattern = townCuts[id] ? id : cut;
  saveAtlas(doc, pattern);
  const mesh = doc.getRoot().listMeshes()[0],
    prim = mesh.listPrimitives()[0];
  for (const [i, name] of slots.entries()) {
    const part = prim.clone().setIndices(attribute(doc, 'SCALAR', new Uint32Array(batches[i])));
    mesh.addPrimitive(compactPrimitive(part.setMaterial(prim.getMaterial().clone().setName(name))));
  }
  mesh.removePrimitive(prim);
  await exportPiece(doc, pattern, female);
  console.log(
    id,
    cut,
    batches.map((v) => v.length / 3),
  );
}
