// Build on the settled adult frames. One piece of headwear has a small
// shape target per compatible skull, or per hairstyle for sewn pieces.
import { mkdirSync, readFileSync as read } from 'node:fs';
import { join, resolve } from 'node:path';
import { BufferAttribute, BufferGeometry } from 'three';
import { io, attribute } from '../glb.mjs';
import { workbench } from './workbench.mjs';
import { makeHat, paintHat } from './hats.mjs';
import { porteHats } from './porte-hats.mjs';
import { hoursHats } from './hours-hats.mjs';
import { worksHats } from './works-hats.mjs';
import { terraceHats } from './terrace-hats.mjs';
import { canalHats } from './canal-hats.mjs';
import { roadHats, hornSeat } from './road-hats.mjs';
import { strandHats } from './strand-hats.mjs';

const [studio, game] = process.argv.slice(2, 4).map((s) => resolve(s));
const tools = await workbench(studio, game);
const { open, save, measure, bind, joint, hatRoom, pressUnder } = tools;
const folder = 'content/atelier/village';
const out = join(folder, 'hats');
const roster = JSON.parse(read(join(folder, 'roster.json')));
mkdirSync(out, { recursive: true });

// A single extra shape on the existing scalp and locks. Rigid hats have
// a common seat. Bonnets keep the unpressed hair, including the rear knot.
async function locks(id, style, skull) {
  const file = join(folder, id + '-' + style + '.glb');
  const doc = await io.read(file);
  const limits = ['top-hat', 'bowler', 'slouch', 'wide-brim'].map((style) => hatRoom(skull, { style }));
  const min = (key) => Math.min(...limits.map((s) => s[key]));
  const seat = { front: min('front'), back: min('back'), room: min('room') };
  const long = ['loose', 'one-braid', 'two-braids'].includes(style);
  const points = [];
  let changed = false;
  for (const mesh of doc.getRoot().listMeshes()) {
    const names = mesh
      .listPrimitives()[0]
      .listTargets()
      .map((t) => t.getName());
    for (const part of mesh.listPrimitives()) {
      const pos = part.getAttribute('POSITION').getArray();
      for (let i = 0; i < pos.length; i += 3) points.push(pos.subarray(i, i + 3));
      if (names.includes('hat-seat')) continue;
      // Appending after published body shapes would damage the publisher's
      // saved vertex ranges. Start from the neutral haircut in this case.
      if (part.listTargets().length)
        throw Error('Repack the neutral hairstyle before adding a seat: ' + file);
      const delta = pos.slice();
      pressUnder(skull, seat, delta, long ? 0.034 : 0.05, long ? 0.012 : 0.016);
      for (let i = 0; i < pos.length; i++) delta[i] -= pos[i];
      part.addTarget(
        doc.createPrimitiveTarget('hat-seat').setAttribute('POSITION', attribute(doc, 'VEC3', delta)),
      );
      changed = true;
    }
    if (!names.includes('hat-seat')) mesh.setWeights([0]);
  }
  if (changed) await io.write(file, doc);
  return points;
}

for (const frame of ['m', 'f']) {
  const heads = [];
  for (const [face, entry] of Object.entries(roster.faces)) {
    if (entry.frame !== frame) continue;
    const rig = open(join('local/resident/village', face, face, 'atelier.glb'));
    const skull = measure(rig);
    const styles = [];
    for (const style of entry.hair)
      styles.push({ name: face + '-' + style, points: await locks(face, style, skull), skull });
    heads.push({ name: face, skull, styles, rig });
  }
  const rig = heads[0].rig;
  for (const [key, entry] of Object.entries(roster.hats)) {
    if (entry.frame !== frame) continue;
    if (process.argv.includes('--brigade') && !key.startsWith('fire-') && key !== 'gate-fez') continue;
    if (process.argv.includes('--service') && !entry.uniform) continue;
    if (process.argv.includes('--porte') && !porteHats[key]) continue;
    if (process.argv.includes('--hours') && !hoursHats[key]) continue;
    if (process.argv.includes('--register') && !worksHats[key]) continue;
    if (process.argv.includes('--terrace') && !terraceHats[key]) continue;
    if (process.argv.includes('--canal') && !canalHats[key]) continue;
    if (process.argv.includes('--road') && !roadHats[key]) continue;
    if (process.argv.includes('--horns') && !hornSeat(key)) continue;
    if (process.argv.includes('--strand') && !strandHats[key]) continue;
    const fits = entry.fit === 'sewn' ? heads.flatMap((h) => h.styles) : heads;
    const zones = entry.uniform ? ['crown', 'band', 'millinery'] : ['millinery'];
    const pieces = zones.map((name, i) => {
      const shapes = fits.map(({ skull, points }) =>
        makeHat(tools, key, skull, points, entry.uniform ? i : null),
      );
      // A second additive target opens the curtain at the sides and
      // moves the string of beads out of the wearer's lateral view.
      if (hornSeat(key))
        shapes.push(makeHat(tools, key, { ...fits[0].skull, hornSeat: true }, fits[0].points, entry.uniform ? i : null));
      const base = shapes[0];
      const shape = new BufferGeometry();
      const attr = (array, n = 3) => new BufferAttribute(Float32Array.from(array), n);
      shape.setIndex(base.indices);
      shape.setAttribute('position', attr(base.positions));
      shape.setAttribute('normal', attr(base.normals));
      shape.setAttribute('color', attr(base.colors));
      shape.setAttribute('uv', attr(base.uvs, 2));
      bind(shape, joint(rig, 'head'));
      shape.morphAttributes.position = shapes.map((fit, i) => {
        // Every fit deforms the same panels. A different seam count would
        // pull unrelated triangles across the face.
        if (fit.positions.length !== base.positions.length)
          throw Error('Inconsistent hat panels for ' + key);
        const offsets = attr(fit.positions);
        offsets.name = fits[i]?.name ?? 'horn-seat';
        for (let j = 0; j < offsets.array.length; j++) offsets.array[j] -= base.positions[j];
        return offsets;
      });
      const material = {
        name,
        doubleSided: true,
        pbrMetallicRoughness: { metallicFactor: 0, roughnessFactor: 0.91 },
      };
      return { shape, material };
    });
    save(join(out, key + '.glb'), rig, pieces);
    await paintHat(key, join(out, key + '.png'));
  }
}
