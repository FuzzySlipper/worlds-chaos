// The survey office and the ship's company share the blue compass
// rose stamped on the dining china. Keep the instrument edges broad.
const { PI, cos, sin, max } = Math,
  turn = 2 * PI;
export function strandKit(key, t) {
  const { patch, oval, front, anchor, strap, neck, waist, uniform } = t;
  const high = neck - 95;
  function rose(x, y, z, r, bind) {
    const bone = bind ?? anchor(x, y, z);
    oval('brass', x, y, z, r, r, 5, bone);
    oval('deep', x, y, z + 4, r * 0.84, r * 0.84, 3, bone);
    patch(
      'chalk',
      16,
      2,
      (u, v) => {
        const a = turn * u,
          d = r * (1 - v) * (Math.round(u * 16) % 2 ? 0.28 : 0.79);
        return [x + d * sin(a), y + d * cos(a), z + 8];
      },
      false,
      bone,
    );
    oval('gold', x, y, z + 10, 5, 5, 3, bone);
  }
  function panel(id, x, y, z, w, h, bind) {
    patch(id, 5, 4, (u, v) => [x + w * (u - 0.5), y + h * (v - 0.5), z + 2 * sin(PI * u)], false, bind);
  }
  function tube(id, a, b, r, bind) {
    const [x, y, z] = a,
      dx = b[0] - x,
      dy = b[1] - y,
      dz = b[2] - z;
    const length = Math.hypot(dx, dy);
    patch(
      id,
      14,
      6,
      (u, v) => {
        const d = v === 0 || v === 1 ? 0 : r,
          k = d * sin(turn * u);
        const f = v === 0 || v === 1 ? v : 0.005 + 0.99 * (v * 1.5 - 0.25);
        return [
          x + dx * f + (dy * k) / length,
          y + dy * f - (dx * k) / length,
          z + dz * f + d * cos(turn * u),
        ];
      },
      false,
      bind,
    );
  }
  function casework(x, y, width, sea = false) {
    const z = front(x, y) + 43,
      bind = anchor(x, waist, z);
    const skin = sea ? 'green' : 'leather';
    const h = sea ? 136 : 111;
    // Round the sides back against the hip and give the lid a rolled lip.
    function bag(u, v, d) {
      const a = turn * u;
      return [x + sin(a) * (width / 2 + d), y + (v - 0.5) * h, z + cos(a) * (40 + d)];
    }
    patch(skin, 32, 6, (u, v) => bag(u, v, 0), false, bind);
    for (const edge of [0, 1]) patch(skin, 32, 3, (u, v) => bag(u, edge, -v * 39), !edge, bind);
    patch(sea ? 'sea' : 'wood', 32, 4, (u, v) => bag(u, 0.64 + 0.37 * v, 4), false, bind);
    panel('brass', x, y + 14, z + 48, 26, 31, bind);
    panel('ink', x, y + 14, z + 51, 9, 11, bind);
    if (sea) {
      for (const side of [-1, 1]) panel('leather', x + side * 75, y, z + 36, 13, h, bind);
      panel('duck', x - 43, y - 22, z + 42, 39, 28, bind);
      for (let i = 0; i < 3; i++) panel('inkblue', x - 52 + i * 8, y - 22, z + 45, 4, 15, bind);
    }
  }
  function brassGlass(x, y, single) {
    const z = front(x, y) + 66,
      bind = anchor(x, y, z);
    for (const sign of single ? [0] : [-1, 1]) {
      const cx = x + sign * 39;
      function barrel(id, r, lo, hi) {
        tube(id, [cx + lo * 0.12, y + lo, z], [cx + hi * 0.12, y + hi, z], r, bind);
      }
      barrel('wood', 29, -77, 71);
      barrel('brass', 20, 68, 98);
      barrel('deep', 22, 90, 107);
      barrel('brass', 33, -79, -43);
      barrel('ink', 34, -86, -75);
      barrel('brass', 31, 42, 61);
    }
    if (!single) {
      panel('brass', x, y, z + 7, 47, 16, bind);
      oval('deep', x, y, z + 23, 13, 19, 13, bind);
    }
  }
  function line(x, y) {
    const z = front(x, y) + 54,
      bind = anchor(x, waist, z);
    for (let i = 0; i < 4; i++) {
      const r = 71 - i * 6;
      patch(
        i % 2 ? 'cane' : 'twine',
        32,
        6,
        (u, v) => {
          const a = turn * u,
            w = 7 * cos(turn * v);
          return [x + (r + w) * cos(a), y + (r + w + 26) * sin(a), z + i * 8 + 7 * sin(turn * v)];
        },
        false,
        bind,
      );
    }
    panel('leather', x, y + 74, z + 34, 33, 72, bind);
    oval('brass', x, y + 61, z + 37, 8, 8, 4, bind);
    tube('twine', [x - 18, y + 80, z + 9], [x - 26, y - 130, z + 32], 4, bind);
    // Different colours mark successive depths, with a plummet on the end.
    for (const [i, id] of ['lacquer', 'deep', 'chalk'].entries())
      panel(id, x - 30, y + 12 - 37 * i, z + 39, 27, 11, bind);
    tube('smoke', [x - 26, y - 114, z + 35], [x - 26, y - 176, z + 35], 15, bind);
    oval('nickel', x - 26, y - 175, z + 35, 17, 6, 16, bind);
  }
  if (key === 'garden') {
    strap('wood', -124, 62, waist - 14, 32, 19);
    casework(53, waist - 82, 222, true);
  } else if (key === 'transit') {
    for (const s of [-1, 1]) strap('leather', s * 97, s * 35, waist + 182, 15, 24);
    brassGlass(0, waist + 118, false);
    strap('wood', 119, -110, waist, 33, 16);
    casework(-103, waist - 68, 117);
  } else if (key === 'sounding' || key === 'pioneer') {
    line(key === 'pioneer' ? 85 : -66, waist - 85);
    const bind = anchor(101, neck, -115);
    tube('wood', [123, waist - 68, -127], [230, neck + 370, -121], 20, bind);
    const n = 18;
    for (let i = 0; i < n; i++) {
      const y = neck - 37 + 22 * i,
        x = 172 + i * 3.2;
      panel(i % 2 ? 'chalk' : 'lacquer', x, y, -102, 42, 23, bind);
      if (i % 2) panel('deep', x - 14, y, -99, 14, 4, bind);
    }
    tube('brass', [229, neck + 354, -122], [231, neck + 380, -122], 24, bind);
    strap(key === 'pioneer' ? 'duck' : 'leather', 131, -81, waist, 42, 24);
  } else if (key === 'stoker-bib' || key === 'nursery') {
    const garden = key === 'nursery';
    const bind = anchor(26, high, 177);
    const z = garden ? 240 : front(0, waist) + 40;
    if (garden) {
      for (const [i, c] of ['green', 'lacquer', 'paperIvory'].entries()) {
        panel('duck', -66 + 54 * i, waist + 86, z, 49, 93, bind);
        panel(c, -66 + 54 * i, waist + 114, z + 4, 36, 16, bind);
      }
    } else {
      for (const s of [-1, 1]) {
        const x = 43 * s;
        panel('smoke', x, waist + 118, z, 17, 130, bind);
        panel('nickel', x, waist + 180, z + 2, 45, 13, bind);
        for (const d of [-1, 1]) panel('nickel', x + 17 * d, waist + 197, z + 2, 12, 32, bind);
      }
    }
    panel(garden ? 'green' : 'deep', 0, waist + 50, z + 8, 213, 101, bind);
    for (const s of [-1, 1]) oval('brass', s * 92, waist + 89, z + 12, 6, 6, 3, bind);
  } else if (key === 'larder' || key === 'seals') {
    const x = 85,
      y = waist - 53,
      z = key === 'seals' ? front(x, y) + 57 : 256,
      bind = anchor(x, waist, z);
    if (key === 'seals') {
      strap('leather', -120, 91, waist, 25, 27);
      casework(83, y - 45, 137);
      rose(83, y - 24, z + 41, 21, bind);
    } else {
      for (let i = 0; i < 3; i++) {
        const a = x - 38 + 38 * i,
          h = y - i * 16;
        tube('brass', [x, waist + 13, z], [a, h + 14, z], 3, bind);
        patch(
          'brass',
          16,
          6,
          (u, v) => [
            a + (16 + 4 * sin(v * turn)) * cos(u * turn),
            h + (18 + 4 * sin(v * turn)) * sin(u * turn),
            z + 4 * cos(v * turn),
          ],
          true,
          bind,
        );
        panel('brass', a, h - 47, z, 8, 64, bind);
        panel('gold', a + 7, h - 72, z, 15, 11, bind);
      }
    }
  } else if (key === 'packet-master' || key === 'collector') {
    const start = [-89, waist + 156],
      end = [-30, waist + 17];
    t.tape('brass', start, end, 6, 22, front, 42);
    rose(-89, waist + 156, front(-89, waist + 156) + 26, 15);
  } else if (key === 'landing') {
    strap('chalk', -126, 96, waist, 63, 22);
    strap('duck', 126, -96, waist, 55, 28);
    for (const s of [-1, 1]) casework(s * 85, waist - 62, 138);
    rose(0, waist + 142, front(0, waist + 142) + 45, 32);
  } else if (key === 'river-major' || key === 'sextant') {
    const major = key === 'river-major';
    strap(major ? 'inkblue' : 'leather', -127, 106, waist, major ? 70 : 33, 25);
    if (major) {
      strap('brass', -127, 106, waist, 8, 30);
      const bind = anchor(-131, waist, 165);
      tube('deep', [-134, waist - 19, 153], [-264, waist - 507, -35], 22, bind);
      tube('wood', [-138, waist - 25, 156], [-113, waist + 118, 181], 16, bind);
      oval('brass', -139, waist + 8, 167, 55, 10, 24, bind);
      oval('gold', -112, waist + 103, 180, 21, 21, 17, bind);
      casework(91, waist - 84, 128);
    } else {
      // Brass sextant with an open frame and a bright index mirror.
      const x = 55,
        y = waist + 154,
        z = front(x, y) + 64,
        bind = anchor(x, y, z);
      const at = (a) => [x + 126 * sin(a), y - 126 * cos(a), z];
      for (const a of [-0.78, 0.04, 0.78]) tube('brass', [x, y, z], at(a), 7, bind);
      patch(
        'brass',
        30,
        2,
        (u, v) => {
          const a = (u - 0.5) * 1.64,
            r = 121 + v * 18;
          return [x + r * sin(a), y - r * cos(a), z + 2];
        },
        false,
        bind,
      );
      for (let i = 0; i <= 12; i++) {
        const [u, h] = at(i * 0.13 - 0.78);
        panel('deep', u, h - 4, z + 6, 4, 7, bind);
      }
      oval('brass', x, y, z, 17, 17, 8, bind);
      panel('sea', x - 31, y - 42, z + 8, 21, 33, bind);
      brassGlass(-88, waist - 65, true);
    }
  }
  if (uniform) rose(0, waist, front(0, waist) + 52, 29);
}
