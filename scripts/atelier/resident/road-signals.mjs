// The miller and the wind reader both use six lengths of sailcloth.
// Keep the spindle fixed to the back frame. Each spar turns in front of it.
import { liftJoint, pivotJoint } from './ratchet.mjs';
const { PI, sin, cos, min, max, round } = Math;
const turn = 2 * PI;
const duration = (clip) => max(...clip.listSamplers().map((s) => s.getInput().getArray().at(-1)));

function staff({ patch, oval }, fixed, tip, y, z) {
  function pole(id, rise, radius, length) {
    patch(
      id,
      10,
      5,
      (u, v) => {
        const h = rise - length * (1 - v);
        return [tip + h * 0.105 + sin(u * turn) * radius, y + h, z + cos(u * turn) * radius];
      },
      false,
      fixed,
    );
  }
  pole('ash', 0, 11, 557);
  for (const i of [0, -71, -290, -411, -505]) pole('braid', i, 13, 17);
  oval('brass', tip, y, z, 15, 23, 16, fixed);
}

export function sailGauge(tools) {
  const { doc, notions, patch, oval } = tools;
  const start = notions.positions.length / 3;
  const x = 249,
    y = 1623,
    z = -42;
  const { fixed, move } = pivotJoint(doc, 'Wind gauge', 'spine_04', x, y, z, function* (clip) {
    const walk = clip.getName() === 'Walk';
    const length = duration(clip);
    for (let i = 0; i <= 96; i++) {
      const t = i / 96;
      yield [t * length, turn * t * (walk ? 1 : 3) - 0.55 * sin(turn * t * 2)];
    }
  });
  staff(tools, fixed, x, y, z - 29);
  oval('brass', x, y, z - 17, 11, 11, 24, fixed);
  for (let i = 0; i < 6; i++) {
    const a = (i * turn) / 6;
    const local = (r, w, d) => [x + r * sin(a) + w * cos(a), y + r * cos(a) - w * sin(a), z + d];
    patch('ash', 2, 8, (u, v) => local(7 + 104 * v, 7 * (u - 0.5), 1), false, move);
    // The leech bows away from the spar. Red hems show which edge is out.
    const sail = (u, v) => local(25 + 80 * v, u * (13 + 22 * v), -3 - 8 * u + 6 * sin(PI * u));
    patch('ivory', 5, 7, sail, false, move);
    patch(
      'poppy',
      5,
      2,
      (u, v) => {
        const [px, py, pz] = sail(u, 0.81 + v * 0.12);
        return [px, py, pz + 2];
      },
      false,
      move,
    );
  }
  oval('sole', x, y, z + 1, 22, 22, 6, move);
  oval('brass', x, y, z + 6, 16, 16, 9, move);
  oval('madder', x, y, z + 13, 9, 9, 4, move);
  notions.rigidDial = { start, count: notions.positions.length / 3 - start };
}

// A small field version of the forked signal cloth above the meeting
// hall. Number the stays from the staff out. The ripple reaches the
// narrower lower tail a little later, and the pole never moves in its socket.
export function standard(tools) {
  const { doc, patch, oval } = tools;
  const x = 183,
    y = 1850,
    z = -128;

  // Both lengths share the first three spans, like the paired ribbons
  // above the hall. The short tail finishes before the last crest.
  const length = 336,
    stays = [];
  for (let i = 1; i <= 3; i++) {
    const reach = i / 3;
    const { fixed, move } = liftJoint(
      doc,
      'Banner ' + i,
      'spine_04',
      x + reach * length,
      y,
      z,
      function* (clip) {
        const seconds = duration(clip);
        const cycles = clip.getName() === 'Walk' ? 1 : 5;
        for (let j = 0; j <= 64; j++) {
          const phase = turn * ((j * cycles) / 64 - 0.78 * reach);
          yield [(seconds * j) / 64, reach * (27 * sin(phase) + 6 * sin(2 * phase))];
        }
      },
    );
    if (i === 1) {
      staff(tools, fixed, x, y, z);
      oval('gold', x, y + 21, z, 9, 19, 9, fixed);
      stays.push(fixed);
    }
    stays.push(move);
  }
  const bind = (px) => {
    const t = min(3, max(0, (3 * (px - x)) / length));
    const k = min(2, Math.floor(t));
    return { j: [stays[k].j[0], stays[k + 1].j[0], 0, 0], w: [1 - (t - k), t - k, 0, 0] };
  };
  function streamer(tail) {
    const span = tail ? 229 : length;
    const base = y - (tail ? 117 : 36);
    function sheet(id, start, end, lo, hi, d) {
      patch(
        id,
        max(3, round(24 * (end - start))),
        6,
        (u, v) => {
          const t = start + (end - start) * u;
          const h = lo + v * (hi - lo);
          const notch = (1 - 2 * Math.abs(h - 0.5)) * max(0, t - 0.77);
          const s = t - notch;
          return [
            x + s * span - 7,
            base + (h - 0.5) * (tail ? 52 : 95) * (1 - 0.28 * s) - s * 31 + 7 * sin(s * turn),
            z + d + 22 * sin(7 * s) - 53 * s,
          ];
        },
        false,
        bind,
      );
    }
    sheet(tail ? 'panel' : 'facing', 0, 1, 0, 1, 0);
    sheet('gold', 0.02, 0.067, 0, 1, 4);
    sheet('earBand', 0.09, 0.35, 0, 1, 5);
    for (const lo of [0, 0.91]) sheet(tail ? 'facing' : 'ivory', 0.34, 0.96, lo, lo + 0.09, 5);
  }
  streamer(0);
  streamer(1);
}
