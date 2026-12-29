import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import { AnimationMixer, Vector3 } from 'three';
import { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';

for (const id of ['marta', 'pavel']) {
  test(`${id} keeps contact with the paving through a full walk`, async () => {
    const bytes = readFileSync(new URL(`../../../content/atelier/${id}.glb`, import.meta.url));
    const { scene, animations } = await new GLTFLoader().parseAsync(Uint8Array.from(bytes).buffer, '');
    const figure = scene.getObjectByName('Character');
    const mixer = new AnimationMixer(scene);
    const walk = animations.find((a) => a.name === 'Walk');
    mixer.clipAction(walk).play();
    const point = new Vector3();
    // Include the boot soles, trousers and the entire hem. An unadjusted
    // fit either floats or passes through the ground by several cm.
    for (let sample = 0; sample < 48; sample++) {
      mixer.setTime((sample * walk.duration) / 48);
      scene.updateMatrixWorld(true);
      let lowest = Infinity;
      for (let i = 0; i < figure.geometry.attributes.position.count; i++) {
        figure.getVertexPosition(i, point).applyMatrix4(figure.matrixWorld);
        lowest = Math.min(lowest, point.y);
      }
      assert.ok(Math.abs(lowest) < 0.008, `frame ${sample} is ${lowest * 1000} mm from the floor`);
    }
  });
}
