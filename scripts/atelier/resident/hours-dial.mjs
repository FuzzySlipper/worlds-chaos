// The dial's hand is a child of the existing chest joint. The game
// and Wardrobe both read its motion from the garment's standing pose.
import { Matrix4, Quaternion, Vector3 } from 'three';
import { attribute } from '../glb.mjs';
const turn = 2 * Math.PI;
export function dial(doc, { oval, patch, notions }, x, y, z) {
  const start = notions.positions.length / 3;
  const skin = doc.getRoot().listSkins()[0];
  const parent = skin.listJoints().find((n) => n.getName() === 'spine_04');
  const pivot = new Matrix4().makeTranslation(x / 1000, y / 1000, z / 1000);
  const local = new Matrix4().fromArray(parent.getWorldMatrix()).invert().multiply(pivot);
  const driver = doc.createNode('Hour hand').setMatrix(local.toArray());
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
    // One tooth every half second. Keep the timing independent of stride.
    if (clip.getName() !== 'Standing-Idle') continue;
    const seconds = [],
      angles = [];
    for (let n = 0; n <= 16; n++) {
      const q = rest.clone().multiply(new Quaternion().setFromAxisAngle(axis, (-turn * n) / 16));
      seconds.push(n * 0.5);
      angles.push(...q.toArray());
      if (n !== 16) {
        seconds.push(n * 0.5 + 0.38);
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
  const fixed = rigid(parent),
    move = rigid(driver);
  function ring(p, r, width, lift, bind = fixed) {
    patch(
      p,
      32,
      3,
      (u, v) => [
        x + (r + v * width) * Math.cos(turn * u),
        y + (r + v * width) * Math.sin(turn * u),
        z + lift + Math.sin(Math.PI * v) * 2,
      ],
      true,
      bind,
    );
  }
  oval('bronze', x, y, z, 65, 65, 12, fixed);
  oval('celestial', x, y, z + 5, 59, 59, 11, fixed);
  ring('gold', 56, 7, 14);
  ring('pool', 34, 5, 18);
  for (let n = 0; n < 8; n++) {
    const a = (n * turn) / 8;
    oval(n % 2 ? 'brass' : 'linen', x + 49 * Math.sin(a), y + 49 * Math.cos(a), z + 17, 4.5, 4.5, 3, fixed);
  }
  // A bright planet and a smaller counterweight travel together.
  patch('brass', 3, 5, (u, v) => [x + (u - 0.5) * 9, y - 22 + v * 68, z + 25], false, move);
  oval('brass', x, y + 43, z + 27, 12, 12, 5, move);
  oval('pool', x, y + 43, z + 31, 8, 8, 5, move);
  oval('ruby', x, y - 22, z + 26, 8, 8, 5, move);
  oval('gold', x, y, z + 28, 10, 10, 6, move);
  // The bezel and pointer share one pivot. A larger chest can push
  // them forward, but may never bend the plate or move the pointer off axis.
  notions.rigidDial = { start, count: notions.positions.length / 3 - start };
}
