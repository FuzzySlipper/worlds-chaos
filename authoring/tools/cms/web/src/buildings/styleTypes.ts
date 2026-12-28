import type { BuildingProblem } from '../types';
import type { Centre } from './StylePreview';

export const groups = {buildings:'Buildings', interiors:'Interiors', blocks:'Blocks'};
export type Group = keyof typeof groups;
export const kinds = Object.keys(groups) as Group[];
export type Membership = Record<Group, string[]>;

export interface Style extends Membership {
  name: string;
  skyline: string;
  inside: string;
  palette: string;
}
export interface Block {name: string; frontage: string[]}
export interface Rules {sets: Record<string, Style>; blockSide: number; blocks: Record<string, Block>}
export interface Piece {name: string; detail: string; width: number; depth: number; height: number; interior?: string}
export type Inventory = Record<'buildings'|'interiors', Record<string, Piece>>;
export interface Check {
  inventory: Inventory;
  layouts: Record<string, Centre[]> | null;
  problems: BuildingProblem[];
}
export interface StyleDoc extends Check {rules: Rules; sha256: string}
export interface Member {group: Group; key: string}
export const memberships = (rules: Rules, group: Group, key: string) =>
  Object.entries(rules.sets).filter(([,s]) => s[group].includes(key));
export const switchKey = (list: string[], key: string) =>
  list.includes(key) ? list.filter(id => id !== key) : [...list, key];
export const blankSet = (name: string, palette: string): Style =>
  ({name, palette, skyline:'', inside:'', buildings:[], interiors:[], blocks:[]});

export function nextId(name: string, taken: object) {
  const stem = name.toLowerCase().replace(/[^a-z0-9]+/g, '_').replace(/^_|_$/g, '') || 'item';
  let id = stem;
  for (let i = 2; Object.hasOwn(taken,id); i++) id = stem + '_' + i;
  return id;
}
