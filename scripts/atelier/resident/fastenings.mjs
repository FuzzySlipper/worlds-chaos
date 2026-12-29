// Small solid fittings. Take the joint weights at the point of attachment
// so a pin stays with the collar or bib as it turns.
import { SphereGeometry } from 'three';
import { linear, primitive } from '../glb.mjs';

export function fastenings(doc, garment, vertices, brooch) {
  const root = doc.getRoot(),
    skin = root.listSkins()[0];
  const name = brooch ? 'Herbalist’s brooch' : 'Apron rivets';
  const mesh = doc.createMesh(name);
  const metal = doc.createMaterial(name).setMetallicFactor(0.28).setRoughnessFactor(0.62);
  const v = { positions: [], normals: [], indices: [], colors: [], uv: [], joints: [], weights: [] };

  function pin(x, y, z) {
    const p = garment.POSITION;
    let nearest = Infinity,
      anchor;
    for (const i of vertices) {
      const d = (p[3 * i] - x) ** 2 + (p[3 * i + 1] - y) ** 2 + (p[3 * i + 2] - z) ** 2;
      if (d < nearest) {
        nearest = d;
        anchor = i;
      }
    }
    // At each rivet follow the actual front of the bib. Its left and
    // right sides settle at slightly different depths.
    if (!brooch) z = p[3 * anchor + 2] + 0.002;
    const joints = garment.JOINTS_0.subarray(4 * anchor, 4 * anchor + 4);
    const weights = garment.WEIGHTS_0.subarray(4 * anchor, 4 * anchor + 4);
    function oval(width, height, rise, depth, colour) {
      const part = new SphereGeometry(1, 16, 8);
      part.scale(width * 0.001, height * 0.001, depth * 0.001);
      if (brooch) part.rotateX(0.48);
      part.translate(x, y, z + rise * 0.001);
      const offset = v.positions.length / 3;
      v.positions.push(...part.attributes.position.array);
      v.normals.push(...part.attributes.normal.array);
      v.uv.push(...part.attributes.uv.array);
      v.indices.push(...part.index.array.map((i) => i + offset));
      const dye = linear(colour);
      for (let i = 0; i < part.attributes.position.count; i++) {
        v.colors.push(...dye);
        v.joints.push(...joints);
        v.weights.push(...weights);
      }
    }
    if (brooch) {
      oval(17, 21, 0, 6, '#99612d');
      oval(15, 19, 2, 6, '#d3aa59');
      oval(12, 16, 5, 7, '#215349');
    } else {
      oval(9, 9, 0, 5, '#613422');
      oval(6, 6, 4, 4, '#d39851');
    }
  }
  if (brooch) pin(0, 1.332, 0.073);
  else for (const side of [-1, 1]) pin(0.078 * side, 1.283, 0.148);
  primitive(doc, mesh, metal, v);
  root.listScenes()[0].addChild(doc.createNode(name).setMesh(mesh).setSkin(skin));
}
