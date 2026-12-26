// Upper-body tailoring and ornaments from the portrait study, extended to
// the wearer's waist and hem. Dimensions in mm right, down and forward of the eyes.
import * as T from 'three';
const vec = (...v) => new T.Vector3(...v);
const { cos, sin, PI, max, min } = Math;
export function costume(s, rig, emit) {
  const y0 = rig.eye.y;
  const shift = [0.002, -0.022, -0.014],
    styles = ['#203559', '#245652', '#772434'];
  const add = (g, k, m, opts = {}) => emit(g, k === 3 ? 'fittings' : 'facing', m, opts);
  const point = (x, y, z) => vec(0.001 * x + rig.eye.x, y0 - 0.001 * y, z * 0.001 + rig.eye.z);
  const brass = '#ac7730',
    flax = '#e1cda0',
    shadow = '#30212a',
    cloth = styles[s];
  const width = [1.04, 0.94, 0.865][s],
    depth = [1.13, 0.94, 0.86][s];
  const dy = shift[s] * 1e3,
    dx = [1, 0.86, 0.88][s],
    zee = [-1, 15, 5][s];
  const rows = (arr, c, k = 0, wrinkle = 0, paint) => {
    let verts = [],
      faces = [],
      tex = [],
      n = 48;
    arr.forEach(([y, rx, rz, off, front = 0], j) => {
      for (let i = 0; i <= n; i++) {
        let a = 2 * PI * (i / n - 0.5),
          r =
            1 +
            wrinkle *
              (0.056 * sin(17 * a + 0.016 * y) + 0.045 * cos(a * 9 - y * 0.042) + 0.026 * sin(a * 8 + y * 0.075));
        let p = point(rx * sin(a) * r, y + front * Math.pow(max(0, cos(a)), 2), off + rz * cos(a) * r);
        verts.push(...p.toArray());
        tex.push(i / n, j / (arr.length - 1));
        if (j && i) {
          let b = i - 1 + (n + 1) * (j - 1);
          faces.push(b, b + n + 1, b + 1, b + 1, b + n + 1, b + n + 2);
        }
      }
    });
    let geo = new T.BufferGeometry();
    geo.setAttribute('position', new T.Float32BufferAttribute(verts, 3));
    geo.setAttribute('uv', new T.Float32BufferAttribute(tex, 2));
    geo.setIndex(faces);
    geo.computeVertexNormals();
    add(geo, k, new T.Color(c), { paint });
  };
  const orb = (p, x, y, z, c, k = 3) => {
    let g = new T.SphereGeometry(1, 10, 6);
    g.scale(x / 1000, y / 1000, z / 1000);
    g.translate(...p.toArray());
    add(g, k, new T.Color(c));
  };
  const line = (path, r, c, k = 3) =>
    add(new T.TubeGeometry(new T.CatmullRomCurve3(path), max(6, path.length), r * 0.001, 5, false), k, new T.Color(c));
  const coat = [
    [121, 65, 55, -97, 25],
    [136, 101, 80, -96, 30],
    [152, 154, 88, -91, 34],
    [169, 199, 99, -85, 36],
    [181, 221, 113, -83, 34],
    [204, 222, 123, -75, 32],
    [246, 215, 140, -71, 24],
    [279, 204, 158, -72, 18],
    [350, 196, 159, -73, 8],
    [409, 187, 151, -68, 0],
  ].map(([y, w, d, z, b]) => [y + dy, w * width, d * depth, z + zee, b]);
  const hip = (y0 - rig.joint('pelvis').y) * 1000;
  const waist = hip - 125;
  const tail = s === 1 ? hip + 108 : hip + 139;
  const girth = s === 0 ? 191 : s === 1 ? 143 : 126;
  coat.push(
    [waist - 36, girth + 5, girth * 0.77, -58 + zee, 0],
    [waist, girth, girth * 0.78, -58 + zee, 0],
    [waist + 26, girth + 3, girth * 0.81, -58 + zee, 0],
    [hip - 25, girth + 26, girth * 0.89, -62 + zee, 0],
    [hip + 18, girth + 39, girth * 0.94, -62 + zee, 0],
    [tail - 35, girth + 49, girth * 0.95, -64 + zee, 0],
    [tail, girth + 55, girth * 0.98, -65 + zee, 0],
    [tail + 6, girth + 53, girth * 0.98, -65 + zee, 0],
    [tail + 9, girth + 38, girth * 0.86, -65 + zee, 0],
  );
  rows(coat, cloth, 0, 0.49, 'coat');
  rows(
    [
      [waist - 20, girth + 11, girth * 0.86, -58 + zee],
      [waist - 16, girth + 12, girth * 0.87, -58 + zee],
      [waist + 20, girth + 14, girth * 0.88, -58 + zee],
      [waist + 24, girth + 9, girth * 0.85, -58 + zee],
    ],
    '#472821',
  );
  orb(point(0, waist, girth * 0.89 - 55 + zee), 29, 25, 8, brass);
  orb(point(0, waist, girth * 0.89 - 51 + zee), 19, 17, 8, shadow);
  rows(
    [
      [tail - 14, girth + 56, girth * 0.99, -65 + zee],
      [tail - 8, girth + 56, girth * 0.99, -65 + zee],
    ],
    s === 1 ? '#ab8e4b' : '#9b352a',
    3,
  );
  if (s === 1) {
    const low = y0 * 1000 - 162;
    const skirt = [
      [hip, 171, 133, -45],
      [hip + 128, 209, 161, -45],
      [hip + 242, 241, 203, -48],
      [low - 171, 297, 242, -55],
      [low - 100, 322, 265, -55],
      [low - 35, 341, 275, -55],
      [low, 346, 276, -55],
      [low + 3, 335, 267, -55],
    ];
    rows(skirt, '#293e42', 0, 1.65, 'skirt');
    rows(
      [
        [low - 48, 341, 275, -55],
        [low - 35, 345, 278, -55],
      ],
      '#af8240',
      3,
      1.65,
    );
  }
  const collar = (a, c, k = 0, v = 0.05) =>
    rows(
      a.map(([y, w, d, z, b = 0]) => [y + dy, w * dx, d * dx, z + zee, b]),
      c,
      k,
      v,
    );
  const facing = s === 0 ? '#942c2e' : s === 1 ? '#17453d' : '#4b2330';
  collar(
    [
      [126, 62, 60, -91, 33],
      [119, 88, 79, -88, 37],
      [127, 95, 92, -84, 38],
      [150, 101, 100, -83, 34],
      [168, 110, 104, -79, 33],
      [179, 112, 107, -77, 33],
    ],
    facing,
    0,
    0.15,
  );
  collar(
    [
      [119, 89, 81, -88, 37],
      [121, 94, 90, -86, 37],
      [125, 96, 93, -85, 37],
    ],
    s === 1 || s === 2 ? flax : brass,
    3,
  );
  collar(
    [
      [168, 110, 105, -79, 33],
      [172, 113, 107, -78, 33],
    ],
    brass,
    3,
  );
  if (s === 1 || s === 2) {
    collar(
      [
        [113, 70, 63, -90, 38],
        [117, 86, 78, -88, 38],
        [120, 88, 84, -88, 38],
      ],
      '#fff0cd',
      0,
      0.4,
    );
  }
  const seamZ = (yy) => {
    let j = 1;
    while (j < coat.length - 1 && coat[j][0] + coat[j][4] < yy) j++;
    let a = coat[j - 1],
      b = coat[j],
      v = (yy - a[0] - a[4]) / (b[0] + b[4] - a[0] - a[4]);
    return (a[2] + a[3]) * (1 - v) + (b[2] + b[3]) * v + 5;
  };
  const pin = point(0, 181 + dy, dx * 106 - 79 + zee + 6);
  orb(pin, 14, 15, 5, brass);
  orb(pin.clone().add(vec(0, 0, 0.004)), 9, 10, 4, s === 0 ? brass : '#75231d');
  const braid = [204, 223, 242, 263, 285, 350, 409, waist - 23].map((y) => point(0, y + dy, seamZ(y + dy)));
  line(braid, 2.5, brass);
  for (let y = 229; y < waist - 30; y += 46) orb(point(10, y + dy, seamZ(y + dy) + 2), 9, 9, 6, brass);
  // Follow the front of the coat with shaped trim and folds.
  function roll(x, y, t = 0) {
    let z = 0;
    for (let j = 1; j < coat.length; j++) {
      let a = coat[j - 1],
        b = coat[j];
      let F = (p) => Math.sqrt(max(0, 1 - (x / p[1]) ** 2));
      let ay = a[0] + a[4] * F(a) ** 2,
        by = b[0] + b[4] * F(b) ** 2;
      if (by < y && j !== coat.length - 1) continue;
      const k = max(0, (y - ay) / (by - ay));
      z = (a[2] * F(a) + a[3]) * (1 - k) + (b[2] * F(b) + b[3]) * k;
      break;
    }
    return point(x, y, z + t);
  }
  const along = (f) => Array.from({ length: 21 }, (_, i) => f(i / 20));
  function clothStrip(path, w, c, lip, k = 0) {
    const edge = [],
      top = [],
      idx = [],
      geo = new T.BufferGeometry();
    const vertices = [];
    for (let i = 0; i < path.length; i++) {
      let [x, y, t] = path[i],
        r = typeof w === 'number' ? w : w(i / (path.length - 1));
      const [a, b] = path[max(0, i - 1)],
        [e, f] = path[min(i + 1, path.length - 1)];
      const ang = Math.atan2(f - b, e - a);
      for (let j = 0; j < 5; j++) {
        const d = r * (j / 2 - 1),
          p = roll(x + d * sin(ang), y - d * cos(ang), t + (j === 2 ? 3 : 0));
        if (j === 0) edge.push(p);
        if (j === 4) top.push(p);
        vertices.push(...p.toArray());
        const l = i * 5 + j;
        if (j && i) idx.push(l - 6, l - 1, l, l, l - 5, l - 6);
      }
    }
    geo.setAttribute('position', new T.Float32BufferAttribute(vertices, 3));
    geo.setIndex(idx);
    geo.computeVertexNormals();
    add(geo, k, new T.Color(c));
    if (lip) {
      line(edge, 2.4, lip);
      line(top, 2.4, lip);
    }
  }
  if (s === 0) {
    rows(
      [
        [-152, 1, 1, -62],
        [-148, 89, 95, -62],
        [-144, 100, 107, -62],
        [-138, 102, 111, -62],
        [-110, 98, 108, -62],
        [-71, 95, 105, -62],
        [-43, 92, 103, -62, -5],
        [-39, 85, 96, -62, -5],
      ],
      '#1e3045',
      0,
      0.1,
      'cap',
    );
    rows(
      [
        [-145, 101, 109, -62],
        [-139, 104, 113, -62],
        [-134, 104, 113, -62],
      ],
      '#902d2a',
    );
    rows(
      [
        [-70, 97, 107, -62],
        [-64, 97, 107, -62],
        [-43, 94, 105, -62, -5],
      ],
      '#322632',
    );
    rows(
      [
        [-68, 98, 108, -62],
        [-64, 98, 108, -62],
      ],
      brass,
      3,
    );
    rows(
      [
        [-47, 95, 106, -62, -5],
        [-44, 95, 106, -62, -5],
      ],
      brass,
      3,
    );
    orb(point(0, -41, 28), 90, 6.8, 59, '#2b2220');
    orb(point(0, -93, 49), 18, 25, 5, brass);
    orb(point(0, -93, 53), 12, 18, 6, '#6d3c22');
    orb(point(0, -91, 59), 8, 12, 5, '#c9984d');
    for (let j of [-1, 1]) {
      line([point(0, -83, 52), point(j * 26, -89, 50), point(j * 32, -100, 47)], 2.8, brass);
      orb(point(j * 86, -57, -9), 7, 8, 5, brass);
      const cap = along((u) => [j * (110 + 119 * u), 168 + 24 * u + 12 * u * u, 13]);
      clothStrip(cap, 16, '#92642e', '#d8a550', 3);
      for (let i = 0; i < 9; i++) {
        let x = 135 + 9 * i,
          y = 180 + i * 2.74;
        line(
          [roll(j * x, y, 12), roll(j * (x + 2), y + 16, 15), roll(j * (x + 3), y + 34, 8)],
          3.2,
          i % 2 ? '#684222' : '#c89144',
        );
      }
    }
    const strap = along((t) => [-161 + t * 295, 179 + (waist - 177) * t, 20 - 12 * t ** 6]);
    clothStrip(strap, 21, '#422428', '#a36834');
    clothStrip(
      strap.map(([x, y, z]) => [x, y, z + 3]),
      15,
      '#72452c',
      '',
    );
    for (let i = 0; i < 3; i++) orb(roll(-120 + i * 7, 241 + i * 10, 30), 4.5, 4.5, 3.5, brass);
    // Two brass keepers, perpendicular to the leather strap.
    const angle = Math.atan2(waist - 177, 295);
    for (const t of [0.58, 0.63]) {
      const x = -161 + t * 295,
        y = 179 + (waist - 177) * t;
      line(
        [-20, 0, 20].map((d) => roll(x + d * sin(angle), y - d * cos(angle), 28)),
        2.5,
        brass,
      );
    }
  } else if (s === 1) {
    for (let side of [-1, 1]) {
      clothStrip(
        along((u) => [side * (87 + 110 * u), 147 + 48 * u, 14]),
        16,
        '#133834',
        '#cc9f56',
      );
      clothStrip(
        along((u) => [side * (84 - 70 * u), 161 + 144 * u, 17]),
        (u) => 10 + 17 * sin(u * 3.14),
        '#284e47',
        brass,
      );
      for (let j = 0; j < 3; j++)
        line(
          along((u) => roll(side * (124 + 99 * u - 12 * j), 173 + j * 21 + 98 * u + 15 * sin(u * PI), 6)),
          10 - j * 1.4,
          '#235850',
          0,
        );
    }
    collar(
      [
        [130, 79, 80, -79, 42],
        [142, 90, 84, -76, 39],
        [150, 89, 85, -76, 36],
        [155, 93, 87, -76, 44],
        [167, 93, 92, -76, 46],
      ],
      '#d1ad76',
      0,
      0.52,
    );
    for (let side of [-1, 1]) {
      for (let i = 0; i < 3; i++)
        clothStrip(
          along((t) => [side * (16 + t * (25 - i * 8)), 181 + t * (40 + i * 14), 28 - i * 4]),
          (u) => 10 + 6 * sin(u * PI),
          i === 1 ? '#b59567' : flax,
          '',
        );
      line(
        along((u) => roll(side * (11 + u * 110), 193 + 31 * sin(PI * u) - 10 * u, 23)),
        2.5,
        brass,
      );
      orb(point(side * 76, 48, -49), 5.5, 6.4, 5.6, brass);
      orb(point(side * 76, 61, -49), 5.3, 10, 6, '#d6b783');
    }
    orb(roll(0, 188, 37), 19, 23, 9, brass);
    orb(roll(0, 188, 44), 13, 17, 8, '#4a212b');
    orb(roll(0, 188, 48), 9, 13, 7, '#82362d');
  } else {
    for (let j of [-1, 1]) {
      clothStrip(
        along((t) => [j * (88 + 112 * t), 154 + 68 * t, 9]),
        15,
        '#4a202c',
        brass,
      );
      clothStrip(
        along((t) => [j * (95 - 46 * t), 158 + 142 * t, 9]),
        (u) => 14 + 9 * sin(u * 3.14),
        '#631e30',
        '#391a31',
      );
      for (let m = 0; m < 4; m++) {
        let y = 194 + 28 * m;
        line(
          along((u) => roll(j * (10 + u * (98 - m * 7)), y + 6 * sin(3 * u) - 11 * u, 16)),
          4.2,
          '#c18e42',
        );
        orb(roll(j * 11, y, 21), 6.7, 7.1, 5, brass);
        orb(roll(j * (109 - m * 7), y - 11, 21), 8, 8, 5, brass);
      }
      orb(point(j * 75, 52, -47), 6, 9, 6, brass);
    }
  }

  // Fit sleeves around the bent elbow and riding breeches along the leg.
  // Split the UV seam underneath, leaving the full length for the brush.
  for (const side of ['l', 'r']) {
    const arm = ['upperarm', 'lowerarm', 'hand'].map((name) => rig.joint(name + '_' + side));
    const leg = ['thigh', 'calf', 'foot'].map((name) => rig.joint(name + '_' + side));
    function limb(points, profile, color, paint, kind = 'facing') {
      const [a, b, c] = points,
        verts = [],
        tex = [],
        indices = [];
      const count = 24;
      const center = (u) => (u < 1 ? a.clone().lerp(b, u) : b.clone().lerp(c, u - 1));
      const along = center(2).sub(a).normalize();
      const across = vec()
        .crossVectors(vec(0, 0, 1), along)
        .normalize();
      profile.forEach(([u, r], j) => {
        const axis = center(u + 0.17)
          .sub(center(u - 0.17))
          .normalize();
        const v = vec().crossVectors(axis, across).normalize();
        const h = vec().crossVectors(v, axis).normalize();
        const middle = center(u);
        for (let i = 0; i <= count; i++) {
          const angle = (2 * PI * i) / count;
          const radius = 0.001 * r * (paint ? 1 + 0.042 * cos(angle * 7 + u * 4) + 0.036 * sin(angle * 5 - u * 6) : 1);
          const p = middle
            .clone()
            .addScaledVector(h, cos(angle) * radius)
            .addScaledVector(v, sin(angle) * radius);
          verts.push(...p.toArray());
          tex.push(i / count, (u - profile[0][0]) / (profile.at(-1)[0] - profile[0][0]));
          if (i && j) {
            const p0 = (j - 1) * (count + 1) + i - 1;
            indices.push(p0, p0 + 1, p0 + count + 1, p0 + 1, p0 + count + 2, p0 + count + 1);
          }
        }
      });
      const geo = new T.BufferGeometry();
      geo.setAttribute('position', new T.Float32BufferAttribute(verts, 3));
      geo.setAttribute('uv', new T.Float32BufferAttribute(tex, 2));
      geo.setIndex(indices);
      geo.computeVertexNormals();
      emit(geo, kind, new T.Color(color), { paint, side, points, arm: points === arm });
    }
    const bulk = s === 0 ? 1.12 : s === 1 ? 1 : 0.89;
    const fit = (a) => a.map(([u, r]) => [u, r * bulk]);
    limb(
      arm,
      fit([
        [-0.24, 14],
        [-0.17, 53],
        [-0.04, 74],
        [0.1, 80],
        [0.27, 73],
        [0.53, 68],
        [0.71, 62],
        [0.82, 59],
        [0.91, 64],
        [0.99, 55],
        [1.08, 58],
        [1.23, 59],
        [1.42, 52],
        [1.57, 51],
        [1.66, 46],
        [1.75, 53],
        [1.83, 44],
        [1.94, 39],
        [1.99, 37],
        [2.01, 27],
      ]),
      cloth,
      'sleeve-' + side,
    );
    limb(
      arm,
      fit([
        [1.69, 54],
        [1.73, 56],
        [1.94, 47],
        [1.98, 47],
        [2, 36],
      ]),
      facing,
    );
    for (const u of [1.72, 1.89])
      limb(
        arm,
        fit([
          [u, u < 1.8 ? 58 : 52],
          [u + 0.035, u < 1.8 ? 58 : 52],
        ]),
        brass,
        undefined,
        'fittings',
      );
    if (s !== 1)
      limb(
        leg,
        fit([
          [-0.17, 86],
          [0.09, 94],
          [0.22, 90],
          [0.43, 82],
          [0.66, 71],
          [0.79, 73],
          [0.89, 59],
          [1, 55],
          [1.13, 55],
          [1.27, 55],
          [1.42, 42],
        ]),
        s === 0 ? '#313749' : '#432d37',
        'leg-' + side,
      );
    limb(
      leg,
      fit([
        [1.12, 65],
        [1.23, 67],
        [1.42, 62],
        [1.65, 55],
        [1.77, 49],
        [1.86, 48],
        [1.98, 47],
      ]),
      '#402620',
    );
    limb(
      leg,
      fit([
        [1.09, 70],
        [1.11, 73],
        [1.23, 70],
        [1.25, 65],
      ]),
      '#65402a',
    );
  }
}
