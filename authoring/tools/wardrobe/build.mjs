// Use the same Three.js and bundler as the Buildings tool.
import { createRequire } from 'node:module';
import { fileURLToPath } from 'node:url';

const web = createRequire(new URL('../cms/web/package.json', import.meta.url));
const { build } = web('esbuild');
await build({
  absWorkingDir: fileURLToPath(new URL('.', import.meta.url)),
  entryPoints: ['preview.mjs'],
  outfile: 'dist/preview.mjs',
  nodePaths: [fileURLToPath(new URL('../cms/web/node_modules', import.meta.url))],
  format: 'esm',
  bundle: true,
  minify: true,
  // Keep the upstream shader line endings inside JS strings in the bundle.
  supported: { 'template-literal': false },
  target: 'es2022',
});
