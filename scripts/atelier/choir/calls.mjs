// Original diegetic effects, following the station lever's offline workflow.
// Offsets here are relative to a creature's first contact. Do not quantise
// the second impact to a beat, it must land with the other hand.
import { writeFileSync, unlinkSync } from 'node:fs';
import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
const { sin, cos, exp, PI, tanh, min, max } = Math;
const hz = 48000;
let seed = 3142728;
const noise = () => (seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0) / 2147483648 - 1;
const smooth = (x) => min(1, max(0, x));
const tau = 2 * PI;
function record(part, length, source) {
  const raw = Buffer.alloc(Math.round(hz * length) * 2);
  for (let i = 0; i < raw.length / 2; i++) {
    const t = i / hz;
    const y = source(t) * smooth(t / 0.004) * smooth((length - t) / 0.14);
    raw.writeInt16LE(Math.round(28700 * tanh(y)), 2 * i);
  }
  const dest = fileURLToPath(
    new URL('../../../src/Chaos/Voxels/Audio/choir-' + part + '.ogg', import.meta.url),
  );
  const pcm = dest + '.pcm';
  writeFileSync(pcm, raw);
  execFileSync('ffmpeg', [
    '-loglevel',
    'error',
    '-y',
    '-f',
    's16le',
    '-ar',
    '48000',
    '-ac',
    '1',
    '-i',
    pcm,
    '-c:a',
    'libvorbis',
    '-q:a',
    '6',
    dest,
  ]);
  unlinkSync(pcm);
}
function knock(t, ratio) {
  if (t < 0) return 0;
  const p = tau * ratio * (t + 0.00042 * (1 - exp(-64 * t)));
  return (
    0.32 * noise() * exp(-148 * t) +
    0.47 * sin(116 * p) * exp(-26 * t) +
    0.44 * sin(307 * p) * exp(-7 * t) +
    0.167 * sin(578 * p) * exp(-4.9 * t) +
    0.087 * sin(921 * p) * exp(-14 * t) +
    0.126 * cos(1482 * p) * exp(-15 * t)
  );
}
record(
  'sounder',
  2.37,
  (t) => knock(t, 1) + 0.76 * knock(t - 1.382, 0.926) + 0.11 * knock(t - 0.113, 1.01),
);

let gust = 0,
  air = 0;
record('caller', 2.9, (t) => {
  gust = 0.97 * gust + 0.03 * noise();
  air = 0.83 * air + 0.17 * noise();
  const pressure = smooth(t / 0.55) * smooth((2.51 - t) / 1.03);
  const breath = smooth(t / 0.19) * smooth((2.76 - t) / 0.8);
  const p =
    tau *
    (138 * t +
      9 * t * t -
      3.27 * t * t * t +
      1.15 * sin(3.34 * t) +
      0.067 * sin(28 * t) +
      0.029 * sin(43 * t));
  const voice =
    0.44 * sin(p) +
    0.18 * sin(2 * p + 0.83) +
    0.13 * sin(p * 3.03 + 0.7) +
    0.071 * sin(p * 5.29) * pressure;
  return (
    breath * (gust * 0.45 + air * 0.109) + pressure * voice * (0.87 + gust * 0.43 + 0.083 * sin(29 * t))
  );
});
function plop(t) {
  if (t < 0) return 0;
  return (
    0.44 * sin(tau * (233 * t + 296 * t * t)) * exp(-29 * t) +
    0.58 * sin(tau * 89 * t) * exp(-10 * t) +
    0.178 * sin(tau * (519 * t - 104 * t * t)) * exp(-18 * t) +
    0.083 * noise() * exp(-52 * t)
  );
}
record(
  'drumback',
  2.07,
  (t) =>
    plop(t) +
    0.29 * plop(t - 0.088) +
    0.64 * plop(t - 0.705) +
    0.132 * plop(t - 0.852) +
    0.067 * plop(t - 1.163),
);
