import { join } from 'node:path';

// Bundle the Studio kernel with the fitting tools in the supplied Wandering checkout.
export async function workbench(studio, game) {
  const { build } = await import(join(studio, 'node_modules/esbuild/lib/main.js'));
  const gear = join(game, 'authoring/tools/people/gear');
  const parahuman = join(studio, 'packages/parahuman');
  const bundle = await build({
    stdin: {
      contents: `
    export { buildHat, hatRoom } from '@studio/kernel/hatter';
    export { pressUnder } from '@studio/kernel/skull';
    export { Sheet, bonnet, cap, capBand } from './millinery.js';
    export { measure } from './hats.js';
    export { growCut } from './hairlines.js';
    export { open, save, bind, joint } from './part.js';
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
  return import(
    'data:text/javascript;base64,' + Buffer.from(bundle.outputFiles[0].contents).toString('base64')
  );
}
