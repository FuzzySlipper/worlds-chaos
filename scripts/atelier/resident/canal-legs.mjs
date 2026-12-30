// The upper trouser is cut generously, especially over the bent knee.
// The surplus cloth turns in just above the first winding of the puttee.
const { PI, sin, cos, abs, min, max } = Math;
const clamp = (t) => min(1, max(0, t));
const mix = (a, b, t) => a + (b - a) * t;
const turn = 2 * PI;

function keepFaces(part, keep) {
  const pos = part.getAttribute('POSITION'),
    indices = part.getIndices(),
    src = indices.getArray(),
    dst = [];
  for (let i = 0; i < src.length; i += 3) {
    const tri = src.subarray(i, i + 3);
    if (tri.every((v) => keep(...pos.getElement(v, [])))) dst.push(...tri);
  }
  indices.setArray(new src.constructor(dst));
}

export function cutLining({ parts, female }) {
  // Keep the fitted sleeves, cuffs and boots. Clear the old tails and
  // concealed calf strips before shaping the new side-split jacket.
  const upper = (x, y) =>
    (y > 0.94 && (abs(x) > 0.14 || y < (female ? 1.294 : 1.394))) || (y > 0.78 && abs(x) > 0.346);
  keepFaces(parts[1], upper);
  keepFaces(
    parts[2],
    (x, y) => (abs(x) > 0.128 || y < (female ? 1.309 : 1.406)) && (y > 0.945 || abs(x) > 0.32),
  );
  keepFaces(parts[0], (x, y) => y < 0.26 || (y > 0.78 && abs(x) > 0.346));
}

export function trousers(key, { doc, parts, patch, female, uniform }, boot) {
  keepFaces(parts[4], (x, y) => y > 0.64);
  const bones = doc.getRoot().listSkins()[0].listJoints();
  const joint = (name) => bones.findIndex((b) => b.getName() === name);
  const position = (i) =>
    bones[i]
      .getWorldMatrix()
      .slice(-4, -1)
      .map((x) => 1000 * x);
  const merchant = key === 'broker' || key === 'redseal';
  const wrapped = boot || uniform || ['locksmith', 'courier', 'gauge', 'boatman'].includes(key);
  for (const side of [-1, 1]) {
    const suffix = side > 0 ? '_l' : '_r';
    const hip = joint('thigh' + suffix),
      knee = joint('calf' + suffix),
      foot = joint('foot' + suffix);
    const [hx, hy, hz] = position(hip),
      [kx, ky, kz] = position(knee),
      [fx, fy, fz] = position(foot);
    const pelvis = joint('pelvis');
    const bind = (_, y) => {
      const upper = clamp((y - ky + 58) / 112);
      const belt = clamp((y - hy + 105) / 135);
      const shoe = clamp((fy + 64 - y) / 93);
      return { j: [pelvis, hip, knee, foot], w: [belt, upper - belt, 1 - upper - shoe, shoe] };
    };
    const size = female ? 0.92 : 1;
    const centre = (y) => {
      const lo = clamp((y - fy) / (ky - fy)),
        hi = clamp((y - ky) / (hy - ky));
      return [mix(mix(fx, kx, lo), hx, hi), mix(mix(fz, kz, lo), hz, hi)];
    };
    const rows = [
      ...(wrapped
        ? [
            [ky - 129, 48, 59],
            [ky - 81, 58, 64],
            [ky - 72, 72, 81],
            [ky - 58, 96, 108],
            [ky - 33, 111, 116],
            [ky - 16, 106, 111],
            [ky + 8, 113, 118],
            [ky + 46, 110, 112],
            [ky + 104, 104, 109],
          ]
        : [
            [fy + 14, 66, 64],
            [fy + 25, 74, 70],
            [fy + 53, 72, 73],
            [fy + 72, 77, 75],
            [fy + 88, 73, 75],
            [ky - 189, 83, 87],
            [ky - 96, 87, 95],
            [ky - 42, 86, 92],
            [ky - 19, 90, 98],
            [ky + 11, 88, 95],
            [ky + 70, 96, 99],
          ]),
      [hy - 201, 94, 99],
      [hy - 141, 91, 98],
      [hy - 69, 90, 93],
      [hy, 84, 87],
      [hy + 77, 65, 70],
    ];
    patch(
      'legs',
      36,
      rows.length - 1,
      (u, v) => {
        const [y, rx, rz] = rows[Math.round(v * (rows.length - 1))];
        const [x, z] = centre(y),
          a = u * turn;
        const gather = clamp(1 - abs(y - ky + 28) / 146);
        const tuck = clamp((hy - y) / 124);
        const fold = (sin(7 * a + (side * y) / 80) + 0.55 * cos(12 * a + y / 84)) * (3 + 6 * gather);
        const ease = merchant ? 0.96 : 1;
        const inside = clamp((y - hy + 200) / 134);
        return [
          x - side * 16 * inside + sin(a) * size * (rx * ease + fold),
          y + tuck * (4 * sin(3 * a) + gather * (6 * cos(a * 6) + side * 16 * sin(a))),
          z * (1 - inside) + cos(a) * size * (rz * ease + fold),
        ];
      },
      false,
      bind,
    );
    if (!wrapped) continue;
    const start = fy - 4,
      end = ky - 62;
    function wrap(u, v, offset) {
      const y = mix(start, end, v);
      const [x, z] = centre(y),
        a = u * turn;
      const r = (48 + 23 * sin(v * 2.18) ** 2 + 6 * max(0, 1 - 8 * v)) * size + offset;
      return [x + r * sin(a), y, z + (r + 10) * cos(a)];
    }
    if (boot) {
      boot(wrap, bind, side);
      continue;
    }
    patch('gaiter', 28, 12, (u, v) => wrap(u, v, 0), false, bind);
    // Wind a single broad strip from ankle to knee. The last turn
    // goes straight across, fastening against the outside of the calf.
    patch(
      'binding',
      28 * 4,
      4,
      (u, v) => {
        const height = (4 * u + v) / 5 + 0.026 * sin(4 * PI * u);
        return wrap(u * 4 * side, height, 1 + 2.3 * v);
      },
      side < 0,
      bind,
    );
    patch('gaiter', 28, 4, (u, v) => wrap(u, 0.89 + 0.11 * v, 4), false, bind);
    patch('pitch', 28, 4, (u, v) => wrap(u, v * 0.21, 4), false, bind);
    patch('leather', 28, 3, (u, v) => wrap(u, 0.13 + v * 0.047, 6), false, bind);
    patch('leather', 6, 4, (u, v) => wrap(side * (0.15 + u * 0.12), 0.913 + v * 0.068, 7), side < 0, bind);
  }
}
