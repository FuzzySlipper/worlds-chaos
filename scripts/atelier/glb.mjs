import { Document, NodeIO } from '@gltf-transform/core';
import { fileURLToPath } from 'node:url';
import { mkdirSync } from 'node:fs';

export const output = fileURLToPath(new URL('../../content/atelier/', import.meta.url));
mkdirSync(output, { recursive: true });
export const io = new NodeIO();

export function model(name) {
  const doc = new Document();
  doc.createBuffer();
  const mesh = doc.createMesh(name);
  doc.createScene().addChild(doc.createNode(name).setMesh(mesh));
  return { doc, mesh };
}

export function attribute(doc, type, data) {
  return doc.createAccessor().setBuffer(doc.getRoot().listBuffers()[0]).setType(type).setArray(data);
}

export function primitive(doc, mesh, material, values) {
  const acc = (type, data) => attribute(doc, type, new Float32Array(data));
  const p = doc
    .createPrimitive()
    .setMaterial(material)
    .setAttribute('POSITION', acc('VEC3', values.positions))
    .setAttribute('NORMAL', acc('VEC3', values.normals))
    .setAttribute('TEXCOORD_0', acc('VEC2', values.uv))
    .setAttribute('COLOR_0', acc('VEC3', values.colors));
  if (values.indices) p.setIndices(attribute(doc, 'SCALAR', new Uint32Array(values.indices)));
  if (values.joints)
    p.setAttribute('JOINTS_0', attribute(doc, 'VEC4', new Uint16Array(values.joints))).setAttribute(
      'WEIGHTS_0',
      acc('VEC4', values.weights),
    );
  mesh.addPrimitive(p);
}

export const rgb = (hex) => [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16) / 255);
export const linear = (hex) => rgb(hex).map((v) => (v <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4));
