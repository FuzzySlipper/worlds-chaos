// Give both fitted globes a single changeable material, as in Wandering.
// The light copy reduces the eyes along with the clothes. Match by bind
// position so neither a brow nor a pair of glasses can join the selection.
import { compactPrimitive } from '@gltf-transform/functions';
import { attribute } from '../glb.mjs';

export function fitEyes(doc, source, dropMm = 0) {
  const root = doc.getRoot();
  const figure = root
    .listMeshes()
    .find((mesh) => mesh.getName() === 'figure')
    .listPrimitives()[0];
  const key = (p, i) => p.subarray(3 * i, 3 * i + 3).join(',');
  const projection = new Map();
  for (const side of ['Left', 'Right']) {
    const p = source.mesh('eye' + side + '_lod0_mesh').POSITION;
    // Use the original silhouette, before reduction can eat a pole. Both
    // catchlights belong on the same side, even on a mirrored head.
    const x = p.filter((_, i) => i % 3 === 0);
    const y = p.filter((_, i) => i % 3 === 1);
    const left = Math.min(...x),
      width = Math.max(...x) - left;
    const top = Math.max(...y),
      height = top - Math.min(...y);
    // Calibrate the gaze to the opening between this head's lids once.
    for (let i = 0; i < x.length; i++) {
      projection.set(key(p, i), [(x[i] - left) / width, (top - y[i] - dropMm / 1000) / height]);
    }
  }

  const pos = figure.getAttribute('POSITION').getArray();
  const indices = figure.getIndices(),
    triangles = indices.getArray();
  const eyes = [],
    rest = [];
  for (let t = 0; t < triangles.length; t += 3) {
    const tri = triangles.subarray(t, t + 3);
    const target = tri.every((i) => projection.has(key(pos, i))) ? eyes : rest;
    target.push(...tri);
  }
  const pair = figure.clone().setIndices(attribute(doc, 'SCALAR', new Uint32Array(eyes)));
  indices.setArray(new Uint32Array(rest));
  compactPrimitive(pair);
  if (rest.length) compactPrimitive(figure);
  else {
    // On a head-only export the two globes can be the last rigid part.
    // Leave the skeleton in place and drop the empty drawable.
    const node = root.listNodes().find((n) => n.getMesh()?.listPrimitives().includes(figure));
    node.setMesh(null).setSkin(null);
  }
  const positions = pair.getAttribute('POSITION').getArray();
  const uv = pair.getAttribute('TEXCOORD_0');
  for (let i = 0; i < uv.getCount(); i++) uv.setElement(i, projection.get(key(positions, i)));
  pair.setMaterial(doc.createMaterial('eyes').setRoughnessFactor(0.85).setMetallicFactor(0));
  const mesh = doc.createMesh('eyes').addPrimitive(pair);
  root.listScenes()[0].addChild(doc.createNode('Eyes').setMesh(mesh).setSkin(root.listSkins()[0]));
}
