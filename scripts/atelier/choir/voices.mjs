import { pt, rot, turn, up, forward, pulse } from './form.mjs';
const { PI, sin, cos, abs } = Math;

// A wet eye under two kiln-coloured valves. Resting, the valves leave a
// single narrow horizontal line. They part when the ground replies.
function valve(g, parent, centre, r, side, angle, sound) {
  const { egg, ring, pin, grid, animate } = g;
  const eye = pin('orbit' + side, centre, parent);
  const pose = rot(0, angle);
  const at = (z) => pt(0, 0, z).applyQuaternion(pose).add(centre);
  ring(parent, at(-0.014), r * 1.065, r * 0.974, r * 0.171, 'lip', pose, 48);
  ring(parent, at(0.015), r, r * 0.9, r * 0.051, 13, pose);
  egg(eye, centre, [r * 0.978, r * 0.9, r * 0.805], 'eye', pose, 40, 26, 0);
  for (let sign of [1, -1]) {
    const lid = pin('valve' + side + '_' + sign, centre, eye);
    grid(
      46,
      14,
      lid,
      (u, v) => (v < 0.08 ? 30 : v < 0.172 ? 10 : 'mask'),
      (u, v, s) => {
        const a = (u - 0.5) * PI,
          t = 0.056 + v * 1.69;
        return pt(
          sin(a) * r,
          (r + s * 0.32) * 0.95 * sign * cos(a) * sin(t),
          (r + s * 0.32) * 0.94 * cos(a) * cos(t),
        )
          .applyQuaternion(pose)
          .add(centre);
      },
      sign > 0,
    );
    animate((t, key) => {
      const open = sound(t),
        a = side * 0.17;
      const blink = pulse(t, 7.32 + a, 7.53 + a, 7.66 + a, 7.94 + a);
      const arc = (0.053 + 0.619 * open) * (1 - blink) - 0.052 * blink;
      key(
        lid,
        null,
        rot(0, angle)
          .multiply(rot(-sign * arc))
          .multiply(rot(0, -angle)),
      );
    });
  }
}

// A thick curl with daylight between successive turns.
export function coil(g, bone, centre, r, side, axis = forward, paint = 'lip') {
  const plane = rot().setFromUnitVectors(forward, axis);
  const path = (t) => {
    const a = turn * (t * 1.23 - 0.18),
      d = r * (1 - 0.82 * t);
    return pt(side * d * cos(a), d * sin(a), -0.075 * r * sin(PI * t))
      .applyQuaternion(plane)
      .add(centre);
  };
  const radius = (t) => r * (0.258 - 0.13 * t);
  g.pipe(bone, path, radius, paint, 22, 82, axis);
  g.pipe(bone, (t) => path(t).addScaledVector(axis, radius(t) * 0.95), r * 0.047, 45, 7, 72, axis);
  g.egg(bone, path(1), [r * 0.151, r * 0.151, r * 0.15], 31);
}

// The open heart is a pair of independently tilting ear cups. Curving
// them up around the eye leaves a slot of visible sky below each cheek.
function heart(g, head, centre, side, call) {
  const { pin, animate, grid, pipe, egg } = g;
  const pivot = centre.clone().add(pt(side * 0.115, 0.281, -0.074));
  const bone = pin('sail' + side, pivot, head);
  function line(t) {
    const a = PI * t;
    return centre
      .clone()
      .add(
        pt(
          side * (0.019 + 0.686 * sin(a) ** 1.33 + 0.124 * sin(2 * a)),
          0.565 * cos(a) - 0.105 * cos(2 * a) - 0.094 * cos(3 * a) - 0.036 * cos(4 * a),
          -0.04 - 0.128 * sin(a) + 0.044 * sin(4 * a),
        ),
      );
  }
  function point(t, v) {
    const p = line(t),
      rim = 0.214 * sin(PI * t) ** 0.54 + 0.077;
    const d = line(Math.min(1, t + 0.001))
      .sub(line(Math.max(0, t - 0.001)))
      .normalize();
    return p
      .addScaledVector(pt(side * -d.y, side * d.x), rim * (v - 0.42))
      .add(pt(0, 0, 0.172 * (v - 0.58) ** 2 + 0.056 * cos(PI * v)));
  }
  grid(89, 26, bone, 'lip', (u, v, s) => point(u, v).add(pt(0, 0, s * 0.54)), side < 0);
  // The back rolls into the two lips, with a glazing line around the bowl.
  grid(
    89,
    24,
    bone,
    'pan',
    (u, v, s) => point(u, v).add(pt(0, 0, -(0.053 + s * 0.68) * sin(PI * v))),
    side > 0,
  );
  for (let i = 0; i <= 2; i++) {
    const v = [0, 0.195, 1][i];
    pipe(
      bone,
      (t) => point(t, v),
      i === 0 ? 0.029 : i === 1 ? 0.009 : 0.021,
      i === 0 ? 7 : i === 1 ? 29 : 10,
      10,
      78,
    );
  }
  for (let j = 0; j < 21; j++) {
    const p = point(0.06 + j * 0.04, 0.89).add(pt(0, 0, 0.011));
    egg(bone, p, [0.016, 0.014, 0.019], j % 4 === 0 ? 18 : 28, rot(), 9, 7);
  }
  animate((t, key) => {
    const flare = call(t);
    key(bone, null, rot(-0.035 * flare, side * (0.76 - 0.87 * flare), -side * (0.03 - 0.091 * flare)));
  });
}

export function head(g, body, centre, style) {
  const { pin, egg, pipe, tube, grid, animate, ring } = g;
  const at = (x, y, z) => centre.clone().add(pt(x, y, z));
  const shell = pin('head', centre, body);
  const hearted = style.id === 'caller',
    beast = style.id === 'drumback';
  const active = (t) =>
    hearted
      ? pulse(t, 3.68, 5.48, 6.88, 8.68)
      : beast
        ? pulse(t, 6.47, 7.74, 8.48, 9.62)
        : pulse(t, 1.58, 2.86, 4.45, 6.05);
  const flare = (t) => (hearted ? pulse(t, 3.24, 5.4, 6.6, 8.28) : active(t));
  egg(
    shell,
    centre,
    [hearted ? 0.29 : beast ? 0.348 : 0.436, hearted ? 0.29 : 0.332, 0.301],
    'mask',
    rot(),
    88,
    58,
    0.69,
    0.86,
  );
  for (const side of [-1, 1]) {
    if (hearted) heart(g, shell, centre, side, flare);
    else if (beast) {
      const seat = at(side * 0.36, 0.12, -0.024);
      const ear = pin('drumEar' + side, seat, shell);
      const axis = pt(side * 0.59, 0.094, 0.83).normalize();
      coil(g, ear, at(side * 0.448, 0.147, 0.017), 0.246, side, axis, 'lip');
      animate((t, key) =>
        key(
          ear,
          null,
          rot(0, side * (-0.39 * active(t) + 0.24), side * (0.12 * sin((2 * turn * t) / 10) - 0.24)),
        ),
      );
    } else {
      const ear = at(0.423 * side, -0.022, -0.031),
        axis = pt(side * 0.82, 0, 0.57);
      egg(shell, ear, [0.109, 0.126, 0.068], 'cuff', rot(0, 0.845 * side), 28, 20);
      ring(shell, ear.clone().addScaledVector(axis, 0.057), 0.057, 0.063, 0.019, 29, rot(0, 0.94 * side));
      coil(g, shell, at(side * 0.193, 0.311, 0.025), 0.17, side);
    }
    valve(
      g,
      shell,
      at(side * (hearted ? 0.205 : beast ? 0.232 : 0.228), 0.034, beast ? 0.211 : hearted ? 0.197 : 0.208),
      hearted ? 0.125 : beast ? 0.126 : 0.18,
      side,
      side * (beast ? 0.81 : hearted ? 0.478 : 0.324),
      active,
    );
  }
  // One continuous tapered windpipe on the caller, with a recessed
  // bell and a second little sounding hole low on the chin.
  if (hearted) {
    const a = at(0, -0.092, 0.148),
      b = at(0, -0.053, 0.542);
    const normal = b.clone().sub(a).normalize(),
      plane = rot().setFromUnitVectors(forward, normal);
    pipe(
      shell,
      (t) => a.clone().lerp(b, t),
      (t) => 0.099 + 0.038 * sin(t * PI * 1.95) + 0.071 * t * t,
      'mask',
      44,
      29,
      up,
      0.13,
    );
    ring(shell, b, 0.174, 0.174, 0.031, 'lip', plane);
    for (let i = 0; i < 4; i++) {
      const seat = b.clone().addScaledVector(normal, -0.027 - i * 0.028);
      ring(shell, seat, 0.147 - 0.015 * i, 0.147 - 0.015 * i, 0.019, i === 0 ? 18 : 53 + i, plane);
    }
    egg(shell, b.clone().addScaledVector(normal, -0.127), [0.113, 0.113, 0.012], 52, plane);
    const jaw = at(0, -0.207, 0.286);
    egg(shell, jaw, [0.131, 0.17, 0.135], 'mask');
    for (const i of [-1, 0, 1]) egg(shell, at(i * 0.052, -0.281, 0.39), [0.016, 0.022, 0.021], 55);
  } else if (beast) {
    const end = at(0, -0.137, 0.497);
    pipe(
      shell,
      (t) => at(0, -0.031 - 0.102 * t, 0.175 + 0.313 * t),
      (t) => 0.142 + 0.068 * t,
      'throat',
      40,
      26,
      up,
    );
    egg(shell, end, [0.208, 0.157, 0.112], 'limb', rot(), 44, 28, 0.34);
    for (const side of [-1, 1]) {
      const p = at(side * 0.118, -0.162, 0.58);
      egg(shell, p, [0.037, 0.062, 0.017], 54, rot(0, 0.38 * side, -0.38 * side));
      ring(shell, p, 0.042, 0.064, 0.009, 28, rot(0, 0.38 * side, -0.38 * side));
      pipe(
        shell,
        (t) =>
          at(
            side * (0.135 + 0.124 * sin(PI * t * 0.64)),
            -0.191 - 0.064 * sin(PI * t * 1.32),
            0.415 + 0.131 * t,
          ),
        (t) => 0.032 * (1 - t) + 0.003,
        42,
        9,
        14,
        up,
      );
    }
  } else {
    egg(shell, at(0, -0.05, 0.259), [0.061, 0.139, 0.067], 'mask', rot(), 28, 18, 0.2);
    for (let i = -3; i <= 3; i++) {
      const z = 0.243 - 0.004 * i * i;
      const p = at(i * 0.037, -0.189 + 0.002 * i * i, z);
      egg(shell, p, [0.012, 0.043 - 0.006 * abs(i), 0.021], 54);
      if (i % 2 === 0) ring(shell, p, 0.015, 0.045 - 0.006 * abs(i), 0.006, 30, rot(), 16);
    }
    ring(shell, at(0, -0.152, 0.223), 0.158, 0.091, 0.014, 29);
  }
  animate((t, key) => {
    const motion = active(t);
    const listening = pulse(t, 0.1, 1.65, 3.71, 5.33);
    const x = hearted
      ? 0.088 - 0.249 * flare(t)
      : beast
        ? 0.138 - 0.466 * motion
        : 0.039 - 0.321 * listening;
    const yaw = hearted ? 0.17 - 0.21 * motion : beast ? -0.26 + 0.53 * motion : -0.13 + 0.57 * listening;
    key(
      shell,
      null,
      rot(x, yaw, hearted ? -0.113 + 0.13 * motion : beast ? 0.04 : 0.049 + 0.222 * listening),
    );
  });
}
