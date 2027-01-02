// Painted at the scale of a fold. The long axis of the atlas goes around
// the body, beginning and ending at the front split of the wrap.
import sharp from 'sharp';
const { sin, cos, abs, round, floor, min, max, PI, hypot } = Math;
const rgb = (h) => [0, 2, 4].map((i) => parseInt(h.slice(i, i + 2), 16));
const mix = (a, b, v) => a.map((x, i) => round(x + (b[i] - x) * v));
const ramp = (a, b, c) =>
  Array.from({ length: 9 }, (_, i) =>
    i <= 4 ? mix(rgb(a), rgb(b), i / 4) : mix(rgb(b), rgb(c), i / 4 - 1),
  );
const tau = 2 * PI;
const field = (x, y) =>
  0.38 * sin(x * 0.139 + sin(y * 0.14)) +
  0.29 * cos(y * 0.36 + x * 0.21) +
  0.22 * sin(y * 0.086 - x * 0.11) +
  0.13 * cos(x * 0.76 - y * 0.51);
const sample = (r, i) => r[max(0, min(8, round(i)))];
export const size = 512;
export const chip = (index) => [(index + 0.5) / size, 508.5 / size];
export const patch = {
  wrap: [0, 0, 384, 256],
  cape: [0, 256, 384, 93],
  flag: [0, 352, 248, 129],
  strip: [260, 352, 31, 142],
  cowl: [384, 0, 128, 64],
  throat: [384, 68, 128, 50],
  inner: [384, 125, 128, 172],
  eye: [384, 300, 62, 54],
};
export function weave(style) {
  const cloth = ramp(...style.wool),
    shoulder = ramp(...style.yoke),
    ink = ramp('15131e', '312436', '604452');
  const bone = ramp('4c3340', 'b2855b', 'ffe8aa'),
    salt = ramp('313344', '8d8471', 'fff1c3');
  const bronze = ramp('4b2427', 'bd6126', 'ffcf72'),
    amber = ramp('902e23', 'f28426', 'ffec89');
  const glass = ramp('100e1d', '262132', '648588');
  const pixels = Buffer.alloc(size * size * 3);
  function put(x, y, c) {
    pixels.set(c, (y * size + x) * 3);
  }
  function pane(label, f) {
    const [x, y, w, h] = patch[label];
    for (let j = 0; j < h; j++)
      for (let i = 0; i < w; i++) put(x + i, y + j, f(i, j, (i + 0.5) / w, (j + 0.5) / h));
  }
  function weather(x, y) {
    return field(floor(x / 2), floor(y / 2)) + 0.35 * field(x, y);
  }
  function wool(x, y, u, t, short) {
    const r = short ? shoulder : cloth;
    const m = weather(x, y),
      a = u * tau,
      k = (abs(x - 191.5) - 191.5) * -1;
    const pleat = k * (1 - 0.056 * t) + sin(t * 5 + 3 * a) * 1.4;
    const ripple = 0.92 * sin(pleat * 0.246) + 0.55 * cos(pleat * 0.53) + 0.24 * sin(pleat * 1.1);
    let v = 4.1 + ripple + 0.64 * m + 0.51 * cos(a * 4 + 0.3 * t) + 0.8 * sin(a * 2 - 1.6 * t);
    if (short) v += 1.5 - 3.1 * t + 0.34 * sin(y / 3 + a * 8);
    else v += -0.87 * t - 2.2 * max(0, 1 - abs(y - 49) / 39) + 0.6 * sin(8 * t + a * 3);
    if (!short && y > 207 + 9 * m) v += 0.7 * m + 0.35;
    return [v, m, r];
  }
  pane('wrap', (x, y, u, t) => {
    const [v, m, r] = wool(x, y, u, t, false),
      k = min(x, 383 - x);
    // Shadow on the folded-under selvedge. The running stitch is broken
    // at the worn corners and the bottom takes up the colour of the road.
    if (k <= 2 || y > 250) return sample(ink, v - 1);
    if (k < 10) {
      if (k === 4 || k === 8) return sample(shoulder, v + 1);
      return sample(ink, v + 0.8);
    }
    const band = y + round(2 * sin(5 * u * tau) + 0.45 * m);
    if (style.name === 'sill' && band >= 220 && band <= 241) {
      const q = abs((x % 24) - 12);
      if (band === 220 || band === 239 || band === 241) return sample(ink, v - 1);
      if (band === 223 || band === 236) return sample(bone, v + 0.2);
      if (abs(q - abs(band - 229) * 2) <= 2) return sample(bone, v - 0.94);
      if (q <= 1 && abs(band - 229) <= 1) return sample(bronze, v + 2);
      return sample(shoulder, v - 0.58);
    }
    // A much larger, low-contrast echo of the cape across the back.
    if (k > 137) {
      const d = abs(k - 192),
        b = y + round(d * 0.8);
      if (b >= 140 && b <= 157) return sample(shoulder, v - 0.5);
      if (abs(b - 133) < 1.2 || b === 162) return sample(bone, v - 1);
      if (abs(d - 32) < 1.4 && y < 136 && y > 73) return sample(ink, v + 1);
    }
    if (abs(k - 41) < 1.4 || abs(k - 112) < 1.1) return sample(r, v - 1.6);
    if (style.name === 'reed' && (abs(band - 231) < 9 || abs(band - 208) < 2))
      return sample(shoulder, v - 1);
    if (y > 231 + m * 9) return mix(sample(r, v), sample(salt, v - 1), 0.23);
    const wear = field(x * 0.28, y * 0.37) + 0.58 * field(x * 0.21, y * 0.11);
    if (wear > 0.92 && m > 0.24) return mix(sample(r, v), sample(salt, v + 2), 0.19);
    if (k > 11 && k < 14 && y % 6 < 3) return sample(shoulder, v + 1.5);
    return sample(r, v + 0.4 * wear);
  });
  pane('cape', (x, y, u, t) => {
    const [v, m, r] = wool(x, y, u, t, true),
      k = min(x, 383 - x);
    const j = y + round(sin(u * 6 * tau) * 2 + 0.4 * m);
    const notch = min(x % 12, 12 - (x % 12));
    if (j <= 6 || j >= 88 || k <= 3) return sample(ink, v - 0.8);
    if (style.name === 'fold') {
      if (j >= 77 && j <= 84) return sample(ink, v - 1);
      if (j === 72 || j === 74) return sample(salt, v - 1);
      return sample(r, v + 0.65 * field(x * 0.15, y * 0.31));
    }
    if (style.name === 'reed') {
      if (j > 72 && j < 79) return sample(salt, v + 0.4);
      if (j > 51 && j < 69 && abs((k % 23) - 11) <= 1) return sample(bone, v + 2);
      return sample(r, v - 1 + 0.52 * field(x * 0.35, y * 0.3));
    }
    if (j <= 10 || j === 83 || j === 61) return sample(bone, v + 1.22);
    if (j >= 64 && j <= 79) {
      if (j <= 65 || j >= 78) return sample(ink, v);
      // Uneven counting bars, in bunches of three.
      if (k % 22 < 14 && (k % 22) % 5 < 3 && abs(j - 71) < 6 - floor((k % 22) / 5))
        return sample(salt, v + 2.64);
      return sample(cloth, v + 0.7);
    }
    if (j > 81 && j < 87 && notch <= 1) return sample(bronze, v + 1.5);
    if (k < 12 || j < 15) return sample(ink, v);
    if (k < 16 || k === 19) return sample(bone, v + 0.79);
    if (abs(k - 72) < 21) {
      const d = abs(k - 72) * 0.85 + abs(j - 37);
      if (abs(d - 14) < 1.4 || d < 4) return sample(bone, v + 0.5);
      if (d < 13) return sample(cloth, v - 1.6);
    }
    return sample(r, v + 1.6 * max(0, 1 - abs(j - 27) / 11));
  });
  pane('flag', (x, y, u, t) => {
    if (style.name === 'smother') {
      const fold = abs(((u * 18) % 1) - 0.5);
      const shade = 5.5 - 4 * fold + weather(x, y) + 0.5 * sin(15 * t);
      if (t > 0.94 || t < 0.19 || fold > 0.454) return sample(ink, shade - 0.7);
      if (t > 0.82) return sample(shoulder, shade + 0.24);
      if (abs(t - 0.809) < 0.015 || abs(t - 0.406) < 0.026) return sample(bone, shade + 1.32);
      if (t < 0.395) return sample(cloth, shade);
      if (abs(t - 0.631) + fold * 0.27 < 0.105) return sample(ink, shade + 0.7);
      return sample(amber, shade - 1.8);
    }
    const rib = abs(((u * 9) % 1) - 0.5),
      v = 6.5 - 5 * rib + sin(t * 17) + 0.6 * weather(x, y);
    if (t > 0.956 || rib > 0.469) return sample(ink, v - 1);
    if (t > 0.9 || t < 0.21) return sample(bronze, v - 1.1);
    if (abs(t - 0.824) < 0.017 || abs(t - 0.32) < 0.03) return sample(bone, v + 1.5);
    if (abs(t - 0.58) + rib * 0.27 < 0.064) return ink[3];
    return sample(amber, v);
  });
  pane('strip', (x, y, u, t) => {
    const k = abs(x - 15),
      j = abs((y % 29) - 14),
      v = 4 + weather(x, y) + 0.9 * cos(13 * t) - 0.055 * k;
    if (k > 12 || k === 8) return sample(ink, v - 1);
    if (k === 10 || abs(j + k * 1.5 - 10) < 1.6) return sample(bone, v + 1.18);
    if (j < 3 && k < 2) return sample(bronze, v + 2);
    return sample(shoulder, v);
  });
  pane('cowl', (x, y, u, t) => {
    const m = weather(x, y),
      v = 4 + 1.46 * sin(u * 6 * tau) + m * 0.6 + 2.2 * cos(t * 4);
    const k = y + round(1.7 * sin(u * 3 * tau));
    if (abs(k - 29) < 2) return sample(bone, v - 0.73);
    if (k >= 16 && k <= 25) return sample(ink, v - 1.1);
    if (k >= 32 && k < 39 && x % 8 < 3) return sample(bone, v - 0.6);
    return sample(ink, v - 1.6);
  });
  pane('inner', (x, y, u, t) =>
    sample(ink, 3.7 - 2 * t + 1.32 * sin(12 * u * tau + 1.42 * t) + weather(x, y)),
  );
  pane('throat', (x, y, u, t) => sample(ink, 1.83 + weather(x, y) + 1.9 * sin(t * 7)));
  pane('eye', (x, y, u, t) => {
    const d = hypot(u - 0.35, t - 0.33);
    if (d < 0.105) return salt[8];
    if (d < 0.11) return bone[6];
    if (hypot(u - 0.63, t - 0.31) < 0.027) return salt[7];
    return sample(glass, 2 + 5 * max(0, 1 - abs(t - 0.36) * 4.9) + weather(x, y) * 0.5);
  });
  // Small pieces are painted from the same stepped ramps.
  const chips = [ink, cloth, shoulder, bone, salt, bronze, glass, amber];
  for (const [i, col] of chips.flat().entries()) for (let j = 507; j <= 510; j++) put(i, j, col);
  return sharp(pixels, { raw: { width: size, height: size, channels: 3 } }).png({
    palette: true,
    dither: 0,
    effort: 4,
  });
}
