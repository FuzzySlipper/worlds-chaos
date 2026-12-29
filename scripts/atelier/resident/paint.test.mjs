import assert from 'node:assert/strict';
import test from 'node:test';
import { surfaceCells } from './cells.mjs';
import { paintFolds } from './folds.mjs';
import { resized } from './point.mjs';

test('all ink shares the same cell across a UV seam, with a separate colour on the reverse', () => {
  // Two continuous points on the front, a point a cell away, and the back.
  // Studio orders them by brush search box, independently of paint pitch.
  const map = {
    size: 4,
    count: 4,
    at: Uint32Array.of(1, 5, 9, 14),
    cells: Uint32Array.of(0, 0, 2, 2, 4),
    pos: Float32Array.of(0.0001, 0, 0, 0.009, 0, 0, 0.002, 0, 0, 0.002, 0, 0),
    nrm: Float32Array.of(0, 0, 1, 0, 0, 1, 0, 0, 1, 0, 0, -1),
    tri: Uint32Array.of(11, 12, 13, 14),
    wa: new Float32Array(4),
    wb: new Float32Array(4),
  };
  const { samples, spread } = surfaceCells(map, 5);
  assert.deepEqual([...samples.cells], [0, 0, 1, 1, 3]);
  assert.deepEqual([...samples.tri], [12, 13, 14]);
  assert.equal(samples.lookup[1], samples.lookup[9]);
  assert.equal(samples.lookup[2], -1);
  const { rgb } = spread({ rgb: [1, 0, 0, 0, 1, 0, 0, 0, 1], height: [0, 0, 0] });
  assert.deepEqual([...rgb], [0, 1, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1]);
});

test('packing an island keeps hard ink edges, including its wraparound gutter', () => {
  const ink = [25, 42, 70, 255],
    linen = [214, 196, 164, 255];
  const island = { width: 2, height: 1, data: Uint8Array.from([...ink, ...linen]) };
  assert.deepEqual(
    [...resized(island, -1, 0, 2, 1, 6, 1)],
    [...linen, ...linen, ...ink, ...ink, ...linen, ...linen],
  );
  assert.deepEqual([...resized(island, 0, 0, 2, 1, 1, 1)], linen);
});

test('plain wool keeps its dye on open panels and takes shadows from creases and overlapping cloth', () => {
  const wool = { id: 'garment.waistcoat', slot: 'waistcoat', color: [0.25, 0.375, 0.25], index: [0, 1, 2] };
  const relief = {
    count: 3,
    weld: [0, 1, 2],
    pos: [0, 0, 0, 0.05, 0, 0, 0, 0.05, 0],
    nrm: [0, 0, 1, 0, 0, 1, 0, 0, 1],
    fine: [0, 0, -15],
    broad: [0, 0, -9],
    near: [1, 1, 1],
    mid: [1, 1, 1],
  };
  const cells = { count: 3, tri: [0, 0, 0], wa: [1, 0, 0], wb: [0, 1, 0] };
  const canvas = { rgb: new Float32Array(9) };
  paintFolds(wool, relief, cells, canvas);
  const { rgb } = canvas;
  assert.deepEqual([...rgb.slice(0, 6)], [...wool.color, ...wool.color]);
  assert.ok(rgb[6] < rgb[0]);

  // A pocket above the first corner. A lining behind the second one.
  paintFolds(wool, relief, cells, canvas, { pos: [0, 0, 0.004, 0.05, 0, -0.004] });
  assert.ok(rgb[0] < rgb[3]);
  assert.deepEqual([...rgb.slice(3, 6)], wool.color);
});
