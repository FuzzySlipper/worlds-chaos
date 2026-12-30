import { compactPrimitive } from '@gltf-transform/functions';

// Long swept locks are separate ribbons. Trim a whole lock at the root
// when its end strays across an eye, leaving the adjacent braids intact.
export function clearEyes(doc, frame) {
  const hair = doc
    .getRoot()
    .listMeshes()
    .find((m) => m.getName() === 'hair.main')
    .listPrimitives()[0];
  const pos = hair.getAttribute('POSITION'),
    indices = hair.getIndices(),
    tri = indices.getArray();
  const parent = Array.from({ length: pos.getCount() }, (_, i) => i);
  function root(i) {
    while (parent[i] !== i) i = parent[i];
    return i;
  }
  for (let t = 0; t < tri.length; t += 3) {
    const a = root(tri[t]);
    parent[root(tri[t + 1])] = a;
    parent[root(tri[t + 2])] = a;
  }
  const drop = new Set();
  for (let i = 0; i < parent.length; i++) {
    const [x, y, z] = pos.getElement(i, []);
    const eye = x < 0 ? frame.eyeR : frame.eyeL;
    if (Math.abs(x - eye[0]) < 0.022 && Math.abs(y - eye[1]) < 0.026 && z > eye[2] + 0.009)
      drop.add(root(i));
  }
  if (drop.size) {
    indices.setArray(tri.filter((i) => !drop.has(root(i))));
    compactPrimitive(hair);
  }
}
