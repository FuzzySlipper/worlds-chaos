import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';
import { AnimationMixer, LoopOnce, Vector3 } from 'three';
import { output } from '../glb.mjs';

for (const name of ['tongs', 'crook', 'smother']) {
  test(name + ' steps on three contacts, braces, and returns to the same footprints', async () => {
    const bytes = readFileSync(output + 'mantles/' + name + '.glb');
    const { scene, animations } = await new GLTFLoader().parseAsync(
      bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.length),
      '',
    );
    const [clip] = animations;
    assert.equal(clip.name, 'Sortie');
    assert.equal(clip.duration, 7);
    const mixer = new AnimationMixer(scene);
    const action = mixer.clipAction(clip);
    action.clampWhenFinished = true;
    action.setLoop(LoopOnce, 1).play();
    const joint = (k) => scene.getObjectByName(k);
    const pos = (n) => n.getWorldPosition(new Vector3());
    for (let i = 0; i < 7; i++) assert.equal(joint('lid' + i).parent, joint('crown'));
    const contacts = [0, 1, 2].map((i) => {
      const hip = joint('root' + i),
        knee = joint('knee' + i),
        ankle = joint('foot' + i);
      return {
        hip,
        knee,
        ankle,
        kneeEnd: hip.worldToLocal(pos(knee)),
        shinEnd: knee.worldToLocal(pos(ankle)),
        start: pos(ankle),
        previous: pos(ankle),
      };
    });
    const mesh = scene.children.find((o) => o.isSkinnedMesh);
    const indices = mesh.geometry.attributes.skinIndex;
    const tools = [];
    for (let i = 0; i < indices.count; i++) {
      if (/^(clamp|haft|press|rib|basket)/.test(mesh.skeleton.bones[indices.getX(i)].name))
        tools.push(i);
    }
    const p = new Vector3();
    let reach = 0,
      lowest = Infinity;
    for (let f = 0; f <= 210; f++) {
      mixer.setTime(f / 30);
      scene.updateMatrixWorld(true);
      let planted = 0;
      for (const leg of contacts) {
        const at = pos(leg.ankle);
        assert.ok(leg.hip.localToWorld(leg.kneeEnd.clone()).distanceTo(pos(leg.knee)) < 0.001);
        assert.ok(leg.knee.localToWorld(leg.shinEnd.clone()).distanceTo(at) < 0.001);
        if (at.distanceTo(leg.previous) < 0.001) planted++;
        if (f === 210) assert.ok(leg.start.distanceTo(at) < 0.001);
        leg.previous = at;
      }
      assert.ok(planted >= (f >= 87 && f <= 118 ? 3 : 2), 'contacts at frame ' + f);
      for (const i of tools) {
        mesh.getVertexPosition(i, p);
        lowest = Math.min(lowest, p.y);
        reach = Math.max(reach, p.z);
      }
    }
    assert.ok(lowest > 0, 'tool below the floor at ' + lowest);
    assert.ok(reach > 3.4 && reach < 4, 'working edge at ' + reach);
  });
}
