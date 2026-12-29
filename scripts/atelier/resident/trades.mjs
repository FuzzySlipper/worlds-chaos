// Colour stays on the same nine-millimetre cells as the rest of the suit.
const ramp = (a, b, x) => Math.max(0, Math.min(1, (x - a) / (b - a)));

function gatherings(x, y, z) {
  // Broad irregular gathers run from the waist down the bias of the skirt.
  const drop = ramp(1.03, 0.08, y);
  const angle = Math.atan2(x, z - 0.03 - 0.092 * drop);
  const fold =
    Math.sin(11 * angle + 0.69 * Math.sin(4 * angle + 0.7 * drop) - 0.85 * drop) +
    0.51 * Math.sin(17 * angle + 0.86 * drop) +
    0.26 * Math.cos(24 * angle - 1.6 * drop);
  return fold * ramp(1.05, 0.77, y);
}

export function workCloth(id, cells, rgb) {
  if (id !== 'garment.skirt' && id !== 'garment.apron') return;
  for (let i = 0; i < cells.count; i++) {
    const o = i * 3,
      x = cells.pos[o],
      y = cells.pos[o + 1],
      z = cells.pos[o + 2];
    if (id === 'garment.skirt') {
      const depth = Math.round(gatherings(x, y, z) * 2);
      rgb[o] += depth * 0.032;
      rgb[o + 1] += depth * 0.019;
      rgb[o + 2] += depth * 0.009;
    } else {
      // Dried slip where the potter wipes each hand. Keep the broad bib clear.
      if (z < 0.06 || y > 1.04) continue;
      const s = x < 0 ? -1 : 1;
      const h = y - 0.823 - 0.064 * s;
      const d = (Math.abs(x) - 0.097 + h * 0.48) / 0.059;
      const blur = Math.max(0, 1 - d * d - (h / 0.092) ** 2);
      const amount = Math.round(
        blur * (2.6 + 0.86 * Math.sin(x * 188 + y * 69) + 0.65 * Math.cos(y * 120)),
      );
      rgb[o] += amount * 0.054;
      rgb[o + 1] += amount * 0.076;
      rgb[o + 2] += amount * 0.077;
    }
  }
}

// Spread the gathered skirt over both knees. Keep the top tucked into the
// belt. The linen settle leaves the front of the skirt bowed well ahead
// of the ankles, so centre it gradually below the knee.
export function skirtFold(body, triangles) {
  const pos = body.POSITION;
  for (const i of new Set(triangles)) {
    const p = 3 * i,
      x = pos[p],
      y = pos[p + 1],
      z = pos[p + 2];
    const depth = gatherings(x, y, z) * 0.012;
    const drop = ramp(0.94, 0.08, y);
    const angle = Math.atan2(x, z - 0.03 - 0.092 * drop);
    pos[p] += depth * Math.sin(angle);
    pos[p + 2] += depth * Math.cos(angle) - drop * drop * 0.13;
  }
}

// Raise the neck loop over the shoulder after the apron has been fitted.
// The two ends stay on the bib. The waist tie keeps its own fit.
export function straps(body, pattern, indices) {
  const p = body.POSITION;
  const above = (x, y, z) => x + ',' + y + ',' + z;
  const loop = new Set();
  for (let i = 0; i < pattern.POSITION.length / 3; i++) {
    if (pattern.TEXCOORD_0[i * 2] > 0.73) loop.add(above(...pattern.POSITION.subarray(i * 3, 3 * i + 3)));
  }
  const points = Array.from(new Set(indices)).filter((i) =>
    loop.has(above(p[i * 3], p[i * 3 + 1], p[i * 3 + 2])),
  );
  return () => {
    // Widen the top of the bib so both ends of the loop sit on leather.
    const loopPoints = new Set(points);
    for (const i of new Set(indices)) {
      const o = 3 * i;
      if (loopPoints.has(i) || p[o + 2] < 0.075) continue;
      p[o] *= 1 + 0.32 * ramp(1.13, 1.28, p[o + 1]);
    }
    for (const i of points) {
      const o = i * 3;
      const y = p[o + 1],
        z = p[o + 2];
      const lift = 0.014 * ramp(1.21, 1.3, y);
      const angle = Math.atan2(y - 1.22, z);
      p[o + 1] += lift * Math.sin(angle);
      p[o + 2] += lift * Math.cos(angle);
      const bib = ramp(1.46, 1.3, y) * ramp(0.07, 0.125, z);
      p[o] *= 1 - 0.15 * bib;
      p[o + 2] += 0.012 * bib;
    }
  };
}
