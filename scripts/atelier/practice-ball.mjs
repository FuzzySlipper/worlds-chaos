// A palm-sized practice ball for checking grip and release. Four oxblood
// leather panels meet under two curved seams with alternating flax stitches.
import { workshop } from './workshop.mjs';

const t = workshop();
const radius = 3.2;
const point = (a, b, r = radius) => [r * Math.sin(a) * Math.cos(b), r * Math.sin(b), r * Math.cos(a) * Math.cos(b)];
const seam = (a, b) => a + 0.42 * Math.sin(2 * b);
for (let panel = 0; panel < 4; panel++) {
  const start = (panel * Math.PI) / 2;
  const rows = Array.from({ length: 25 }, (_, j) => {
    const b = (j / 24 - 0.5) * Math.PI;
    return Array.from({ length: 13 }, (_, i) => {
      const a = seam(start + (i * Math.PI) / 24, b);
      return t.vert(point(a, b, radius - 0.042 * Math.cos((i * Math.PI) / 6) ** 8));
    });
  });
  for (let i = 0; i < 12; i++)
    for (let j = 0; j < 24; j++) {
      const p = rows[j],
        q = rows[j + 1];
      t.plate([p[i], p[i + 1], q[i + 1], q[i]], 'red', panel % 2 ? -0.49 : 0.24);
    }
  t.tube(
    Array.from({ length: 33 }, (_, i) => {
      const b = (i / 32 - 0.5) * Math.PI;
      return point(seam(start, b), b, radius - 0.034);
    }),
    0.063,
    'seam',
    6,
  );
  for (let i = -8; i <= 8; i++) {
    const b = i * 0.15;
    const skew = i % 2 ? 0.05 : -0.05;
    t.tube(
      [-1, 0, 1].map((k) =>
        point(seam(start, b) + (0.048 * k) / Math.cos(b), b + k * skew, radius + (k === 0 ? 0.072 : 0.005)),
      ),
      0.042,
      'ivory',
      6,
    );
  }
}
await t.save('practice-ball');
