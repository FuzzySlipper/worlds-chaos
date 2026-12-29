import type { BuildingProblem } from '../types';
import type { Centre } from './StylePreview';

export const groups = { buildings: 'Buildings', interiors: 'Interiors', blocks: 'Blocks' };
export type Group = keyof typeof groups;
export const kinds = Object.keys(groups) as Group[];
export type Membership = Record<Group, string[]>;

export interface Style extends Membership {
  name: string;
  skyline: string;
  inside: string;
  palette: string;
}
export interface Block {
  name: string;
  frontage: string[];
}
export interface Rules {
  sets: Record<string, Style>;
  blockSide: number;
  blocks: Record<string, Block>;
  town?: TownLibrary;
}
export interface Piece {
  name: string;
  detail: string;
  width: number;
  depth: number;
  height: number;
  interior?: string;
  kind: string;
  door: number;
}
export interface Point {
  x: number;
  z: number;
}
export interface Size {
  width: number;
  depth: number;
}
export interface Placed extends Point {
  name: string;
  facing: number;
}
export interface Lot extends Placed, Size {
  building?: string;
  set?: string;
  kind?: string;
  choices?: string[];
  enterable?: boolean;
}
export interface Prop extends Placed {
  kind: string;
}
export interface Spot extends Placed {
  use: string;
  who: string;
}
export interface Drawing {
  name: string;
  zone?: string;
  sets: string[];
  sides: string[];
  square?: boolean;
  turns: number[];
  ground: string[];
  plots: Lot[];
  props: Prop[];
  spots: Spot[];
  minimum?: number;
  maximum?: number;
}
export interface TownLibrary {
  side: number;
  quarters?: Record<string, { name: string; rows: string[]; choices?: Record<string, string[]> }>;
  blocks: Record<string, Drawing>;
  joins?: string[];
}
export interface TownPlan {
  set: string;
  quarter?: string;
  seed: number;
  side: number;
  columns: number;
  rows: number;
  tiers: boolean;
  entrances: number;
  cells: (Point & { id: string; turn: number; y: number })[];
  houses: (Point & { id: string; plot: string; facing: number; at: Point })[];
  walls: { line: Point[]; height: number }[];
  steps: { foot: Point; facing: number; rise: number; run: number; width: number }[];
}
export type Inventory = Record<'buildings' | 'interiors', Record<string, Piece>>;
export interface Check {
  ok: boolean;
  propSizes: Record<string, Size>;
  preview?: TownPlan;
  inventory: Inventory;
  layouts: Record<string, Centre[]> | null;
  problems: BuildingProblem[];
}
export interface StyleDoc extends Check {
  rules: Rules;
  sha256: string;
}
export interface Member {
  group: Group;
  key: string;
}
export const memberships = (rules: Rules, group: Group, key: string) =>
  Object.entries(rules.sets).filter(([, s]) => s[group].includes(key));
export const switchKey = (list: string[], key: string) =>
  list.includes(key) ? list.filter((id) => id !== key) : [...list, key];
export const blankSet = (name: string, palette: string): Style => ({
  name,
  palette,
  skyline: '',
  inside: '',
  buildings: [],
  interiors: [],
  blocks: [],
});

export function nextId(name: string, taken: object) {
  const stem =
    name
      .toLowerCase()
      .replace(/[^a-z0-9]+/g, '_')
      .replace(/^_|_$/g, '') || 'item';
  let id = stem;
  for (let i = 2; Object.hasOwn(taken, id); i++) id = stem + '_' + i;
  return id;
}
