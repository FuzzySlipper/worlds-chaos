import { pt, rot, turn, up, pulse } from './form.mjs';

// One damp seam is enough to grow a little beard of rushes. Keep the
// blades in groups with empty clay between them.
export function sedge(g, bone, root, size, count, lean) {
  const { sin, cos, PI } = Math;
  for (let i = 0; i < count; i++) {
    const b = sin(12 * i + 0.74),
      a = i * 2.39;
    const step = root.clone().add(pt(cos(a) * size * 0.21, 0, sin(a) * size * 0.17));
    const h = size * (0.74 + b * 0.34);
    g.grid(
      3,
      7,
      bone,
      (u, v) => (v > 0.72 ? 113 + (i % 3) : 109 + (i % 5)),
      (u, v) => {
        const wide = size * 0.087 * (1 - v ** 2);
        return step
          .clone()
          .add(
            pt(
              size * (0.291 * cos(a) * v + lean * v * v) + (u - 0.5) * wide,
              h * v - 0.32 * size * v ** 3,
              0.056 * size * sin(u * PI) + size * 0.35 * sin(a) * v,
            ),
          );
      },
    );
  }
}

// A small pool, free to stay level inside the rocking rim. Two little
// rings of reflected sky pass the flower when the drum sounds.
export function pool(g, shell, drum, frame, beat) {
  const { sin, cos, max, PI } = Math;
  const { pin, egg, ring, animate, grid } = g;
  const centre = drum.clone().add(pt(0, -0.037, 0));
  const water = pin('water', centre);
  grid(34, 27, water, 'water', (u, v) => {
    const a = 2 * u - 1,
      b = 2 * v - 1;
    return centre
      .clone()
      .add(pt(0.351 * a * Math.sqrt(1 - 0.5 * b * b), 0.011, 0.299 * b * Math.sqrt(1 - 0.5 * a * a)));
  });
  const waves = [0, 1].map((i) => {
    const joint = pin('ring' + i, centre, water);
    ring(joint, centre.clone().add(pt(0, 0.014, 0)), 0.302, 0.254, 0.005, 85, rot(PI / 2), 54);
    return joint;
  });
  function leaf(x, z, r, twist) {
    const base = centre.clone().add(pt(x, 0.017, z));
    grid(
      33,
      6,
      water,
      (u, v) => (v > 0.88 ? 114 : u < 0.47 ? 111 : 112),
      (u, v) => {
        const a = (0.12 + u * 0.88) * turn + twist;
        return base
          .clone()
          .add(pt(r * v * cos(a), 0.009 * v * v + 0.003 * sin(3 * a) * v, r * 0.85 * sin(a) * v));
      },
    );
  }
  leaf(-0.173, -0.037, 0.105, 1.74);
  leaf(0.103, 0.128, 0.109, 1.03);
  leaf(0.185, -0.051, 0.077, -1);
  const flower = centre.clone().add(pt(-0.098, 0.033, 0.073));
  egg(water, flower, [0.054, 0.056, 0.051], 70);
  const petals = [];
  for (let j = 0; j < 13; j++) {
    const a = (turn * j) / 13,
      dir = pt(sin(a), 0, cos(a));
    const base = flower.clone().addScaledVector(dir, 0.035);
    const part = pin('bloom' + j, base, water);
    const length = j % 2 ? 0.082 : 0.108;
    const axis = pt(cos(a), 0, -sin(a));
    const angle = 0.42 + 0.18 * cos(5 * a);
    grid(
      6,
      9,
      part,
      (u, v) => (v < 0.25 ? 44 : v < 0.65 ? 47 : 49),
      (u, v) => {
        const spread = sin(PI * v) ** 0.68;
        const p = base
          .clone()
          .addScaledVector(up, length * v)
          .addScaledVector(axis, (u - 0.5) * 0.055 * spread)
          .addScaledVector(dir, 0.038 * v * v + 0.013 * spread * sin(PI * u));
        return p.sub(base).applyAxisAngle(axis, angle).add(base);
      },
      true,
    );
    petals.push({ part, dir, axis });
  }
  animate((t, key) => {
    key(
      water,
      frame(t).at(centre),
      rot(0.027 * sin(t * turn * 0.6) + beat(t) * 0.068, 0, 0.018 * sin(t * turn * 0.4)),
    );
    waves.forEach((part, j) => {
      const a = (t - 6.98 - j * 0.224) / 1.1,
        k = max(0.001, a);
      const r = a > 0 && a < 1 ? k : 0.001;
      key(part, null, null, pt(r, 1, r));
    });
    const open = pulse(t, 7.03, 7.99, 8.67, 9.96);
    for (const { part, axis } of petals) key(part, null, rot().setFromAxisAngle(axis, 0.68 * open));
  });
  sedge(g, shell, drum.clone().add(pt(-0.239, 0.004, -0.236)), 0.276, 20, -0.42);
  sedge(g, shell, drum.clone().add(pt(0.303, -0.004, -0.164)), 0.214, 13, 0.56);
}
