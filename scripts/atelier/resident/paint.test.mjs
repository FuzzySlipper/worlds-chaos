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

test('folds and overlaps deepen the local wool colour without darkening nearby cloth', () => {
  const wool = { id: 'garment.waistcoat', slot: 'waistcoat', color: [0.25, 0.375, 0.25], index: [0, 1, 2] };
  const relief = {
    count: 3,
    weld: [0, 1, 2],
    pos: [0, 0, 0, 0.05, 0, 0, 0, 0.05, 0],
    nrm: [0, 0, 1, 0, 0, 1, 0, 0, 1],
    sky: [0.7, 0.7, 0.7],
    fine: [0, 0, 0],
    broad: [0, 0, 0],
    near: [1, 1, 1],
    mid: [1, 1, 1],
  };
  const cells = {
    count: 3,
    tri: [0, 0, 0],
    wa: [1, 0, 0],
    wb: [0, 1, 0],
    pos: relief.pos,
    nrm: relief.nrm,
  };
  const canvas = { rgb: new Float32Array(9) };
  paintFolds(wool, relief, cells, canvas);
  const dye = canvas.rgb.slice();

  // Pocket above the first corner, lining behind the second, crease at the third.
  relief.fine[2] = -15;
  relief.broad[2] = -9;
  paintFolds(wool, relief, cells, canvas, { pos: [0, 0, 0.004, 0.05, 0, -0.004] });
  const { rgb } = canvas;
  for (let d = 0; d < 3; d++) {
    assert.ok(rgb[d] < dye[d]);
    assert.equal(rgb[3 + d], dye[3 + d]);
    assert.ok(rgb[6 + d] < dye[6 + d]);
  }
});

test('the dye changes in groups of cells on an open panel, with the same paint across UV seams', () => {
  const wool = { id: 'garment.waistcoat', slot: 'waistcoat', color: [0.25, 0.325, 0.31], index: [0, 1, 2] };
  const relief = {
    weld: [0, 1, 2],
    fine: [0, 0, 0],
    broad: [0, 0, 0],
    near: [1, 1, 1],
    mid: [1, 1, 1],
    sky: [0.75, 0.75, 0.75],
  };
  // Two copies of a 36 cm strip with the same physical positions.
  const strip = Array.from({ length: 40 }, (_, i) => [0.075, 0.98 + 0.009 * i, 0.14]);
  const pos = strip.concat(strip).flat();
  const cells = {
    count: 80,
    tri: new Uint32Array(80),
    wa: new Float32Array(80),
    wb: new Float32Array(80),
    pos,
    nrm: strip.concat(strip).flatMap(() => [0, 0, 1]),
  };
  const canvas = { rgb: new Float32Array(pos.length) };
  paintFolds(wool, relief, cells, canvas);
  assert.deepEqual(canvas.rgb.slice(0, 120), canvas.rgb.slice(120));
  const colours = new Set(strip.map((_, i) => canvas.rgb.slice(3 * i, 3 * i + 3).join(',')));
  assert.ok(colours.size > 1 && colours.size < strip.length / 2);
});
