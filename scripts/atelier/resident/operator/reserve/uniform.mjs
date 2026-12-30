// Distinguish rank with the cut and large value changes at the shoulder
// and waist. All ranks keep the factory check and the same three dyes.
const { sin, cos, PI, max, min, abs } = Math;
const mix = (a, b, t) => a + (b - a) * t;
const clamp = (v) => min(1, max(0, v));

export function uniform({ panel, box, stud, rod, surface, shoulder, sleeve }, { name, rank }) {
  const officer = rank === 'officers',
    chief = name === 'colonel';
  const grade = { lieutenant: 1, captain: 2, major: 3, colonel: 4 }[name] ?? 0;
  const sergeant = name === 'sergeant',
    gunner = name === 'corporal';
  function ribbon(dye, from, to, width, lift, drop = 0) {
    const dx = to[0] - from[0],
      dy = to[1] - from[1],
      l = Math.hypot(dx, dy);
    const point = (u, v, inset = 0) => {
      const x = from[0] + dx * u - (dy / l) * width * (v - 0.5),
        y = from[1] + dy * u + (dx / l) * width * (v - 0.5) - drop * sin(PI * u);
      return [
        x,
        y,
        surface(x, y) + (typeof lift === 'function' ? lift(u) : lift) + 2 * sin(PI * v) - inset,
      ];
    };
    panel(dye, 27, 5, point);
    // Return the thick edges into the base coat when seen in profile.
    if (width > 32)
      for (const side of [0, 1]) panel(dye, 27, 2, (u, v) => point(u, side, 13 * v), 'spine_04', 0.7);
  }
  // Two turns over the shoulder, from the front of the coat to the
  // far side of the pack. Set the keepers across the ends of the straps.
  function strap(x, y, z, width, id) {
    const side = Math.sign(x);
    panel(id, 5, 26, (u, v) => {
      const px = mix(x, side * 143, v) + (u - 0.5) * width;
      const pz = mix(z, -156, v);
      const crest = shoulder(px, pz) + 10;
      const h = mix(y, 1421, v) + 43 * sin(PI * v);
      return [px, max(h, crest), pz];
    });
    box('leather', [x, y, z + 4], [width + 4, 22, 14]);
    box('worn', [x, y, z + 13], [width, 9, 6]);
  }
  function webbing(x, dx, width, id, lift, low = 1049) {
    const y = 1404;
    ribbon(id, [x, y], [dx, low], width, (u) => lift - 18 * clamp((u - 0.87) / 0.13));
    strap(x, y, surface(x, y) + lift, width, id);
    box('leather', [dx, low + 12, surface(dx, low + 12) + 16], [width + 7, 31, 21]);
  }
  function mantle() {
    // A heavier single drape hides the short service cape. Offset the
    // hem in the direction of its own normal all the way round the back.
    const point = (u, v, lift) => {
      const a = (0.022 + u * 0.956) * 2 * PI,
        s = sin(a),
        c = cos(a);
      const x = s * mix(88, 297, v),
        z = c * mix(110, 236, v);
      const edge = 1176 + 111 * c * c * (c > 0 ? 1 : -1);
      const h = mix(1468, edge, v);
      const y = max(h, shoulder(x, z) + 22 - 70 * v ** 6);
      const d = max(abs(z), abs(surface(x, y, Math.sign(c))) + 24);
      const depth = mix(abs(z), d, clamp((abs(c) - 0.25) * 3));
      const pleat = 5 * v * sin(12 * a) + lift;
      return [x + pleat * s, y + 0.43 * lift, Math.sign(c) * depth + pleat * c];
    };
    panel(
      'panel',
      84,
      23,
      (u, v) => point(u, 1 - v, 0),
      'spine_04',
      (u, v) => 0.73 + 0.2 * v + 0.054 * cos(u * 72),
    );
    panel('facing', 84, 3, (u, v) => point(u, 1 - 0.08 * v, 6));
    panel('worn', 84, 2, (u, v) => point(u, 0.91 - 0.021 * v, 8));
    for (const sign of [0, 1]) panel('facing', 3, 23, (u, v) => point(mix(sign, 0.5, u * 0.039), 1 - v, 7));
  }
  function boards() {
    for (const side of [-1, 1]) {
      const top = (u, v, off = 0) => {
        const x = side * mix(87, 215, u),
          z = mix(-53, 25, v);
        return [x, shoulder(x, z) + off + 18, z];
      };
      panel('pitch', 12, 5, (u, v) => top(u, v, 0));
      panel(grade > 1 ? 'worn' : 'tin', 12, 5, (u, v) => top(u, 0.04 + 0.92 * v, 4));
      panel('facing', 12, 4, (u, v) => top(0.03 + 0.94 * u, 0.12 + 0.76 * v, 7));
      for (let i = 0; i < grade; i++)
        panel('porcelain', 3, 4, (u, v) => top(0.82 - 0.16 * i + 0.075 * u, 0.19 + 0.62 * v, 11));
      for (const edge of [0, 1])
        panel('iron', 12, 3, (u, v) => {
          const [x, y, z] = top(u, edge);
          return [x, y - v * 23, z];
        });
      const end = top(0.93, 0.93, 4);
      const w = grade > 2 ? 49 : 35;
      box('worn', [end[0], end[1] - 16, end[2] - 29], [24, w, 73]);
      for (let i = 0; i < grade; i++)
        box('porcelain', [end[0] + side * 13, end[1] - 13, end[2] - 8 - i * 13], [5, w - 10, 7]);
    }
  }
  function sash() {
    // Keep the binding level around the waist even over a deep fold.
    const r = Array.from({ length: 65 }, (_, i) => {
      const a = (i * PI) / 32,
        dx = sin(a),
        dz = cos(a);
      let best = 156;
      for (let x = -183; x < 184; x += 9) {
        const z = surface(x, 1114, Math.sign(dz));
        best = max(best, dx * x + dz * z - 0.013 * (x * dz - z * dx) ** 2);
      }
      return best + 9;
    });
    const wrap = (u, v, off) => {
      const a = u * 2 * PI,
        dx = sin(a),
        dz = cos(a),
        radius = r[Math.round(u * 64)] + off;
      return [radius * dx, 1081 + 59 * v + 7 * dx - 6 * dz, radius * dz];
    };
    panel('facing', 64, 6, (u, v) => wrap(u, v, 0));
    for (const j of [0, 0.9]) panel(j ? 'pitch' : 'worn', 64, 2, (u, v) => wrap(u, j + 0.103 * v, 2));
    if (name === 'captain' || chief) {
      const start = chief ? [-46, 1313] : [-126, 1416],
        end = [115, 1091];
      // The baldric emerges under the cape and tucks into the sword frog.
      const fold = (t) => min(clamp((t - 0.07) / 0.25), clamp((0.96 - t) / 0.14));
      for (const [id, w, d] of [
        ['pitch', 64, 27],
        [chief ? 'worn' : 'facing', 55, 33],
        [chief ? 'leather' : 'oxide', 27, 36],
      ])
        ribbon(id, start, end, w, (t) => -22 + (d + 22) * fold(t));
      box('leather', [115, 1092, 186], [66, 42, 22], 'spine_04', -0.09);
      box('worn', [115, 1095, 201], [42, 23, 10], 'spine_04', -0.09);
    }
  }
  if (chief) mantle();
  if (sergeant || gunner)
    for (let i = 0; i < (sergeant ? 3 : 2); i++) sleeve('porcelain', 140 + 31 * i, 16, 42);
  if (officer) {
    boards();
    sleeve('facing', 141, 49, 0);
    sleeve('worn', 132, 8, 0);
    sleeve('worn', 192, 8, 0);
    if (!chief)
      for (const side of [-1, 1]) {
        const a = [side * 7, 1431],
          b = [side * 88, 1413];
        ribbon('facing', a, b, name === 'lieutenant' ? 56 : 43, 18);
        for (let j = 0; j < grade; j++) {
          const x = side * (18 + j * 17),
            y = 1432 - j * 4;
          ribbon('porcelain', [x, y - 16], [x, y + 11], 8, 23);
        }
      }
    for (let y = name === 'lieutenant' ? 1369 : 1291; y > 1140; y -= 63)
      for (const side of [-1, 1]) {
        const x = side * (name === 'lieutenant' ? 76 : 67);
        stud('brass', [x, y, surface(x, y) + 12], [8, 8, 6]);
      }
    sash();
    if (chief) {
      // Two weighty clasps on the shoulder drape.
      panel('panel', 9, 12, (u, v) => [
        (u - 0.5) * (65 + 37 * v),
        1455 - v * 170,
        127 + v * 108 + 4 * sin(u * PI),
      ]);
      for (let i = 0; i < 3; i++) box('facing', [0, 1422 - i * 46, 157 + i * 30], [60, 10, 14]);
      const chain = (height, drop, width, id) => {
        panel(id, 22, 4, (u, v) => [
          (u - 0.5) * 183,
          height - drop * 4 * u * (1 - u) + v * width,
          204 + 50 * 4 * u * (1 - u),
        ]);
      };
      chain(1377, 67, 9, 'brass');
      chain(1374, 79, 8, 'worn');
      for (const side of [-1, 1]) stud('brass', [side * 92, 1381, 205], [16, 16, 29]);
    }
  } else if (gunner) {
    webbing(116, -130, 51, 'leather', 13);
    for (let i = 0; i < 7; i++) {
      const x = 94 - i * 23,
        y = 1371 - i * 33,
        z = surface(x, y) + 24;
      rod('hide', [x - 18, y + 9, z], [x + 18, y - 9, z], 12);
      rod('worn', [x - 27, y + 14, z], [x - 17, y + 9, z], 12);
      rod('brass', [x + 15, y - 8, z], [x + 20, y - 10, z], 12);
    }
  } else if (name === 'private') {
    webbing(-134, 121, 43, 'canvas', 10);
    webbing(150, -118, 42, 'canvas', 16);
    box('worn', [0, 1222, surface(0, 1222) + 25], [51, 48, 12]);
    box('enamel', [0, 1222, surface(0, 1222) + 32], [38, 35, 6]);
    for (const x of [-8, 8]) box('porcelain', [x, 1222, surface(0, 1222) + 38], [9, 24, 4]);
  } else if (sergeant) {
    ribbon('worn', [-86, 1419], [-35, 1212], 9, 10, 19);
    ribbon('worn', [31, 1418], [-35, 1212], 8, 11, 12);
    const z = surface(-35, 1212) + 21;
    rod('tin', [-35, 1218, z], [-35, 1156, z], 9);
    box('pitch', [-35, 1180, z + 8], [12, 11, 2]);
  } else {
    for (const side of [-1, 1]) webbing(side * 116, side * 113, 34, 'leather', 14);
  }
}
