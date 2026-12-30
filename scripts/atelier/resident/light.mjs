import sharp from 'sharp';
import { createRequire } from 'node:module';
import { fileURLToPath } from 'node:url';
import { join } from 'node:path';

export async function light(studio) {
  const src = join(studio, 'packages/parahuman/src');
  const { build } = createRequire(join(studio, 'package.json'))('esbuild');
  const bundle = await build({
    stdin: {
      contents: "export {makeLightCopy} from './light/index'; export {decodePng} from './skin/png';",
      resolveDir: src,
      loader: 'ts',
    },
    plugins: [
      {
        name: 'point-pack',
        setup(b) {
          b.onResolve({ filter: /^[.]\/pixels$/ }, ({ importer }) =>
            importer === join(src, 'light/atlas.ts')
              ? { path: fileURLToPath(new URL('point.mjs', import.meta.url)) }
              : undefined,
          );
        },
      },
    ],
    nodePaths: [join(studio, 'packages/parahuman/node_modules')],
    bundle: true,
    platform: 'node',
    format: 'esm',
    write: false,
  });
  return import(
    'data:text/javascript;base64,' + Buffer.from(bundle.outputFiles[0].contents).toString('base64')
  );
}

export async function jpegMaps(source) {
  const { j } = source;
  const pictures = new Map();
  for (let i = 0; i < j.images.length; i++) {
    if (j.images[i].mimeType !== 'image/jpeg') continue;
    const { data, info } = await sharp(source.image(i))
      .ensureAlpha()
      .raw()
      .toBuffer({ resolveWithObject: true });
    pictures.set(i, { width: info.width, height: info.height, data, channels: 4 });
  }
  return pictures;
}
