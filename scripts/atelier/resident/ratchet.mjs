import { Matrix4, Quaternion, Vector3 } from 'three';
import { attribute } from '../glb.mjs';
const turn = 2 * Math.PI;
// A joint whose local Z points out of the cloth at rest. Instruments
// turn about it at the chest and the accountant's cords hang at the hip.
export function pivotJoint(doc, name, bone, x, y, z, motion) {
  const axis = new Vector3(0, 0, 1);
  return movingJoint(doc, name, bone, x, y, z, motion, 'rotation', (driver) => {
    const rest = new Quaternion().fromArray(driver.getRotation());
    return (angle) => rest.clone().multiply(new Quaternion().setFromAxisAngle(axis, angle)).toArray();
  });
}

// The carrier's letter travels in millimetres along the tunic in
// bind space. Convert its displacement into the parent's local frame.
export function liftJoint(doc, name, bone, x, y, z, motion) {
  return movingJoint(doc, name, bone, x, y, z, motion, 'translation', (_, parent) => {
    const inverse = new Matrix4().fromArray(parent.getWorldMatrix()).invert();
    return (rise) => new Vector3(x, y + rise, z).multiplyScalar(0.001).applyMatrix4(inverse).toArray();
  });
}

function movingJoint(doc, name, bone, x, y, z, motion, path, pose) {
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
  const sample = pose(driver, parent);
  for (const clip of doc.getRoot().listAnimations()) {
    const seconds = [],
      values = [];
    for (const [time, position] of motion(clip)) {
      seconds.push(time);
      values.push(...sample(position));
    }
    if (!seconds.length) continue;
    const sampler = doc
      .createAnimationSampler()
      .setInterpolation('LINEAR')
      .setInput(attribute(doc, 'SCALAR', new Float32Array(seconds)))
      .setOutput(attribute(doc, path === 'rotation' ? 'VEC4' : 'VEC3', new Float32Array(values)));
    clip
      .addSampler(sampler)
      .addChannel(doc.createAnimationChannel().setTargetNode(driver).setTargetPath(path).setSampler(sampler));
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
