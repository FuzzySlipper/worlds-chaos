import { rgb } from '../glb.mjs';

const { round } = Math;
export function fleecePalette({ shadow, skin, light, ink }) {
  const mix = (lo, hi, n) =>
    Array.from({ length: n }, (_, i) => rgb(lo).map((v, j) => v + ((rgb(hi)[j] - v) * i) / (n - 1)));
  return [
    ...mix(shadow, skin, 9),
    ...mix(skin, light, 6), // 0-14
    ...mix('#79604c', '#fff1c8', 8), //15-22
    ...mix('#1c161c', '#75545a', 6), //23-28
    ...mix('#211824', ink, 5), //29-33
    rgb('#150f16'),
  ].map((c) => c.map((x) => round(x * 255)));
}
