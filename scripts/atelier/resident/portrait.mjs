// Paint trials for Orchard Cross. The eyelids, mouth and brows are always
// drawn on the original grid. Only the ground under them changes scale.
const brushes = {
  quiet: {
    size: 1.27,
    form: 0.95,
    breaks: 0.6,
    dry: 0.18,
    flicker: [0.012, 0.014, 0.011],
    opacity: [0.97, 0.76, 0.42],
  },
  grouped: {
    size: 1,
    form: 0.97,
    breaks: 0.72,
    dry: 0.27,
    flicker: [0.017, 0.018, 0.012],
    opacity: [0.94, 0.72, 0.44],
    broad: 0.63,
    spots: 0.45,
  },
  cut: {
    size: 1.14,
    form: 1.03,
    breaks: 0.6,
    dry: 0.21,
    flicker: [0.01, 0.01, 0.01],
    opacity: [0.97, 0.6, 0.33],
    steps: [0.66, 0.54, 0.21],
    broad: 0.92,
    spots: 0.32,
    valueSteps: 17,
  },
};

export const defaultPortrait = 'grouped';

// Keep "current" as the original reference for the recorded brush trials.
export function studyPaint(name = defaultPortrait) {
  if (name === 'cloth') return { portrait: 'current', halfSteps: true };
  if (name === 'balance') return { portrait: 'grouped', halfSteps: true };
  if (name !== 'current' && !Object.hasOwn(brushes, name)) {
    console.warn('Unknown portrait treatment. Using grouped skin.');
    name = defaultPortrait;
  }
  return { portrait: name, halfSteps: false };
}

export function portraitPainter(painter, name) {
  const brush = brushes[name];
  if (!brush) return painter;
  const { style, dials } = painter;
  return {
    ...painter,
    brush,
    style: {
      ...style,
      dry: brush.dry,
      breaks: style.breaks * brush.breaks,
      opacity: brush.opacity,
      flicker: brush.flicker,
      steps: brush.steps ?? style.steps,
    },
    dials: { ...dials, size: dials.size * brush.size, form: dials.form * brush.form },
  };
}

const ramp = (a, b, x) => Math.max(0, Math.min(1, (x - a) / (b - a)));

// Ellipses around the fitted features. The nose and philtrum are easy
// to lose when a single broad stroke crosses the upper lip.
function focus(frame, x, y, z) {
  const eye = x < 0 ? frame.eyeR : frame.eyeL;
  const pupil = Math.hypot((x - eye[0]) / 0.026, (y - eye[1]) / 0.015);
  const mouth = Math.hypot(x / 0.033, (y - frame.mouthY + 0.009) / 0.016);
  const nose = Math.hypot(x / 0.024, (y - frame.noseTipY) / 0.018);
  return ramp(1.32, 0.75, Math.min(pupil, nose, mouth)) * ramp(0.03, 0.065, z);
}

export function finishPortrait(hand, samples, canvas, fine, wide) {
  const { brush, frame } = hand;
  for (let i = 0; i < samples.count; i++) {
    const o = i * 3,
      y = samples.pos[o + 1];
    const detail = focus(frame, samples.pos[o], y, samples.pos[o + 2]);
    const mix = brush.broad * ramp(frame.chinY - 0.115, frame.chinY - 0.04, y) * (1 - detail);
    const channel = (d) => fine.rgb[o + d] * (1 - mix) + wide.rgb[o + d] * mix;
    const r = channel(0),
      g = channel(1),
      b = channel(2);
    const luma = 0.28 * r + 0.55 * g + 0.17 * b;
    // In the boldest trial, step the light before the ink goes on.
    const steps = brush.valueSteps;
    const shift = steps ? (0.86 - 0.55 * detail) * (Math.round(luma * steps) / steps - luma) : 0;
    const left = canvas.left[i];
    canvas.rgb[o] += left * (r + shift);
    canvas.rgb[o + 1] += left * (g + shift);
    canvas.rgb[o + 2] += left * (b + shift);
    canvas.height[i] += left * fine.height[i];
  }
}
