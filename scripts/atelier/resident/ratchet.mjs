import { Matrix4, Quaternion, Vector3 } from 'three';
import { attribute } from '../glb.mjs';
const turn = 2 * Math.PI;
// A joint whose local Z points out of the cloth at rest. Instruments
// turn about it at the chest and the accountant's cords hang at the hip.
export function pivotJoint(doc, name, bone, x, y, z, motion) {
  const skin = doc.getRoot().listSkins()[0];
  const parent = skin.listJoints().find((n) => n.getName() === bone);
  const pivot = new Matrix4().makeTranslation(x / 1000, y / 1000, z / 1000);
  const local = new Matrix4().fromArray(parent.getWorldMatrix()).invert().multiply(pivot);
  const driver = doc.createNode(name).setMatrix(local.toArray());
  parent.addChild(driver);
  const old = skin.getInverseBindMatrices();
  const bind = new Float32Array(old.getArray().length + 16);
  bind.set(old.getArray());
  bind.set(pivot.invert().elements, old.getArray().length);
  old.setArray(bind);
  skin.addJoint(driver);
  const axis = new Vector3(0, 0, 1);
  const rest = new Quaternion().fromArray(driver.getRotation());
  for (const clip of doc.getRoot().listAnimations()) {
    const seconds = [],
      angles = [];
    for (const [time, angle] of motion(clip)) {
      const q = rest.clone().multiply(new Quaternion().setFromAxisAngle(axis, angle));
      seconds.push(time);
      angles.push(...q.toArray());
    }
    if (!seconds.length) continue;
    const sampler = doc
      .createAnimationSampler()
      .setInterpolation('LINEAR')
      .setInput(attribute(doc, 'SCALAR', new Float32Array(seconds)))
      .setOutput(attribute(doc, 'VEC4', new Float32Array(angles)));
    clip
      .addSampler(sampler)
      .addChannel(
        doc.createAnimationChannel().setTargetNode(driver).setTargetPath('rotation').setSampler(sampler),
      );
  }
  const rigid = (node) => ({ j: [skin.listJoints().indexOf(node), 0, 0, 0], w: [1, 0, 0, 0] });
  return { fixed: rigid(parent), move: rigid(driver) };
}

export function ratchet(doc, name, teeth, x, y, z) {
  return pivotJoint(doc, name, 'spine_04', x, y, z, function* (clip) {
    // Both instruments settle between steps in an eight-second standing loop.
    if (clip.getName() !== 'Standing-Idle') return;
    for (let n = 0; n <= teeth; n++) {
      const angle = (-turn * n) / teeth;
      yield [(n * 8) / teeth, angle];
      if (n !== teeth) yield [((n + 1) * 8) / teeth - 0.12, angle];
    }
  });
}
