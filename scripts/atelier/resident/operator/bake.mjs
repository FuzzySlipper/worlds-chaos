// Run from the Chaos root after the Green Register fitting. The coat and
// hat stay on the same rig as the bones. Omit the human skin completely.
import { mkdirSync, readFileSync } from 'node:fs';
import { prune } from '@gltf-transform/functions';
import { io, primitive, attribute } from '../../glb.mjs';
import { anatomy } from './anatomy.mjs';
import { paint } from './bone-paint.mjs';
import { motion, addCycle, tool } from './winding.mjs';
import { fitKit } from './reserve/kit.mjs';

const root = 'content/atelier/village/',
  target = root + 'operator/';
mkdirSync(target, { recursive: true });
async function save(doc, name, dress = false) {
  addCycle(doc, cycle, 'Winding');
  if (dress) addCycle(doc, salute, 'Salute');
  doc.setLogger({ debug() {}, info() {}, warn: console.warn, error: console.error });
  await doc.transform(prune({ keepAttributes: true, keepLeaves: true }));
  await io.write(target + name + '.glb', doc);
}
// The fitted medium frame has the same landmarks and clips for every
// cut. Start from a clean rig with no existing instrument or face keys.
const read = (id) => io.read(root + id + '.glb');
const rig = await read('fitter'),
  boneMesh = rig.getRoot().listMeshes()[0];
const cycle = await motion(rig);
const salute = await motion(rig, 'Salute');
await tool(target + 'crank.glb');
for (const p of boneMesh.listPrimitives()) p.dispose();
boneMesh.setWeights([]).setExtras({}).setName('Second shift');
rig.getRoot().setExtras({});
const bones = await anatomy(process.argv[2], rig.getRoot().listSkins()[0]);
const surface = await paint(bones, target + 'bone.png');
primitive(rig, boneMesh, rig.createMaterial('bone').setDoubleSided(true), surface);
// Keep the crown under the cap and the occiput on the atlas. A change
// of breadth at the cheek or lower jaw carries the teeth with it.
const head = rig
  .getRoot()
  .listSkins()[0]
  .listJoints()
  .findIndex((j) => j.getName() === 'head');
const variants = [
  ['oak', -0.061, 0.042, -0.098, -0.003, 0.003],
  ['alder', -0.027, 0.022, 0.046, 0.005, -0.002],
  ['ash', 0.056, -0.031, 0.081, 0.002, 0.001],
];
const face = boneMesh.listPrimitives()[0];
for (const [name, breadth, length, jaw, bridge, slant] of variants) {
  const delta = new Float32Array(surface.positions.length);
  for (let i = 0; i < delta.length / 3; i++) {
    if (surface.joints[4 * i] !== head) continue;
    const x = surface.positions[3 * i],
      y = surface.positions[3 * i + 1],
      z = surface.positions[3 * i + 2];
    const mask =
      Math.min(1, Math.max(0, (1.652 - y) / 0.05)) * Math.min(1, Math.max(0, (z + 0.012) / 0.064));
    const chin = Math.min(1, Math.max(0, (1.557 - y) / 0.046));
    delta[i * 3] = mask * (x * (breadth + chin * jaw) + slant * chin);
    delta[i * 3 + 1] = mask * ((y - 1.594) * length + x * slant * 6);
    delta[i * 3 + 2] = mask * (bridge * (1 - chin) + chin * 0.021 * jaw);
  }
  face.addTarget(rig.createPrimitiveTarget(name).setAttribute('POSITION', attribute(rig, 'VEC3', delta)));
}
boneMesh.setWeights(variants.map(() => 0));
await save(rig, 'bone', true);

async function fit(id, shape, hat = false) {
  const doc = await read(id);
  doc.getRoot().setExtras({});
  for (const mesh of doc.getRoot().listMeshes()) {
    const index = mesh.getExtras().targetNames.indexOf(shape);
    mesh.setWeights([]).setExtras({});
    for (const p of mesh.listPrimitives()) {
      if (p.getMaterial().getName() === 'skin') {
        p.dispose();
        continue;
      }
      const pos = p.getAttribute('POSITION').getArray();
      const delta = p.listTargets()[index].getAttribute('POSITION').getArray();
      for (let i = 0; i < pos.length; i++) pos[i] += delta[i];
      if (hat)
        for (let i = 0; i < pos.length; i += 3) {
          pos[i] *= 0.874;
          pos[i + 1] = 1.65 + (pos[i + 1] - 1.65) * 0.93 - 0.021;
          pos[i + 2] = pos[i + 2] * 0.924 - 0.006;
        }
      // A worn coat has a visible inside at the neck and at the wrist.
      // Let the lining fall into shade where the living body used to be.
      if (!hat) {
        const colours = new Float32Array(pos.length).fill(1);
        for (let i = 0; i < pos.length; i += 3) {
          const d = Math.hypot(pos[i], pos[i + 2]);
          const shade =
            Math.min(1, Math.max(0, (pos[i + 1] - 1.41) / 0.06)) *
            Math.min(1, Math.max(0, (0.146 - d) / 0.066));
          colours.fill(1 - 0.76 * shade, i, i + 3);
        }
        p.setAttribute('COLOR_0', attribute(doc, 'VEC3', colours));
      }
      for (const t of p.listTargets()) t.dispose();
      p.setExtras({});
    }
  }
  return doc;
}
const jobs = JSON.parse(readFileSync(target + 'shift.json'));
const ranks = JSON.parse(readFileSync(target + 'reserve.json'));
const uniforms = new Set(ranks.map((p) => p.cut));
for (const job of jobs) {
  if (!uniforms.has(job.cut)) await save(await fit(job.cut, job.build), job.cut);
  if (job.hat) await save(await fit('hats/' + job.hat, job.face, true), job.hat);
}
mkdirSync(target + 'kit', { recursive: true });
for (const id of uniforms) {
  const coat = await fit(id, 'm-regular');
  await save(coat, id, true);
}
for (const job of ranks) {
  const kit = await fit(job.cut, 'm-regular');
  fitKit(kit, job);
  await save(kit, 'kit/' + job.name, true);
}
