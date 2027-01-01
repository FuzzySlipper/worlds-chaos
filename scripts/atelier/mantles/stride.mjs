// A short bound on three legs. Independently pinned upper and lower sections
// let us solve the triangle in bind metres before baking the clip. All three
// toes stay on their marks through the strike.
import { Vector3, Quaternion, Euler } from 'three';
import { attribute } from '../glb.mjs';

const { sin, cos, PI, sqrt, min, max } = Math;
export const point = (x, y, z) => new Vector3(x, y, z);
export const rotate = (x, y, z) => new Quaternion().setFromEuler(new Euler(x, y, z, 'YXZ'));
const smooth = (x) => x * x * (3 - 2 * x);
const fade = (t, a, b) => smooth(min(1, max(0, (t - a) / (b - a))));
const up = point(0, 1, 0);

export function take(t) {
  const pulse = (a, b, c, d) => fade(t, a, b) - fade(t, c, d);
  // Nine steps of five frames out and six frames back. Handoffs must
  // land exactly on baked frames so both supporting feet remain planted.
  const advance = pulse(1.3, 2.8, 4, 5.8);
  const ready = pulse(0.39, 1.27, 3.76, 5.54);
  const crouch = pulse(0.43, 1.26, 1.38, 1.88) + pulse(2.32, 2.71, 2.8, 3.09);
  const hit = pulse(2.72, 3.05, 3.48, 4.1);
  const pull = pulse(3.32, 3.92, 4.12, 4.67);
  const step = t < 3.5 ? (t - 1.3) / 1.5 : 1 - (t - 4) / 1.8;
  const pace = step > 0 && step < 1 ? sin(PI * step) : 0;
  return { t, advance, ready, crouch, hit, pull, step, pace };
}

function plantedFoot(start, id, reach, phase) {
  // One foot moves at a time. The stance point is halfway between this
  // step and the next step on that same leg. Retrace the track on return.
  const p = start.clone();
  let previous = 0;
  for (let beat = id; beat < 9; beat += 3) {
    const step = min(1, max(0, phase * 9 - beat));
    const next = beat >= 6 ? 1 : smooth((beat + 2) / 9);
    p.z += reach * (next - previous) * smooth(step);
    p.y += 0.145 * sin(PI * step) ** 2;
    previous = next;
  }
  return p;
}

function solve(leg, p, q) {
  const line = q.clone().sub(p);
  const dist = line.length();
  line.normalize();
  const pole = leg.pole.clone().addScaledVector(line, -leg.pole.dot(line)).normalize();
  const along = (leg.upper ** 2 - leg.lower ** 2 + dist ** 2) / (2 * dist);
  return p
    .clone()
    .addScaledVector(line, along)
    .addScaledVector(pole, sqrt(max(0, leg.upper ** 2 - along ** 2)));
}
function aim(a, b, c, d) {
  return new Quaternion().setFromUnitVectors(
    b.clone().sub(a).normalize(),
    d.clone().sub(c).normalize(),
  );
}
export function strike(rig, body, legs, style, arms) {
  const { doc, skin } = rig;
  const clip = doc.createAnimation('Sortie');
  const tracks = new Map();
  const times = [];
  function key(joint, translation, rotation) {
    if (!tracks.has(joint)) tracks.set(joint, { translation: [], rotation: [] });
    const track = tracks.get(joint);
    if (translation) track.translation.push(...translation.toArray());
    if (rotation) track.rotation.push(...rotation.toArray());
  }
  const centre = point(0, style.hip, 0);
  for (let frame = 0; frame <= 210; frame++) {
    const t = frame / 30,
      f = take(t);
    times.push(t);
    const { advance, crouch, ready, hit, pull, pace, step } = f;
    const beat = step * PI * 3;
    const sway = sin(beat * 2) * pace;
    const smother = style.name === 'smother';
    const hip = centre
      .clone()
      .add(
        point(
          0.066 * sway,
          -0.13 * crouch -
            0.052 * ready -
            0.055 * hit +
            0.036 * pace * cos(beat * 6) +
            0.013 * sin((t * 4 * PI) / 7),
          style.stride * advance + 0.205 * hit - 0.12 * crouch - 0.15 * pull,
        ),
      );
    const pitch = 0.095 * crouch + 0.075 * ready + (smother ? 0.33 : 0.21) * hit - 0.1 * pull;
    const lean = rotate(
      pitch,
      (style.name === 'crook' ? 0.16 : 0.033) * (ready - 2 * hit) - 0.051 * sway,
      0.05 * sway + 0.021 * sin((2 * PI * t) / 7),
    );
    key(body, hip, lean);
    for (const [id, leg] of legs.entries()) {
      const root = leg.start.clone().sub(centre).applyQuaternion(lean).add(hip);
      const toe = plantedFoot(leg.foot, id, style.stride, step);
      const knee = solve(leg, root, toe);
      key(leg.thigh, root, aim(leg.start, leg.knee, root, knee));
      key(leg.shin, knee, aim(leg.knee, leg.foot, knee, toe));
      key(leg.ankle, toe, new Quaternion().setFromAxisAngle(up, (toe.y - leg.foot.y) * 0.58));
    }
    for (const pose of arms) pose(f, key);
  }
  const input = attribute(doc, 'SCALAR', new Float32Array(times));
  for (const [joint, track] of tracks) {
    for (const path of ['translation', 'rotation']) {
      const samples = track[path];
      if (samples.length === 0) continue;
      const values = attribute(doc, path === 'rotation' ? 'VEC4' : 'VEC3', new Float32Array(samples));
      const sampler = doc
        .createAnimationSampler()
        .setInput(input)
        .setOutput(values)
        .setInterpolation('LINEAR');
      clip
        .addSampler(sampler)
        .addChannel(
          doc
            .createAnimationChannel()
            .setSampler(sampler)
            .setTargetNode(skin.listJoints()[joint])
            .setTargetPath(path),
        );
    }
  }
}
