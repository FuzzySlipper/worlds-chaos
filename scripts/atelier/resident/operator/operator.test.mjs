import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { AnimationMixer, Vector3 } from 'three';
import { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';
import { io } from '../../glb.mjs';

const folder = new URL('../../../../content/atelier/village/operator/', import.meta.url);
const file = (name) => new URL(name + '.glb', folder);
const jobs = JSON.parse(readFileSync(new URL('shift.json', folder)));
const reserve = JSON.parse(readFileSync(new URL('reserve.json', folder)));
const roster = JSON.parse(readFileSync(new URL('../roster.json', folder)));

test('one rigid joint carries each bone, including the finger segments', async () => {
  const root = (await io.read(file('bone').pathname)).getRoot(),
    skin = root.listSkins()[0];
  const part = root.listMeshes()[0].listPrimitives()[0];
  const weights = part.getAttribute('WEIGHTS_0'),
    joints = part.getAttribute('JOINTS_0');
  const faces = part.getIndices().getArray(),
    names = new Set();
  for (let i = 0; i < faces.length; i += 3) {
    const joint = joints.getElement(faces[i], [])[0];
    names.add(skin.listJoints()[joint].getName());
    for (let j = i; j < i + 3; j++) {
      assert.equal(weights.getElement(faces[j], [])[0], 1);
      assert.equal(joints.getElement(faces[j], [])[0], joint);
    }
  }
  for (const side of ['l', 'r'])
    for (const digit of ['index', 'middle', 'ring', 'pinky', 'thumb'])
      for (const part of [1, 2, 3]) assert.ok(names.has(digit + '_0' + part + '_' + side));
  assert.ok(names.has('head') && names.has('neck_01'));
  assert.deepEqual(
    part.listTargets().map((t) => t.getName()),
    jobs.slice(1).map((j) => j.face),
  );
});

test('the issued coats keep their cloth slots and move with the worker', async () => {
  assert.deepEqual(
    jobs.map((j) => j.name),
    ['fitter', 'stoker', 'inspector', 'sapper'],
  );
  for (const job of jobs) {
    const pattern = roster.cuts[job.cut];
    assert.equal(pattern.trims, 'register');
    assert.ok(roster.colours[job.colour]);
    const root = (await io.read(file(job.cut).pathname)).getRoot();
    assert.deepEqual(
      root.listMaterials().map((m) => m.getName()),
      ['details', 'outer', 'shirt', 'legs', 'notions', 'facing', 'panel'],
    );
    if (job.hat) assert.equal(roster.hats[job.hat].frame, pattern.frame);
    for (const role of [job.cut, job.hat].filter(Boolean)) {
      const doc = (await io.read(file(role).pathname)).getRoot();
      assert.deepEqual(
        doc.listAnimations().map((a) => a.getName()),
        ['Standing-Idle', 'Walk', 'Winding', ...(role === 'sapper' ? ['Salute'] : [])],
      );
    }
  }
});

test('the Sixth Regiment keeps one coat and one fitted kit per rank across all issues', async () => {
  const full = ['Standing-Idle', 'Walk', 'Winding', 'Salute'];
  const bones = (await io.read(file('bone').pathname)).getRoot();
  const joints = (root) =>
    root
      .listSkins()[0]
      .listJoints()
      .map((j) => j.getName());
  const clips = (root) => root.listAnimations().map((a) => a.getName());
  assert.deepEqual(clips(bones), full);
  assert.equal(new Set(reserve.map((r) => r.name)).size, 8);
  for (const group of ['enlisted', 'officers'])
    assert.equal(reserve.filter((r) => r.rank === group).length, 4);
  for (const { name, cut, face } of reserve) {
    assert.ok(jobs.some((worker) => worker.face === face));
    assert.equal(roster.cuts[cut].trims, 'register');
    const coat = (await io.read(file(cut).pathname)).getRoot();
    const kit = (await io.read(file('kit/' + name).pathname)).getRoot();
    assert.deepEqual(
      kit.listMaterials().map((m) => m.getName()),
      ['notions', 'panel', 'facing'],
    );
    assert.deepEqual(
      coat.listMaterials().map((m) => m.getName()),
      ['details', 'outer', 'shirt', 'legs', 'notions', 'facing', 'panel'],
    );
    for (const part of [coat, kit]) {
      assert.deepEqual(joints(part), joints(bones));
      assert.deepEqual(clips(part), full);
      for (const accessor of part.listAccessors())
        assert.ok(accessor.getArray().every(Number.isFinite), name);
    }
  }
});

test('salute lifts the hand to the brim, holds, then releases the fingers and loops', async () => {
  const bytes = readFileSync(file('bone'));
  const { scene, animations } = await new GLTFLoader().parseAsync(Uint8Array.from(bytes).buffer, '');
  const mixer = new AnimationMixer(scene);
  mixer.clipAction(animations[3]).play();
  const position = (name) => scene.getObjectByName(name).getWorldPosition(new Vector3());
  let rest;
  for (const t of [0, 1.35, 2.25, 3.52, 3.99]) {
    mixer.setTime(t);
    const hand = position('hand_r'),
      index = position('index_03_r');
    if (t === 0) rest = index;
    if (t > 1 && t < 3) {
      const offset = index.sub(position('head'));
      assert.ok(offset.distanceTo(new Vector3(-0.083, 0.073, 0.072)) < 0.012);
    } else {
      assert.ok(index.y < hand.y - 0.1);
      assert.ok(index.distanceTo(rest) < 0.06);
    }
  }
});

test('fingers follow the rotating key between samples as well as on keys', async () => {
  async function play(name) {
    const bytes = Uint8Array.from(readFileSync(file(name)));
    const { scene, animations } = await new GLTFLoader().parseAsync(bytes.buffer, '');
    const mixer = new AnimationMixer(scene);
    mixer.clipAction(animations.find((a) => a.name === 'Winding')).play();
    return {
      scene,
      set(t) {
        mixer.setTime(t);
        scene.updateMatrixWorld(true);
      },
    };
  }
  const operator = await play('bone'),
    key = await play('crank');
  const middle = operator.scene.getObjectByName('middle_01_r');
  const shaft = key.scene.getObjectByName('Shaft');
  const origin = new Vector3();
  for (let i = 0; i <= 128; i++) {
    operator.set(i / 32);
    key.set(i / 32);
    const contact = shaft.localToWorld(new Vector3(0.206, 0, 0.406));
    middle.getWorldPosition(origin);
    // The base of the middle finger rides 30 mm over the axis.
    assert.ok(origin.distanceTo(contact.add(new Vector3(0, 0.03, 0))) < 0.001, 'grip at ' + i / 32);
  }
});
