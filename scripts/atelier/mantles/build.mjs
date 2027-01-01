import { output } from '../glb.mjs';
import { make } from './model.mjs';
import { mkdirSync } from 'node:fs';
const folder = output + 'mantles/';
mkdirSync(folder, { recursive: true });
for (const style of [
  {
    name: 'sill',
    width: 0.976,
    height: 3.12,
    neck: 0.423,
    slant: 0.081,
    head: 1.14,
    fall: 0.333,
    pleats: 15,
    offset: 1,
    side: 1,
    reach: 1.36,
    wool: ['21182a', '703830', 'b7563d'],
    yoke: ['191b2d', '403749', '886054'],
  },
  {
    name: 'reed',
    width: 0.689,
    height: 3.27,
    neck: 0.588,
    slant: 0.217,
    head: 0.99,
    fall: 0.486,
    pleats: 12,
    offset: 2,
    side: -1,
    reach: 1.04,
    wool: ['181927', '2c4240', '677871'],
    yoke: ['30202a', '88452d', 'e6a450'],
  },
  {
    name: 'fold',
    width: 0.627,
    height: 2.31,
    neck: 0.294,
    slant: 0.318,
    head: 1.03,
    fall: 0.55,
    pleats: 11,
    offset: 0.6,
    side: -1,
    reach: 0.96,
    wool: ['171727', '3c3944', '877465'],
    yoke: ['1a1b26', '38313e', '655347'],
  },
])
  await make(folder, style);
