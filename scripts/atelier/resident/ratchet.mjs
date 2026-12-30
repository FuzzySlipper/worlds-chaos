import { Matrix4, Quaternion, Vector3 } from 'three';
import { attribute } from '../glb.mjs';
const turn = 2 * Math.PI;
export function ratchet(doc, name, teeth, x, y, z) {
  const skin = doc.getRoot().listSkins()[0];
  const parent = skin.listJoints().find((n) => n.getName() === 'spine_04');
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
    // Both instruments settle between steps in an eight-second standing loop.
    if (clip.getName() !== 'Standing-Idle') continue;
    const seconds = [],
      angles = [];
    for (let n = 0; n <= teeth; n++) {
      const q = rest.clone().multiply(new Quaternion().setFromAxisAngle(axis, (-turn * n) / teeth));
      seconds.push((n * 8) / teeth);
      angles.push(...q.toArray());
      if (n !== teeth) {
        seconds.push(((n + 1) * 8) / teeth - 0.12);
        angles.push(...q.toArray());
      }
    }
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
