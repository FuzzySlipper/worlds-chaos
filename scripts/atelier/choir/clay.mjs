// Ridges and hollows are cut from the same drawing as the bands of colour.
// Atlas y runs from crown to foot. The seam goes down the back.
import sharp from 'sharp';
const { PI, sin, cos, abs, exp, max, min, hypot, floor, round } = Math;
const tau = PI * 2;
const clamp = (x, a = 0, b = 1) => max(a, min(x, b));
const rgb = (h) => [0, 2, 4].map((i) => parseInt(h.slice(i, i + 2), 16));
const mix = (a, b, v) => a.map((x, i) => round(x + (b[i] - x) * v));
function ramp(...hex) {
  const stops = hex.map(rgb);
  return Array.from({ length: 13 }, (_, i) => {
    const f = (i / 12) * (stops.length - 1),
      j = floor(f);
    return mix(stops[j], stops[min(j + 1, stops.length - 1)], f - j);
  });
}
const size = 512;
const patches = {
  breast: [0, 0, 320, 190],
  limb: [0, 192, 178, 156],
  cuff: [180, 192, 140, 82],
  mask: [0, 350, 256, 138],
  pan: [322, 0, 190, 164],
  lip: [324, 166, 188, 96],
  spiral: [322, 264, 190, 190],
  throat: [180, 276, 140, 70],
  eye: [258, 350, 62, 62],
  water: [258, 414, 62, 74],
};
const field = (x, y) =>
  0.58 * sin(0.142 * x + 0.82 * sin(0.041 * y)) +
  0.29 * sin(0.071 * x + 0.23 * y) +
  0.18 * cos(0.39 * x - 0.223 * y) +
  0.23 * sin(0.59 * x + 0.71 * y);
const warp = (x, y) =>
  0.67 * field(x * 0.35 + 9, y * 0.5) + 0.5 * field(x, y) + 0.19 * field(x * 2.26, y * 1.93);
const tone = (r, i) => r[clamp(round(i), 0, 12)];
const amber = ramp('48202a', 'b45c2e', 'ffbb53', 'fff3b4');
const black = ramp('0e0f1d', '21182a', '44404a', '857059');
const tooth = ramp('452232', '89513c', 'dfb370', 'fff1c9');
const pearl = ramp('17313b', '23686a', '72caba', 'fff4cc');
const pupil = ramp('08101a', '171e2c', '3b5360', 'aa9d83');

export function clay(style) {
  const glaze = ramp(...style.glaze),
    inlay = ramp(...style.inlay),
    clay = ramp(...style.body);
  const moss = ramp('21242c', '404f3b', '758049', 'c3b76a');
  const sheets = [clay, glaze, inlay, tooth, black, amber, pearl, pupil, moss];
  const light = Buffer.alloc(size * size),
    paint = Buffer.alloc(size * size * 3);
  const relief = new Float32Array(size * size);
  const at = (name, u, v) => {
    const [x, y, w, h] = patches[name];
    return [x + clamp(u) * (w - 1), y + clamp(v) * (h - 1)];
  };
  const sample = (name, u, v) => {
    const [x, y] = at(name, u, v);
    return relief[round(x) + size * round(y)];
  };
  const uv = (name, u, v) => {
    if (typeof name === 'number') return [(name + 0.5) / size, 506.5 / size];
    const [x, y] = at(name, u, v);
    return [(x + 0.5) / size, (y + 0.5) / size];
  };
  const write = (x, y, rgb, height = 0, heat = 0) => {
    const k = x + y * size;
    paint.set(rgb, k * 3);
    relief[k] = height;
    light[k] = round(clamp(heat) * 255);
  };
  for (const [i, c] of sheets.flat().entries()) write(i, 506, c, 0, i >= 65 && i <= 75 ? 0.85 : 0);
  // A spiral that unrolls into a stream of parallel raised cords.
  function whorl(cx, cy, r, start, sweep, run) {
    const pts = [];
    for (let k = 0; k <= 96; k++) {
      const t = k / 96,
        a = start + sweep * t;
      pts.push([cx + r * (0.078 + 0.922 * t) * cos(a), cy + r * (0.078 + 0.922 * t) * sin(a)]);
    }
    pts.push(...run);
    return pts;
  }
  // Brush distance in atlas pixels. Keep the incisions joined where a
  // curve moves between two parts of a panel.
  function carve(w, h, paths) {
    const dist = new Float32Array(w * h).fill(100);
    for (const path of paths)
      for (let k = 1; k < path.length; k++) {
        const [x, y] = path[k - 1],
          [a, b] = path[k],
          dx = a - x,
          dy = b - y;
        for (let j = max(0, floor(min(y, b) - 11)); j <= min(h - 1, b + 11 + max(0, y - b)); j++)
          for (let i = max(0, floor(min(x, a) - 11)); i <= min(w - 1, max(x, a) + 11); i++) {
            const t = clamp(((i - x) * dx + (j - y) * dy) / (dx * dx + dy * dy || 1));
            dist[i + j * w] = min(dist[i + j * w], hypot(i - x - t * dx, j - y - t * dy));
          }
      }
    return dist;
  }
  function panel(name, paths, side = 0) {
    const [x0, y0, w, h] = patches[name];
    const carved = carve(w, h, paths);
    const ivory = style.id === 'caller';
    for (let j = 0; j < h; j++)
      for (let i = 0; i < w; i++) {
        const x = abs(i - (w - 1) * 0.5),
          u = (i + 0.5) / w,
          v = (j + 0.5) / h;
        const m = warp(i + side, j + side),
          grain = 0.52 * field(i * 1.58, j * 1.75);
        const d = carved[round(x) + j * w] + m * 0.38;
        const slope =
          0.84 * cos(u * tau * 3 + v * 1.24) + 0.93 * sin(u * tau * 2 + cos(4 * v)) + 0.42 * cos(v * 9.3);
        let value = 6.1 + 1.6 * m + slope + 1.34 * cos(PI * v) + grain;
        const edge = min(v, 1 - v) * h;
        let body = name === 'throat' || name === 'cuff' ? glaze : clay;
        let paint = tone(body, value - 0.52),
          height = m * 0.003,
          heat = 0;
        const relief = name === 'breast' || name === 'spiral' ? 0.027 : 0.016;
        if (d <= 7.4) {
          if (d < 2.3) {
            paint = tone(ivory ? clay : inlay, value + 1.62 - 0.73 * d);
            paint = mix(paint, tone(clay, value), name === 'breast' ? 0.075 : 0.43);
            height = relief * (0.95 - d * 0.21);
          } else if (d < 4.1) {
            paint = tone(glaze, value - 1.84);
            height = -relief * 0.34;
            heat = 0.61 + 0.24 * (1 - v);
          } else if (d < 5.6) {
            paint = tone(inlay, value - 1.65);
            height = 0.29 * relief;
          } else if (d < 6.4) paint = tone(clay, value - 1.68);
        } else if (name !== 'mask' && m > 0.17 && abs(sin((x + 0.61 * j) * 1.01)) > 0.86)
          paint = tone(body, value - 0.92);
        if ((name === 'limb' || name === 'mask') && v > 0.39) {
          paint = mix(paint, tone(body, value - 0.87), name === 'limb' ? 0.59 : 0.76);
          heat *= 0.46;
        }
        if (name === 'limb' && v > 0.715) {
          paint = tone(clay, value - 1.35);
          if (v < 0.806 || abs(v - 0.896) < 0.009) paint = tone(glaze, value - 1);
          if (abs(v - 0.85) < 0.007) paint = tone(inlay, value);
        }
        if (['limb', 'breast', 'mask', 'pan'].includes(name)) {
          // Mineral bloom from the high-water line. Darken the hollows,
          // keep the raised, handled surfaces cleaner.
          const lichen = field(i * 0.414, j * 0.51) + 0.61 * field(i * 0.19, j * 0.28) + 0.34 * m;
          if (lichen > 1.13 && d > 3) {
            paint = mix(paint, tone(moss, value - 1), lichen > 1.65 ? 0.76 : 0.43);
            height += 0.0016;
          }
          if (name === 'limb' && v > 0.78) paint = mix(paint, tone(black, value + 1), 0.53);
        }
        if (name === 'cuff' || name === 'throat') {
          const a = abs((x % 13) - 6.5);
          if (edge < 7) {
            paint = tone(inlay, value + 1.7);
            height = 0.01;
          } else if (edge < 10) {
            paint = tone(black, value - 1);
            height = -0.005;
          } else if (edge < 15) {
            paint = tone(clay, value);
            height = 0.014;
          } else if (a > 4.5) {
            paint = tone(inlay, value + 1);
            height = 0.016;
          } else if (a > 3.4) paint = tone(black, value);
          else if (a < 2.4 && abs(j - h / 2) < h * 0.17) {
            paint = tone(glaze, value + 1);
            heat = 0.35;
          }
        } else if (name === 'lip') {
          const n = sin(u * tau * 22);
          if (edge < 7 || edge > 43) paint = tone(inlay, value + 1.37);
          else if (edge < 11 || edge > 40) paint = tone(glaze, value - 1.07);
          else if (n > 0.86) {
            paint = tone(glaze, value - 0.79);
            height = -0.008;
          } else if (n > 0.47) paint = tone(inlay, value + 0.46);
        } else if (name === 'water') {
          const r = hypot((u - 0.5) * 2, (v - 0.5) * 2);
          paint = tone(pearl, 4.2 + 1.4 * m + 0.71 * cos(22 * r) - 2.27 * r);
          if (abs(u - 0.38 + 0.14 * v) < 0.042) paint = pearl[7];
        } else if (name === 'eye') {
          const r = hypot(u - 0.5, v - 0.5);
          paint = tone(pupil, 4.3 + 2 * m + 1.5 * sin(v * tau));
          if (r < 0.28) paint = tone(glaze, 7 + 1.76 * m + 2 * sin(u * tau * 15));
          if (r < 0.16) paint = tone(inlay, 5.3 + 1.37 * m);
          if (r < 0.079) paint = black[1];
          if (hypot(u - 0.436, v - 0.429) < 0.035) paint = pearl[12];
          if (hypot(u - 0.37, v - 0.33) < 0.065 || hypot(u - 0.52, v - 0.291) < 0.025) paint = pearl[12];
        } else if (edge < 3.2) {
          height = 0.003;
          paint = tone(glaze, value - 1.65);
        }
        // Small punch marks in the finished lip, clear of the lit grooves.
        if (['breast', 'pan', 'limb'].includes(name) && hypot((x % 10) - 5, j - h + 10) < 2.14) {
          paint = black[3];
          height = -0.008;
          heat = 0;
        }
        write(x0 + i, y0 + j, paint, height, heat);
      }
  }
  if (style.id === 'caller')
    panel('breast', [
      whorl(0, 52, 21, 0, tau * 1.37, [
        [9, 83],
        [4, 110],
        [4, 162],
      ]),
      whorl(57, 35, 16, PI, -tau * 1.49, [
        [82, 51],
        [108, 42],
        [138, 20],
        [160, 27],
      ]),
      [
        [0, 21],
        [22, 25],
        [46, 10],
        [86, 15],
        [116, 28],
      ],
      [
        [8, 151],
        [13, 99],
        [23, 71],
        [39, 60],
        [65, 61],
        [84, 63],
        [111, 57],
        [156, 36],
      ],
      [
        [18, 145],
        [21, 116],
        [32, 88],
        [52, 75],
        [92, 77],
        [122, 71],
        [160, 50],
      ],
      [
        [29, 133],
        [40, 109],
        [54, 95],
        [103, 90],
        [129, 82],
        [160, 65],
      ],
      [
        [0, 177],
        [30, 150],
        [51, 123],
        [71, 109],
        [119, 101],
        [160, 84],
      ],
    ]);
  else
    panel('breast', [
      whorl(30, 56, 26, 0, -tau * 1.47, [
        [1, 70],
        [2, 89],
        [10, 99],
        [23, 102],
      ]),
      whorl(27, 115, 26, PI, tau * 1.41, [
        [51, 126],
        [49, 141],
        [30, 149],
        [9, 154],
        [0, 165],
      ]),
      whorl(123, 85, 38, -1, tau * 1.42, [
        [114, 133],
        [86, 139],
        [70, 151],
        [60, 171],
      ]),
      [
        [1, 20],
        [25, 21],
        [56, 5],
        [76, 8],
        [83, 22],
        [77, 51],
        [62, 79],
        [60, 110],
        [74, 126],
      ],
      [
        [0, 174],
        [39, 161],
        [52, 161],
        [63, 166],
        [82, 165],
        [92, 154],
        [123, 149],
        [159, 165],
      ],
    ]);
  panel(
    'limb',
    [
      whorl(26, 48, 21, PI, tau * 1.52, [
        [54, 52],
        [61, 75],
        [60, 105],
        [47, 130],
      ]),
      [
        [0, 11],
        [31, 14],
        [53, 22],
        [71, 38],
        [87, 34],
      ],
      [
        [0, 77],
        [33, 88],
        [45, 102],
        [39, 115],
        [0, 130],
      ],
      [
        [0, 139],
        [37, 130],
        [63, 144],
        [89, 135],
      ],
    ],
    23,
  );
  panel(
    'pan',
    [
      whorl(41, 84, 40, 0, -tau * 1.68, [
        [72, 114],
        [53, 133],
        [18, 140],
        [0, 133],
      ]),
      [
        [0, 9],
        [37, 19],
        [70, 14],
        [89, 19],
      ],
      [
        [0, 26],
        [25, 34],
        [63, 31],
        [78, 45],
        [94, 99],
      ],
    ],
    5,
  );
  panel('mask', [
    [
      [0, 15],
      [34, 12],
      [67, 24],
      [79, 32],
      [96, 29],
      [117, 18],
      [128, 21],
    ],
    whorl(89, 72, 23, PI, tau * 1.43, [
      [99, 109],
      [122, 112],
      [128, 109],
    ]),
    [
      [0, 78],
      [22, 94],
      [53, 101],
      [63, 116],
      [99, 128],
      [128, 124],
    ],
  ]);
  panel('spiral', [whorl(0, 95, 83, PI, tau * 2.31, []), whorl(0, 95, 83, 0, tau * 2.31, [])]);
  for (const name of ['eye', 'throat', 'lip', 'cuff', 'water']) panel(name, []);
  return {
    sample,
    uv,
    save: async (path) => {
      await sharp(paint, { raw: { width: size, height: size, channels: 3 } })
        .png({ palette: true, dither: 0, effort: 5 })
        .toFile(path + '.png');
      await sharp(light, { raw: { width: size, height: size, channels: 1 } })
        .toColourspace('b-w')
        .png()
        .toFile(path + '-line.png');
    },
  };
}
