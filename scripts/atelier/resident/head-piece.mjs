import { prune } from '@gltf-transform/functions';
import { BufferGeometry, Float32BufferAttribute } from 'three';
import { io, primitive } from '../glb.mjs';

export async function headPiece(
  source,
  target,
  name,
  { positions, uv, indices },
  alpha = 'OPAQUE',
  meshName = name,
  articulate,
) {
  const doc = await io.read(source),
    root = doc.getRoot();
  const skin = root.listSkins()[0],
    joint = skin.listJoints().findIndex((j) => j.getName() === 'head');
  // Some fittings put the body and the skeleton on the same parent.
  for (const node of root.listNodes())
    if (node.getMesh()) {
      if (node.listChildren().length) node.setMesh(null).setSkin(null);
      else node.dispose();
    }
  const piece = doc.createMesh(meshName);
  root.listScenes()[0].addChild(doc.createNode(meshName).setMesh(piece).setSkin(skin));
  const colors = [],
    joints = [],
    weights = [];
  for (let i = 0; i < positions.length; i += 3) {
    colors.push(1, 1, 1);
    joints.push(joint, 0, 0, 0);
    weights.push(1, 0, 0, 0);
  }
  const shape = new BufferGeometry();
  shape.setAttribute('position', new Float32BufferAttribute(positions, 3));
  shape.setIndex(indices);
  shape.computeVertexNormals();
  primitive(doc, piece, doc.createMaterial(name).setDoubleSided(true).setAlphaMode(alpha), {
    positions,
    colors,
    uv,
    joints,
    weights,
    indices,
    normals: shape.attributes.normal.array,
  });
  if (articulate) articulate(doc, piece.listPrimitives()[0]);
  await doc.transform(prune({ keepAttributes: true, keepLeaves: true }));
  await io.write(target, doc);
}
