import { mkdirSync } from 'node:fs';
import { output } from '../glb.mjs';
import { figure } from './bodies.mjs';
mkdirSync(output + 'choir/', { recursive: true });
for (const style of [
  {
    id: 'sounder',
    body: ['1a1723', '493433', '755845', '977356'],
    glaze: ['121b23', '28464a', '497568', 'b2bb8c'],
    inlay: ['53342a', '92663f', 'c09763', 'e9d6a9'],
  },
  {
    id: 'caller',
    body: ['5d4441', 'b8986b', 'e0c89c', 'fff1cb'],
    glaze: ['162032', '304559', '588890', '95ada5'],
    inlay: ['643124', 'a6532c', 'd68448', 'efbc75'],
  },
  {
    id: 'drumback',
    body: ['241a25', '6c3831', '964f35', 'ce8457'],
    glaze: ['151f2c', '353641', '624352', '995759'],
    inlay: ['7b4824', 'be8142', 'f1c47c', 'fff3c0'],
  },
])
  await figure(style);
