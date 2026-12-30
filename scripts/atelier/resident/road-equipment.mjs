// Every load has to travel. A map rides in a sealed tube and the
// household hanging goes on the front of a travelling bag.
const { PI, sin, cos, max, min, abs } = Math;
const turn = 2 * PI;
const mix = (a, b, t) => a + (b - a) * t;

export function outfit(key, tools) {
  const { uniform, patch, oval, anchor, front, depth, strip, drape, sling, waist, neck, design, band } =
    tools;
  const heavy = key === 'iron-rider',
    captain = key === 'trail-captain';
  const dark = heavy || captain ? 'scales' : 'leather';
  function cylinder(id, from, to, r, bind) {
    const [x, y, z] = from,
      dx = to[0] - x,
      dy = to[1] - y,
      dz = to[2] - z;
    const length = Math.hypot(dx, dy);
    patch(
      id,
      12,
      5,
      (u, t) => {
        const v = t === 0 || t === 1 ? t : 0.012 + ((t - 0.2) * 0.976) / 0.6;
        const w = r * sin(turn * u),
          l = v < 0.01 ? 0 : v > 0.99 ? 0 : 1;
        return [
          x + dx * v + (dy * w * l) / length,
          y + dy * v - (dx * w * l) / length,
          z + dz * v + r * cos(turn * u) * l,
        ];
      },
      false,
      bind,
    );
  }
  function cloth(id, x, y, w, h, lift) {
    patch(
      id,
      22,
      24,
      (u, v) => {
        const a = x + (u - 0.5) * w,
          b = y + (v - 0.5) * h;
        return [a, b, max(front(a, b) + lift, 180 + lift - 23 * (a / 172) ** 2) + 5 * sin(PI * 4 * u + v)];
      },
      false,
      drape,
    );
  }
  function story(size) {
    const h = waist - size / 2 - 32;
    cloth('sole', 0, h - 6, size + 21, size + 25, 17);
    cloth(design + 'Cloth', 0, h, size, size, 25);
    for (let i = -6; i <= 6; i++) {
      const x = (i * size) / 14,
        y = h - size * 0.5 - 5,
        z = front(x, y) + 31;
      oval(i % 2 ? 'ivory' : 'saffron', x, y - 15, z, 5, 21, 4, drape(x, y, z));
    }
  }
  // Smaller loads hang from one loop on the right hip.
  function purse(x, body) {
    const y = waist - 83,
      z = front(x, y) + 28;
    const fixed = anchor(x, waist, z);
    const rect = (id, dy, w, h, d) =>
      patch(
        id,
        12,
        8,
        (u, v) => [x + w * (u - 0.5), y + dy + (v - 0.5) * h, z + d + 6 * sin(PI * u)],
        false,
        fixed,
      );
    rect('sole', 0, 103, 138, 0);
    rect(body, 1, 97, 130, 3);
    rect(band, 21, 106, 62, 11);
    rect('leather', -11, 24, 60, 17);
    oval('brass', x, y - 21, z + 23, 8, 8, 5, fixed);
  }
  function rings(x) {
    const y = waist - 74,
      z = front(x, y) + 35;
    const fixed = anchor(x, waist, z);
    for (let i = 0; i < 4; i++)
      patch(
        i === 2 ? 'brass' : 'ash',
        24,
        7,
        (u, v) => {
          const r = 61 - i * 3 + 6 * sin(v * turn);
          return [x + r * cos(u * turn), y + (r + 23) * sin(u * turn), z + i * 8 + 6 * cos(v * turn)];
        },
        true,
        fixed,
      );
    oval('leather', x, y + 68, z + 13, 17, 39, 28, fixed);
    oval('brass', x, y + 57, z + 41, 7, 7, 4, fixed);
  }
  function tube() {
    // A cylindrical case slung across the back. Keep a finger's width
    // between the tied cap and the crown of the hat.
    const fixed = anchor(0, neck - 80, -162);
    const at = (t) => [241 - 437 * t, neck + 176 - 497 * t, -199 - 14 * t];
    const big = key === 'remount';
    const r = big ? 64 : 46;
    cylinder(big ? 'lake' : 'leather', at(0), at(1), r, fixed);
    for (const t of [0.023, 0.18, 0.76, 0.91])
      cylinder(big ? 'sole' : 'brass', at(t), at(t + 0.07), r + 6, fixed);
    oval(big ? 'madder' : 'brass', ...at(0.023), r * 0.73, r * 0.73, r, fixed);
    sling('leather', 129, -126, waist + 12, 63, 21);
    sling('hide', 129, -126, waist + 12, 43, 26);
    for (const v of [0.11, 0.78]) {
      const x = mix(129, -126, v),
        y = mix(neck, waist + 12, v);
      oval('brass', x, y, front(x, y) + 31, 8, 8, 4);
    }
  }
  function armour() {
    // Separate lames overlap on a padded coat. The scout has only a
    // hide crossbelt, while the captain and lancer have iron shoulders.
    const scout = key === 'advance';
    const width = heavy ? 163 : captain ? 145 : 126;
    if (!scout) {
      if (!captain) {
        // A rolled neck guard above the first row of plates.
        const plate = (u, v, d) => tools.shoulders(0.5 + (u - 0.5) * 0.17, v, d);
        patch(heavy ? 'iron' : 'leather', 16, 7, (u, v) => plate(u, v, 11));
        patch('rim', 16, 2, (u, v) => plate(u, v * 0.09, 14));
        for (const u of [0.25, 0.5, 0.75]) oval('brass', ...plate(u, 0.22, 15), 5, 5, 4);
      }
      const rows = heavy ? 4 : 3;
      for (let i = 0; i < rows; i++) {
        const h = (neck - waist - 43) / rows;
        const lo = waist + 39 + h * i;
        const section = (u, v, rise) => {
          const x = (u - 0.5) * 2 * (width - 13 * i);
          const y = lo + (h + 8) * v + 13 * (2 * u - 1) ** 2;
          return [x, y, front(x, y) + rise + 7 * (1 - v)];
        };
        patch(dark, 22, 8, (u, v) => section(u, v, 11));
        patch('rim', 22, 2, (u, v) => section(u, v * 0.075, 15));
      }
    }
    for (const side of [-1, 1]) {
      // Each saddle skirt has its own binding and follows one thigh.
      if (heavy || captain)
        for (let i = 0; i < (heavy ? 3 : 2); i++) {
          const skirt = (u, v, d) => {
            const x = side * (48 + u * 135 + 9 * i);
            const y = waist - 118 - 52 * i + v * 58 + 13 * u;
            return [x, y, front(x, y) + d + 6 * (1 - v)];
          };
          patch('scales', 14, 6, (u, v) => skirt(u, v, 18), side < 0, drape);
          patch('brass', 14, 2, (u, v) => skirt(u, v * 0.078, 22), side < 0, drape);
        }
      if (!scout) {
        // The cap is fixed to the upper arm. Overlap the next plate on
        // the outside and let its lower edge follow the turn of the arm.
        const w = heavy ? 134 : captain ? 119 : 111;
        const mount = anchor(side * 205, neck, -10);
        const plate = (u, t, lift) => {
          const a = u * PI,
            radius = w + lift + 13 * t;
          return [
            side * (116 + radius * sin(a)),
            neck + 15 + 43 * sin(a) - 39 * t,
            (147 + lift) * cos(a) - 6,
          ];
        };
        patch(
          'iron',
          20,
          6,
          (u, v) => {
            const [x, y, z] = plate(u, 0, 0);
            return [mix(x, side * 116, v), y + 16 * sin(PI * v) + 9 * v, z * (1 - 0.47 * v)];
          },
          side < 0,
          mount,
        );
        for (let n = 0; n < (heavy ? 3 : 2); n++) {
          const scale = (u, v, d) => plate(u, n + v, d + 3 * n + 5 * v);
          patch(
            heavy ? 'iron' : captain ? 'scales' : 'leather',
            22,
            6,
            (u, v) => scale(u, 1 - v, 0),
            side < 0,
            mount,
          );
          patch(captain ? 'gold' : 'brass', 22, 2, (u, v) => scale(u, 1 - 0.11 * v, 3), side < 0, mount);
          for (const t of [0.066, 0.32, 0.68, 0.934]) oval('brass', ...scale(t, 0.4, 3), 6, 6, 6, mount);
        }
      }
    }
    // The recognition stripe runs through every issue in the same place.
    sling('sole', -126, 111, waist + 4, 98, 28);
    sling('facing', -126, 111, waist + 4, 86, 33);
    sling(captain ? 'gold' : band, -126, 111, waist + 4, captain ? 16 : 32, 38, 4);
    const x = -50,
      y = mix(neck, waist + 4, 0.32),
      z = front(x, y) + 52;
    oval('brass', x, y, z, 32, 32, 7);
    oval('sole', x, y, z + 6, 24, 24, 6);
    oval('gold', x, y, z + 12, 15, 15, 5);
    if (scout || heavy) {
      // A short row of capped cartridges in the leather carrier.
      sling('leather', 140, -39, waist + 25, 62, 52);
      for (let i = 0; i < 6; i++) {
        const a = 105 - 15 * i,
          b = neck - 57 - i * 24,
          c = front(a, b) + 68;
        const fixed = anchor(a, b, c);
        cylinder('hide', [a - 25, b + 18, c], [a + 27, b - 18, c], 10, fixed);
        oval('brass', a - 19, b + 14, c + 3, 10, 10, 9, fixed);
      }
    }
    purse(98, 'hide');
    if (captain || key === 'wind-banner') {
      // A short, curved sidearm in a leather scabbard. Lie it against
      // the left skirt so the free hand can pass it on a stride.
      const grip = anchor(-131, waist, 152);
      const sheath = (u, v, r) => {
        const x = -138 - 113 * v - v * v * 36;
        const y = waist - 19 - 438 * v;
        return [x + (r - 9 * v) * sin(turn * u), y, 156 - v * 179 + (r - 10 * v) * cos(turn * u)];
      };
      patch('sole', 12, 26, (u, v) => sheath(u, 1 - v, 23), false, grip);
      for (const t of [0.021, 0.26, 0.922])
        patch('brass', 12, 4, (u, v) => sheath(u, t + 0.065 * (1 - v), 28), false, grip);
      cylinder('leather', [-139, waist - 40, 156], [-94, waist + 111, 181], 17, grip);
      oval('brass', -136, waist + 5, 163, 60, 9, 21, grip);
      oval('gold', -97, waist + 105, 181, 19, 19, 17, grip);
    }
  }
  if (uniform) armour();
  else if (['swifts', 'knotwork', 'three-ears', 'nine-wagons'].includes(key))
    story(key === 'nine-wagons' ? 279 : 241);
  else if (key === 'saddler') {
    for (const side of [-1, 1]) {
      sling('sole', side * 103, side * 89, waist + 2, 52, 18);
      sling('hide', side * 103, side * 89, waist + 2, 34, 21);
      for (let i = 0; i < 3; i++) {
        const y = neck - 64 - 68 * i,
          x = side * (99 - 4 * i);
        oval('brass', x, y, front(x, y) + 24, 6, 6, 5);
      }
    }
    for (const h of [waist + 105, waist + 174]) strip('leather', [-96, h], [96, h], 36, 19);
    rings(-79);
    purse(87, 'hide');
  } else if (key === 'spokes') {
    cloth('leather', 0, waist - 22, 263, 512, 10);
    cloth('hide', 0, waist + 134, 234, 173, 15);
    cloth('wheelCloth', 0, waist - 150, 188, 181, 23);
    for (const x of [-99, 99]) {
      sling('hide', x * 1.19, x, waist + 136, 39, 16);
      oval('brass', x, waist + 171, front(x, waist + 171) + 25, 10, 10, 4);
    }
    const fixed = anchor(-73, waist, 213);
    for (const sign of [-1, 1])
      cylinder('rim', [-68, waist + 171, 208], [-68 + sign * 41, waist + 23, 218], 9, fixed);
    oval('gold', -68, waist + 167, 215, 17, 17, 6, fixed);
  } else if (key === 'drover') rings(-82);
  else if (key === 'skeins' || key === 'loft') {
    for (let i = 0; i < 5; i++) {
      const x = -123 + 28 * i,
        y = waist - 70,
        z = front(x, y) + 43;
      const fixed = anchor(x, waist, z);
      oval(['madder', 'lapis', 'saffron', 'lake', 'plum'][i], x, y, z, 15, 54 + (i % 2) * 9, 16, fixed);
      oval('ivory', x, y + 16, z, 17, 7, 17, fixed);
    }
  } else purse(-95, 'hide');
  if (key === 'wayfinder' || key === 'remount') tube();
  // A square of the home weaving on the back, large enough to see when
  // following the line of riders. The mill and standard frames sit over it.
  if (uniform || key === 'windward' || key === 'wayfinder') {
    const h = min(220, neck - waist - 65);
    patch(design + 'Cloth', 18, 18, (u, v) => {
      const x = (0.5 - u) * h,
        y = waist + 57 + v * h;
      return [x, y, depth(x, y, -1) - 21];
    });
  }
  if (key === 'windward' || key === 'wind-banner') {
    sling('leather', 133, 54, waist, 47, 24);
    for (const [x, y] of [
      [112, neck - 87],
      [76, waist + 71],
    ])
      oval('brass', x, y, front(x, y) + 29, 11, 11, 4);
    cylinder('hide', [117, waist, -114], [215, neck + 59, -104], 30, anchor(122, neck, -117));
  }
}
