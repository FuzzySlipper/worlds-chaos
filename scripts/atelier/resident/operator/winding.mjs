// A removable hand crank fits over the boss behind the guard. Bake the
// reach once on the medium adult frame. No IK or joint queries at play time.
import { AnimationMixer, BoxGeometry, CylinderGeometry, Matrix4, Quaternion, Vector3 } from 'three';
import { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';
import { attribute, io, model, primitive } from '../../glb.mjs';

const { cos, sin, PI, sqrt, max } = Math;
const vec = (...p) => new Vector3(...p),
  q = () => new Quaternion();
const axis = (a, b) => b.clone().sub(a);
const xAxis = vec(1, 0, 0),
  zAxis = vec(0, 0, 1);
const turn = 2 * PI,
  frames = 64;
// From the left foot mark to the shaft, in the operator's forward frame.
// Feet at (bayX - 3, 2, -20), axle at (bayX, 25, -35), in 62.5 mm cells.
const hub = vec(-3, 23, 0).multiplyScalar(0.0625),
  radius = 0.206,
  reach = 0.406;
const angle = (t) => (turn * t) / frames;
const palmAngle = -0.13;
const offset = vec(0, 0.03, 0);
function grip(t) {
  return hub.clone().add(vec(radius * cos(angle(t)), radius * sin(angle(t)), reach));
}
function basis(a, b) {
  const x = a.clone().normalize(),
    z = vec().crossVectors(x, b).normalize();
  return q().setFromRotationMatrix(new Matrix4().makeBasis(x, vec().crossVectors(z, x), z));
}
function shoulder(elbowTarget, wrist, start, length, forearm) {
  const ray = axis(start, wrist),
    d = ray.length();
  ray.normalize();
  const pole = elbowTarget.addScaledVector(ray, -elbowTarget.dot(ray)).normalize();
  const along = (length * length + d * d - forearm * forearm) / (2 * d);
  return start
    .clone()
    .addScaledVector(ray, along)
    .addScaledVector(pole, sqrt(max(0, length * length - along * along)));
}

// Use the ordinary standing clip for the feet and free arm. Solve the
// working arm in world space and write the results back as local rotations.
export async function motion(source, gesture = 'Winding') {
  const { scene, animations } = await new GLTFLoader().parseAsync(
    (await io.writeBinary(source)).slice().buffer,
    '',
  );
  const mixer = new AnimationMixer(scene),
    action = mixer.clipAction(animations[0]);
  const joint = (name) => scene.getObjectByName(name);
  const pos = (name) => joint(name).getWorldPosition(vec());
  const orientation = (name) => joint(name).getWorldQuaternion(q());
  const rest = {},
    rot = {};
  scene.updateMatrixWorld(true);
  scene.traverse((j) => {
    if (j.isBone) {
      rest[j.name] = pos(j.name);
      rot[j.name] = orientation(j.name);
    }
  });
  const upper = 'upperarm_r',
    lower = 'lowerarm_r',
    hand = 'hand_r';
  const span = (a, b) => axis(rest[a], rest[b]);
  const palm = span(hand, 'middle_01_r'),
    wide = span('pinky_01_r', 'index_01_r');
  const palmBasis = basis(palm, wide).invert();
  const length = span(upper, lower).length(),
    forearm = span(lower, hand).length();
  const samples = new Map();
  const record = (name, bone) => {
    const list = samples.get(name) ?? [];
    const value = bone.quaternion.clone().normalize();
    if (list.length && list.at(-1).dot(value) < 0) value.set(-value.x, -value.y, -value.z, -value.w);
    list.push(value);
    samples.set(name, list);
  };
  const previous = new Map();
  function setWorld(name, quaternion) {
    const bone = joint(name);
    if (gesture === 'Salute') previous.set(bone, bone.quaternion.clone());
    bone.quaternion.copy(bone.parent.getWorldQuaternion(q()).invert().multiply(quaternion));
    bone.updateWorldMatrix(true, true);
    record(name, bone);
  }
  function aim(name, restDirection, to, weight = 1) {
    const direction = axis(pos(name), to);
    const rotation = q().setFromUnitVectors(restDirection.clone().normalize(), direction.normalize());
    const target = rotation.multiply(rot[name]);
    setWorld(name, weight === 1 ? target : orientation(name).slerp(target, weight));
  }
  function salute(seconds) {
    const start = 0.51,
      end = 2.45;
    const arc = Math.max(0, Math.min(1, (seconds - start) / 0.73, (end + 0.81 - seconds) / 0.81));
    const raised = arc * arc * (3 - 2 * arc);
    const fingers = vec(0.925, 0.376, -0.062).normalize();
    const palmTurn = basis(fingers, vec(0.03, 0.22, -1)).multiply(palmBasis);
    // Pass outside the equipment on the way to the brim. Let the
    // elbow flare at the end of the movement, with the wrist straight.
    const wrist = pos(hand).lerp(pos('head').add(vec(-0.223, 0.015, 0.106)), raised);
    wrist.x -= 0.109 * sin(raised * PI);
    wrist.z += 0.232 * sin(raised * PI);
    const elbow = shoulder(vec(-1, -0.52, 0.25), wrist, pos(upper), length, forearm);
    const weight = Math.min(1, raised * 7);
    aim(upper, span(upper, lower), elbow, weight);
    aim(lower, span(lower, hand), wrist, weight);
    setWorld(hand, orientation(hand).slerp(palmTurn.clone().multiply(rot[hand]), raised));
    for (const digit of ['thumb', 'index', 'middle', 'ring', 'pinky']) {
      const names = [1, 2, 3].map((n) => digit + '_0' + n + '_r');
      for (const [j, name] of names.entries()) {
        const dir = digit === 'thumb' ? vec(1, 0.34, 0.21) : fingers;
        const restAxis = j < 2 ? span(name, names[j + 1]) : span(names[1], name);
        const correction = q().setFromUnitVectors(
          restAxis.applyQuaternion(palmTurn).normalize(),
          dir.clone().normalize(),
        );
        setWorld(name, orientation(name).slerp(correction.multiply(palmTurn).multiply(rot[name]), raised));
      }
    }
  }
  action.play();
  for (let i = 0; i <= frames; i++) {
    // The mixer skips unchanged keys. Restore the original pose before
    // sampling or the salute's straight fingers persist on the way down.
    for (const [bone, rotation] of previous) bone.quaternion.copy(rotation);
    previous.clear();
    mixer.setTime((i * 8) / frames);
    scene.updateMatrixWorld(true);
    if (gesture === 'Salute') {
      salute((i * 4) / frames);
      continue;
    }
    const t = angle(i);
    // A small transfer of weight over planted boots. The gaze follows
    // the upper part of the stroke, with a little lag at each reversal.
    setWorld(
      'spine_02',
      q()
        .setFromAxisAngle(xAxis, 0.15 + 0.068 * (0.72 * sin(t) - 0.69 * cos(t)))
        .multiply(orientation('spine_02')),
    );
    setWorld(
      'spine_04',
      q()
        .setFromAxisAngle(zAxis, -0.048 * cos(t))
        .multiply(orientation('spine_04')),
    );
    setWorld(
      'head',
      q()
        .setFromAxisAngle(xAxis, 0.21 - 0.113 * sin(t - 0.23))
        .multiply(q().setFromAxisAngle(vec(0, 1, 0), -0.19 + 0.084 * cos(t - 0.23)))
        .multiply(rot.head),
    );
    const centre = grip(i);
    const fingers = vec(cos(palmAngle), sin(palmAngle), 0);
    const orient = basis(fingers, vec(0, 0, -1)).multiply(palmBasis);
    const wrist = centre.clone().add(offset).sub(palm.clone().applyQuaternion(orient));
    const elbow = shoulder(vec(-0.85, -1, -0.2), wrist, pos(upper), length, forearm);
    aim(upper, span(upper, lower), elbow);
    aim(lower, span(lower, hand), wrist);
    setWorld(hand, orient.clone().multiply(rot[hand]));
    // Wrap three segments around a 36 mm grip. The thumb opposes
    // the index finger, with the palm remaining clear of the turning arm.
    for (const finger of ['index', 'middle', 'ring', 'pinky', 'thumb']) {
      const names = [1, 2, 3].map((n) => finger + '_0' + n + '_r');
      const thumb = finger === 'thumb';
      for (const [j, name] of names.entries()) {
        // Each finger wraps a different length of the circumference.
        // Aim each shaft tangent to the handle, allowing for bone thickness.
        const start = pos(name),
          x = start.x - centre.x,
          y = start.y - centre.y;
        const r = Math.hypot(x, y);
        const tangent = Math.min(1, [0.0238, 0.0225, 0.0215][j] / r);
        const inward = sqrt(max(0, 1 - tangent * tangent));
        const end = thumb
          ? centre.clone().add(vec([-0.039, -0.022, 0.007][j], [0.0, -0.021, -0.023][j], -0.046))
          : start.clone().add(vec(y * tangent - x * inward, -x * tangent - y * inward, 0));
        aim(name, j < 2 ? span(name, names[j + 1]) : span(names[1], name), end);
      }
    }
  }
  return samples;
}

function track(doc, clip, node, values) {
  const seconds = Float32Array.from(values, (_, i) => (i * 4) / frames);
  const sampler = doc
    .createAnimationSampler()
    .setInterpolation('LINEAR')
    .setInput(attribute(doc, 'SCALAR', seconds))
    .setOutput(attribute(doc, 'VEC4', new Float32Array(values.flatMap((v) => v.toArray()))));
  clip
    .addSampler(sampler)
    .addChannel(
      doc.createAnimationChannel().setTargetNode(node).setTargetPath('rotation').setSampler(sampler),
    );
}
export function addCycle(doc, samples, name) {
  const idle = doc.getRoot().listAnimations()[0];
  const action = doc.createAnimation(name);
  const times = new Map();
  for (const ch of idle.listChannels()) {
    const path = ch.getTargetPath(),
      node = ch.getTargetNode(),
      name = node.getName();
    if (samples.has(name) && path === 'rotation') {
      track(doc, action, node, samples.get(name));
      continue;
    }
    const sampler = ch.getSampler(),
      input = sampler.getInput();
    if (!times.has(input))
      times.set(
        input,
        attribute(
          doc,
          'SCALAR',
          input.getArray().map((t) => t * 0.5),
        ),
      );
    const copy = sampler.clone().setInput(times.get(input));
    action.addSampler(copy).addChannel(ch.clone().setSampler(copy));
  }
}

// Keep the tool in its own appearance. No operator or handwheel needs
// to be baked into the hall, and no tool shows up on a walk or portrait.
export async function tool(path) {
  const { doc, mesh } = model('Winding key'),
    node = doc.getRoot().listNodes()[0];
  const pin = doc.createNode('Shaft').setTranslation(hub.toArray());
  node.addChild(pin);
  const skin = doc
    .createSkin()
    .addJoint(pin)
    .setSkeleton(pin)
    .setInverseBindMatrices(
      attribute(doc, 'MAT4', new Float32Array(new Matrix4().makeTranslation(hub).invert().elements)),
    );
  node.setSkin(skin);
  const out = { positions: [], uv: [], normals: [], indices: [], joints: [], weights: [], colors: [] };
  // Use the existing works paint chart for dark iron, copper and the grip.
  function add(shape, x, z, slot) {
    const base = out.positions.length / 3;
    shape.translate(hub.x + x, hub.y, z);
    for (const k of shape.index.array) out.indices.push(base + k);
    const { position, normal, uv } = shape.attributes;
    for (let i = 0; i < position.count; i++) {
      out.positions.push(position.getX(i), position.getY(i), position.getZ(i));
      out.normals.push(normal.getX(i), normal.getY(i), normal.getZ(i));
      out.uv.push(0.025 + 0.95 * uv.getX(i), (slot + 0.025 + 0.95 * uv.getY(i)) / 18);
      out.colors.push(1, 1, 1);
      out.joints.push(0, 0, 0, 0);
      out.weights.push(1, 0, 0, 0);
    }
  }
  const rod = (x, z, r, length, dye) =>
    add(new CylinderGeometry(r, r, length, 12).rotateX(PI / 2), x, z, dye);
  rod(0, 0.69, 0.036, 0.504, 11);
  rod(0, 0.535, 0.052, 0.056, 12);
  add(new BoxGeometry(radius + 0.05, 0.055, 0.047), radius / 2, 0.52, 11);
  rod(0, 0.49, 0.025, 0.017, 12);
  rod(radius, 0.51, 0.033, 0.074, 12);
  rod(radius, reach, 0.018, 0.151, 4);
  for (const z of [reach - 0.073, reach + 0.073]) rod(radius, z, 0.024, 0.012, 12);
  primitive(doc, mesh, doc.createMaterial('crank').setDoubleSided(true), out);
  track(
    doc,
    doc.createAnimation('Winding'),
    pin,
    Array.from({ length: frames + 1 }, (_, t) => q().setFromAxisAngle(zAxis, angle(t))),
  );
  await io.write(path, doc);
}
