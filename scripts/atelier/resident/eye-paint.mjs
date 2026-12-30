// One brush chart, in the bind pose. The lids belong to the moving face.
// Shade the bone whites in the corners and under the lid. A broken line
// of light along the lower iris and a single catchlight keep the gaze clear.
import { readFileSync, mkdirSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import sharp from 'sharp';

const chart = [
  '........................',
  '........................',
  '........................',
  '........................',
  '........................',
  '........................',
  '........................',
  '.........:rrrr:.........',
  '.......::rssssr::.......',
  '...::::rssssssssr::::...',
  '..:----rsisppsisr----:..',
  '.:----:rsi*pppiir:----:.',
  '.:--===siippppiis===--:.',
  '.:-====siiippi+is====-:.',
  '.:--===:si++i+is:===--:.',
  '..:----=:siiiis:=----:..',
  '...:-----:ssss:-----:...',
  '.....::::::::::::::.....',
  '........................',
  '........................',
  '........................',
  '........................',
  '........................',
  '........................',
];

export function eyePixels([shadow, iris, light]) {
  const ink = {
    '.': '#816e68',
    '-': '#a99b8b',
    '=': '#b7aa98',
    ':': '#908176',
    r: '#33282b',
    s: shadow,
    i: iris,
    '+': light,
    p: '#1b181b',
    '*': '#f1e2c3',
  };
  const data = Buffer.from(
    chart
      .join('')
      .split('')
      .map((k) => ink[k].slice(1))
      .join(''),
    'hex',
  );
  return { data, raw: { width: chart[0].length, height: chart.length, channels: 3 } };
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const dir = fileURLToPath(new URL('../../../content/atelier', import.meta.url));
  const { eyes } = JSON.parse(readFileSync(join(dir, 'wardrobe.json')));
  mkdirSync(join(dir, 'eyes'), { recursive: true });
  for (const [id, palette] of Object.entries(eyes)) {
    const { data, raw } = eyePixels(palette);
    await sharp(data, { raw }).toFile(join(dir, 'eyes', id + '.png'));
  }
}
