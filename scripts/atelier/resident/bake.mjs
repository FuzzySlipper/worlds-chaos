// Use Wandering's stroke rasterizer and fitting workbench against the supplied
// Studio checkout. The clothes settle on this character before any paint lands.
import { execFileSync } from 'node:child_process';
import { readFileSync, writeFileSync, mkdirSync } from 'node:fs';
import { resolve, join } from 'node:path';
import { fileURLToPath } from 'node:url';
const [studio, game] = process.argv.slice(2).map((v) => resolve(v));
const tailor = join(game, 'authoring/assets/parahuman-work/metahuman-tailoring');
const w = resolve('local/resident/bake');
const id = 'ivar';
const dir = join(w, id);
mkdirSync(dir, { recursive: true });
const read = (path) => JSON.parse(readFileSync(path, 'utf8'));
const save = (name, obj) => writeFileSync(join(dir, name), JSON.stringify(obj, null, 2));
const recipe = read(fileURLToPath(new URL('ivar.json', import.meta.url)));
const face = read(join(tailor, 'fifth-fitting/drover/identity.character.json'));
face.automatic = [];
face.first = face.second = recipe.first;
for (const key in face.recipe) face.recipe[key] = 0;
Object.assign(face.recipe, recipe.recipe);
save('identity.character.json', face);
const fit = read(join(tailor, 'fitted-everyday/men/trade.outfit.json'));
Object.assign(fit.params, recipe.params);
fit.paint = recipe.paint;
save('atelier.outfit.json', fit);
function extract(folder, file) {
  return execFileSync('unzip', ['-p', join(tailor, folder, 'Preparation.zip'), file], {
    maxBuffer: 4 << 20,
  });
}
for (const file of ['build.mjs', 'load.mjs', 'dry.json', 'profiles.json', 'stencil.part', 'men-clips.glb'])
  writeFileSync(join(w, file), extract('face-variety', file));
// Use the face painter's dry hair nib alongside the settled outfit painter.
const work = extract('fitted-everyday', 'work.ts')
  .toString()
  .replace("w+'/'+key+'-clips.glb'", "w+'/men-clips.glb'")
  .replace(
    'import {baker}',
    `import {steppedLocks} from '@src/paint/locks';
import {paintStyle,resolveDials} from '@src/paint/style';
import {baker}`,
  )
  .replace(
    ' const aux=await',
    ` const mask=JSON.parse(read(w+'/dry.json'));
 const dials=resolveDials(paint,scene.frame);
 const locks=steppedLocks(mask,paint.seed,{size:dials.size,dry:paintStyle(paint.style).dry,bold:dials.hair*mask.contrast});
 write(dir+'/dry.png',encodePng({width:locks.size,height:locks.size,channels:4,data:locks.color}));
 write(dir+'/frame.json',json(scene.frame));
 const aux=await`,
  )
  .replace("write(w+'/'+key+'.scene',aux.serialize(scene));", '');
writeFileSync(join(w, 'work.ts'), work);
const env = {
  ...process.env,
  w,
  s: studio,
  p: join(studio, 'packages/parahuman'),
  studioRevision: execFileSync('git', ['-C', studio, 'rev-parse', 'HEAD'], { encoding: 'utf8' }).trim(),
};
execFileSync(process.execPath, ['build.mjs'], { stdio: 'inherit', cwd: w, env });
execFileSync(process.execPath, ['--max-old-space-size=6000', join(w, 'load.mjs'), id], {
  stdio: 'inherit',
  cwd: studio,
  env,
});
