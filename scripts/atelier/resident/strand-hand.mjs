// The left hand carries the shade. Bake the contact into both ordinary
// clips on the coat, leaving head, feet and the free arm on their own tracks.
import { AnimationMixer, Matrix4, Quaternion, Vector3 } from 'three';
import { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';
import { io, attribute } from '../glb.mjs';

const { PI, sin, cos, sqrt, max, min } = Math;
const v = (...a) => new Vector3(...a);
const turn = PI * 2;
function frame(forward, up) {
  const y = up.clone().normalize(),
    x = v().crossVectors(y, forward).normalize();
  return new Quaternion().setFromRotationMatrix(new Matrix4().makeBasis(x, y, v().crossVectors(x, y)));
}

function writeRotations(doc, clip, seconds, keys) {
  const nodes = doc.getRoot().listSkins()[0].listJoints();
  const times = attribute(doc, 'SCALAR', Float32Array.from(seconds));
  for (const [name, values] of keys) {
    const node = nodes.find((n) => n.getName() === name);
    const target = clip
      .listChannels()
      .find((c) => c.getTargetNode() === node && c.getTargetPath() === 'rotation');
    const sampler = doc
      .createAnimationSampler()
      .setInterpolation('LINEAR')
      .setInput(times)
      .setOutput(attribute(doc, 'VEC4', new Float32Array(values)));
    clip.addSampler(sampler);
    if (!target) {
      clip.addChannel(
        doc.createAnimationChannel().setTargetNode(node).setTargetPath('rotation').setSampler(sampler),
      );
      continue;
    }
    const old = target.getSampler();
    target.setSampler(sampler);
    if (!clip.listChannels().some((c) => c.getSampler() === old)) {
      const data = [old.getInput(), old.getOutput()];
      old.dispose();
      for (const a of data) if (a.listParents().length === 1) a.dispose();
    }
  }
}

export async function dressHand(doc, key) {
  const { scene, animations } = await new GLTFLoader().parseAsync(
    (await io.writeBinary(doc)).slice().buffer,
    '',
  );
  const bones = new Map();
  scene.updateMatrixWorld(true);
  scene.traverse((b) => {
    if (b.isBone) bones.set(b.name, b);
  });
  const pos = (name) => bones.get(name).getWorldPosition(v());
  const rest = new Map(
    [...bones].map(([k, b]) => [k, { p: pos(k), q: b.getWorldQuaternion(new Quaternion()) }]),
  );
  const span = (a, b) => rest.get(b).p.clone().sub(rest.get(a).p);
  const upper = 'upperarm_l',
    lower = 'lowerarm_l',
    hand = 'hand_l',
    middle = 'middle_01_l';
  const palm = span(hand, middle),
    across = span('pinky_01_l', 'index_01_l');
  const axes = frame(palm, across);
  const handle = rest
    .get(middle)
    .p.clone()
    .add(v(-0.028, 0, 0.005).applyQuaternion(axes));
  const wrist = rest.get(hand).p.clone().sub(handle);
  const a = span(upper, lower).length(),
    b = span(lower, hand).length();
  const mixer = new AnimationMixer(scene);
  const parasol = key === 'parasol';
  for (const clip of doc.getRoot().listAnimations()) {
    const walk = clip.getName() === 'Walk';
    const keys = new Map(),
      seconds = [];
    const action = animations.find((a) => a.name === clip.getName());
    mixer.stopAllAction();
    mixer.clipAction(action).play();
    function setWorld(name, q) {
      const node = bones.get(name);
      const local = node.parent.getWorldQuaternion(new Quaternion()).invert().multiply(q).normalize();
      node.quaternion.copy(local);
      node.updateWorldMatrix(true, true);
      const data = keys.get(name) ?? [];
      if (data.length && local.dot(new Quaternion().fromArray(data, data.length - 4)) < 0)
        local.set(-local.x, -local.y, -local.z, -local.w);
      data.push(...local.toArray());
      keys.set(name, data);
    }
    function aim(name, axis, direction) {
      const rotation = new Quaternion().setFromUnitVectors(axis.normalize(), direction.normalize());
      setWorld(name, rotation.multiply(rest.get(name).q));
    }
    const count = walk ? 40 : 160;
    for (let i = 0; i <= count; i++) {
      const part = i / count;
      seconds.push(action.duration * part);
      mixer.setTime(action.duration * part);
      scene.updateMatrixWorld(true);
      const phase = turn * part;
      const wave = walk ? 0.19 * sin(phase) : sin(phase * 8) * (0.55 + 0.45 * cos(2 * phase));
      const axis = parasol
        ? v(0.115 + 0.027 * sin(phase * 2), 1, -0.29 + 0.025 * cos(phase))
        : v(-0.27, 1, wave * 0.57 - 0.11);
      axis.normalize();
      const pose = frame(v(-0.29, 0, 1), axis);
      const change = pose.clone().multiply(axes.clone().invert());
      const shoulder = pos(upper);
      const centre = shoulder
        .clone()
        .add(
          parasol
            ? v(0.109, -0.121 + 0.009 * sin(phase * 2), 0.295)
            : v(0.032 + 0.046 * sin(phase), -0.177 + 0.025 * sin(phase * 2), 0.361 + wave * 0.029),
        );
      const joint = centre.clone().add(wrist.clone().applyQuaternion(change));
      // Solve the elbow outboard so the folded fan clears the bodice.
      const ray = joint.clone().sub(shoulder),
        d = ray.length();
      ray.normalize();
      const pole = v(0.75, -1, -0.2);
      pole.addScaledVector(ray, -pole.dot(ray)).normalize();
      const along = (a * a - b * b + d * d) / (2 * d);
      const elbow = shoulder
        .clone()
        .addScaledVector(ray, along)
        .addScaledVector(pole, sqrt(max(0, a * a - along * along)));
      aim(upper, span(upper, lower), elbow.clone().sub(shoulder));
      aim(lower, span(lower, hand), joint.clone().sub(elbow));
      setWorld(hand, change.clone().multiply(rest.get(hand).q));
      for (const finger of ['index', 'middle', 'ring', 'pinky', 'thumb']) {
        const names = [1, 2, 3].map((n) => finger + '_0' + n + '_l');
        for (const [j, name] of names.entries()) {
          const start = pos(name),
            r = start.clone().sub(centre);
          r.addScaledVector(axis, -axis.dot(r));
          const tangent = min(1, [0.023, 0.021, 0.019][j] / r.length());
          const dir =
            finger === 'thumb'
              ? v([-0.035, -0.021, -0.009][j], [0.033, 0.043, 0.043][j], [-0.013, 0.012, 0.027][j])
                  .applyQuaternion(pose)
                  .add(centre)
                  .sub(start)
              : v()
                  .crossVectors(r, axis)
                  .multiplyScalar(tangent)
                  .addScaledVector(r, -sqrt(1 - tangent * tangent));
          aim(name, j < 2 ? span(name, names[j + 1]) : span(names[1], name), dir);
        }
      }
    }
    writeRotations(doc, clip, seconds, keys);
  }
  return {
    axes,
    handle,
    bone: doc
      .getRoot()
      .listSkins()[0]
      .listJoints()
      .findIndex((n) => n.getName() === hand),
  };
}

// Produce a second canopy position for every rib and fold. Its tip stays
// on the shaft and its outer edge swings down beside the handle.
export function addFold(doc, mesh, fold) {
  for (const p of mesh.listPrimitives()) {
    const delta =
      p.getMaterial().getName() === 'notions'
        ? fold
        : new Float32Array(p.getAttribute('POSITION').getCount() * 3);
    p.addTarget(
      doc.createPrimitiveTarget('fold-parasol').setAttribute('POSITION', attribute(doc, 'VEC3', delta)),
    );
  }
  mesh.setWeights([0]).setExtras({ targetNames: ['fold-parasol'] });
}
export function handwork({ notions, patch, oval, grip }, key) {
  const { axes, handle, bone } = grip;
  const fixed = { j: [bone, 0, 0, 0], w: [1, 0, 0, 0] };
  const start = notions.positions.length / 3;
  const parasol = key === 'parasol';
  function ring(id, y, end, r) {
    patch(id, 12, 5, (u, v) => [r * sin(u * turn), y + v * (end - y), r * cos(u * turn)], false, fixed);
  }
  ring('wood', -84, parasol ? 863 : 84, parasol ? 11 : 10);
  oval('brass', 0, -84, 0, 16, 16, 16, fixed);
  ring('brass', 44, 79, 13);
  const cover = notions.positions.length / 3;
  if (parasol) {
    const ribs = 12;
    function canopy(a, t, d) {
      const open = (turn * a) / ribs;
      const fold = sin(PI * (a - Math.floor(a)));
      const reach = (458 - 14 * fold) * t;
      const h = 835 - 171 * t * t - 10 * t * fold + d;
      return [reach * sin(open), h, reach * cos(open)];
    }
    for (let i = 0; i < ribs; i++) {
      const sheet = (id, lo, hi, d) =>
        patch(id, 8, 8, (u, v) => canopy(i + u, hi - v * (hi - lo), d), false, fixed);
      sheet('paperIvory', 0, 1, 0);
      sheet('canopyPrint', 0.67, 0.979, 3);
      for (const d of [-4, 5]) sheet('deep', 0.962, 1, d);
      patch(
        'paperIvory',
        9,
        3,
        (u, v) => {
          const p = canopy(i + u, 1, 0);
          p[1] -= (1 - v) * (12 + 34 * sin(u * PI));
          return p;
        },
        false,
        fixed,
      );
      patch('cane', 3, 14, (u, v) => canopy(i + 0.04 * (u - 0.5), 1 - v, -6), false, fixed);
      patch('inkblue', 3, 11, (u, v) => canopy(i + 0.021 * (u - 0.5), 1 - v, 7), false, fixed);
      oval('brass', ...canopy(i, 1, 0), 7, 7, 7, fixed);
    }
    oval('wood', 0, 843, 0, 32, 20, 32, fixed);
    oval('brass', 0, 869, 0, 12, 22, 12, fixed);
  } else {
    const petal = (u, v, d) => {
      const a = (u - 0.5) * 2.19;
      const r = 55 + v * 187;
      return [r * sin(a), 74 + r * cos(a), d + 10 * Math.cos(14 * turn * u) * v];
    };
    patch('fanPrint', 56, 14, (u, v) => petal(u, v, 0), false, fixed);
    for (let j = 0; j <= 14; j++)
      patch(
        'cane',
        2,
        8,
        (u, v) => {
          const [x, y, z] = petal(j / 14, 1, 3);
          return [v * x + 7 * (u - 0.5), 74 + v * (y - 74), z * v + 2];
        },
        false,
        fixed,
      );
    oval('brass', 0, 73, 3, 17, 17, 11, fixed);
    oval('cobalt', 0, 73, 11, 11, 11, 7, fixed);
  }
  const { positions, normals } = notions;
  notions.held = { start, count: positions.length / 3 - start };
  if (parasol) notions.fold = new Float32Array(positions.length);
  for (let i = start * 3; i < positions.length; i += 3) {
    // The assembled sheet is in metres. The rib lengths below are mm.
    const p = v().fromArray(positions, i).multiplyScalar(1000);
    if (parasol && i >= cover * 3 && Math.hypot(p.x, p.z) > 34) {
      const r = Math.hypot(p.x, p.z),
        angle = Math.atan2(p.x, p.z);
      const radius = 12 + 0.077 * r + 7 * sin(angle * 12);
      const down = 835 - Math.hypot(r, 835 - p.y);
      v(radius * sin(angle), down, radius * cos(angle))
        .sub(p)
        .multiplyScalar(0.001)
        .applyQuaternion(axes)
        .toArray(notions.fold, i);
    }
    p.multiplyScalar(0.001).applyQuaternion(axes).add(handle).toArray(positions, i);
    v().fromArray(normals, i).applyQuaternion(axes).toArray(normals, i);
  }
}
