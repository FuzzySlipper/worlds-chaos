// Use Wandering's fitting workbench and dry hair brush with the supplied
// Studio checkout. The clothes settle on this character before any paint lands.
import { studyPaint } from './portrait.mjs';
import { execFileSync } from 'node:child_process';
import { readFileSync, writeFileSync, mkdirSync } from 'node:fs';
import { resolve, join } from 'node:path';
import { fileURLToPath } from 'node:url';
const [studio, game] = process.argv.slice(2, 4).map((v) => resolve(v));
const tailor = join(game, 'authoring/assets/parahuman-work/metahuman-tailoring');
const w = resolve('local/resident/bake');
const id = process.argv[4] ?? 'ivar';
const dir = join(w, id);
mkdirSync(dir, { recursive: true });
const read = (path) => JSON.parse(readFileSync(path, 'utf8'));
const save = (name, obj) => writeFileSync(join(dir, name), JSON.stringify(obj, null, 2));
const recipe = read(fileURLToPath(new URL(id + '.json', import.meta.url)));
const { pitchMm, clothPitchMm, beard } = recipe;
const { portrait, halfSteps } = studyPaint(process.argv[5]);
const face = read(join(tailor, 'fifth-fitting', recipe.foundation, 'identity.character.json'));
face.automatic = [];
face.first = face.second = recipe.first;
for (const key in face.recipe) face.recipe[key] = 0;
Object.assign(face.recipe, recipe.recipe);
save('identity.character.json', face);
const fit = read(join(tailor, recipe.outfit + '.outfit.json'));
Object.assign(fit.params, recipe.params);
fit.paint = recipe.paint;
save('atelier.outfit.json', fit);
function extract(folder, file) {
  return execFileSync('unzip', ['-p', join(tailor, folder, 'Preparation.zip'), file], {
    maxBuffer: 4 << 20,
  });
}
const clips = face.bodies[0].frame.startsWith('f_') ? 'women-clips.glb' : 'men-clips.glb';
for (const file of ['load.mjs', clips]) writeFileSync(join(w, file), extract('face-variety', file));
// Keep the workbench's stepped hair brush and its handoff to the cloth
// solver. The other surfaces use our own common canvas. Each stencil
// already owns a whole cell, so skip Studio's subpixel edge blending.
const build = extract('face-variety', 'build.mjs')
  .toString()
  .replace(
    /\{name:'brush-tip'[\s\S]*?(?=\{name:'study')/,
    `{name:'flat-ink',setup(b){
    b.onLoad({filter:/strokes[.]ts$/},({path})=>({
      loader:'ts', resolveDir:dirname(path),
      contents:read(path,'utf8')
        .replace('this.texelAt = texelIndex(map);','this.texelAt = map.lookup;')
        .replace('stencil?.blendBorders(rgb, this.texelAt!);','')
    }))
  }},`,
  );
writeFileSync(join(w, 'build.mjs'), build);
const painter = fileURLToPath(new URL('paint.mjs', import.meta.url));
const work = extract('fitted-everyday', 'work.ts')
  .toString()
  .replace("w+'/'+key+'-clips.glb'", `w+'/${clips}'`)
  .replace(
    'import {baker}',
    `import {paintResident} from ${JSON.stringify(painter)};
import {steppedLocks} from '@src/paint/locks';
import {paintStyle,resolveDials} from '@src/paint/style';
import {baker}`,
  )
  .replace(
    / const aux=await[\s\S]*?(?= const evidence=)/,
    ` const pitch=${recipe.pitchMm};
 const mask={across:Math.round(80/pitch),along:Math.round(156/pitch),steps:4,contrast:1.06,split:false};
 const dials=resolveDials(paint,scene.frame);
 const locks=steppedLocks(mask,paint.seed,{size:dials.size,dry:paintStyle(paint.style).dry,bold:dials.hair*mask.contrast});
 write(dir+'/dry.png',encodePng({width:locks.size,height:locks.size,channels:4,data:locks.color}));
 write(dir+'/frame.json',json(scene.frame));
 const figureRead=await readFigure(scene,{sliceMs:2500});
 const image=paintResident(figureRead,paint,${JSON.stringify({ pitchMm, clothPitchMm, beard, portrait, halfSteps })});
`,
  );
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
