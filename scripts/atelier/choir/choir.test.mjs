import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';
import { AnimationMixer, Vector3, LoopOnce } from 'three';
import sharp from 'sharp';
import { output } from '../glb.mjs';

for (const kind of ['caller', 'sounder', 'drumback']) {
  test(kind + ' has a fitted relief atlas, connected joints and a complete response', async () => {
    const path = output + 'choir/' + kind;
    const bytes = readFileSync(path + '.glb');
    const { scene, animations } = await new GLTFLoader().parseAsync(
      bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.length),
      '',
    );
    const clip = animations[0];
    assert.equal(clip.duration, 10);
    const mixer = new AnimationMixer(scene);
    const action = mixer.clipAction(clip);
    action.clampWhenFinished = true;
    action.setLoop(LoopOnce, 1).play();
    const mesh = scene.children.find((n) => n.isSkinnedMesh);
    const pos = (node) => node.getWorldPosition(new Vector3());
    const joints = mesh.skeleton.bones;
    const get = (id) => scene.getObjectByName(id);

    const limbs = joints
      .filter((n) => n.name.endsWith('upper'))
      .map((upper) => {
        const lower = get(upper.name.replace('upper', 'lower'));
        return { upper, lower, end: upper.worldToLocal(pos(lower)) };
      });
    assert.equal(limbs.length, 4);
    // The listening stance on frame zero differs from the upright bind pose.
    mixer.setTime(0);
    const rest = joints.map(pos);
    let minY = Infinity,
      touch = [Infinity, Infinity],
      maxTilt = 0;
    const p = new Vector3();
    for (let frame = 0; frame <= 300; frame++) {
      mixer.setTime(frame / 30);
      scene.updateMatrixWorld(true);
      for (const { upper, lower, end } of limbs) {
        const gap = upper.localToWorld(end.clone()).distanceTo(pos(lower));
        assert.ok(gap < 0.001, upper.name + ' gap at frame ' + frame);
      }
      if (frame % 3 !== 0) continue;
      const bones = mesh.geometry.attributes.skinIndex;
      for (let j = 0; j < bones.count; j += 5) {
        mesh.getVertexPosition(j, p);
        minY = Math.min(minY, p.y);
        const joint = joints[bones.getX(j)].name;
        if (joint.startsWith('pad')) {
          const which = joint === 'pad1' ? 1 : 0;
          touch[which] = Math.min(touch[which], p.y);
        }
      }
      if (kind === 'drumback')
        maxTilt = Math.max(maxTilt, get('water').quaternion.angleTo(joints[0].quaternion));
    }
    assert.ok(minY > -0.005, 'below bank: ' + minY);
    if (kind === 'sounder')
      assert.ok(
        touch.every((y) => y < 0.02),
        'both hands meet the ground',
      );
    if (kind === 'drumback') assert.ok(maxTilt < 0.11);
    for (let i = 0; i < joints.length; i++)
      assert.ok(rest[i].distanceTo(pos(joints[i])) < 0.003, joints[i].name);
    const mask = await sharp(path + '-line.png')
      .extractChannel(0)
      .raw()
      .toBuffer({ resolveWithObject: true });
    const paint = await sharp(path + '.png').metadata();
    if (kind === 'drumback') {
      // The moving surface has a separate atlas panel beneath the eye.
      const pool = await sharp(path + '.png')
        .extract({ left: 260, top: 415, width: 55, height: 70 })
        .removeAlpha()
        .raw()
        .toBuffer();
      assert.ok(
        pool.some((v) => v > 90),
        'paint the water as well as the rim',
      );
    }
    assert.deepEqual([mask.info.width, mask.info.height], [paint.width, paint.height]);
    const marked = mask.data.reduce((n, v) => n + (v > 0), 0);
    assert.ok(marked > 1000 && marked < mask.data.length * 0.2);
  });
}
