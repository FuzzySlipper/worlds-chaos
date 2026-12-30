// Fit period whiskers to the joined face tile, before Atlas packing loses
// those landmarks. One skinned mesh per cut, with a named fit for each jaw.
import { mergeGeometries } from 'three/examples/jsm/utils/BufferGeometryUtils.js';
import { readFileSync as read, mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const [studio, game] = process.argv.slice(2, 4).map((v) => resolve(v));
const { build } = await import(join(studio, 'node_modules/esbuild/lib/main.js'));
const gear = join(game, 'authoring/tools/people/gear');
const parahuman = join(studio, 'packages/parahuman');
const bundle = await build({
  stdin: {
    contents: `
    export { measure } from './hats.js';
    export { growCut } from './hairlines.js';
    export { open, save } from './part.js';
    export { beardSurface } from './beard-surface.js';
    export { whiskers } from './whiskers.js';`,
    resolveDir: gear,
  },
  format: 'esm',
  platform: 'node',
  bundle: true,
  write: false,
  nodePaths: [join(parahuman, 'node_modules')],
  alias: { '@studio': join(parahuman, 'src') },
});
const { open, save, measure, growCut, beardSurface, whiskers } = await import(
  'data:text/javascript;base64,' + Buffer.from(bundle.outputFiles[0].contents).toString('base64')
);
const folder = 'content/atelier/village';
const book = JSON.parse(read(join(folder, 'roster.json')));
mkdirSync(join(folder, 'groom'), { recursive: true });

const men = Object.keys(book.faces)
  .filter((k) => book.faces[k].frame === 'm')
  .sort();
const { cuts } = JSON.parse(
  read(join(game, 'authoring/assets/parahuman-work/metahuman-tailoring/fitted-faces/gear.json')),
);
const heads = men.map((id, i) => {
  const rig = open(join('local/resident/village', id, id, 'atelier.glb'));
  const skull = measure(rig);
  for (const name of book.faces[id].hair) {
    if (!cuts[name]) continue; // The two original styles come from separate.mjs.
    const materials = ['hair.main', 'hair.scalp'].map((name) => ({
      name,
      material: {
        name,
        doubleSided: true,
        alphaMode: name === 'hair.scalp' ? 'BLEND' : 'OPAQUE',
        pbrMetallicRoughness: { metallicFactor: 0, roughnessFactor: 0.85 },
      },
    }));
    const locks = growCut(rig, skull, materials, cuts[name], 1303 + i * 217);
    save(join(folder, id + '-' + name + '.glb'), rig, locks);
  }
  const mesh = rig.doc.meshes[rig.doc.nodes.find((n) => n.name === 'Character').mesh];
  // These residents blink but don't speak. The hair uses the head joint for
  // motion and reserves its morph channels for the individual jaw shapes.
  mesh.primitives[0].targets = [];
  mesh.extras.targetNames = [];
  return { rig, surface: beardSurface(rig) };
});
// Change the guide on the curved upper lip in thousandths of the fitted face tile.
function cutFor({ rig, surface }, profile, style) {
  const grow = (name, guide = surface) => whiskers(rig, profile, name, null, guide);
  if (!['friendly-chops', 'walrus', 'swept', 'moustache'].includes(style)) return grow(style);
  const joined = style === 'friendly-chops',
    heavy = style === 'walrus';
  const item = grow(style === 'swept' ? 'swept' : 'moustache', {
    ...surface,
    sample(x, y) {
      const tip = Math.max(0, Math.min(1, (Math.abs(x) - 42) / 69));
      const bend = tip * tip * (3 - 2 * tip);
      if (joined)
        return surface.sample(
          x * (1 + 0.51 * bend),
          y + 62 * Math.max(0, Math.min(1, (Math.abs(x) - 78) / 33)),
        );
      return surface.sample(x * (heavy ? 1.06 : 0.94), y);
    },
  });
  if (joined) {
    // Friendly chops meet above the corners of the mouth and keep the
    // entire chin clear. Root the two halves in the same sideburns.
    item.shape = mergeGeometries([grow('mutton-chops').shape, item.shape]);
  } else if (heavy) {
    const p = item.shape.attributes.position;
    const lip = surface.sample(0, 575).skin.y;
    for (let i = 0; i < p.count; i++) {
      // Keep the outer roots above the lip even where the upper lip
      // slopes down. Only the tips fall across the mouth.
      const edge = Math.min(1, Math.abs(p.getX(i)) / 0.036);
      const fall = Math.max(0, Math.min(1, (lip + 0.014 - 0.005 * edge - p.getY(i)) / 0.011));
      p.setY(i, p.getY(i) + 0.0015 + 0.002 * edge - fall * (0.009 + 0.001 * edge));
      p.setZ(i, p.getZ(i) + fall * 0.002);
    }
  }
  item.material.name = style;
  return item;
}

for (const style of Object.keys(book.grooming)) {
  if (style === 'none') continue;
  // Retain the same strand order on every jaw. Move each root and tip
  // to its own fitted position. The dye and brush tile come from the wearer.
  const profile = { seed: 17093, silver: 0.08, tint: [1, 1, 1] };
  const pieces = heads.map((head) => cutFor(head, profile, style));
  const part = pieces[0];
  delete part.picture;
  delete part.material.pbrMetallicRoughness.baseColorTexture;
  part.material.pbrMetallicRoughness.baseColorFactor = [1, 1, 1, 1];
  const position = part.shape.attributes.position;
  part.shape.morphAttributes.position = pieces.map(({ shape }, i) => {
    // A change in strand count would slide a lock onto another person's lip.
    if (shape.attributes.position.count !== position.count)
      throw Error('Mismatched whisker fit on ' + men[i]);
    const delta = shape.attributes.position.clone();
    delta.name = men[i];
    for (let n = 0; n < delta.array.length; n++) delta.array[n] -= position.array[n];
    return delta;
  });
  // Group the marks in the same small steps as the dry scalp brush.
  const colors = part.shape.attributes.color.array;
  for (let i = 0; i < colors.length; i++)
    colors[i] = Math.min(1, Math.round((0.25 + colors[i] * 1.4) * 6) / 6);
  const path = join(folder, 'groom', style + '.glb');
  save(path, heads[0].rig, [part]);
}
