import { Vector3 } from 'three';
const { PI, sin, cos, abs } = Math;
const tau = 2 * PI;
const up = new Vector3(0, 1, 0);
const point = (x, y, z) => new Vector3(x, y, z);

// Every wearer has the same seven independently shuttered eyes. Position
// the crown farther forward when the wearer has gathered up the mantle.
export function addCrown({ skin, grid, round, pin }, crown, cone, witness, depth = 0.012) {
  // Rounded seed case with a continuous low brow and a row of small wet lenses.
  const section = [
    [0.411, 0],
    [0.39, 0.104],
    [0.354, 0.164],
    [0.295, 0.202],
    [0.233, 0.224],
    [0.196, 0.223],
    [0.164, 0.201],
    [0.096, 0.19],
    [0.045, 0.182],
    [0.01, 0.164],
    [-0.035, 0.118],
    [-0.079, 0.041],
    [-0.08, 0],
  ];
  grid(
    52,
    section.length - 1,
    (u, v) => {
      const [y, r] = section[Math.round(v * (section.length - 1))];
      const a = u * tau;
      const shell = 1 + 0.017 * sin(7 * a + v * 4) + 0.012 * sin(13 * a);
      return point(
        cone * r * shell * sin(a),
        crown + y + (r / 0.22) * 0.008 * sin(4 * a + 1),
        depth + cone * r * shell * cos(a) * 0.89,
      );
    },
    (u, v) => (v > 0.41 ? 'throat' : 'cowl'),
    witness,
  );
  for (let i = -3; i <= 3; i++) {
    const a = i * 0.473;
    const lens = (r, dy) =>
      point(
        sin(a) * r * cone,
        crown + 0.129 + dy + 0.018 * sin(i * 1.76),
        depth + 0.002 + cos(a) * r * 0.91 * cone,
      );
    const rr = i === 0 ? 0.044 : abs(i) === 2 ? 0.042 : 0.028;
    round(lens(0.206, 0), [rr + 0.009, rr * 0.87, 0.023], i % 2 ? 4 : 27, witness, a);
    round(lens(0.219, 0), [rr, rr * 0.82, 0.024], 1, witness, a);
    const eye = lens(0.23, 0);
    round(eye, [rr * 0.85, rr * 0.68, 0.02], 'eye', witness, a, 15, 9);
    // Each lid rolls from under the brow over a wet lens. Its pin is
    // local to the crown, so the lids still meet when the head inclines.
    const lid = pin('lid' + (i + 3), eye, skin.listJoints()[witness]);
    grid(
      16,
      7,
      (u, v) => {
        const sweep = (u - 0.5) * PI;
        const tilt = 1.02 + v * 2.36;
        const r = (rr * 0.78 + 0.009) * cos(sweep);
        return point(rr * sin(sweep), r * sin(tilt), r * cos(tilt))
          .applyAxisAngle(up, a)
          .add(eye);
      },
      (u, v) => (v < 0.16 ? 4 : 2),
      lid,
      undefined,
      true,
    );
  }
  for (const [y, r, thick, tone] of [
    [0.196, 0.217, 0.013, 27],
    [0.216, 0.224, 0.023, 5],
    [0.248, 0.22, 0.012, 28],
    [0.281, 0.21, 0.007, 4],
    [0.019, 0.158, 0.013, 4],
  ]) {
    grid(
      54,
      7,
      (u, v) => {
        const d = cone * (r + thick * cos(v * tau));
        return point(
          d * sin(u * tau),
          crown + y - thick * sin(v * tau) + 0.007 * sin(4 * u * tau + 1),
          depth + 0.003 + 0.89 * d * cos(u * tau),
        );
      },
      tone,
      witness,
    );
  }
  // The dark mouth of the bellows has small overlapping scales.
  for (let i = -4; i <= 4; i++) {
    const a = i * 0.32;
    const d = 0.166 * cone;
    round(
      point(d * sin(a), crown + 0.013, depth - 0.002 + d * cos(a) * 0.91),
      [0.036, 0.067 - 0.002 * abs(i), 0.022],
      3 + (abs(i) % 3),
      witness,
      a,
      8,
      5,
    );
  }
}
