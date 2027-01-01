import test from 'node:test';
import assert from 'node:assert/strict';
import { Vector3, Quaternion } from 'three';
import { io, output } from '../glb.mjs';

for (const cut of ['sill', 'reed', 'fold']) {
  test(cut + ' closes its signal inside the shoulder and keeps the crown free', async () => {
    const root = (await io.read(output + 'mantles/' + cut + '.glb')).getRoot();
    const mesh = root.listMeshes()[0].listPrimitives()[0];
    const rig = root.listSkins()[0].listJoints();
    const crown = rig.find((j) => j.getName() === 'crown');
    const signal = root.listAnimations().find((clip) => clip.getName() === 'signal');
    for (let n = 0; n < 7; n++)
      assert.equal(rig.find((j) => j.getName() === 'lid' + n).getParentNode(), crown);

    const turns = new Map();
    for (const channel of signal.listChannels()) {
      const bone = channel.getTargetNode();
      assert.match(bone.getName(), /^leaf[0-9]$/);
      const curve = channel.getSampler().getOutput();
      assert.deepEqual(curve.getElement(1, []), [0, 0, 0, 1]);
      turns.set(rig.indexOf(bone), new Quaternion().fromArray(curve.getElement(0, [])));
    }
    assert.equal(turns.size, 10);
    const shoulder = new Vector3().fromArray(rig.find((j) => j.getName() === 'leaf0').getTranslation());
    const side = Math.sign(shoulder.x);
    const pos = mesh.getAttribute('POSITION'),
      joints = mesh.getAttribute('JOINTS_0');
    const weights = mesh.getAttribute('WEIGHTS_0');
    let open = 0,
      closed = 0;
    for (let i = 0; i < pos.getCount(); i++) {
      const p = new Vector3().fromArray(pos.getElement(i, []));
      const j = joints.getElement(i, []),
        w = weights.getElement(i, []);
      assert.ok(Math.abs(w.reduce((s, k) => s + k, 0) - 1) < 0.00001);
      if (!turns.has(j[0])) continue;
      // Only the pleated lining and its stays use these pins. A fastener
      // bound to one of them would float above the head when folded.
      assert.ok(Math.abs(p.z - shoulder.z) < 0.1);
      const tucked = shoulder.clone();
      for (let k = 0; k < 4; k++) {
        if (!w[k]) continue;
        tucked.addScaledVector(p.clone().sub(shoulder).applyQuaternion(turns.get(j[k])), w[k]);
      }
      open = Math.max(open, side * p.x);
      closed = Math.max(closed, side * tucked.x);
    }
    assert.ok(open - closed > 0.75);
    assert.ok(closed < Math.abs(shoulder.x) + 0.04);
  });
}
