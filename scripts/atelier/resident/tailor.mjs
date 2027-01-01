// Dress a settled, reduced coat before its body shapes are published.
// The same cloth supports a civilian cut and its buttoned service version.
import { readFileSync } from 'node:fs';
import sharp from 'sharp';
import { BufferGeometry, Float32BufferAttribute, SphereGeometry } from 'three';
import { io, primitive, rgb } from '../glb.mjs';
import { porteDyes, embroider, finishPorte } from './porte-tailor.mjs';
import { hoursDyes, courtWeave } from './hours-weave.mjs';
import { finishHours } from './hours-tailor.mjs';
import { finishWorks, worksDyes } from './works-tailor.mjs';
import { finishTerrace } from './terrace-tailor.mjs';
import { terraceDyes, terraceWeave, woven } from './terrace-weave.mjs';
import { canalDyes, canalWeave, finishCanal } from './canal-tailor.mjs';
import { roadDyes, roadWeave } from './road-weave.mjs';
import { finishRoad } from './road-tailor.mjs';
import { strandDyes, strandPrint } from './strand-print.mjs';
import { finishStrand } from './strand-tailor.mjs';
import { dressHand, addFold } from './strand-hand.mjs';

const folder = 'content/atelier/village';
const { cuts } = JSON.parse(readFileSync(folder + '/roster.json'));
const { sin, cos, PI, abs, max, min } = Math;
const turn = 2 * PI;
const lerp = (a, b, t) => a + (b - a) * t;
const limit = (x) => max(0, min(1, x));

// The first two swatches take a dye. Leather, linen, tarnished metal and
// the jet at the throat have their own stepped values, independent of it.
const colours = {
  panel: '#e1d5c4',
  facing: '#f5e6d2',
  brass: '#d6a658',
  gold: '#f9d48a',
  leather: '#573727',
  ink: '#28232a',
  linen: '#f1e5cb',
  jet: '#27525a',
};
async function swatches(name, pigments) {
  const paint = {
    hours: courtWeave,
    strait: embroider,
    terrace: terraceWeave,
    canal: canalWeave,
    road: roadWeave,
    strand: strandPrint,
  }[name];
  const paints = Object.keys(pigments);
  const w = 64,
    h = 64,
    pixels = Buffer.alloc(w * h * paints.length * 3);
  for (const [n, id] of paints.entries()) {
    const base = rgb(pigments[id]).map((c) => c * 255);
    for (let y = 0; y < h; y++)
      for (let x = 0; x < w; x++) {
        const wave =
          sin(0.18 * x + 0.25 * y) + 0.7 * sin(0.39 * x - 0.13 * y) + 0.42 * cos(0.42 * y + 0.09 * x);
        const metal = id === 'brass' || id === 'gold';
        let q =
          5 * Math.round(wave) + (metal ? (y < 18 ? 23 : y > 40 ? -35 : 0) : y < 3 ? 11 : y > 59 ? -21 : 0);
        if (id === 'panel') q += Math.round(1.2 * cos(0.41 * x + 0.07 * y)) * 4;
        // The Court paints the light into the weave at the same pitch as
        // the motif. A second fine wash here would break up those stitches.
        if (name === 'hours' && (id.endsWith('Band') || ['tablet', 'panel', 'facing'].includes(id))) q = 0;
        if (name === 'terrace' && woven(id)) q = 0;
        if (name === 'canal' && ['panel', 'legs', 'selvedge'].includes(id)) q = 0;
        if (
          name === 'road' &&
          (id.endsWith('Band') ||
            id.endsWith('Cloth') ||
            ['legs', 'panel', 'facing', 'fleece', 'iron', 'scales'].includes(id))
        )
          q = 0;
        if (name === 'strand' && (id.endsWith('Print') || ['legs', 'panel', 'facing'].includes(id))) q = 0;
        const swatch = paint ? paint(id, x, y, base) : base;
        pixels.set(
          swatch.map((c) => max(0, min(255, c + q))),
          ((n * h + y) * w + x) * 3,
        );
      }
  }
  await sharp(pixels, { raw: { width: w, height: h * paints.length, channels: 3 } })
    .png()
    .toFile(folder + '/' + name + '.png');
}

const sheet = () => ({
  indices: [],
  positions: [],
  normals: [],
  colors: [],
  uv: [],
  joints: [],
  weights: [],
});

// The turned cuffs are separate connected pieces of the sleeve. Transfer
// the actual pieces to the facing dye with their original bone weights.
function cuffs(part, out, paints) {
  const points = part.getAttribute('POSITION'),
    tri = part.getIndices().getArray();
  const parent = Array.from({ length: points.getCount() }, (_, i) => i);
  const root = (i) => (parent[i] === i ? i : (parent[i] = root(parent[i])));
  const seam = new Map();
  for (let i = 0; i < points.getCount(); i++) {
    const key = points
      .getElement(i, [])
      .map((x) => Math.round(x * 1000))
      .join();
    if (seam.has(key)) parent[i] = seam.get(key);
    else seam.set(key, i);
  }
  for (let i = 0; i < tri.length; i += 3)
    for (let j = 1; j <= 2; j++) parent[root(tri[i + j])] = root(tri[i]);
  const grouped = Object.values(
    Object.groupBy(
      parent.map((_, i) => i),
      root,
    ),
  );
  const marked = new Map();
  for (const group of grouped) {
    if (group.length < 75 || !group.every((i) => abs(points.getElement(i, [])[0]) > 0.27)) continue;
    for (const i of group) {
      const [x, y, z] = points.getElement(i, []);
      marked.set(i, out.positions.length / 3);
      out.positions.push(x, y, z);
      out.normals.push(...part.getAttribute('NORMAL').getElement(i, []));
      out.uv.push(limit(abs(x) * 4 - 1.08), (1.02 + 0.96 * limit((y - 0.8) * 3.5)) / paints.length);
      out.colors.push(1, 1, 1);
      out.joints.push(...part.getAttribute('JOINTS_0').getElement(i, []));
      out.weights.push(...part.getAttribute('WEIGHTS_0').getElement(i, []));
    }
  }
  const rest = [];
  for (const i of tri)
    if (marked.has(i)) out.indices.push(marked.get(i));
    else rest.push(i);
  part.getIndices().setArray(new tri.constructor(rest));
}

// The open town coat has a turned-back velvet lapel. Cover its light
// underside above the collar in the same wool as the service tunic.
function lining(part, out, neck) {
  const pos = part.getAttribute('POSITION');
  const tri = part.getIndices().getArray(),
    kept = [],
    bound = new Map();
  for (let j = 0; j < tri.length; j += 3) {
    const face = tri.subarray(j, j + 3);
    if (!face.every((i) => pos.getElement(i, [])[1] > neck - 0.085)) {
      kept.push(...face);
      continue;
    }
    for (const i of face) {
      const point = pos.getElement(i, []);
      if (!bound.has(i)) {
        bound.set(i, out.positions.length / 3);
        out.positions.push(...point);
        out.normals.push(...part.getAttribute('NORMAL').getElement(i, []));
        out.uv.push(0.5 + point[0] * 1.5, 0.04);
        out.colors.push(0.77, 0.77, 0.77);
        out.joints.push(...part.getAttribute('JOINTS_0').getElement(i, []));
        out.weights.push(...part.getAttribute('WEIGHTS_0').getElement(i, []));
      }
      out.indices.push(bound.get(i));
    }
  }
  part.getIndices().setArray(new tri.constructor(kept));
}
function tailor(doc, key, spec, paints, grip) {
  const mesh = doc.getRoot().listMeshes()[0],
    parts = mesh.listPrimitives();
  const cloth = { notions: sheet(), facing: sheet() };
  if (spec.uniform || spec.panel) cloth.panel = sheet();
  if (spec.boundLegs) cloth.legs = sheet();
  const female = spec.frame === 'f';
  // Work in millimetres in the garment's own rest pose. Sample the outer
  // layers of the chest and back, including raised lapels and pocket flaps.
  const chest = [];
  for (const part of parts.slice(0, 4)) {
    const get = (field, i) => part.getAttribute(field).getElement(i, []);
    const n = part.getAttribute('POSITION').getCount();
    for (let i = 0; i < n; i++) {
      const [x, y, z] = get('POSITION', i).map((v) => v * 1000);
      if (abs(x) > 225 || y < 740) continue;
      chest.push({ x, y, z, j: get('JOINTS_0', i), w: get('WEIGHTS_0', i) });
    }
  }
  const front = chest.filter((p) => p.z > 0),
    back = chest.filter((p) => p.z < 0);
  function surface(x, y, sign = 1) {
    let depth = 0;
    for (const p of sign > 0 ? front : back) {
      const d = (x - p.x) ** 2 + (y - p.y) ** 2;
      if (d < 10000) depth = max(depth, sign * p.z - 0.009 * d);
    }
    return sign * depth;
  }
  function anchor(x, y, z) {
    let point,
      dist = Infinity;
    for (const q of chest) {
      const d = (x - q.x) ** 2 + (y - q.y) ** 2 + (z - q.z) ** 2;
      if (d < dist) {
        dist = d;
        point = q;
      }
    }
    return point;
  }
  function add(id, geo, bind) {
    const out = cloth[id] ?? cloth.notions,
      a = geo.attributes,
      index = out.positions.length / 3;
    const tile = paints.indexOf(id);
    for (let i = 0; i < a.position.count; i++) {
      const x = a.position.getX(i),
        y = a.position.getY(i),
        z = a.position.getZ(i);
      const joint = typeof bind === 'function' ? bind(x, y, z) : (bind ?? anchor(x, y, z));
      out.positions.push(x / 1000, y / 1000, z / 1000);
      out.normals.push(a.normal.getX(i), a.normal.getY(i), a.normal.getZ(i));
      out.colors.push(1, 1, 1);
      out.uv.push(0.02 + 0.96 * a.uv.getX(i), (tile + 0.02 + 0.96 * a.uv.getY(i)) / paints.length);
      out.joints.push(...joint.j);
      out.weights.push(...joint.w);
    }
    for (const i of geo.index.array) out.indices.push(index + i);
  }
  function patch(id, n, m, fn, flip = false, bind) {
    const p = [],
      uv = [],
      indices = [];
    for (let j = 0; j <= m; j++)
      for (let i = 0; i <= n; i++) {
        const u = i / n,
          v = j / m;
        p.push(...fn(u, v));
        uv.push(u, v);
        if (i === n || j === m) continue;
        const a = j * (n + 1) + i,
          b = a + n + 1;
        indices.push(...(flip ? [a, b, a + 1, a + 1, b, b + 1] : [a, a + 1, b, b, a + 1, b + 1]));
      }
    const g = new BufferGeometry();
    g.setAttribute('position', new Float32BufferAttribute(p, 3));
    g.setAttribute('uv', new Float32BufferAttribute(uv, 2));
    g.setIndex(indices);
    g.computeVertexNormals();
    add(id, g, bind);
  }
  function oval(id, x, y, z, rx, ry = rx, rz = 4, bind) {
    const g = new SphereGeometry(1, 12, 6);
    g.scale(rx, ry, rz);
    g.translate(x, y, z);
    add(id, g, bind ?? anchor(x, y, z));
  }
  function button(x, y, z, r = 8) {
    oval('ink', x, y, z, r + 1, r + 1, 3);
    oval('brass', x, y, z + 2, r, r, 5);
    oval('gold', x - 1, y + 2, z + 6, r * 0.58, r * 0.4, 2);
  }
  // The shoulder straps turn over the upper seam and down the back.
  function shoulderHeight(x, z) {
    let high = 0;
    for (const p of chest) high = max(high, p.y - 0.027 * ((x - p.x) ** 2 + (z - p.z) ** 2));
    return high;
  }
  function shoulder(side, issued) {
    const edge = female ? 164 : 188,
      inside = female ? 77 : 88;
    const top = shoulderHeight;
    const panel = (id, width, lift) =>
      patch(
        id,
        11,
        6,
        (u, v) => {
          const x = side * lerp(inside, edge, u),
            z = (0.5 - v) * width + 4;
          return [x, top(x, z) + lift, z];
        },
        side < 0,
      );
    // A padded edge sits down against the coat on either side.
    for (const sign of [-1, 1])
      patch(
        'panel',
        11,
        3,
        (u, v) => {
          const x = side * lerp(inside, edge, u),
            z = 4 + sign * 25;
          return [x, top(x, z) + 1 - 14 * v, z];
        },
        side === sign,
      );
    panel('brass', 52, 1);
    panel('facing', 43, 3);
    if (issued) {
      const x = side * (edge - 7);
      for (let j = -3; j <= 3; j++) oval('brass', x, top(x, j * 8) - 10, j * 8, 7, 17, 5);
    }
  }
  // A ribbon follows the outside of the assembled coat rather than a
  // straight chord across its folds. 'face' can be the buttoned bib.
  function tape(id, from, to, width, lift, face = surface, bow = 0) {
    const [x, y] = from,
      dx = to[0] - x,
      dy = to[1] - y;
    const length = Math.hypot(dx, dy);
    patch(id, max(6, Math.ceil(length / 11)), 4, (u, v) => {
      const w = (v - 0.5) * width,
        a = x + u * dx - (w * dy) / length,
        b = y + u * dy + (w * dx) / length - bow * 4 * u * (1 - u);
      return [a, b, face(a, b) + lift + 1.8 * sin(PI * v)];
    });
  }
  const throat = female ? 1328 : 1435;
  function cravat() {
    const y = throat - (key === 'mantle' ? 10 : 0);
    const wide = ['greatcoat', 'formal', 'mantle'].includes(key);
    for (const side of [-1, 1]) {
      patch(
        'linen',
        5,
        8,
        (u, v) => {
          const x = side * (u * (29 + 21 * v) + 16 + 8 * v);
          const h = y + 47 * v - 32 * (1 - v) + 14 * u;
          return [x, h, surface(x, h) + 10 + 7 * (1 - u)];
        },
        side < 0,
      );
      if (wide || female)
        patch(
          'facing',
          7,
          6,
          (u, v) => {
            const x = side * (4 + u * (wide ? 66 : 44)),
              h = y + (v - 0.5) * (18 + 25 * u) + 4 * sin(PI * u);
            return [x, h, surface(x, h) + 28 + sin(u * PI) * 11 + 5 * cos(v * turn)];
          },
          side < 0,
        );
      if (female) tape('facing', [side * 3, y], [side * 25, y - (key === 'habit' ? 82 : 63)], 19, 18);
    }
    if (!female && !wide) {
      patch(
        'facing',
        6,
        11,
        (u, v) => {
          const x = (u - 0.5) * (24 + 22 * v),
            h = y - 7 - 152 * v - 17 * v ** 9 * (1 - abs(u * 2 - 1));
          return [x, h, surface(x, h) + 12 + 5 * sin(PI * u)];
        },
        true,
      );
      button(0, y - 70, surface(0, y - 70) + 18, 5);
    }
    oval('facing', 0, y, surface(0, y) + 32, 18, 14, 12);
    if (female) {
      button(0, y, surface(0, y) + 42, 12);
      oval('jet', 0, y, surface(0, y) + 48, 7, 9, 3);
    }
  }
  function civilian() {
    cravat();
    if (female && key !== 'mantle') {
      for (let i = 0; i < 5; i++) {
        const y = throat - 102 - 39 * i;
        button(0, y, surface(0, y) + 4, 5);
      }
    }
    if (['merchant', 'formal', 'greatcoat'].includes(key)) {
      // A watch guard hanging from a button to the left pocket.
      const y = key === 'greatcoat' ? 1132 : 1158;
      tape('brass', [3, y], [118, y - 16], 5, 12, surface, 43);
      button(0, y, surface(0, y) + 10);
      button(118, y - 16, surface(118, y - 16) + 10, 5);
    }
    if (key === 'reefer' || key === 'warden') {
      const y = 1300;
      tape('ink', [-151, y], [-80, y], 26, 6);
      tape('brass', [-149, y], [-82, y], 18, 10);
      tape('ink', [-140, y], [-91, y], 7, 15);
    }
  }
  function service() {
    const staff = key === 'staff',
      rifle = key === 'rifles',
      line = key === 'line';
    const waist = female ? 1032 : 1080,
      base = female ? 943 : 876,
      top = throat + 26;
    // Button the open coat with a slightly bowed plastron. Overlap the
    // lapels, taper above the chest and leave the legs free below the belt.
    const width = (y) => (female ? 121 : 140) - limit((y - throat + 105) / 128) * 44;
    function face(x, y) {
      const edge = width(y),
        t = x / edge;
      const body = surface(x, y);
      if (abs(t) > 1 || y < base || y > top) return body;
      const raised = lerp(surface(-edge, y), surface(edge, y), (t + 1) / 2) + 26 * (1 - t * t);
      return max(body + 2, raised) + 4;
    }
    patch('panel', 22, 34, (u, v) => {
      const y = lerp(base, top, v),
        x = (u * 2 - 1) * width(y);
      return [x, y, face(x, y)];
    });
    for (const side of [-1, 1]) {
      patch(
        'panel',
        3,
        34,
        (u, v) => {
          const y = lerp(base, top, v),
            x = side * width(y);
          return [x + side * 7 * u, y, face(x, y) - 24 * u];
        },
        side < 0,
      );
    }
    patch('panel', 22, 3, (u, v) => {
      const x = (u * 2 - 1) * width(top);
      return [x, top + 2 * v, face(x, top) - v * 41];
    });
    const lapel = staff ? 59 : 0;
    tape('facing', [lapel, base + 2], [lapel, top - 2], staff ? 11 : 7, 3, face);
    for (const side of [-1, 1]) {
      shoulder(side, staff);
      const x = side * 76;
      tape('facing', [side * 3, throat - 1], [x, throat + 13], 38, 10, face);
      tape('brass', [side * 3, throat - 20], [x, throat - 6], 4, 17, face);
      button(x * 0.78, throat + 2, face(x * 0.78, throat + 2) + 17, 5);
    }
    for (let i = 0; i < 6; i++) {
      const y = lerp(throat - 54, waist + 48, i / 5);
      if (rifle) {
        const width = 100 - i * 6;
        tape('ink', [-width, y], [width, y], 12, 5, face, 10);
        tape('brass', [-width, y], [width, y], 4, 8, face, 10);
        for (const x of [-width, width]) button(x, y, face(x, y) + 10, 6);
      }
      for (const x of staff ? [-49, 49] : [0]) button(x, y, face(x, y) + 7, staff ? 10 : 8);
    }
    if (line || rifle || female) {
      const id = line ? 'linen' : 'leather',
        w = line ? 54 : 44;
      // Run each side of the crossbelt to the shoulder. Turn it over
      // under the board and let both ends tuck into the waist strap.
      const strap = (back, id, shift, span, lift) => {
        const side = back ? -1 : 1;
        patch(
          id,
          5,
          35,
          (u, v) => {
            const t = limit(v / 0.83),
              up = (limit((v - 0.83) / 0.17) * PI) / 2;
            const x = lerp(136, -123, t) + (shift + (u - 0.5) * span) * (1.22 - 0.22 * t);
            const h = lerp(waist + 7, throat - 4, t);
            const y = up ? lerp(h, shoulderHeight(x, 0) - 2, sin(up)) : h;
            const depth = back ? surface(x, h, -1) : face(x, h);
            // Clear the fastenings down the centre, then flatten at each end.
            const rise = back ? 0 : 10 * sin(PI * t);
            return [x, y, (depth + side * (lift + rise + 2 * sin(PI * u))) * cos(up)];
          },
          back,
        );
      };
      for (const back of [false, true]) {
        strap(back, id, 0, w, 9);
        if (!line) strap(back, 'brass', -w * 0.38, 3, 13);
      }
      const y = lerp(throat - 4, waist + 7, 0.32),
        x = -40;
      button(x, y, face(x, y) + 22, 15);
    }
    // Two halves meet at the brass clasp and return around the waist.
    const belt = staff ? 'facing' : line ? 'linen' : 'ink';
    const beltLine = Array.from({ length: 61 }, (_, i) => {
      const x = -150 + 5 * i;
      return [x, face(x, waist)];
    });
    const girth = (a, y) => {
      const sx = sin(a),
        sz = cos(a);
      let r = 0;
      for (const p of chest) {
        if (abs(p.x) > 200 || abs(p.y - y) > 50) continue;
        r = max(r, sx * p.x + sz * p.z - 0.013 * ((p.z * sx - p.x * sz) ** 2 + (p.y - y) ** 2));
      }
      for (const [x, z] of beltLine) r = max(r, sx * x + sz * z - 0.011 * (x * sz - z * sx) ** 2);
      if (!staff) r += 12 * limit(sz * 3) * limit(1 - abs(sx - 0.67));
      return [(r + 6) * sx, y, (r + 6) * sz];
    };
    const band = (id, lo, hi, rise) =>
      patch(id, 60, 5, (u, v) => {
        const a = turn * u,
          [x, y, z] = girth(a, waist + lerp(lo, hi, v));
        return [x + rise * sin(a), y, z + rise * cos(a)];
      });
    band(belt, -31, 31, 0);
    for (const y of [-31, 27]) band(staff ? 'gold' : 'leather', y, y + 4, 2);
    for (const side of [-1, 1])
      patch(
        belt,
        60,
        2,
        (u, v) => {
          const a = turn * u,
            [x, y, z] = girth(a, waist + side * 31);
          return [x - 18 * v * sin(a), y, z - 18 * v * cos(a)];
        },
        side < 0,
      );
    const z = girth(0, waist)[2];
    oval('brass', 0, waist, z + 4, 35, 27, 8);
    oval('ink', 0, waist, z + 11, 23, 18, 3);
    button(0, waist, z + 14, 12);
    if (staff || female)
      for (const x of [69, 85, 101]) {
        const y = throat - 104;
        tape(x === 85 ? 'linen' : 'facing', [x, y], [x, y + 33], 14, 10, face);
        button(x, y - 6, face(x, y - 6) + 13, 8);
      }
  }
  if (spec.uniform || ['register', 'terrace', 'canal', 'road', 'strand'].includes(spec.trims)) {
    cuffs(parts[1], cloth.facing, paints);
    lining(parts[0], cloth.panel, throat / 1000);
  }
  const finish = {
    hours: finishHours,
    strait: finishPorte,
    register: finishWorks,
    terrace: finishTerrace,
    canal: finishCanal,
    road: finishRoad,
    strand: finishStrand,
  }[spec.trims];
  if (finish) {
    finish(key, {
      doc,
      grip,
      anchor,
      female,
      boundLegs: spec.boundLegs,
      uniform: spec.uniform,
      parts,
      notions: cloth.notions,
      paints,
      throat,
      chest,
      surface,
      shoulderHeight,
      patch,
      oval,
      tape,
      button,
    });
  } else if (spec.uniform) service();
  else civilian();
  for (const [name, values] of Object.entries(cloth)) {
    if (name === 'legs') {
      // Keep the five original paint slots and replace only the cut
      // below the waist. The shoes are sewn into the details piece.
      const legs = parts[3];
      legs.getIndices().setArray(new Uint16Array(values.indices));
      for (const [slot, data] of Object.entries({
        POSITION: values.positions,
        NORMAL: values.normals,
        TEXCOORD_0: values.uv,
        JOINTS_0: values.joints,
        WEIGHTS_0: values.weights,
      })) {
        legs
          .getAttribute(slot)
          .setArray(slot === 'JOINTS_0' ? new Uint16Array(data) : new Float32Array(data));
      }
      continue;
    }
    const mat = doc.createMaterial(name).setDoubleSided(true).setRoughnessFactor(0.82);
    primitive(doc, mesh, mat, values);
    if (values.rigidDial) mesh.listPrimitives().at(-1).setExtras({ rigidDial: values.rigidDial });
    if (values.held) mesh.listPrimitives().at(-1).setExtras({ held: values.held });
  }
  if (cloth.notions.fold) addFold(doc, mesh, cloth.notions.fold);
}
const charts = {
  trims: colours,
  strait: { ...colours, ...porteDyes },
  hours: { ...colours, ...hoursDyes },
  register: { ...colours, ...worksDyes },
  terrace: { ...colours, ...terraceDyes },
  canal: { ...colours, ...canalDyes },
  road: { ...colours, ...roadDyes },
  strand: { ...colours, ...strandDyes },
};
const painted = new Set();
for (const [key, spec] of Object.entries(cuts)) {
  if (
    !spec.pattern ||
    (process.argv.length > 2 &&
      !process.argv.slice(2).some((k) => k === key || k === spec.pattern || k === spec.trims))
  )
    continue;
  const chart = spec.trims ?? 'trims';
  if (!painted.has(chart)) {
    await swatches(chart, charts[chart]);
    painted.add(chart);
  }
  const doc = await io.read('local/resident/village/' + spec.pattern + '/plain.glb');
  const grip = key === 'parasol' || key === 'rose-fan' ? await dressHand(doc, key) : null;
  tailor(doc, key, spec, Object.keys(charts[chart]), grip);
  await io.write(folder + '/' + key + '.glb', doc);
}
