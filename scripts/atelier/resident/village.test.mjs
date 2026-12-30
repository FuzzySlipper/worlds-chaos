import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';
import { AnimationMixer, Vector3 } from 'three';
import { dress } from '../../../authoring/tools/wardrobe/dress.mjs';
import { neighbours, fitting } from './neighbours.mjs';

const file = (name) => new URL('../../../content/atelier/' + name, import.meta.url);
const read = (name) => JSON.parse(readFileSync(file(name)));
const roster = read('village/roster.json');
const { eyes } = read('wardrobe.json');

test('Studio and the in-game fitting share the seed and independent choices', () => {
  const book = { ...roster, edits: {} };
  const roll = dress(book, 18, eyes);
  assert.equal(
    roll.map((p) => p.face).join(' '),
    'lilac alder elm sorrel plum birch rose oak ash rue yew quince',
  );
  assert.deepEqual(roll[3], {
    name: 'anja',
    face: 'sorrel',
    hair: 'two-braids',
    ink: 'auburn',
    cut: 'day',
    colour: 'ochre',
    eyes: 'slate',
    height: 172,
  });
  assert.equal(new Set(roll.map((p) => p.cut)).size, 12);
  const look = { face: 'quince', hair: 'loose', eyes: 'peat' };
  book.edits.anja = look;
  for (let seed = 0; seed < 48; seed++) {
    const cast = dress(book, seed, eyes);
    assert.equal(new Set(cast.map((p) => p.face)).size, cast.length);
    for (const p of cast) {
      assert.equal(book.faces[p.face].frame, book.cuts[p.cut].frame);
      assert.ok(book.faces[p.face].hair.includes(p.hair));
      if (p.name === 'anja') assert.deepEqual({ ...p, ...look }, p);
    }
  }
});

function glb(id) {
  const bytes = readFileSync(file('village/' + id + '.glb'));
  return JSON.parse(bytes.subarray(20, 20 + bytes.readUInt32LE(12)));
}
test('all fitted pieces have the expected paint slots, bind frame and walk', () => {
  for (const [id, head] of Object.entries(roster.faces)) {
    const recipe = fitting(id);
    assert.equal(neighbours[id].frame, head.frame);
    assert.equal(head.skin, recipe.params['style.skinTone']);
    assert.equal(roster.cuts[recipe.outfit.split('/').pop()].base, id);
    assert.deepEqual(
      head.hair.toSorted(),
      [false, true].map((alt) => fitting(id, alt).params['style.hairStyle']).sort(),
    );
    for (const ink of head.inks) assert.ok(roster.inks[ink]);
    const face = glb(id);
    assert.deepEqual(
      face.materials.map((m) => m.name),
      ['figure', 'eyes'],
    );
    assert.ok(face.meshes.some((m) => m.name === 'face' && m.primitives[0].targets.length));
    for (const h of head.hair)
      assert.deepEqual(
        glb(id + '-' + h).meshes.map((m) => m.name),
        ['hair.main', 'hair.scalp'],
      );
  }
  for (const [name, cut] of Object.entries(roster.cuts)) {
    const model = glb(name);
    assert.deepEqual(
      model.materials.map((m) => m.name),
      ['details', 'outer', 'shirt', 'legs', 'skin'],
    );
    assert.equal(roster.faces[cut.base].frame, cut.frame);
  }
  for (const job of roster.people) {
    for (const id of job.cuts) assert.equal(roster.cuts[id].frame, job.frame);
    for (const dye of job.colours) assert.equal(roster.colours[dye].length, 3);
  }
  for (const { name, face, hair, cut } of dress(roster, roster.seed, eyes)) {
    for (const id of [face, face + '-' + hair, cut]) {
      const model = glb(id);
      assert.deepEqual(
        model.animations.map((a) => a.name),
        ['Standing-Idle', 'Walk'],
        name,
      );
      assert.ok(
        model.accessors.every((a) => a.count > 0),
        id,
      );
      const walk = model.animations[1];
      const pelvis = walk.channels.find(
        (c) => c.target.path === 'translation' && model.nodes[c.target.node].name === 'pelvis',
      );
      assert.equal(model.accessors[walk.samplers[pelvis.sampler].input].count, 65);
    }
  }
});

test('the twelve cuts keep contact with the ground through a stride', async () => {
  for (const id of Object.keys(roster.cuts)) {
    const bytes = readFileSync(file('village/' + id + '.glb'));
    const { scene, animations } = await new GLTFLoader().parseAsync(Uint8Array.from(bytes).buffer, '');
    const mixer = new AnimationMixer(scene),
      walk = animations[1];
    mixer.clipAction(walk).play();
    const point = new Vector3(),
      feet = [];
    scene.traverse((mesh) => {
      if (!mesh.isSkinnedMesh) return;
      const pos = mesh.geometry.attributes.position;
      for (let i = 0; i < pos.count; i++) if (pos.getY(i) < 0.25) feet.push([mesh, i]);
    });
    for (let step = 0; step < 48; step++) {
      mixer.setTime((walk.duration * step) / 48);
      scene.updateMatrixWorld(true);
      let ground = Infinity;
      for (const [mesh, i] of feet) ground = Math.min(ground, mesh.getVertexPosition(i, point).y);
      assert.ok(Math.abs(ground) < 0.009, id + ' / ' + step + ': ' + ground * 1000 + ' mm');
    }
  }
});
