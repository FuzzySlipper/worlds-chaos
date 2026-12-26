// Offline bridge from Studio's dressed MetaHuman game examples to the Redgate uniforms.
// Keep the original joint order, expression targets and native facial anatomy.
import { resolve, join } from 'node:path';
import { createRequire } from 'node:module';
import { compactPrimitive, prune } from '@gltf-transform/functions';
import sharp from 'sharp';
import { Vector3, MathUtils } from 'three';
import { attribute, io, linear, output, primitive, rgb } from './glb.mjs';
import { costume } from './costumes.mjs';

const studio = resolve(process.argv[2]);
const pkg = join(studio, 'packages/parahuman');
const { build } = createRequire(join(studio, 'package.json'))('esbuild');
const bundle = await build({
  stdin: { contents: "export {readFigure,paintFigure,defaultPaint} from './src/paint/index.ts'", resolveDir: pkg },
  platform: 'node',
  bundle: true,
  write: false,
  format: 'esm',
});
const { readFigure, paintFigure, defaultPaint } = await import(
  'data:text/javascript;base64,' + Buffer.from(bundle.outputFiles[0].contents).toString('base64')
);
const people = ['bruce', 'jelena', 'zuri'];

function skeleton(doc, s) {
  const bones = doc.getRoot().listSkins()[0].listJoints();
  const eye = new Vector3(...doc.getRoot().getAsset().extras.eyeMidpoint);
  const byName = new Map(bones.map((node, i) => [node.getName(), i]));
  const joint = (name) => new Vector3(...bones[byName.get(name)].getWorldTranslation());
  const mouthY = eye.y - [0.078, 0.068, 0.067][s];
  const limbs = [{ id: 'spine', joints: ['neck_01', 'pelvis'].map((n) => joint(n).toArray()) }];
  for (const side of ['l', 'r']) {
    for (const [id, chain] of [
      ['arm', ['upperarm', 'lowerarm', 'hand']],
      ['leg', ['thigh', 'calf', 'foot', 'ball']],
    ]) {
      limbs.push({ id, joints: chain.map((n) => joint(n + '_' + side).toArray()) });
    }
  }
  const frame = {
    limbs,
    eyeL: joint('eye.L').toArray(),
    eyeR: joint('eye.R').toArray(),
    eyeRadius: 0.013,
    mouthY,
    noseTipY: eye.y - 0.037,
    upperLipY: mouthY + 0.005,
    lowerLipY: mouthY - 0.006,
    chinY: eye.y - [0.136, 0.113, 0.109][s],
    groundY: 0,
    crownY: eye.y + 0.111,
    heightM: eye.y + 0.111,
    masculine: s === 0 ? 1 : 0,
    hair: rgb(['#8d8072', '#854629', '#301f25'][s]),
    haired: true,
  };
  // Sew each cuff to its forearm, keep shoulder insignia with the coat and
  // attach the headdress and earrings to the same animated head as the hair.
  function bind(p, { side, points, arm }, head) {
    const pair = (a, b = a, w = 0) => [
      [byName.get(a), byName.get(b), 0, 0],
      [1 - w, w, 0, 0],
    ];
    if (head) return pair('head');
    if (points) {
      const [a, b, c] = points;
      const t = p.clone().sub(b).dot(c.clone().sub(a).normalize());
      const u = MathUtils.smoothstep(t, -0.069, 0.069);
      if (!arm) return pair('thigh_' + side, 'calf_' + side, u);
      if (p.y > a.y - 0.03)
        return pair('spine_04', 'upperarm_' + side, 1 - MathUtils.smoothstep(p.y - a.y, -0.03, 0.108));
      return pair('upperarm_' + side, 'lowerarm_' + side, u);
    }
    const chest = joint('spine_04').y,
      waist = joint('spine_03').y,
      hip = joint('pelvis').y;
    if (p.y > waist) return pair('spine_03', 'spine_04', MathUtils.smoothstep(p.y, waist, chest));
    return pair('pelvis', 'spine_03', MathUtils.smoothstep(p.y, hip, waist));
  }
  return { joint, eye, frame, bind };
}

function cutUnderCloth(doc, body, rig) {
  const pos = body.getAttribute('POSITION').getArray(),
    indices = body.getIndices().getArray();
  const exposed = new Set();
  const hands = ['l', 'r'].map((side) => {
    const wrist = rig.joint('hand_' + side);
    return {
      wrist,
      axis: wrist
        .clone()
        .sub(rig.joint('lowerarm_' + side))
        .normalize(),
    };
  });
  for (let i = 0; i < pos.length; i += 3) {
    const p = new Vector3().fromArray(pos, i);
    if (
      (p.y > rig.frame.chinY - 0.076 && Math.abs(p.x) < 0.125) ||
      hands.some(({ wrist, axis }) => p.distanceTo(wrist) < 0.29 && p.clone().sub(wrist).dot(axis) > -0.078)
    )
      exposed.add(i / 3);
  }
  const keep = [];
  for (let j = 0; j < indices.length; j += 3) {
    const tri = indices.subarray(j, j + 3);
    if (tri.some((i) => exposed.has(i))) keep.push(...tri);
  }
  body.setIndices(attribute(doc, 'SCALAR', new Uint32Array(keep)));
}

async function paint(id, s, rig, body, art, pieces) {
  const tex = await sharp(art).ensureAlpha().raw().toBuffer({ resolveWithObject: true });
  const skin = {
    id: 'skin',
    kind: 'skin',
    positions: body.getAttribute('POSITION').getArray(),
    uv: body.getAttribute('TEXCOORD_0').getArray(),
    index: Uint32Array.from(body.getIndices().getArray()),
    color: rgb(['#b47959', '#ce9274', '#764330'][s]),
    art: { ...tex.info, data: tex.data },
  };
  const surfaces = [skin];
  for (const { geo, color, fit } of pieces) {
    if (!fit.paint) continue;
    surfaces.push({
      id: fit.paint,
      kind: 'cloth',
      formed: fit.paint === 'cap',
      positions: geo.attributes.position.array,
      uv: geo.attributes.uv.array,
      index: Uint32Array.from(geo.index.array),
      color: color.clone().convertLinearToSRGB().toArray(),
    });
  }
  const figure = await readFigure({ surfaces, frame: rig.frame });
  const settings = {
    ...defaultPaint('oil'),
    seed: 1764 + s * 137,
    dials: {
      size: 1.1,
      breaks: 1.44,
      contrast: 1.13,
      form: 0.67,
      folds: 1.19,
      age: s === 0 ? 1.14 : 0.32,
      stubble: s === 0 ? 0.45 : 0,
      crop: 0,
    },
  };
  const result = await paintFigure(figure, settings, { skinSize: 1536, wearSize: 512 });
  const [face, ...fabric] = result.surfaces;
  // Retain the model's own brows, lip edges and skin colour underneath the broad paint.
  const raw = { width: face.size, height: face.size, channels: 4 };
  const pigment = await sharp(art).resize(raw.width, raw.height, { fit: 'fill' }).ensureAlpha().raw().toBuffer();
  for (let i = 0; i < pigment.length; i += 4)
    for (let c = i; c < i + 3; c++) pigment[c] = Math.round(0.62 * pigment[c] + 0.38 * face.rgba[c]);
  await sharp(pigment, { raw })
    .removeAlpha()
    .png({ palette: true, colours: 256, dither: 0, effort: 3 })
    .toFile(output + id + '-skin.png');
  const layers = fabric.map((f, i) => ({
    input: Buffer.from(f.rgba),
    raw: { width: f.size, height: f.size, channels: 4 },
    left: (i % 3) * 512,
    top: Math.floor(i / 3) * 512,
  }));
  await sharp({ create: { width: 1536, height: 1024, channels: 3, background: '#41354a' } })
    .composite(layers)
    .png({ palette: true, colours: 256, dither: 0, effort: 3 })
    .toFile(output + id + '-cloth.png');
  const ridges = fabric.map((f, i) => ({
    input: Buffer.from(f.height),
    raw: { width: f.size, height: f.size, channels: 1 },
    left: layers[i].left,
    top: layers[i].top,
  }));
  await sharp({ create: { width: 1536, height: 1024, channels: 3, background: '#808080' } })
    .composite(ridges)
    .png({ palette: true, colours: 32, dither: 0 })
    .toFile(output + id + '-ridges.png');
  console.log(id, ...result.surfaces.map((f) => f.id + ' ' + f.strokes));
  return new Map(fabric.map(({ id }, i) => [id, [i % 3, Math.floor(i / 3)]]));
}

async function buildActor(id, s) {
  const doc = await io.read(join(studio, 'workspace/metahuman-faces/detail', id, id + '_30k.glb'));
  const root = doc.getRoot(),
    rig = skeleton(doc, s);
  const main = root.listNodes().find((n) => n.getName() === 'Character');
  const body = main.getMesh().listPrimitives()[0];
  const art = body.getMaterial().getBaseColorTexture().getImage();
  const materials = {};
  for (const key of ['skin', 'detail', 'oil', 'facing', 'fittings', 'eyes'])
    materials[key] = doc.createMaterial(key).setDoubleSided(true);
  for (const clip of root.listAnimations())
    if (!['Standing-Idle', 'Wave'].includes(clip.getName())) {
      for (const c of clip.listChannels()) c.dispose();
      for (const sampler of clip.listSamplers()) sampler.dispose();
      clip.dispose();
    }
  for (const node of root.listNodes()) {
    if (!node.getMesh()) continue;
    const p = node.getMesh().listPrimitives()[0];
    if (p === body) {
      p.setMaterial(materials.skin);
      continue;
    }
    if (!p.getAttribute('COLOR_0')) {
      const color = node.getName().startsWith('teeth')
        ? linear('#753931')
        : p.getMaterial().getBaseColorFactor().slice(0, 3);
      const colors = new Float32Array(p.getAttribute('POSITION').getCount() * 3);
      for (let i = 0; i < colors.length; i += 3) colors.set(color, i);
      p.setAttribute('COLOR_0', attribute(doc, 'VEC3', colors));
    }
    p.setMaterial(node.getName().startsWith('eye') ? materials.eyes : materials.detail);
  }
  const pieces = [];
  costume(s, rig, (geo, slot, color, fit = {}) => pieces.push({ geo, slot, color, fit }));
  cutUnderCloth(doc, body, rig);
  compactPrimitive(body);
  const atlas = await paint(id, s, rig, body, art, pieces);
  const uniform = doc.createMesh('Tailoring');
  main.addChild(doc.createNode('Uniform').setMesh(uniform).setSkin(main.getSkin()));
  for (const slot of ['oil', 'facing', 'fittings']) {
    const positions = [],
      normals = [],
      colors = [],
      uv = [],
      indices = [],
      joints = [],
      weights = [];
    for (const { geo, color, fit, slot: kind } of pieces) {
      if ((fit.paint ? 'oil' : kind) !== slot) continue;
      const offset = positions.length / 3;
      const attr = geo.attributes;
      geo.computeBoundingBox();
      const head = geo.boundingBox.min.y > rig.eye.y - 0.1;
      for (let i = 0; i < attr.position.count; i++) {
        const p = new Vector3().fromBufferAttribute(attr.position, i);
        const [bone, weight] = rig.bind(p, fit, head);
        joints.push(...bone);
        weights.push(...weight);
        positions.push(...p.toArray());
        normals.push(...new Vector3().fromBufferAttribute(attr.normal, i).toArray());
        if (fit.paint) {
          const [x, y] = atlas.get(fit.paint);
          colors.push(1, 1, 1);
          uv.push((x + 0.001 + 0.998 * attr.uv.getX(i)) / 3, (y + 0.001 + 0.998 * attr.uv.getY(i)) / 2);
        } else {
          colors.push(color.r, color.g, color.b);
          uv.push(p.x + p.z * 0.6, p.y);
        }
      }
      for (const j of geo.index.array) indices.push(offset + j);
    }
    primitive(doc, uniform, materials[slot], { positions, normals, colors, uv, indices, joints, weights });
  }
  for (const acc of root.listAccessors()) if (acc.listParents().length === 1) acc.dispose();
  await doc.transform(prune({ keepAttributes: true, keepLeaves: true }));
  delete root.getAsset().extras.triangles;
  await io.write(output + id + '.glb', doc);
}
for (const [s, id] of people.entries()) if (!process.argv[3] || id === process.argv[3]) await buildActor(id, s);
