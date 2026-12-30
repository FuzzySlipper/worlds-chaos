const { min, max } = Math;
const turn = Math.PI * 2;
const mix = (a, b, t) => a + (b - a) * t;
// Clip the narrow woven ribbon to the actual pleats. Carry the joint
// weights through each intersection so it stays sewn down during a step.
export function skirtBraid(part, out, paints, id, level, width) {
  const low = (level - width / 2) / 1000,
    high = low + width / 1000;
  clothBand(
    part,
    out,
    paints,
    id,
    low,
    high,
    (p) => ({
      u: 8 * (0.5 + Math.atan2(p[0], p[2] - 0.07) / turn),
      v: (p[1] - low) / (high - low),
    }),
    true,
  );
}
// A single piece of trim can end partway around a sleeve. On a
// skirt the same projection repeats eight times across the back seam.
export function clothBand(part, out, paints, id, low, high, project, repeat = false) {
  const attr = (name, i) => part.getAttribute(name).getElement(i, []);
  const positions = part.getAttribute('POSITION');
  const indices = part.getIndices().getArray(),
    tile = paints.indexOf(id);
  const vertex = (i) => {
    const p = positions.getElement(i, []),
      joint = attr('JOINTS_0', i),
      w = attr('WEIGHTS_0', i);
    const bones = {};
    for (let j = 0; j < 4; j++) if (w[j]) bones[joint[j]] = w[j];
    return {
      p,
      n: attr('NORMAL', i),
      bones,
      ...project(p),
    };
  };
  function along(a, b, t) {
    const bones = {};
    for (const j of [...Object.keys(a.bones), ...Object.keys(b.bones)])
      bones[j] = mix(a.bones[j] ?? 0, b.bones[j] ?? 0, t);
    const between = (p, q) => p.map((x, k) => mix(x, q[k], t));
    return { p: between(a.p, b.p), n: between(a.n, b.n), bones, u: mix(a.u, b.u, t), v: mix(a.v, b.v, t) };
  }
  function trim(polygon, axis, edge, sign) {
    const result = [];
    let last = polygon.at(-1);
    for (const point of polygon) {
      const a = sign * (last[axis] - edge),
        b = sign * (point[axis] - edge);
      if (a * b < 0) result.push(along(last, point, a / (a - b)));
      if (b >= 0) result.push(point);
      last = point;
    }
    return result;
  }
  function emit(polygon, offset) {
    const first = out.positions.length / 3;
    for (const { p, n, bones, u, v } of polygon) {
      const weights = Object.entries(bones)
        .sort((a, b) => b[1] - a[1])
        .slice(0, 4);
      const sum = weights.reduce((s, b) => s + b[1], 0);
      while (weights.length < 4) weights.push([0, 0]);
      const scale = 1 / (Math.hypot(...n) || 1);
      for (let j = 0; j < 3; j++) {
        out.positions.push(p[j] + 0.0035 * n[j] * scale);
        out.normals.push(n[j] * scale);
      }
      out.uv.push(0.01 + 0.98 * (u - offset), (tile + 0.02 + 0.96 * v) / paints.length);
      out.colors.push(1, 1, 1);
      for (const [joint, w] of weights) {
        out.joints.push(Number(joint));
        out.weights.push(w / sum);
      }
    }
    for (let j = 2; j < polygon.length; j++) out.indices.push(first, first + j - 1, first + j);
  }
  for (let j = 0; j < indices.length; j += 3) {
    const ids = [indices[j], indices[j + 1], indices[j + 2]];
    if (
      ids.every((i) => positions.getElement(i, [])[1] < low) ||
      ids.every((i) => positions.getElement(i, [])[1] > high)
    )
      continue;
    const tri = ids.map(vertex);
    if (!repeat && tri.some((p) => p.inside)) continue;
    if (repeat && tri.some((p) => p.u < 2) && tri.some((p) => p.u > 6))
      for (const point of tri) if (point.u < 2) point.u += 8;
    const strip = trim(trim(tri, 'v', 0, 1), 'v', 1, -1);
    if (strip.length < 3) continue;
    if (!repeat) {
      emit(trim(trim(strip, 'u', 0, 1), 'u', 1, -1), 0);
      continue;
    }
    for (let i = Math.floor(min(...strip.map((p) => p.u))); i < max(...strip.map((p) => p.u)); i++) {
      emit(trim(trim(strip, 'u', i, 1), 'u', i + 1, -1), i);
    }
  }
}
