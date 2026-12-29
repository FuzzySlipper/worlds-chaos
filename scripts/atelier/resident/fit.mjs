// A small change to the idle on this rig only. Relax the curled fingers,
// and turn the upper arms inwards a few degrees at the shoulders.
import { Quaternion, Vector3, CatmullRomCurve3, TubeGeometry } from 'three';
import { primitive, linear } from '../glb.mjs';

export function relax(root, skirt = false) {
  const rest = root.listAnimations().find((a) => a.getName() === 'Standing-Idle');
  for (const channel of rest.listChannels()) {
    if (channel.getTargetPath() !== 'rotation') continue;
    const joint = channel.getTargetNode(),
      id = joint.getName();
    const hand = /^(thumb|index|middle|ring|pinky)_/.test(id);
    const arm = /^upperarm_[lr]$/.test(id);
    if (!hand && !arm) continue;
    const sampler = channel.getSampler(),
      values = sampler.getOutput().clone();
    sampler.setOutput(values);
    const bind = new Quaternion(...joint.getRotation());
    const parent = new Quaternion(...joint.getParentNode().getWorldRotation());
    const axis = new Vector3(0, 0, 1).applyQuaternion(parent.invert());
    const adjust = new Quaternion().setFromAxisAngle(
      axis,
      (id.endsWith('_l') ? -0.13 : 0.105) * (skirt ? 0.32 : 1),
    );
    for (let i = 0; i < values.getCount(); i++) {
      const q = new Quaternion(...values.getElement(i, []));
      if (hand) q.slerp(bind, 0.77);
      else q.premultiply(adjust);
      values.setElement(i, q.normalize().toArray());
    }
  }
}

// Light oval wire frames. Both temples carry the same head weight as
// the bridge. No glass surface over the painted catchlight.
export function spectacles(doc) {
  const root = doc.getRoot(),
    skin = root.listSkins()[0];
  const head = skin.listJoints().findIndex((n) => n.getName() === 'head');
  const [x, y, z] = root.getAsset().extras.eyeMidpoint;
  const mesh = doc.createMesh('Reading glasses');
  const mat = doc.createMaterial('Old bronze').setMetallicFactor(0.35).setRoughnessFactor(0.59);
  const values = { positions: [], normals: [], indices: [], colors: [], uv: [], joints: [], weights: [] };
  function wire(points, radius, closed = false) {
    const curve = new CatmullRomCurve3(
      points.map(([u, v, w]) => new Vector3(x + 0.001 * u, y + 0.001 * v, z + 0.001 * w)),
      closed,
    );
    const g = new TubeGeometry(curve, closed ? 40 : 18, radius * 0.001, 6, closed);
    const offset = values.positions.length / 3;
    values.positions.push(...g.attributes.position.array);
    values.normals.push(...g.attributes.normal.array);
    values.uv.push(...g.attributes.uv.array);
    values.indices.push(...g.index.array.map((k) => k + offset));
    for (let i = 0; i < g.attributes.position.count; i++) {
      values.colors.push(...linear(closed ? '#685138' : '#806342'));
      values.joints.push(head, 0, 0, 0);
      values.weights.push(1, 0, 0, 0);
    }
  }
  for (const side of [-1, 1]) {
    wire(
      Array.from({ length: 24 }, (_, i) => {
        const a = (i * Math.PI) / 12;
        return [side * (33 + 22 * Math.cos(a)), -5 + 17 * Math.sin(a), 27 - 2 * Math.cos(a)];
      }),
      1.22,
      true,
    );
    wire(
      [
        [55 * side, -4, 25],
        [62 * side, -3, 22],
        [67 * side, -1, 9],
        [71 * side, 0, -35],
        [74 * side, 2, -77],
        [74 * side, -8, -102],
      ],
      1.05,
    );
  }
  wire(
    [
      [-11, -4, 29],
      [-9, 1, 31],
      [0, 5, 33],
      [9, 1, 31],
      [11, -4, 29],
    ],
    1.3,
  );
  primitive(doc, mesh, mat, values);
  root.listScenes()[0].addChild(doc.createNode('Spectacles').setMesh(mesh).setSkin(skin));
}
