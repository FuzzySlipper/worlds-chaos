// Settle the whole body, including the interchangeable head and hair,
// against the same boot soles. The two Studio frames have different walks.
import { readFileSync as read } from 'node:fs';
import { join } from 'node:path';
import { AnimationMixer, Vector3 } from 'three';
import { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';
import { io } from '../glb.mjs';

const dir = 'content/atelier/village';
const book = JSON.parse(read(join(dir, 'roster.json')));
const path = (id) => join(dir, id + '.glb');
function pelvisTrack(doc) {
  return doc
    .getRoot()
    .listAnimations()
    .find((a) => a.getName() === 'Walk')
    .listChannels()
    .find((ch) => ch.getTargetNode().getName() === 'pelvis' && ch.getTargetPath() === 'translation')
    .getSampler();
}

for (const [frame, reference] of [
  ['m', 'surveyor'],
  ['f', 'spencer'],
]) {
  const { scene, animations } = await new GLTFLoader().parseAsync(
    Uint8Array.from(read(path(reference))).buffer,
    '',
  );
  const mixer = new AnimationMixer(scene);
  const walk = animations.find((a) => a.name === 'Walk');
  mixer.clipAction(walk).play();
  const bone = scene.getObjectByName('pelvis'),
    parent = bone.parent;
  const feet = [];
  scene.traverse((mesh) => {
    if (!mesh.isSkinnedMesh) return;
    const positions = mesh.geometry.attributes.position;
    for (let v = 0; v < positions.count; v++) if (positions.getY(v) < 0.08) feet.push([mesh, v]);
  });
  // The contact point can switch from toe to heel between pelvis keys.
  const times = Float32Array.from({ length: 65 }, (_, i) => (i * walk.duration) / 64);
  const values = new Float32Array(times.length * 3);
  const p = new Vector3();
  for (const [i, time] of times.entries()) {
    mixer.setTime(time);
    scene.updateMatrixWorld(true);
    let ground = Infinity;
    for (const [mesh, v] of feet) ground = Math.min(ground, mesh.getVertexPosition(v, p).y);
    parent
      .worldToLocal(p.set(0, -ground, 0))
      .sub(parent.worldToLocal(new Vector3()))
      .add(bone.position)
      .toArray(values, 3 * i);
  }
  const names = Object.keys(book.cuts).filter((k) => book.cuts[k].frame === frame);
  for (const [id, hat] of Object.entries(book.hats)) if (hat.frame === frame) names.push('hats/' + id);
  if (frame === 'm')
    for (const style of Object.keys(book.grooming)) if (style !== 'none') names.push('groom/' + style);
  for (const [key, head] of Object.entries(book.faces))
    if (head.frame === frame) names.push(key, ...head.hair.map((style) => key + '-' + style));
  for (const name of names) {
    const doc = await io.read(path(name));
    const track = pelvisTrack(doc);
    // A fresh cut can share key times with other joints. Detach once,
    // and leave the already grounded pieces alone on a partial rebuild.
    const input = track.getInput(),
      output = track.getOutput();
    if (
      input.getCount() === times.length &&
      output.getArray().every((v, i) => Math.abs(v - values[i]) < 1e-6)
    )
      continue;
    track.setInput(input.clone().setArray(times.slice()));
    track.setOutput(output.clone().setArray(values.slice()));
    for (const old of [input, output]) if (old.listParents().length === 1) old.dispose();
    await io.write(path(name), doc);
  }
}
