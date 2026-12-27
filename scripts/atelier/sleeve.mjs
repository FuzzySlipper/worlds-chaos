// One cut of wool for either arm. All measurements are centimetres from
// the heel of the glove towards the elbow. The shirt and braid share the
// cuff edge, so turning the wrist cannot expose gaps between stacked bands.
import { add, mul, unit, cross } from './workshop.mjs';

// The gauntlet stays fitted to the grip while the sleeve bends.
export function rightSleeve(tools, rig, wrist, axis, across, hem) {
  armSleeve(tools, rig, wrist, axis, across, hem, 'Shooting');
}

export function armSleeve(tools, rig, wrist, axis, across, hem, name, parent = 0) {
  const elbow = add(wrist, mul(axis, 23.6));
  const forearm = rig.pivot(name + ' forearm', elbow, parent);
  const upper = rig.pivot(name + ' upper sleeve', elbow, parent);
  const crease = rig.pivot(name + ' elbow fold', elbow, parent);
  sleeve(tools, wrist, axis, across, hem, (i, d) => {
    const u = Math.min(1, Math.abs(d - 23.6) / 8.5);
    rig.weights[i] = [crease, d < 23.6 ? forearm : upper, u * (2 - u)];
  });
}

export function sleeve(tools, wrist, direction, across, hem, skin) {
  const { vert, rings, plate, rod } = tools;
  const axis = unit(direction);
  const v = unit(cross(axis, across)),
    u = cross(v, axis);
  const point = (d, x, y) => add(wrist, add(mul(axis, d), add(mul(u, x), mul(v, y))));
  let previous, finish;
  const count = 20;
  // The two radii describe the broad and flat planes of a wrist. Bias
  // tilts the fold. Tuck controls its depth on the inside of the arm.
  function row(material, d, width, depth, bias = 0, tuck = 0) {
    const ring = [];
    for (let i = 0; i < count; i++) {
      const a = (-2 * Math.PI * i) / count;
      const x = Math.cos(a),
        y = Math.sin(a);
      const side = -Math.cos(a - 0.25);
      const fold = tuck * (0.5 + 0.5 * side);
      const id = vert(point(d + bias * Math.sin(a + 0.32), x * (width + fold), y * (depth + fold)));
      if (skin) skin(id, d);
      ring.push(id);
    }
    if (previous) rings([previous, ring], finish, 0, false);
    else plate(ring, material);
    previous = ring;
    finish = material;
  }
  // The leather lies close at the wrist. One stitched keeper sits just
  // above the linen and moves with the cuff.
  row('leather', -1.4, 2.86, 2.62);
  row('leather', 0, 2.99, 2.71);
  row('leather', hem - 1.6, 3.13, 2.79);
  row('seam', hem - 1.45, 3.17, 2.84);
  row('seam', hem - 1.37, 3.29, 2.94);
  row('seam', hem - 0.48, 3.29, 2.94);
  row('leather', hem - 0.4, 3.19, 2.84);
  row('ivory', hem - 0.18, 3.23, 2.91);
  row('ivory', hem - 0.13, 3.42, 3.01);
  row('cloth', hem + 0.16, 3.46, 3.04);
  row('cloth', hem + 0.2, 3.73, 3.32);
  row('cloth', hem + 0.33, 3.78, 3.35);
  row('red', hem + 0.92, 3.79, 3.36);
  row('gold', hem + 1.3, 3.8, 3.37);
  row('cloth', hem + 1.42, 3.81, 3.38);
  // Leave a clean line from the cuff up the outside of the forearm.
  // Only the cloth on the inside gathers into short, shallow creases.
  row('cloth', hem + 4.3, 3.96, 3.51, 0.13);
  row('cloth', hem + 4.52, 3.94, 3.5, 0.13, -0.08);
  row('cloth', hem + 5.95, 4.06, 3.6, 1.3, 0.19);
  row('cloth', hem + 6.43, 4.09, 3.64, 1.48, -0.28);
  row('cloth', hem + 7.23, 4.14, 3.68, 1.39, 0.175);
  row('cloth', hem + 9.8, 4.35, 3.86, -0.63);
  row('cloth', hem + 11.48, 4.49, 3.99, -1.78, 0.2);
  row('cloth', hem + 12.08, 4.53, 4.07, -1.95, -0.22);
  row('cloth', hem + 12.98, 4.62, 4.18, -1.92, 0.12);
  row('cloth', hem + 16.2, 4.85, 4.32);
  if (skin) {
    // Small, staggered compression folds, then a hollow at the elbow.
    // Continue far enough up the arm to cover the edge of a wide view.
    row('cloth', 18.8, 4.99, 4.48, 0.13, 0.05);
    row('cloth', 20.2, 4.99, 4.5, 0.93, 0.29);
    row('cloth', 20.75, 4.92, 4.44, 1.07, -0.21);
    row('cloth', 21.38, 4.98, 4.51, 1.04, 0.23);
    row('cloth', 23.1, 4.91, 4.45, -0.34, -0.28);
    row('cloth', 24.05, 4.93, 4.43, -0.75, 0.26);
    row('cloth', 24.7, 4.8, 4.36, -0.81, -0.09);
    row('cloth', 26.03, 5.12, 4.59, -0.27, 0.21);
    row('cloth', 28.55, 5.24, 4.68, 0.6);
    row('cloth', 33, 5.41, 4.9);
    row('cloth', 42, 5.68, 5.23);
    row('cloth', 56, 6.26, 5.84);
  } else {
    row('cloth', hem + 20.5, 5.09, 4.54);
    row('cloth', hem + 25, 5.18, 4.68);
    row('cloth', hem + 32, 5.29, 4.84);
  }
  plate(previous.reverse(), finish);

  const strap = (a, d, rise) => point(hem + d, (3.29 + rise) * Math.cos(a), (2.94 + rise) * Math.sin(a));
  const start = tools.pts.length;
  for (let i = 0; i < 30; i++) {
    const a = (i * Math.PI) / 15;
    rod(strap(a, -0.7, 0), strap(a + 0.093, -0.7, 0), 0.046, 'wood', 5, 0.32);
  }
  const stud = (h) => strap(Math.PI, -0.94, h);
  rod(stud(-0.1), stud(0.12), 0.325, 'bronze', 10);
  rod(stud(0.1), stud(0.175), 0.209, 'gold', 9, 0.24);
  if (skin) for (let i = start; i < tools.pts.length; i++) skin(i, hem - 0.94);

  // A close-set pair of flat buttons on the outside of the coat cuff.
  const a = Math.PI * 1.2;
  for (const d of [2.26, 3.54]) {
    const at = (h) => point(hem + d, (3.73 + 0.053 * d + h) * Math.cos(a), (3.31 + 0.047 * d + h) * Math.sin(a));
    const first = tools.pts.length;
    rod(at(-0.09), at(0.07), 0.345, 'bronze', 10);
    rod(at(0.06), at(0.126), 0.256, 'gold', 10);
    if (skin) for (let i = first; i < tools.pts.length; i++) skin(i, hem + d);
  }
}
