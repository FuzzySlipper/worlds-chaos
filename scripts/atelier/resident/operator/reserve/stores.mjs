// Carried equipment in the wardrobe only. Each rigid object moves with
// the belt or pack it hangs from, leaving both hands free to salute.
const { PI, sin, cos } = Math;
export function stores({ box, bar, stud, rod, panel, surface }, { name, rank }) {
  const pel = 'pelvis',
    spine = 'spine_04',
    officer = rank === 'officers';
  function roll() {
    const h = name === 'sergeant' ? 1497 : 1458;
    box('leather', [0, 1242, -189], [330, 305, 117]);
    box('hide', [0, 1319, -249], [330, 127, 13]);
    for (const x of [-104, 104]) {
      box('rubber', [x, 1250, -260], [33, 301, 14]);
      box('worn', [x, 1253, -272], [44, 35, 12]);
      box('leather', [x, 1253, -279], [27, 24, 7]);
    }
    // Tarred blanket with the cut end visible above each shoulder.
    const cloth = name === 'private' ? 'canvas' : name === 'engineer' ? 'rubber' : 'facing';
    rod(cloth, [-268, h, -190], [268, h, -190], 76, spine, 76, 16);
    for (const sign of [-1, 1]) {
      for (const r of [24, 45, 68])
        panel('leather', 24, 2, (u, v) => [
          sign * 270,
          h + (r + v * 4) * cos(u * 2 * PI),
          -190 + (r + v * 4) * sin(u * 2 * PI),
        ]);
      const x = sign * 164;
      rod('leather', [x - 16, h, -190], [x + 16, h, -190], 79, spine, 79, 16);
      box('worn', [x, h, -109], [36, 18, 8]);
      bar('leather', [x, 1380, -247], [x, 1449, -255], 24, 16);
    }
  }
  function rifle() {
    // Silhouette from the street. The butt and walnut fore-end sit on
    // the far side of the pack. Two bands cross the upper barrel.
    const side = name === 'private' ? -1 : 1;
    const at = (h, x = 0, z = 0) => [side * (0.348 * (h - 1144) + 8 + x), h, -311 + z];
    bar('hide', at(752, -26), at(964), 80, 56);
    bar('iron', at(733, -30), at(752, -26), 94, 55);
    bar('leather', at(964), at(1346), 48, 42);
    bar('hide', at(1310), at(1660), 30, 34);
    rod('iron', at(1036, 21), at(1916, 21), 14, spine, 11);
    rod('pitch', at(1887, 21), at(1925, 21), 16);
    for (const y of [1122, 1366, 1578, 1656]) bar('tin', at(y - 8, 10), at(y + 8, 10), 52, 43);
    bar('leather', at(941, -34), at(1533, -42), 19, 16);
  }
  function spade() {
    bar('hide', [-172, 1047, -282], [247, 1700, -276], 34, 26);
    bar('iron', [217, 1650, -275], [253, 1713, -276], 46, 31);
    bar('iron', [165, 1745, -276], [320, 1650, -276], 51, 34);
    bar('iron', [165, 1745, -276], [196, 1790, -276], 30, 33);
    bar('iron', [316, 1650, -276], [375, 1632, -276], 26, 28);
    bar('leather', [196, 922, -285], [-144, 1517, -285], 28, 35);
    bar('iron', [-136, 1495, -286], [-207, 1621, -286], 45, 30);
    bar('iron', [-200, 1571, -285], [-274, 1712, -285], 174, 19);
    bar('tin', [-267, 1707, -285], [-278, 1725, -285], 168, 20);
    bar('pitch', [-143, 1505, -306], [-260, 1695, -306], 19, 8);
  }
  function satchel() {
    const x = -115,
      y = 909;
    const z = 183;
    box('leather', [x, y, z], [197, 196, 76], pel, -0.055);
    box('hide', [x, y + 31, z + 42], [201, 135, 14], pel, -0.055);
    for (const c of [x - 53, x + 53]) {
      box('leather', [c, y + 63, z + 49], [22, 159, 17], pel, -0.055);
      box('brass', [c, y + 16, z + 60], [24, 20, 7], pel);
    }
    if (name === 'lieutenant') {
      rod('canvas', [x - 97, y + 102, z + 24], [x + 88, y + 114, z + 24], 19, pel);
      rod('leather', [x - 23, y + 107, z + 24], [x + 18, y + 110, z + 24], 21, pel);
    }
  }
  function sword() {
    const x = 193,
      z = 116;
    const axis = (t) => [x + 48 * t, 997 - 772 * t, z - 302 * t];
    for (const t of [0, 0.19]) bar('leather', [164 - t * 63, 1060, 84], axis(t), 23, 10, pel);
    // Scabbard with an iron shoe and two copper suspension rings.
    bar('pitch', axis(-0.032), axis(1), 38, 32, pel);
    for (const t of [0, 0.17, 0.95]) rod('worn', axis(t), axis(t + 0.038), 23, pel);
    rod('brass', axis(-0.056), axis(-0.009), 26, pel);
    const from = axis(-0.056),
      to = axis(-0.207);
    rod('rubber', from, to, 15, pel);
    for (const t of [-0.096, -0.142, -0.187]) rod('worn', axis(t - 0.006), axis(t + 0.006), 17, pel);
    stud('brass', to, [23, 17, 20], pel);
    const bow = (t) => [x - 5 + 44 * sin(t * PI), 1033 + 153 * t, z + 14 + t * 45 + 36 * sin(t * PI)];
    for (let j = 0; j < 9; j++) rod('brass', bow(j / 9), bow((j + 1) / 9), 7, pel);
    bar('worn', [157, 1030, z], [243, 1054, z + 31], 18, 52, pel);
    if (name === 'captain' || name === 'colonel') {
      rod('leather', to, [x + 51, 1004, z + 105], 7, pel);
      rod('facing', [x + 51, 1005, z + 105], [x + 66, 876, z + 108], 11, pel, 22);
    }
  }
  function survey() {
    const z = surface(-30, 1195) + 71;
    for (const side of [-1, 1]) {
      bar('leather', [side * 118, 1427, 136], [side * 41, 1236, z], 15, 9);
      const x = side * 38;
      rod('pitch', [x, 1260, z], [x, 1129, z + 12], 22, spine, 32);
      rod('worn', [x, 1224, z + 4], [x, 1204, z + 6], 29);
      rod('brass', [x, 1136, z + 11], [x, 1120, z + 13], 34);
    }
    box('iron', [0, 1201, z + 7], [82, 27, 17]);
    const a = [-201, 903, -232],
      b = [257, 1585, -241];
    rod('hide', a, b, 46);
    rod('worn', [228, 1543, -240], b, 51);
    rod('pitch', [-201, 903, -232], [-173, 946, -232], 50);
  }
  if (!officer) {
    roll();
    if (name === 'engineer') spade();
    else if (name === 'corporal') satchel();
    else rifle();
  } else {
    if (name === 'major') survey();
    else sword();
    if (name === 'lieutenant') satchel();
  }
}
