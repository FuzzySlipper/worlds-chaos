// The stock walk is in place. Plant its lowest boot on the ground at
// each pelvis key, retaining the motion of both legs and the skirt hem.
import { AnimationMixer, Vector3 } from 'three';
import { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';

export async function plantBoots(io, doc, triangles) {
  const bytes = await io.writeBinary(doc);
  const { scene, animations } = await new GLTFLoader().parseAsync(Uint8Array.from(bytes).buffer, '');
  const body = scene.getObjectByName('Character');
  const pelvis = scene.getObjectByName('pelvis');
  const sampler = doc
    .getRoot()
    .listAnimations()
    .find((a) => a.getName() === 'Walk')
    .listChannels()
    .find((ch) => ch.getTargetNode().getName() === 'pelvis' && ch.getTargetPath() === 'translation')
    .getSampler();
  const output = sampler.getOutput().clone();
  sampler.setOutput(output);
  const mixer = new AnimationMixer(scene);
  mixer.clipAction(animations.find((a) => a.name === 'Walk')).play();
  const v = new Vector3(),
    boots = new Set(triangles),
    shift = new Vector3(),
    origin = new Vector3();
  const values = output.getArray();
  for (const [key, time] of sampler.getInput().getArray().entries()) {
    mixer.setTime(time);
    scene.updateMatrixWorld(true);
    let ground = Infinity;
    for (const i of boots)
      ground = Math.min(ground, body.getVertexPosition(i, v).applyMatrix4(body.matrixWorld).y);
    // Translate the world vertical back into the imported parent space.
    const parent = pelvis.parent;
    parent.worldToLocal(origin.set(0, 0, 0));
    parent.worldToLocal(shift.set(0, -ground, 0)).sub(origin);
    shift.add(v.fromArray(values, key * 3)).toArray(values, key * 3);
  }
}
