// The thread, turned skins and narrow patterned bands of the ferry quarter.
// Each motif is read from a 64-square swatch at the same sampling as the coat.
export const porteDyes = {
  sable: '#493531',
  lamb: '#b89e7e',
  seal: '#842e2d',
  enamel: '#255152',
  weave: '#802f31',
  strait: '#295056',
  smoke: '#393339',
  snow: '#d8c5a3',
};
const { PI, sin, cos, abs, min, max } = Math;
const turn = 2 * PI;
const mix = (a, b, v) => a + (b - a) * v;
const clamp = (x) => max(0, min(1, x));
export function embroider(id, x, y, base) {
  if (id === 'lamb' || id === 'sable' || id === 'smoke' || id === 'snow') {
    const tooth = Math.floor(3 * sin(y * 0.26 + x * 0.2) + 0.4 * x);
    const pile = 6 * Math.round(1.6 * sin(1.7 * x + 0.38 * y + tooth) + 0.8 * cos(2.15 * x - 0.5 * y));
    return base.map((c) => c + pile);
  }
  if (id !== 'weave' && id !== 'strait') return base;
  const d = abs((x % 16) - 8) * 3 + abs(y - 32);
  if (y === 9 || y === 53 || d < 6) return [235, 200, 132];
  if ((y > 3 && y < 7) || (y > 56 && y < 60) || (d > 17 && d < 22)) return [196, 140, 66];
  if (d >= 6 && d < 14) return id === 'weave' ? [48, 69, 63] : [117, 42, 44];
  return base;
}

// Clip the narrow woven ribbon to the actual pleats. Carry the joint
// weights through each intersection so it stays sewn down during a step.
function skirtBraid(part, out, paints, id, level, width) {
  const attr = (name, i) => part.getAttribute(name).getElement(i, []);
  const positions = part.getAttribute('POSITION');
  const low = (level - width / 2) / 1000,
    high = low + width / 1000;
  const indices = part.getIndices().getArray(),
    tile = paints.indexOf(id);
  const center = 0.07;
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
      u: 8 * (0.5 + Math.atan2(p[0], p[2] - center) / turn),
      v: (p[1] - low) / (high - low),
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
    if (tri.some((p) => p.u < 2) && tri.some((p) => p.u > 6))
      for (const point of tri) if (point.u < 2) point.u += 8;
    const strip = trim(trim(tri, 'v', 0, 1), 'v', 1, -1);
    if (strip.length < 3) continue;
    for (let i = Math.floor(min(...strip.map((p) => p.u))); i < max(...strip.map((p) => p.u)); i++) {
      emit(trim(trim(strip, 'u', i, 1), 'u', i + 1, -1), i);
    }
  }
}

export function finishPorte(
  key,
  {
    female,
    uniform,
    parts,
    notions,
    paints,
    throat,
    chest,
    surface,
    shoulderHeight,
    patch,
    oval,
    tape,
    button,
  },
) {
  const admiral = key === 'admiral',
    watch = key === 'sentinel',
    horse = key === 'outrider',
    lamp = key === 'lantern';
  const velvet = key === 'silkhouse' || key === 'saloon';
  const waist = female ? 1010 : 1064;
  // A padded collar rolls over both shoulders. Bring the ends together
  // under the jaw and carry the gathered back above the coat's own collar.
  function collar(fabric, width, rise, drop, opening = 0) {
    const centre = (a) => {
      const f = cos(a),
        side = sin(a);
      const x = (female ? 99 : 111) * side;
      const z = 8 + (f > 0 ? 103 : 101) * f;
      const front = max(0, f);
      const y = mix(shoulderHeight(x, z * 0.63) + rise * 0.26, throat - drop, front ** 1.25);
      return [x, y, mix(z, surface(x, y) + 9, front ** 2)];
    };
    patch(fabric, 56, 12, (u, v) => {
      const a = mix(opening, turn - opening, u),
        b = v * turn;
      const [x, y, z] = centre(a);
      const lump =
        fabric === 'facing'
          ? 0.91 + 0.09 * cos(4 * b + 0.8 * sin(3 * a))
          : 0.95 + 0.073 * cos(17 * a + 1.6 * b) + 0.056 * sin(22 * a - 2 * b);
      const fold = width * (0.8 + 0.2 * cos(a) ** 2) * cos(b) * lump;
      return [x + sin(a) * fold, y + rise * sin(b) * lump, z + cos(a) * fold];
    });
    if (opening > 0)
      for (const a of [opening, turn - opening]) {
        const [x, y, z] = centre(a);
        oval(fabric, x, y, z, width * 0.75, rise * 0.96, width * 0.9);
      }
  }
  function diamond(x, y, z, r, stone = 'seal') {
    // The long brass lozenge of the customs pediment, repeated at the throat.
    for (const [material, size, lift] of [
      ['ink', 1, 0],
      ['brass', 0.9, 2],
      [stone, 0.61, 4],
    ]) {
      patch(material, 4, 4, (u, v) => [
        x + (u - v) * r * size,
        y + (u + v - 1) * r * 1.24 * size,
        z + lift + 3 * sin(u * PI) * sin(v * PI),
      ]);
    }
    oval('gold', x, y, z + 9, r * 0.1, r * 0.33, 3);
  }
  function frontPanel(base, extent) {
    const side = (y) => extent - 43 * clamp((y - throat + 116) / 128);
    const top = throat + 14;
    function depth(x, y) {
      const w = side(y),
        v = (1 + x / w) * 0.5;
      const d = surface(x, y);
      if (v < 0 || v > 1 || y < base || y > top) return d;
      return 5 + max(d + 2, mix(surface(-w, y), surface(w, y), v) + 98 * v * (1 - v));
    }
    patch('panel', 20, 30, (u, v) => {
      const y = mix(base, top, v),
        x = side(y) * (2 * u - 1);
      return [x, y, depth(x, y)];
    });
    for (const sign of [-1, 1])
      patch(
        'panel',
        3,
        30,
        (u, v) => {
          const y = mix(base, top, v),
            x = side(y) * sign;
          return [x + 10 * u * sign, y, depth(x, y) - 24 * u];
        },
        sign < 0,
      );
    return depth;
  }
  // Fit the sash to the outside of both coat panels as well as the
  // shirt in the opening. Its ends overlap towards the left hip.
  function sash(fabric, depth = surface, breadth = 84, end = false) {
    const contour = Array.from({ length: 65 }, (_, i) => {
      const a = (turn * i) / 64,
        dx = sin(a),
        dz = cos(a);
      const y = waist - 12 * sin(a + 0.2);
      let r = 0;
      for (const p of chest) {
        if (abs(p.x) > 205 || abs(y - p.y) > 58) continue;
        r = max(r, dx * p.x + dz * p.z - 0.012 * ((p.y - y) ** 2 + (p.z * dx - p.x * dz) ** 2));
      }
      if (dz > 0)
        for (let x = -155; x <= 155; x += 10) {
          const z = depth(x, y);
          r = max(r, dx * x + dz * z - 0.011 * (z * dx - x * dz) ** 2);
        }
      return { dx, dz, y, r: r + 11 };
    });
    function band(name, lo, hi, extra, rows = 3) {
      for (let i = 0; i < 64; i += 16)
        patch(name, 16, rows, (u, v) => {
          const p = contour[i + Math.round(u * 16)];
          const w = mix(lo, hi, v),
            a = (u + i / 16) * PI * 0.5;
          const radius = p.r + extra + 2 * sin(w * 18 + a) + 3 * abs(w) + 4 * max(0, -p.dz);
          return [p.dx * radius, p.y + w * breadth, p.dz * radius];
        });
    }
    band(fabric, -0.5, 0.5, 0, 12);
    for (const t of [-0.48, 0.4]) band(uniform ? 'brass' : 'facing', t, t + 0.075, 5);
    if (end) {
      const p = contour[6];
      for (const side of [-1, 1])
        patch(
          fabric,
          5,
          12,
          (u, v) => {
            const x = p.dx * p.r + (u - 0.5) * 52 + side * v * 29,
              y = p.y + 11 - v * (side > 0 ? 124 : 163);
            return [x, y, max(p.dz * p.r, depth(x, y)) + 15 + 9 * sin(PI * v) + 5 * sin(PI * u)];
          },
          true,
        );
      oval('facing', p.dx * p.r, p.y, p.dz * p.r + 22, 35, 23, 18);
    } else diamond(0, waist, contour[0].r + 7, uniform ? 29 : 22, uniform ? 'enamel' : 'seal');
  }
  function chain(y, n = 3) {
    for (let i = 0; i < n; i++) {
      const w = 74 + 9 * i;
      tape(i === 0 ? 'brass' : 'gold', [-w, y], [w, y], i === 0 ? 6 : 4, 15, surface, 23 + i * 14);
    }
    for (const x of [-82, 82]) button(x, y, surface(x, y) + 13, 9);
    const low = y - 22 - (n - 1) * 14;
    diamond(0, low - 13, surface(0, low - 13) + 18, 16, 'enamel');
  }
  function wrap(from, to, width = 33, under = surface, style = 'facing') {
    tape(style, from, to, width, 9, under);
    const dx = to[0] - from[0],
      dy = to[1] - from[1],
      length = Math.hypot(dx, dy);
    for (const sign of [-1, 1]) {
      const x = (sign * dy * (width / 2 - 2)) / length,
        y = (-sign * dx * (width / 2 - 2)) / length;
      tape('brass', [from[0] + x, from[1] + y], [to[0] + x, to[1] + y], 3, 14, under);
    }
  }
  if (uniform) {
    const face = frontPanel(female ? 921 : 852, female ? 117 : 138);
    const y = throat - 54;
    // The patrol wears cartridges across both sides of the breast.
    // The sentry has a plain oblique opening, the officer a looped one.
    if (horse) {
      for (const side of [-1, 1]) {
        const left = side * 39,
          right = side * 142;
        tape('leather', [left, y - 110], [right, y - 83], 74, 12, face);
        for (let i = 0; i < 6; i++) {
          const x = side * (49 + i * 16),
            h = y - 110 + i * 4;
          tape('ink', [x, h - 21], [x, h + 55], 13, 17, face);
          tape('linen', [x, h + 24], [x, h + 49], 9, 20, face);
          oval('brass', x, h + 52, face(x, h + 52) + 20, 6, 6, 5);
        }
      }
      wrap([0, waist], [0, y + 22], 11, face);
    } else if (watch) {
      wrap([-62, y + 2], [70, waist + 21], 22, face);
      for (let i = 0; i < 5; i++) {
        const x = -63 + 29 * i,
          h = mix(y, waist + 55, i / 4);
        button(x, h, face(x, h) + 16, 8);
      }
    } else {
      for (let i = 0; i < (admiral ? 5 : 4); i++) {
        const w = (admiral ? 112 : 86) - i * 6,
          h = y - 46 - i * (admiral ? 48 : 40);
        for (const side of [-1, 1]) {
          const end = side * w;
          tape(admiral ? 'brass' : 'facing', [0, h], [end, h + 12], 11, 10, face, 8);
          tape('gold', [0, h + 4], [end, h + 16], 3, 13, face, 8);
          button(end, h + 12, face(end, h + 12) + 12, 7);
        }
        oval('brass', 0, h, face(0, h) + 13, 19, 5, 6);
      }
    }
    if (admiral) {
      wrap([-121, y + 34], [128, waist + 19], 49, (x, h) => face(x, h) + 19);
      for (let i = 0; i < 2; i++) tape('gold', [94, y + 49], [-93, y + 18], 5, 28, face, 33 + i * 14);
      diamond(-27, y - 73, face(-27, y - 73) + 38, 23);
    }
    if (lamp) {
      for (const x of [104, 119, 134]) {
        const h = throat - 128;
        tape('facing', [x, h + 17], [x, h - 21], 12, 10, face);
        oval('brass', x, h - 25, face(x, h - 25) + 12, 7, 10, 4);
      }
    }
    sash(
      horse ? 'weave' : watch ? 'leather' : lamp ? 'strait' : 'facing',
      face,
      horse ? 94 : watch ? 58 : 70,
      horse,
    );
    collar(
      admiral ? 'sable' : watch ? 'lamb' : horse ? 'smoke' : 'snow',
      admiral ? 52 : 40,
      admiral ? 52 : 39,
      admiral ? 18 : 6,
    );
    diamond(0, throat - 25, face(0, throat - 25) + 36, 17, lamp ? 'seal' : 'enamel');
    if (female) skirtBraid(parts[3], notions, paints, 'strait', 301, 26);
    return;
  }
  if (key === 'firebox') {
    collar('lamb', 32, 33, 54, 0.47);
    tape('lamb', [-79, throat - 32], [0, throat - 177], 28, 10);
    tape('lamb', [79, throat - 32], [0, throat - 177], 28, 10);
    sash('weave', surface, 87, true);
  } else if (key === 'ice' || key === 'wick' || key === 'lighter') {
    const long = key === 'lighter';
    collar('facing', long ? 33 : 40, 34, 18);
    for (const sign of [1, -1]) {
      const y = throat - 14,
        x = sign * 30;
      tape('facing', [x, y], [sign * 51 - 21, y - (sign > 0 ? 174 : 124)], 50, 18);
      tape(
        'strait',
        [sign * 51 - 42, y - (sign > 0 ? 154 : 104)],
        [sign * 51 + 3, y - (sign > 0 ? 146 : 96)],
        15,
        26,
      );
    }
    if (long) sash('leather', surface, 57);
    if (female) skirtBraid(parts[3], notions, paints, 'weave', 302, 22);
  } else if (key === 'linen' || key === 'saloon') {
    collar(velvet ? 'smoke' : 'linen', velvet ? 44 : 28, velvet ? 41 : 27, 28);
    if (velvet) chain(throat - 65);
    else diamond(0, throat - 63, surface(0, throat - 63) + 16, 20, 'enamel');
    skirtBraid(parts[velvet ? 3 : 2], notions, paints, velvet ? 'weave' : 'strait', 301, 38);
    if (velvet) wrap([0, throat - 155], [0, throat - 290], 19);
    else tape('facing', [-75, throat - 80], [78, throat - 80], 12, 14, surface, 68);
  } else {
    const grand = key === 'merchantman' || key === 'council';
    const silk = key === 'silkhouse',
      tea = key === 'samovar';
    const fur = key === 'dispatch' ? 'smoke' : silk ? 'snow' : 'sable';
    if (tea) {
      collar('linen', 23, 22, 40);
      tape('weave', [-89, throat - 54], [42, waist], 42, 9);
      tape('weave', [81, throat - 51], [-51, waist], 42, 12);
    } else {
      collar(fur, grand ? 52 : 38, grand ? 45 : 36, 35, 0.42);
      for (const side of [-1, 1]) {
        const dx = side * (grand ? 89 : 85);
        tape(fur, [side * 85, throat + 2], [dx, throat - 160], grand ? 54 : 38, 14);
        tape(
          silk ? 'weave' : 'facing',
          [side * 67, throat - 34],
          [side * 59, waist + 25],
          silk ? 28 : 15,
          15,
        );
      }
      if (silk || key === 'merchantman') chain(throat - 102, silk ? 3 : 2);
      else
        for (let i = 0; i < 4; i++) {
          const y = throat - 96 - 48 * i;
          tape(
            key === 'dispatch' ? 'leather' : 'brass',
            [-43, y],
            [43, y],
            key === 'dispatch' ? 10 : 5,
            12,
            surface,
            5,
          );
          oval('brass', 0, y - 5, surface(0, y) + 14, 13, 6, 6);
        }
      if (key === 'dispatch')
        wrap([-105, throat - 31], [123, waist + 15], 39, (x, y) => surface(x, y) + 12, 'leather');
    }
    sash(
      silk || grand ? 'weave' : tea ? 'strait' : 'facing',
      surface,
      silk ? 110 : 85,
      tea || silk || key === 'dispatch',
    );
    if (female)
      skirtBraid(
        parts[tea ? 2 : 3],
        notions,
        paints,
        silk || tea ? 'weave' : 'strait',
        326,
        silk ? 57 : 26,
      );
  }
}
