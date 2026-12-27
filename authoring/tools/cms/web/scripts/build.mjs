// Builds the Chaos Buildings & Towns Asset Studio plugin (dist/buildings.mjs, tracked),
// compiling @asset-studio/plugin-kit from the sibling asset-studio checkout.
import { build, context } from 'esbuild';
import { execFileSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const web = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const root = path.resolve(process.env.ASSET_STUDIO_ROOT || path.join(os.homedir(), 'dev', 'asset-studio'));
const packages = path.join(root, 'packages');
const link = path.join(web, 'node_modules', '.asset-studio');

if (!fs.existsSync(path.join(packages, 'plugin-kit', 'src', 'index.ts'))) {
  console.error(`No asset-studio checkout at ${root} (packages/plugin-kit is missing): set ASSET_STUDIO_ROOT.`);
  process.exit(1);
}
fs.mkdirSync(path.dirname(link), { recursive: true });
if (!fs.existsSync(link) || fs.realpathSync(link) !== fs.realpathSync(root)) {
  fs.rmSync(link, { force: true });
  fs.symlinkSync(root, link, 'dir');
}

if (process.argv.includes('--check')) {
  const tsc = path.join(web, 'node_modules', 'typescript', 'bin', 'tsc');
  execFileSync(process.execPath, [tsc, '--noEmit', '--pretty', 'false'], { cwd: web, stdio: 'inherit' });
  process.exit(0);
}

const alias = { three: path.join(web, 'node_modules', 'three') };
for (const name of fs.readdirSync(packages)) {
  const index = path.join(packages, name, 'src', 'index.ts');
  if (fs.existsSync(index)) alias[`@asset-studio/${name}`] = index;
}

const watch = process.argv.includes('--watch');
const options = {
  bundle: true,
  format: 'esm',
  target: 'es2022',
  alias,
  jsx: 'automatic',
  jsxImportSource: 'preact',
  loader: { '.css': 'text' },
  logLevel: 'warning',
  entryPoints: [path.join(web, 'src', 'buildings', 'plugin.tsx')],
  outfile: path.join(web, 'dist', 'buildings.mjs'),
  minify: !watch,
  sourcemap: watch,
};

if (watch) {
  await (await context(options)).watch();
} else {
  fs.mkdirSync(path.join(web, 'dist'), { recursive: true });
  await build(options);
  console.log('Built authoring/tools/cms/web/dist/buildings.mjs');
}
