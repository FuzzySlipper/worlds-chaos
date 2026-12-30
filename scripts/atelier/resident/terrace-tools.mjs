import { pivotJoint } from './ratchet.mjs';
const { sin, cos, PI } = Math,
  turn = 2 * PI;

// The exchange issues a short counting rail that hooks onto a woven
// belt. Three bunches of cords follow the hip with slightly different timing.
function accounts({ doc, notions, patch, oval }, x, y, z) {
  const start = notions.positions.length / 3;
  for (let group = 0; group < 3; group++) {
    const a = x + (group - 1) * 49;
    const { fixed, move } = pivotJoint(doc, 'Cords ' + group, 'pelvis', a, y, z, function* (clip) {
      const walk = clip.getName() === 'Walk';
      if (!walk && clip.getName() !== 'Standing-Idle') return;
      const duration = Math.max(...clip.listSamplers().map((s) => s.getInput().getArray().at(-1)));
      for (let k = 0; k <= 48; k++) {
        const t = k / 48;
        const phase = turn * t * (walk ? 1 : 4) - group * 0.32;
        const arc = sin(phase) + 0.22 * sin(2 * phase);
        yield [duration * t, arc * (walk ? 0.126 : 0.024)];
      }
    });
    if (group === 0) {
      for (const side of [-1, 1]) {
        oval('leather', x + side * 70, y + 18, z - 9, 11, 36, 14, fixed);
        oval('brass', x + side * 70, y + 28, z + 4, 7, 7, 4, fixed);
        oval('brass', x + side * 83, y, z, 9, 12, 12, fixed);
      }
      oval('bark', x, y, z, 88, 9, 9, fixed);
    }
    for (let i = 0; i < 3; i++) {
      const j = group * 3 + i;
      const length = [154, 193, 173, 247, 230, 209, 185, 150, 168][j];
      const id = ['maize', 'wool', 'scarlet', 'pool', 'wool', 'pool', 'scarlet', 'wool', 'maize'][j];
      const cord = (v) => [a + (i - 1) * (13 + 5 * v) + 2 * sin(v * 7 + j), y - v * length, z + 8 + v * 32];
      patch(
        id,
        6,
        14,
        (u, v) => {
          const [bx, by, bz] = cord(1 - v);
          return [bx + 4 * sin(u * turn), by, bz + 4 * cos(u * turn)];
        },
        false,
        move,
      );
      oval(id, ...cord(0), 6, 9, 6, move);
      for (const h of [0.33 + 0.067 * (j % 3), 0.78 - 0.048 * (j % 2)])
        for (let k = 0; k < 1 + ((j + Math.round(h)) % 3); k++)
          oval(id, ...cord(h + (10 * k) / length), 7.5, 6, 7, move);
    }
  }
  // Translate the complete rail and all pivots together on deeper builds.
  notions.rigidDial = { start, count: notions.positions.length / 3 - start };
}

export function toolsAtWaist(key, tools, y, z) {
  const { patch, oval, anchor } = tools;
  const fixed = anchor(0, y, z);
  const strip = (id, x, h, w, length, d, angle = 0) =>
    patch(
      id,
      5,
      6,
      (u, v) => {
        const a = (u - 0.5) * w,
          b = (v - 0.5) * length;
        return [
          x + a * cos(angle) - b * sin(angle),
          y + h + b * cos(angle) + a * sin(angle),
          z + d + 3 * sin(u * PI),
        ];
      },
      false,
      fixed,
    );
  if (key === 'cords') accounts(tools, -30, y - 27, z + 16);
  if (key === 'hanks' || key === 'dyer') {
    // Twist each sample around its middle, then wrap the paper band
    // around both sides of the skein. The lower ends fan out.
    const shades =
      key === 'dyer' ? ['river', 'pool', 'maize', 'wool'] : ['scarlet', 'wine', 'indigo', 'pool', 'wool'];
    const x = key === 'dyer' ? 58 : -67;
    strip('leather', x, 0, 31, 64, 4);
    oval('brass', x, y + 12, z + 12, 9, 9, 4, fixed);
    oval('pewter', x, y - 18, z + 16, 84, 8, 7, fixed);
    for (const [i, id] of shades.entries()) {
      const a = x + 31 * (i - (shades.length - 1) / 2),
        l = 62 + 10 * ((i * 2) % 3);
      patch(
        id,
        32,
        8,
        (u, v) => {
          const t = u * turn,
            r = 9 * cos(v * turn),
            h = sin(t);
          return [
            a + (12 * h + r) * cos(t) + 4 * (i - 2) * (1 - h),
            y - 17 - l + (l + r) * h,
            z + 25 + 8 * sin(v * turn) + 8 * cos(t) - 8 * h,
          ];
        },
        false,
        fixed,
      );
      oval('wool', a + 4 * (i - 2), y - l - 15, z + 25, 15, 13, 19, fixed);
    }
  }
  if (key === 'sluice' || key === 'vats' || key === 'gunner') {
    // A brass folding rule, a pair of dye paddles, a covered vent pick.
    const vat = key === 'vats',
      rule = key === 'sluice';
    for (const side of [-1, 1]) {
      const a = -66 + side * 14;
      strip(vat ? 'bark' : rule ? 'brass' : 'pewter', a, -28, 16, 172, 6, -side * 0.078);
      if (vat) oval(side < 0 ? 'wine' : 'river', a + side * 6, y + 53, z + 12, 17, 31, 7, fixed);
      if (rule) for (let i = 0; i < 6; i++) strip('ink', a + side * 5, 47 - i * 9, i % 3 ? 7 : 13, 3, 10);
    }
    strip('leather', -66, -51, 91, 110, 15);
    strip('bark', -66, -13, 95, 30, 19);
    for (const x of [-103, -29]) oval('brass', x, y - 13, z + 23, 5, 5, 4, fixed);
  }
  if (['runner', 'semaphore', 'beacon', 'haul'].includes(key)) {
    const side = key === 'runner' ? 1 : -1;
    const x = side * 77;
    strip('leather', x, -73, 132, 133, 7);
    strip('bark', x, -79, 121, 108, 12);
    if (key !== 'haul') {
      strip('wool', x, -12, 103, 79, 14, 0.12);
      strip('scarlet', x + 24, 10, 13, 27, 19, 0.12);
    }
    strip('leather', x, -43, 138, 61, 22);
    strip('brass', x, -66, 23, 25, 27);
    strip('ink', x, -66, 12, 15, 30);
  }
}
