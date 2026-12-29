// A cropped beard on Ivar's own cheek and chin, including the turning
// under the jaw. Distances in mm around the fitted head's mouth line.
const ramp = (a, b, x) => Math.max(0, Math.min(1, (x - a) / (b - a)));
function growth(x, y, z) {
  const side = ramp(21, 65, x);
  const cheek = -26 + 22 * ramp(10, 32, x) + 23 * side + 35 * ramp(53, 71, x);
  const jaw = ramp(-93, -66, y) * ramp(60 - 38 * side, 86 - 38 * side, z) * ramp(82, 69, x);
  // On this head the lip seam sits 15 mm below the mouth landmark.
  const corner = ramp(4, 30, x);
  const lip =
    ramp(37, 26, x) *
    ramp(-9, -3, y + corner * 6) *
    ramp(12, 5, y + corner * 6) *
    ramp(131, 126, z) *
    ramp(103, 114, z) *
    (0.76 + 0.24 * ramp(1, 6, x));
  const mouth = ramp(15, 7, Math.abs(y + 14)) * ramp(32, 18, x);
  const grain = x * (1 - 0.004 * y) - Math.sin(z * 0.12) * 1.8;
  const lock =
    0.78 * Math.sin(0.38 * grain) +
    0.5 * Math.sin(0.76 * grain + 0.15 * y) +
    0.43 * Math.sin(0.52 * grain + 0.29 * y);
  const fade = ramp(-6, 15, cheek - y + lock * 3);
  return { lip, lock, cover: jaw * fade * (1 - mouth) };
}

function visit(pos, frame, brush) {
  const center = (frame.eyeL[0] + frame.eyeR[0]) / 2;
  for (let o = 0; o < pos.length; o += 3) {
    const y = (pos[o + 1] - frame.mouthY) * 1000;
    if (y > 60 || y < -93) continue;
    const u = (pos[o] - center) * 1000,
      x = Math.abs(u),
      z = pos[o + 2] * 1000;
    if (x > 82 || z < 18) continue;
    const { lip, cover, lock } = growth(x, y, z);
    brush(o, u, y, z, lip, cover, lock);
  }
}

// Let the flesh show between the locks towards the cheek and upper lip.
// The marks share the surface grid with the rest of the face.
export function whiskerPaint(map, canvas, frame) {
  const { rgb } = canvas;
  visit(map.pos, frame, (o, u, y, z, lip, cover, lock) => {
    // A dark crease inside the mouth can otherwise colour a whole
    // exposed lip cell. Keep the red of the lower lip on its upper turn.
    if (y < -12 && y > -23 && z > 110 && Math.abs(u) < 28 && map.nrm[o + 1] > 0) {
      const lift = Math.max(0, 0.61 - rgb[o]) * ramp(110, 117, z) * ramp(28, 16, Math.abs(u));
      rgb[o] += lift;
      rgb[o + 1] += lift * 0.68;
      rgb[o + 2] += lift * 0.55;
    }
    const strength = Math.max(cover, lip);
    const silver = lock > 1.02 && Math.abs(u) > 22 ? 0.07 : 0;
    const light = 0.137 + 0.196 * rgb[o] + 0.062 * lock + silver + 0.026 * Math.sin(0.28 * y + 0.16 * u);
    const colour = [light, light * 0.802, light * 0.683];
    for (let d = 0; d < 3; d++) rgb[o + d] += strength * (colour[d] - rgb[o + d]);
  });
}

// Give the beard a short turned edge. Pull the same skin vertices down
// and out, so the jaw, lip and beard share weights and speech shapes.
export function shapeBeard(pos, frame) {
  visit(pos, frame, (o, u, y, z, lip, cover, lock) => {
    const chin = ramp(-28, -64, y) * ramp(65, 31, Math.abs(u)) * ramp(69, 104, z);
    const fullness = cover * (1 + lock * 0.065);
    pos[o] += fullness * u * 0.000063;
    pos[o + 1] -= (fullness * (1.5 + 10 * chin) + lip * 2) / 1000;
    pos[o + 2] += (fullness * (3 + 6 * chin) + lip * 4.5) / 1000;
  });
}
