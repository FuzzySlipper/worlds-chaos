// Fit one continuous skin over pads and tapered finger bones. The distance
// field only exists at the workbench. The game gets a weighted triangle mesh.
import { MarchingCubes } from 'three/examples/jsm/objects/MarchingCubes.js';
import { add, mul, unit } from './workshop.mjs';

const clamp = (v) => Math.min(1, Math.max(0, v));
function blend(a, b, k) {
  const t = clamp(0.5 + (0.5 * (b - a)) / k);
  return b + (a - b) * t - k * t * (1 - t);
}

// Each digit carries one or more flexion centres along its centreline.
// As the pad fades into the palm its weights fade to the palm as well.
export function leather(tools, rig, centre, palm, pads, digits, span = 15.6) {
  function sample([x, y, z], skin = false) {
    let pad = 20;
    for (const [a, b, c, rx, ry, rz] of pads) {
      const d = (Math.sqrt(((x - a) / rx) ** 2 + ((y - b) / ry) ** 2 + ((z - c) / rz) ** 2) - 1) * Math.min(rx, ry, rz);
      pad = blend(pad, d, 0.78);
    }
    let closest = 20,
      finger,
      where;
    for (const digit of digits) {
      const { path, radii } = digit;
      for (let i = 1; i < path.length; i++) {
        const [ax, ay, az] = path[i - 1],
          [bx, by, bz] = path[i];
        const dx = bx - ax,
          dy = by - ay,
          dz = bz - az;
        const t = clamp(((x - ax) * dx + (y - ay) * dy + (z - az) * dz) / (dx * dx + dy * dy + dz * dz));
        const d =
          Math.sqrt((x - ax - t * dx) ** 2 + (y - ay - t * dy) ** 2 + (z - az - t * dz) ** 2) -
          radii[i - 1] * (1 - t) -
          radii[i] * t;
        if (d < closest) {
          closest = d;
          finger = digit;
          where = i - 1 + t;
        }
      }
    }
    if (!skin) return blend(pad, closest, 1.23);
    if (pad + 1.32 < closest || !finger.joints) return [palm];
    // Keep the webbing nearly stationary while the proximal joint turns.
    let joint = palm;
    for (const [next, along] of finger.joints) {
      const t = clamp(0.5 + (where - along) * 0.91);
      const w = t * t * (3 - 2 * t);
      if (joint === palm) {
        const web = clamp(0.5 + (pad - closest) * 0.38);
        if (w * web < 1) return [joint, next, w * web];
      } else if (w < 1) return [joint, next, w];
      joint = next;
    }
    return [joint];
  }

  const n = Math.ceil(span / 0.325);
  const mesh = new MarchingCubes(n, undefined, false, false, 32000);
  mesh.isolation = 0;
  for (let z = 0, i = 0; z < n; z++)
    for (let y = 0; y < n; y++)
      for (let x = 0; x < n; x++, i++)
        mesh.field[i] = -sample(add(centre, mul([x - n / 2, y - n / 2, z - n / 2], span / n)));
  mesh.update();
  const tri = [];
  for (let i = 0; i < mesh.count * 3; i += 3) {
    const p = add(centre, mul(mesh.positionArray.subarray(i, i + 3), span / 2));
    const id = tools.vert(p, unit(mesh.normalArray.subarray(i, i + 3)));
    rig.weights[id] = sample(p, true);
    tri.push(id);
    if (tri.length === 3) {
      tools.plate(tri, 'leather');
      tri.length = 0;
    }
  }
  mesh.geometry.dispose();
  // Expose the same surface to the tailor for laying raised seams.
  return sample;
}
