import type { Check, Drawing, Lot, Point, Rules } from './styleTypes';
export const edges = ['street', 'open', 'closed', 'water'];
export const directions = ['North', 'East', 'South', 'West'];
export const shapes: Record<string, string> = {
  Straight: '0101',
  Corner: '1100',
  'T junction': '0111',
  Crossing: '1111',
  End: '0010',
  Square: '1111',
  Yard: '0000',
};
export const grounds: Record<string, [string, string]> = {
  '.': ['Auto', '#565e6a'],
  r: ['Street', '#85818a'],
  p: ['Paving', '#cfbea2'],
  e: ['Earth', '#a88466'],
  g: ['Grass', '#70886b'],
  f: ['Garden', '#496d56'],
  w: ['Water', '#46788c'],
};
export type Layer = 'plots' | 'props' | 'spots';
export type Tool = Layer | 'select' | 'ground';
export type Pick = { layer: Layer; index: number };
export const turns = Array.from({ length: 8 }, (_, i) => i);
export function spun(point: Point, side: number, t: number, inverse = false) {
  let { x, z } = point;
  if (t >= 4 && !inverse) z = side - z;
  for (let i = 0; i < (inverse ? (4 - (t % 4)) % 4 : t % 4); i++) [x, z] = [side - z, x];
  if (t >= 4 && inverse) z = side - z;
  return { x, z };
}
export function facing(face: number, t: number) {
  return ((t >= 4 ? 2 - face : face) + t + 4) % 4;
}
export function shapeOf(b: Drawing) {
  const mask = b.sides.map((e) => Number(e === 'street')).join('');
  if (b.square) return 'Square';
  const n = mask.split('1').length - 1;
  return n === 2 && b.sides[0] !== b.sides[2] ? 'Corner' : ['Yard', 'End', 'Straight', 'T junction', 'Crossing'][n];
}
export function shape(old: Drawing, key: string): Drawing {
  return {
    ...old,
    square: key === 'Square',
    sides: [...shapes[key]].map((c, i) =>
      c === '1' ? 'street' : old.sides[i] === 'street' ? 'open' : (old.sides[i] ?? 'open'),
    ),
  };
}
export function choices(lot: Lot, rules: Rules, check: Check) {
  const houses = check.inventory.buildings;
  if (lot.building) return houses[lot.building] ? [lot.building] : [];
  const keys = lot.set ? (rules.sets[lot.set]?.buildings ?? []) : Object.keys(houses);
  return keys
    .filter(
      (k) =>
        houses[k] &&
        houses[k].width <= lot.width &&
        houses[k].depth <= lot.depth &&
        (!lot.kind || lot.kind === houses[k].kind) &&
        (!lot.choices?.length || lot.choices.includes(k)),
    )
    .sort();
}
export function surface(b: Drawing, x: number, z: number, s: number) {
  const painted = b.ground[z]?.[x] ?? '.';
  if (painted !== '.') return painted;
  const a = Math.abs(x + 0.5 - s / 2),
    d = Math.abs(z + 0.5 - s / 2),
    r = Math.max(a, d);
  const across = b.sides[x < s / 2 ? 3 : 1] === 'street',
    along = b.sides[z < s / 2 ? 0 : 2] === 'street',
    any = b.sides.includes('street');
  if (b.square && r < 7) return r > 3 && any ? 'r' : 'p';
  if ((across && d < 2) || (along && a < 2) || (any && r < 2)) return 'r';
  if ((across && d < 3) || (along && a < 3) || (any && r < 3)) return 'p';
  return 'e';
}
