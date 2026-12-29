import assert from 'node:assert/strict';
import test from 'node:test';
import { surfaceCells } from './cells.mjs';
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
