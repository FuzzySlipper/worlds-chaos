import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import sharp from 'sharp';
import { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';
import { AnimationMixer, Vector3, Quaternion } from 'three';
import { io } from '../glb.mjs';
import { hoursDyes } from './hours-weave.mjs';
import { terraceDyes } from './terrace-weave.mjs';
import { canalDyes } from './canal-tailor.mjs';
import { hornSeat } from './road-hats.mjs';
import { houses, roadDyes, roadWeave } from './road-weave.mjs';
import { strandDyes } from './strand-print.mjs';
import { dress, fittingSet } from '../../../authoring/tools/wardrobe/dress.mjs';
import { neighbours, fitting, townCuts } from './neighbours.mjs';

const file = (name) => new URL('../../../content/atelier/' + name, import.meta.url);
const read = (name) => JSON.parse(readFileSync(file(name)));
const roster = read('village/roster.json');
const frames = read('village/bodies.json');
const { eyes } = read('wardrobe.json');

test('the Court leaves half the cast unmarked and fits the light to each face and sleeve', async () => {
  const wearers = Object.values(roster.workings).flat();
  const cast = dress(roster, 18, eyes, frames, roster.sets.celestial);
  assert.equal(wearers.length * 2, cast.length);
  assert.equal(new Set(wearers).size, wearers.length);
  for (const name of wearers) assert.ok(cast.some(look => look.name === name), name);
  const mask = async (name) => {
    const { data, info } = await sharp(file('village/hours/' + name + '.png').pathname)
      .extractChannel(0).raw().toBuffer({ resolveWithObject: true });
    assert.deepEqual([info.width, info.height], [1024, 1024]);
    const count = data.reduce((n, v) => v ? n + 1 : n, 0);
    // A misplaced transfer misses the wearer. A skin fill lights entire UV islands.
    assert.ok(count > 100 && count < data.length * .01, name + ' lit pixels: ' + count);
  };
  for (const face of Object.keys(roster.faces)) {
    await mask('stars-' + face);
    await mask('eclipse-' + face);
    await mask('stars-wind-' + face);
    await mask('eclipse-wind-' + face);
  }
  const cuts = new Set(Object.entries(roster.cuts).map(([key, cut]) => cut.pattern ?? key));
  for (const cut of cuts) await mask('hand-' + cut);
});

test('the wandering sun keeps both stones in orbit through idle and walk on each frame', async () => {
  for (const frame of ['f', 'm']) {
    const root = (await io.read(file('village/hours/sun-' + frame + '.glb').pathname)).getRoot();
    const joints = root.listSkins()[0].listJoints();
    const mesh = root.listMeshes()[0].listPrimitives()[0];
    const clips = root.listAnimations();
    assert.deepEqual(clips.map(c => c.getName()), ['Standing-Idle', 'Walk']);
    for (const name of ['Blue moon', 'Red moon']) {
      const stone = joints.find(j => j.getName() === name);
      assert.equal(stone.getParentNode().getName(), 'head');
      assert.ok(mesh.getAttribute('JOINTS_0').getArray().includes(joints.indexOf(stone)));
      for (const clip of clips) {
        const channel = clip.listChannels().find(c => c.getTargetNode() === stone);
        assert.equal(channel.getTargetPath(), 'rotation');
        const turns = channel.getSampler().getOutput();
        const at = i => new Quaternion().fromArray(turns.getElement(i, []));
        assert.ok(at(0).angleTo(at(turns.getCount() - 1)) < .001);
        assert.ok(at(0).angleTo(at(Math.floor(turns.getCount() / 4))) > 1);
      }
    }
  }
});

test('a glaze travels with the wearer and leaves the fitting unchanged', async () => {
  const variants = Object.keys(roster.porcelain);
  assert.deepEqual(
    Object.values(roster.porcelain)
      .flatMap((p) => p.faces)
      .sort(),
    Object.keys(roster.faces).sort(),
  );
  for (const face of Object.keys(roster.faces)) {
    for (const key of variants) {
      const texture = await sharp(
        file('village/porcelain/' + face + '-' + key + '.png').pathname,
      ).metadata();
      assert.deepEqual([texture.width, texture.height], [1024, 1024]);
    }
  }
  for (const town of [roster.sets.utilitarian, roster.sets.garrison]) {
    const human = dress(roster, 18, eyes, frames, town);
    for (const variant of ['mixed', ...variants]) {
      const set = dress(roster, 18, eyes, frames, town, variant);
      assert.deepEqual(
        set.map(({ glaze, ...clothes }) => clothes),
        human,
      );
      for (const look of set) {
        if (variant === 'mixed') assert.ok(roster.porcelain[look.glaze].faces.includes(look.face));
        else assert.equal(look.glaze, variant);
      }
    }
  }
});

test('Wind Road keeps the wearer and clips while moving each eye and lid around the skull', async () => {
  const all = Object.keys(roster.faces).sort();
  assert.deepEqual(Object.values(roster.fleeces).flatMap(f => f.faces).sort(), all);
  assert.deepEqual(Object.values(roster.horns).flat().sort(), all);
  for (const town of [roster.sets.long_caravan, roster.sets.wind_lancers]) {
    const original = dress(roster, 18, eyes, frames, town);
    for (const crest of ['mixed', ...Object.keys(roster.horns)]) {
      const cast = dress(roster, 18, eyes, frames, town, null, null, crest);
      assert.deepEqual(cast.map(({ horns, fleece, ...rest }) => rest),
        original.map(person => ({ ...person, beard: 'none' })));
      for (const look of cast) {
        assert.ok(roster.fleeces[look.fleece].faces.includes(look.face));
        if (crest === 'mixed') assert.ok(roster.horns[look.horns].includes(look.face));
        else assert.equal(look.horns, crest);
      }
    }
  }
  const load = async (name) => (await io.read(file('village/' + name + '.glb').pathname)).getRoot();
  const joints = (root) => root.listSkins()[0].listJoints().map(j => j.getName());
  const mesh = (root, name) => root.listMeshes().find(m => m.getName() === name);
  const pupil = root => {
    const a = mesh(root, 'eyes').listPrimitives()[0].getAttribute('POSITION');
    let front = [0,0,-Infinity];
    for (let i=0; i<a.getCount(); i++) {
      const v = a.getElement(i, []);
      if (v[0]>0 && v[2]>front[2]) front=v;
    }
    return front[0];
  };
  for (const id of all) {
    const base = await load(id), head = await load('wind/'+id);
    assert.deepEqual(joints(base), joints(head));
    const names = mesh(head, 'face').getExtras().targetNames;
    assert.deepEqual(names, mesh(base, 'face').getExtras().targetNames);
    const targets = mesh(head, 'face').listPrimitives()[0].listTargets();
    for (const name of ['blink_L', 'blink_R']) {
      const delta = targets[names.indexOf(name)].getAttribute('POSITION').getArray();
      assert.ok(delta.every(Number.isFinite) && delta.some(v => Math.abs(v) > .002));
    }
    assert.ok(pupil(head) > pupil(base) + .012, id);
    assert.ok(readFileSync(file('village/wind/' + id + '.png')).length);
  }
  for (const key of Object.keys(roster.horns)) {
    for (const [frame, id] of [['f','lilac'],['m','alder']]) {
      const horn = await load('wind/'+key+'-'+frame);
      assert.deepEqual(joints(horn), joints(await load(id)));
      assert.deepEqual(horn.listAnimations().map(a => a.getName()), ['Standing-Idle', 'Walk']);
      const p = horn.listMeshes()[0].listPrimitives()[0];
      const positions = p.getAttribute('POSITION').getArray();
      assert.ok(positions.every(Number.isFinite));
      const z = positions.filter((_, i) => i % 3 === 2);
      assert.ok(Math.min(...z) < -.17 && Math.max(...z) < .1);
    }
  }
});

test('river paint keeps the fitted head and uniform, and both fans travel with a reachable head joint', async () => {
  const base = 'village/soundings/';
  const all = Object.keys(roster.faces).sort();
  assert.deepEqual(Object.values(roster.soundings).flatMap((v) => v.faces).sort(), all);
  for (const key of Object.keys(roster.soundings)) {
    for (const face of all) {
      const map = await sharp(file(base + face + '-' + key + '.png').pathname).metadata();
      assert.deepEqual([map.width, map.height], [1024, 1024]);
    }
    const membrane = await sharp(file(base + key + '-fans.png').pathname).metadata();
    assert.ok(membrane.hasAlpha);
    const eye = await sharp(file(base + key + '-eyes.png').pathname).metadata();
    assert.deepEqual([eye.width, eye.height], [24, 24]);
  }
  for (const town of [roster.sets.colonial, roster.sets.survey_corps]) {
    const set = dress(roster, 18, eyes, frames, town, undefined, 'mixed');
    assert.deepEqual(set.map(({ tide, ...base }) => base), dress(roster, 18, eyes, frames, town));
    for (const p of set) assert.ok(roster.soundings[p.tide].faces.includes(p.face));
  }
  for (const frame of ['m', 'f']) {
    const root = (await io.read(file(base + 'fans-' + frame + '.glb').pathname)).getRoot();
    const seen = new Set();
    root.listScenes()[0].traverse((n) => seen.add(n));
    const joints = root.listSkins()[0].listJoints();
    for (const joint of joints) assert.ok(seen.has(joint));
    const primitive = root.listMeshes()[0].listPrimitives()[0];
    const head = joints.findIndex((j) => j.getName() === 'head');
    const ids = primitive.getAttribute('JOINTS_0').getArray();
    for (let i = 0; i < ids.length; i += 4) assert.equal(ids[i], head);
    assert.deepEqual(root.listAnimations().map((a) => a.getName()), ['Standing-Idle', 'Walk']);
  }
});

test('the ticket caller turns two printed destinations while only the porcelain mouth speaks', async () => {
  const base = 'village/porcelain/station-';
  const data = await sharp(file(base + 'call.png').pathname)
    .removeAlpha()
    .raw()
    .toBuffer();
  // A missing row offset once printed all five legends over the first destination.
  for (let row = 0; row < 5; row++) {
    const inks = new Set();
    for (let y = 0; y < 16; y++)
      for (let x = 0; x < 64; x++) inks.add(data.readUIntBE(((row * 16 + y) * 128 + x) * 3, 3));
    assert.equal(inks.size, 2, 'enamel row ' + row);
  }
  const doc = await io.read(file(base + 'call.glb').pathname);
  const mesh = doc.getRoot().listMeshes()[0];
  assert.deepEqual(mesh.getExtras().targetNames, ['mouth_open', 'mouth_oh']);
  const [face, cabinet] = mesh.listPrimitives();
  for (const target of face.listTargets())
    assert.ok(
      target
        .getAttribute('POSITION')
        .getArray()
        .some((v) => Math.abs(v) > 0.001),
    );
  for (const target of cabinet.listTargets())
    assert.ok(
      target
        .getAttribute('POSITION')
        .getArray()
        .every((v) => v === 0),
    );
  const channel = doc.getRoot().listAnimations()[0].listChannels()[0];
  assert.equal(channel.getTargetNode().getName(), 'Departure');
  const flap = channel.getSampler();
  const times = flap.getInput().getArray();
  const aim = (t) =>
    new Vector3(0, 0, 1).applyQuaternion(
      new Quaternion().fromArray(flap.getOutput().getElement(times.indexOf(t), [])),
    ).z;
  assert.ok(aim(0) > 0.99 && aim(4) < -0.99 && aim(8) > 0.99);
});

test('Studio and the in-game fitting share the seed and independent choices', () => {
  const book = { ...roster, edits: {} };
  const roll = dress(book, 18, eyes, frames);
  assert.equal(
    roll.map((p) => p.face).join(' '),
    'lilac alder elm sorrel plum birch rose oak ash rue yew quince',
  );
  assert.equal(
    roll.map((p) => p.hat).join(' '),
    'riding slouch flat sun coif kepi poke harvest silk kerchief derby boater',
  );
  const { build, ...anja } = roll[3];
  assert.ok(frames.f.builds.some((b) => b.key === build));
  assert.deepEqual(anja, {
    name: 'anja',
    face: 'sorrel',
    hair: 'two-braids',
    ink: 'auburn',
    cut: 'day',
    colour: 'ochre',
    eyes: 'slate',
    hat: 'sun',
    height: 172,
    beard: 'none',
  });
  assert.equal(new Set(roll.map((p) => p.cut)).size, 12);
  const look = { face: 'quince', hair: 'loose', eyes: 'peat', hat: 'coif' };
  book.edits.anja = look;
  for (let seed = 0; seed < 48; seed++) {
    const cast = dress(book, seed, eyes, frames);
    assert.equal(new Set(cast.map((p) => p.face)).size, cast.length);
    for (const p of cast) {
      assert.equal(book.faces[p.face].frame, book.cuts[p.cut].frame);
      assert.ok(book.faces[p.face].hair.includes(p.hair));
      const frame = book.faces[p.face].frame;
      assert.equal(book.hats[p.hat].frame, frame);
      assert.ok(frames[frame].builds.some((b) => b.key === p.build));
      if (frame === 'f') assert.equal(p.beard, 'none');
      if (p.name === 'anja') assert.deepEqual({ ...p, ...look }, p);
    }
  }
});

test('a pinned body and whiskers survive changes to a weighted draw', () => {
  const book = { ...roster, bodyWeights: {}, grooming: { none: 0, full: 1 }, edits: {} };
  const men = frames.m.builds;
  for (const { key } of men) book.bodyWeights[key] = 0;
  book.bodyWeights[men[0].key] = 1;
  const fit = { build: men.at(-1).key, beard: 'none' };
  book.edits.oskar = fit;
  const cast = dress(book, 18, eyes, frames);
  assert.deepEqual([cast[1].build, cast[1].beard], [fit.build, 'none']);
  assert.deepEqual([cast[2].build, cast[2].beard], [men[0].key, 'full']);
});

function glb(id) {
  const bytes = readFileSync(file('village/' + id + '.glb'));
  return JSON.parse(bytes.subarray(20, 20 + bytes.readUInt32LE(12)));
}
test('extra port roles use matching models and the brigades share both working cuts', () => {
  const original = dress(roster, 18, eyes, frames, roster.sets.winter_porte);
  for (const key of Object.keys(roster.fittings)) {
    const group = fittingSet(roster, key);
    const cast = dress(roster, 18, eyes, frames, group);
    assert.equal(cast.length, Object.keys(group.roles).length);
    for (const p of cast) {
      assert.equal(roster.cuts[p.cut].frame, roster.faces[p.face].frame);
      assert.equal(roster.hats[p.hat].frame, roster.faces[p.face].frame);
    }
  }
  assert.deepEqual(dress(roster, 18, eyes, frames, roster.sets.winter_porte), original);
  const watch = fittingSet(roster, 'south_gate');
  assert.deepEqual(watch.roles.lida, roster.sets.quay_guard.roles.sentry_f);
  assert.deepEqual(watch.roles.lida.cuts, ['quay-sentry']);
  assert.deepEqual(watch.roles.nels.cuts, ['sentinel']);
  const helmets = new Set();
  const styles = read('../buildings/rules/style-sets.json');
  for (const district of Object.keys(styles.sets)) {
    const fire = roster.sets[district + '_fire'];
    assert.equal(fire.district, district);
    assert.equal(fire.kind, 'service');
    for (const [name, frame] of [
      ['oskar', 'm'],
      ['lida', 'f'],
    ]) {
      assert.deepEqual(fire.roles[name].cuts, ['pump-' + frame]);
      const helm = fire.roles[name].hats[0];
      assert.equal(roster.hats[helm].frame, frame);
      const model = glb('hats/' + helm);
      const parts = model.meshes.flatMap((m) => m.primitives);
      assert.deepEqual(
        parts.map((p) => model.materials[p.material].name),
        ['crown', 'band', 'millinery'],
      );
      for (const p of parts) assert.ok(model.accessors[p.indices].count > 0, helm);
      assert.ok(!helmets.has(helm));
      helmets.add(helm);
    }
  }
});

test('a change of dress keeps the wearers and issues one livery at a time', () => {
  const book = {
    ...roster,
    edits: { lida: { cut: 'spencer', hat: 'none' }, oskar: { face: 'oak', ink: 'bark' } },
  };
  const town = { ...book.sets.utilitarian, edits: { lida: { cut: 'habit', hat: 'boater' } } };
  const units = Object.values(book.sets).filter((s) => s.liveries);
  const allDyes = units.flatMap((s) => s.liveries);
  assert.equal(new Set(allDyes).size, allDyes.length);
  for (const set of Object.values(book.sets))
    for (const [name, role] of Object.entries(set.roles)) {
      const wearers = Object.values(book.fittings)
        .filter((f) => book.sets[f.source] === set)
        .flatMap((f) => Object.keys(f.slots).filter((id) => f.slots[id] === name));
      const { frame } = book.people.find((p) => p.id === name || wearers.includes(p.id));
      for (const id of role.cuts) assert.equal(book.cuts[id].frame, frame);
      for (const id of role.hats) assert.equal(book.hats[id].frame, frame);
      for (const id of role.colours ?? set.liveries) assert.equal(book.colours[id].length, 4);
    }
  const identity = ({ cut, colour, hat, ...who }) => who;
  for (let seed = 0; seed < 32; seed++) {
    const rural = dress(book, seed, eyes, frames);
    const urban = dress(book, seed, eyes, frames, town);
    assert.deepEqual(urban.map(identity), rural.map(identity));
    assert.deepEqual(
      [rural[0].cut, rural[0].hat, urban[0].cut, urban[0].hat],
      ['spencer', 'none', 'habit', 'boater'],
    );
    const port = dress(book, seed, eyes, frames, { ...book.sets.winter_porte, edits: {} });
    assert.deepEqual(port.map(identity), rural.map(identity));
    assert.ok(port.every((p) => book.cuts[p.cut].trims === 'strait'));
    const court = dress(book, seed, eyes, frames, { ...book.sets.celestial, edits: {} });
    assert.deepEqual(court.map(identity), rural.map(identity));
    assert.ok(court.every((p) => book.cuts[p.cut].trims === 'hours'));
    if (seed === 18) assert.equal(new Set(court.map((p) => p.cut)).size, 12);
    const staff = dress(book, seed, eyes, frames, { ...book.sets.necromancers, edits: {} });
    assert.deepEqual(staff.map(identity), rural.map(identity));
    assert.ok(staff.every((p) => book.cuts[p.cut].trims === 'register'));
    const heights = dress(book, seed, eyes, frames, { ...book.sets.heights, edits: {} });
    assert.deepEqual(heights.map(identity), rural.map(identity));
    assert.ok(heights.every((p) => book.cuts[p.cut].trims === 'terrace'));
    const current = dress(book, seed, eyes, frames, { ...book.sets.still_current, edits: {} });
    assert.deepEqual(current.map(identity), rural.map(identity));
    assert.ok(current.every((p) => book.cuts[p.cut].trims === 'canal'));
    const caravan = dress(book, seed, eyes, frames, { ...book.sets.long_caravan, edits: {} });
    assert.deepEqual(caravan.map(identity), rural.map(identity));
    assert.ok(caravan.every((p) => book.cuts[p.cut].trims === 'road'));
    const strand = dress(book, seed, eyes, frames, { ...book.sets.colonial, edits: {} });
    assert.deepEqual(strand.map(identity), rural.map(identity));
    assert.ok(strand.every((p) => book.cuts[p.cut].trims === 'strand'));
    if (seed === 18) {
      assert.equal(new Set(staff.map((p) => p.cut)).size, 12);
      assert.equal(new Set(staff.map((p) => p.hat)).size, 12);
      assert.equal(new Set(heights.map((p) => p.cut)).size, 12);
      assert.equal(new Set(heights.map((p) => p.hat)).size, 12);
      assert.equal(heights.find((p) => p.name === 'oskar').cut, 'cords');
      assert.equal(new Set(current.map((p) => p.cut)).size, 12);
      assert.equal(new Set(current.map((p) => p.hat)).size, 12);
      assert.equal(current.find((p) => p.name === 'silas').cut, 'courier');
      assert.equal(new Set(caravan.map((p) => p.cut)).size, 12);
      assert.equal(new Set(caravan.map((p) => p.hat)).size, 12);
      assert.equal(caravan.find((p) => p.name === 'mara').cut, 'windward');
      assert.equal(new Set(strand.map((p) => p.cut)).size, 12);
      assert.equal(new Set(strand.map((p) => p.hat)).size, 12);
      assert.equal(strand.find((p) => p.name === 'anja').cut, 'parasol');
      assert.equal(strand.find((p) => p.name === 'rosa').cut, 'rose-fan');
    }
    for (const unit of units) {
      const baseline = dress(book, seed, eyes, frames, unit);
      assert.deepEqual(baseline.map(identity), rural.filter((p) => unit.roles[p.name]).map(identity));
      for (const colour of unit.liveries)
        assert.deepEqual(
          dress(book, seed, eyes, frames, { ...unit, livery: colour }),
          baseline.map((p) => ({ ...p, colour })),
        );
    }
  }
});

async function stitchCount(atlas, palette, bands, rows) {
  const { data, info } = await sharp(file('village/' + atlas + '.png').pathname)
    .raw()
    .toBuffer({ resolveWithObject: true });
  const stride = info.width * info.channels;
  const dyes = Object.keys(palette);
  for (const id of bands) {
    const top = info.height - (dyes.length - dyes.indexOf(id)) * info.width;
    const row = (y) => data.subarray((top + y) * stride, (top + y + 1) * stride);
    let runs = 1;
    for (let y = 1; y < info.width; y++) if (!row(y).equals(row(y - 1))) runs++;
    assert.equal(runs, rows, id);
  }
}

test('the published Court braids keep nine rows of stitches after shading', async () => {
  await stitchCount('hours', hoursDyes, ['cobaltBand', 'gardenBand', 'emberBand'], 9);
});

test('the dye works keeps eleven rows of stitches and the guard check stays two squares deep', async () => {
  await stitchCount('terrace', terraceDyes, ['emberBand', 'waterBand', 'dayBand', 'loomBand', 'steps'], 11);
  await stitchCount('terrace', terraceDyes, ['checks'], 2);
});

test('the Court hands and the stroke wheel turn around a fixed pin through every build', async () => {
  for (const [id, name, teeth] of [
    ['sphere', 'Hour hand', 16],
    ['meridian', 'Hour hand', 16],
    ['tally', 'Stroke wheel', 10],
  ]) {
    const doc = await io.read(file('village/' + id + '.glb').pathname);
    const root = doc.getRoot();
    const skin = root.listSkins()[0];
    const hand = skin.listJoints().findIndex((j) => j.getName() === name);
    assert.ok(hand > 0);
    const parts = root.listMeshes()[0].listPrimitives();
    const part = parts.find((p) => p.getExtras().rigidDial);
    const { start, count } = part.getExtras().rigidDial;
    const joint = part.getAttribute('JOINTS_0');
    const drivers = new Set();
    for (let i = start; i < start + count; i++) drivers.add(joint.getElement(i, [])[0]);
    assert.ok(drivers.has(hand) && drivers.size === 2);
    for (const shape of part.listTargets()) {
      const delta = shape.getAttribute('POSITION');
      const expected = [0, 0, delta.getElement(start, [])[2]];
      for (let i = start; i < start + count; i++) assert.deepEqual(delta.getElement(i, []), expected);
    }
    const bytes = readFileSync(file('village/' + id + '.glb'));
    const { scene, animations } = await new GLTFLoader().parseAsync(Uint8Array.from(bytes).buffer, '');
    const mixer = new AnimationMixer(scene);
    mixer.clipAction(animations[0]).play();
    const driver = scene.getObjectByName(name.replace(' ', '_'));
    const rest = new Quaternion().copy(driver.quaternion);
    for (let i = 0; i <= teeth; i++) {
      mixer.setTime((i * 8) / teeth);
      const expected = rest
        .clone()
        .multiply(new Quaternion().setFromAxisAngle(new Vector3(0, 0, 1), (-i * 2 * Math.PI) / teeth));
      assert.ok(expected.angleTo(driver.quaternion) < 0.002);
    }
  }
});

test('the ledger has three independently suspended bunches that return to the same pose each loop', async () => {
  const doc = await io.read(file('village/cords.glb').pathname);
  const skin = doc.getRoot().listSkins()[0];
  const part = doc
    .getRoot()
    .listMeshes()[0]
    .listPrimitives()
    .find((p) => p.getExtras().rigidDial);
  const { start, count } = part.getExtras().rigidDial;
  const joint = part.getAttribute('JOINTS_0');
  const weights = new Set();
  for (let i = start; i < start + count; i++)
    weights.add(skin.listJoints()[joint.getElement(i, [])[0]].getName());
  assert.deepEqual([...weights].sort(), ['Cords 0', 'Cords 1', 'Cords 2', 'pelvis']);
  for (const name of ['Walk', 'Standing-Idle']) {
    const clip = doc
      .getRoot()
      .listAnimations()
      .find((a) => a.getName() === name);
    const channels = clip.listChannels().filter((c) => c.getTargetNode().getName().startsWith('Cords '));
    assert.equal(channels.length, 3);
    const samples = channels.map((c) => c.getSampler().getOutput());
    for (const q of samples) {
      assert.deepEqual(q.getElement(0, []), q.getElement(q.getCount() - 1, []));
      assert.notDeepEqual(q.getElement(0, []), q.getElement(3, []));
    }
    assert.equal(new Set(samples.map((q) => q.getElement(3, []).join())).size, 3);
  }
});

test('the letter clears the holder twice at rest and stays latched on the walk', async () => {
  const doc = await io.read(file('village/courier.glb').pathname);
  const root = doc.getRoot();
  const slot = root
    .listMeshes()[0]
    .listPrimitives()
    .find((p) => p.getExtras().rigidDial);
  const joint = root
    .listSkins()[0]
    .listJoints()
    .find((n) => n.getName() === 'Letter');
  const channel = (name) =>
    root
      .listAnimations()
      .find((a) => a.getName() === name)
      .listChannels()
      .find((c) => c.getTargetNode() === joint);
  assert.equal(channel('Walk'), undefined);
  const lift = channel('Standing-Idle');
  assert.equal(lift.getTargetPath(), 'translation');
  const positions = lift.getSampler().getOutput();
  const rest = new Vector3().fromArray(joint.getTranslation());
  for (const i of [0, 80, 160])
    assert.ok(rest.distanceTo(new Vector3().fromArray(positions.getElement(i, []))) < 1e-6);
  for (const i of [40, 120])
    assert.ok(rest.distanceTo(new Vector3().fromArray(positions.getElement(i, []))) > 0.137);
  const { start, count } = slot.getExtras().rigidDial;
  const drivers = slot.getAttribute('JOINTS_0');
  const letter = root.listSkins()[0].listJoints().indexOf(joint);
  const moving = Array.from({ length: count }, (_, i) => drivers.getElement(start + i, [])[0] === letter);
  assert.ok(moving.includes(true) && moving.includes(false));
});

test('each household has a travelling cloth and a narrow binding at the scale of the painted folds', async () => {
  const { data, info } = await sharp(file('village/road.png').pathname)
    .raw()
    .toBuffer({ resolveWithObject: true });
  const dyes = Object.keys(roadDyes);
  // The same wool can continue into the next row. Check whole
  // stitches against the pattern, including where those rows agree.
  for (const [ending, across, down] of [
    ['Band', 24, 11],
    ['Cloth', 31, 31],
  ]) {
    const squares = [];
    for (const house of houses) {
      const name = house + ending;
      const top = info.height - (dyes.length - dyes.indexOf(name)) * info.width;
      const colours = new Map();
      for (let y = 0; y < 64; y++)
        for (let x = 0; x < 64; x++) {
          const i = ((top + y) * info.width + x) * info.channels;
          const value = data.readUIntBE(i, 3);
          const cell = (p, n) => Math.min(n - 1, Math.max(0, Math.floor(((p - 0.8) * n) / 62.4)));
          const stitch = cell(x, across) + across * cell(y, down);
          if (!colours.has(stitch))
            colours.set(stitch, Buffer.from(roadWeave(name, x, y)).readUIntBE(0, 3));
          assert.equal(value, colours.get(stitch), name);
        }
      assert.equal(colours.size, across * down);
      squares.push([...colours.values()].join());
    }
    assert.equal(new Set(squares).size, houses.length);
  }
});

test('the wind reader and standard bearer carry their moving equipment into both poses', async () => {
  for (const [cut, names] of [
    ['windward', ['Wind gauge']],
    ['wind-banner', ['Banner 1', 'Banner 2', 'Banner 3']],
  ]) {
    const doc = await io.read(file('village/' + cut + '.glb').pathname);
    const root = doc.getRoot(),
      joints = root.listSkins()[0].listJoints();
    const bound = new Set();
    for (const part of root.listMeshes()[0].listPrimitives()) {
      const j = part.getAttribute('JOINTS_0'),
        w = part.getAttribute('WEIGHTS_0');
      for (let i = 0; i < j.getCount(); i++) {
        const indices = j.getElement(i, []),
          weights = w.getElement(i, []);
        for (let k = 0; k < 4; k++) if (weights[k] > 0) bound.add(joints[indices[k]].getName());
      }
    }
    for (const name of names) {
      assert.ok(bound.has(name), name);
      for (const pose of ['Standing-Idle', 'Walk']) {
        const clip = root.listAnimations().find((a) => a.getName() === pose);
        const channel = clip.listChannels().find((c) => c.getTargetNode().getName() === name);
        const data = channel.getSampler().getOutput();
        const first = data.getElement(0, []),
          end = data.getElement(data.getCount() - 1, []);
        if (cut === 'windward') {
          // A whole revolution can reverse the quaternion sign.
          const angle = (v) => new Quaternion().fromArray(first).angleTo(new Quaternion().fromArray(v));
          assert.ok(angle(end) < 0.002 && angle(data.getElement(24, [])) > 0.6);
        } else {
          const distance = (v) => new Vector3().fromArray(first).distanceTo(new Vector3().fromArray(v));
          assert.ok(distance(end) < 0.00001);
          let excursion = 0;
          for (let i = 0; i < data.getCount(); i++)
            excursion = Math.max(excursion, distance(data.getElement(i, [])));
          assert.ok(excursion > 0.005);
        }
      }
    }
  }
});

test('the fitted trousers occupy the leg dye slot and use the dedicated fold swatch', async () => {
  const charts = {};
  for (const [name, dyes] of Object.entries({ canal: canalDyes, road: roadDyes, strand: strandDyes })) {
    const tiles = Object.keys(dyes);
    const atlas = await sharp(file('village/' + name + '.png').pathname).metadata();
    const rows = atlas.height / atlas.width;
    const first = rows - tiles.length + tiles.indexOf('legs');
    charts[name] = { rows, first };
  }
  for (const [key, cut] of Object.entries(roster.cuts)) {
    if (!cut.boundLegs) continue;
    const { rows, first } = charts[cut.trims];
    const doc = await io.read(file('village/' + key + '.glb').pathname);
    const part = doc.getRoot().listMeshes()[0].listPrimitives()[3];
    assert.equal(part.getMaterial().getName(), 'legs');
    const uv = part.getAttribute('TEXCOORD_0');
    for (let i = 0; i < uv.getCount(); i++) {
      assert.equal(Math.floor(uv.getElement(i, [])[1] * rows), first, key);
    }
  }
});

test('the jacket fit brings the braids forward without moving the hairline or nape', async () => {
  for (const [id, head] of Object.entries(roster.faces)) {
    if (!head.hair.includes('two-braids')) continue;
    const doc = await io.read(file('village/' + id + '-two-braids.glb').pathname);
    let clearance = 0;
    for (const mesh of doc.getRoot().listMeshes()) {
      const fit = mesh.getExtras().targetNames.indexOf('jacket');
      assert.equal(mesh.getWeights()[fit], 0);
      for (const part of mesh.listPrimitives()) {
        const position = part.getAttribute('POSITION');
        const delta = part.listTargets()[fit].getAttribute('POSITION');
        for (let i = 0; i < position.getCount(); i++) {
          const [, y, z] = position.getElement(i, []);
          const lift = delta.getElement(i, [])[2];
          if (y > 1.394 || z < -0.017) assert.equal(lift, 0);
          clearance = Math.max(clearance, lift);
        }
      }
    }
    assert.ok(clearance > 0.06 && clearance < 0.09);
  }
});

test('the artist and painter keep hold of the shaft across builds, the parasol folds and the fan rocks', async () => {
  for (const key of ['parasol', 'rose-fan']) {
    const bytes = readFileSync(file('village/' + key + '.glb'));
    const { scene, animations } = await new GLTFLoader().parseAsync(Uint8Array.from(bytes).buffer, '');
    const mixer = new AnimationMixer(scene);
    let cloth;
    scene.traverse((m) => {
      if (m.isSkinnedMesh && m.geometry.userData.held) cloth = m;
    });
    const { start, count } = cloth.geometry.userData.held;
    const held = cloth.geometry.attributes.skinIndex;
    const hand = cloth.skeleton.bones.findIndex((b) => b.name === 'hand_l');
    const positions = cloth.geometry.morphAttributes.position;
    for (let i = start; i < start + count; i++) {
      assert.equal(held.getX(i), hand);
      for (const shape of positions.slice(key === 'parasol' ? 1 : 0))
        assert.equal(new Vector3().fromBufferAttribute(shape, i).lengthSq(), 0);
    }
    const vertex = (i) => cloth.localToWorld(cloth.getVertexPosition(i, new Vector3()));
    const shaft = (i) => vertex(i).lerp(vertex(i + 6), 0.5);
    for (const clip of animations) {
      mixer.stopAllAction();
      mixer.clipAction(clip).play();
      const angles = [];
      for (let i = 0; i <= 40; i++) {
        mixer.setTime((clip.duration * i) / 40);
        scene.updateMatrixWorld(true);
        const foot = shaft(start),
          tip = shaft(start + 65);
        const axis = tip.sub(foot).normalize();
        const centre = foot.addScaledVector(axis, 0.084);
        const knuckle = scene.getObjectByName('middle_01_l').getWorldPosition(new Vector3());
        assert.ok(centre.distanceTo(knuckle) < 0.034, key + ' ' + clip.name);
        angles.push(axis.z);
      }
      if (key === 'rose-fan' && clip.name === 'Standing-Idle')
        assert.ok(Math.max(...angles) - Math.min(...angles) > 0.65);
    }
    if (key === 'parasol') {
      const span = (weight) => {
        cloth.morphTargetInfluences[cloth.morphTargetDictionary['fold-parasol']] = weight;
        const base = shaft(start),
          axis = shaft(start + 65)
            .sub(base)
            .normalize();
        let radius = 0;
        for (let i = start; i < start + count; i++) {
          radius = Math.max(radius, vertex(i).sub(base).cross(axis).length());
        }
        return radius;
      };
      assert.ok(span(0) > 0.45);
      assert.ok(span(1) < 0.075);
    }
  }
});

test('all fitted pieces have the expected paint slots, bind frame and walk', () => {
  for (const [id, head] of Object.entries(roster.faces)) {
    const recipe = fitting(id);
    assert.equal(neighbours[id].frame, head.frame);
    assert.equal(head.skin, recipe.params['style.skinTone']);
    assert.equal(roster.cuts[recipe.outfit.split('/').pop()].base, id);
    for (const alt of [false, true])
      assert.ok(head.hair.includes(fitting(id, alt).params['style.hairStyle']));
    for (const ink of head.inks) assert.ok(roster.inks[ink]);
    const face = glb(id);
    assert.deepEqual(
      face.materials.map((m) => m.name),
      ['figure', 'eyes'],
    );
    assert.ok(face.meshes.some((m) => m.name === 'face' && m.primitives[0].targets.length));
    for (const h of head.hair) {
      const hair = glb(id + '-' + h);
      const slots = hair.meshes.flatMap((m) =>
        m.primitives.map((p) => hair.materials[p.material].name ?? m.name),
      );
      assert.deepEqual(slots, ['hair.main', 'hair.scalp']);
      const expected = ['hat-seat'];
      if (['one-braid', 'two-braids', 'loose'].includes(h))
        expected.push(...frames[head.frame].builds.map((b) => b.key));
      if (h === 'two-braids') expected.push('jacket');
      for (const m of hair.meshes) assert.deepEqual(m.extras.targetNames, expected);
    }
  }
  for (const [name, cut] of Object.entries(roster.cuts)) {
    const model = glb(name);
    const slots = ['details', 'outer', 'shirt', 'legs', 'skin'];
    if (cut.pattern) {
      assert.equal(townCuts[cut.pattern]?.[0] ?? roster.cuts[cut.pattern].base, cut.base);
      assert.ok(readFileSync(file('village/' + (cut.trims ?? 'trims') + '.png')).length);
      slots.push('notions', 'facing');
      if (cut.uniform || cut.panel) slots.push('panel');
      assert.ok(readFileSync(file('village/' + cut.pattern + '.png')).length);
    }
    assert.deepEqual(
      model.meshes[0].primitives.map((p) => model.materials[p.material].name),
      slots,
    );
    assert.equal(roster.faces[cut.base].frame, cut.frame);
    const names = frames[cut.frame].builds.map((b) => b.key);
    if (name === 'parasol') names.unshift('fold-parasol');
    for (const mesh of model.meshes) {
      assert.deepEqual(mesh.extras.targetNames, names);
      for (const part of mesh.primitives)
        for (const target of part.targets)
          assert.equal(
            model.accessors[target.POSITION].count,
            model.accessors[part.attributes.POSITION].count,
          );
    }
  }
  for (const job of roster.people) {
    for (const id of job.cuts) assert.equal(roster.cuts[id].frame, job.frame);
    for (const id of job.hats) assert.equal(roster.hats[id].frame, job.frame);
    for (const dye of job.colours) assert.equal(roster.colours[dye].length, 3);
  }
  for (const { name, face, hair, cut } of dress(roster, roster.seed, eyes, frames)) {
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

test('every block and sewn panel has a fit for all eligible heads and a grounded walk', () => {
  for (const [key, hat] of Object.entries(roster.hats)) {
    const doc = glb('hats/' + key);
    const expected = Object.entries(roster.faces)
      .filter(([, f]) => f.frame === hat.frame)
      .flatMap(([id, f]) => (hat.fit === 'sewn' ? f.hair.map((h) => id + '-' + h) : [id]));
    if (hornSeat(key)) expected.push('horn-seat');
    const mesh = doc.meshes[0];
    assert.deepEqual(mesh.extras.targetNames.toSorted(), expected.sort(), key);
    assert.ok(!mesh.weights.some((w) => w !== 0));
    for (const part of mesh.primitives) {
      const n = doc.accessors[part.attributes.POSITION].count;
      assert.equal(part.targets.length, expected.length);
      for (const target of part.targets) assert.equal(doc.accessors[target.POSITION].count, n);
      for (const a of Object.values(part.attributes)) assert.equal(doc.accessors[a].count, n);
    }
    assert.deepEqual(
      mesh.primitives.map((p) => doc.materials[p.material].name),
      hat.uniform ? ['crown', 'band', 'millinery'] : ['millinery'],
    );
    assert.ok(readFileSync(file('village/hats/' + key + '.png')).length);
    const walk = doc.animations[1];
    const track = walk.channels.find(
      (c) => c.target.path === 'translation' && doc.nodes[c.target.node].name === 'pelvis',
    );
    assert.equal(doc.accessors[walk.samplers[track.sampler].input].count, 65);
  }
});

test('the barber has a matching jaw for every male head and follows the corrected walk', () => {
  const jaws = Object.keys(roster.faces)
    .filter((id) => roster.faces[id].frame === 'm')
    .sort();
  for (const id of Object.keys(roster.grooming)) {
    if (id === 'none') continue;
    const model = glb('groom/' + id);
    assert.deepEqual(model.meshes[0].extras.targetNames, jaws);
    assert.equal(model.meshes[0].primitives[0].targets.length, jaws.length);
    const walk = model.animations[1];
    const track = walk.channels.find(
      (c) => c.target.path === 'translation' && model.nodes[c.target.node].name === 'pelvis',
    );
    assert.equal(model.accessors[walk.samplers[track.sampler].input].count, 65);
  }
});

test('all cloven shoes stay grounded as the toe bends and all cut patterns have hand paint', async () => {
  const patterns = new Set();
  const hides = new Set();
  for (const [key, cut] of Object.entries(roster.cuts)) {
    patterns.add(cut.pattern ?? key);
    hides.add(cut.shoes ?? 'caravan');
  }
  for (const id of patterns) {
    const base = 'village/wind/hands/' + id + '-';
    const upper = await sharp(file(base + 'upper.png').pathname).metadata();
    assert.ok(upper.hasAlpha, id);
    for (const fleece of Object.keys(roster.fleeces)) {
      const skin = await sharp(file(base + fleece + '.png').pathname).metadata();
      assert.deepEqual([skin.width, skin.height], [1024, 1024]);
    }
  }
  for (const leather of hides) assert.ok(readFileSync(file('village/wind/' + leather + '-leather.png')).length);
  for (const id of ['f', 'm', 'parasol', 'rose-fan']) {
    const bytes = readFileSync(file('village/wind/kit-' + id + '.glb'));
    const { scene, animations } = await new GLTFLoader().parseAsync(Uint8Array.from(bytes).buffer, '');
    const mixer = new AnimationMixer(scene);
    const walk = animations.find(clip => clip.name === 'Walk');
    mixer.clipAction(walk).play();
    const shoe = scene.getObjectByProperty('isSkinnedMesh', true);
    const shapes = shoe.morphTargetDictionary;
    const positions = shoe.geometry.attributes.position;
    const feet = [], tips = new Set();
    for (let i = 0; i < positions.count; i++) {
      if (positions.getY(i) < .06) feet.push(i);
      if (positions.getY(i) > .5) tips.add(shoe.skeleton.bones[shoe.geometry.attributes.skinIndex.getX(i)].name);
    }
    assert.equal(tips.size, 10);
    for (const key of ['filed','hook','curl',...frames[id==='m'?'m':'f'].builds.map(b=>b.key)]) {
      const delta = shoe.geometry.morphAttributes.position[shapes[key]].array;
      assert.ok(delta.every(Number.isFinite) && delta.some(v=>Math.abs(v)>.0001),id+' '+key);
    }
    const point = new Vector3();
    for (const curl of [0, 1]) {
      shoe.morphTargetInfluences[shapes.curl] = curl;
      for (let step = 0; step < 48; step++) {
        mixer.setTime(walk.duration * step / 48);
        scene.updateMatrixWorld(true);
        let floor = Infinity;
        for (const i of feet) floor = Math.min(floor, shoe.getVertexPosition(i, point).y);
        assert.ok(Math.abs(floor) < .009, id + ' ' + curl + ' ' + step + ' ' + floor);
      }
    }
  }
});

test('every civilian and service cut keeps contact with the ground through a stride', async () => {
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
