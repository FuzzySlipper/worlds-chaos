import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import sharp from 'sharp';
import { NodeIO } from '@gltf-transform/core';
import { eyePixels } from './eye-paint.mjs';

const content = (file) => fileURLToPath(new URL('../../../content/atelier/' + file, import.meta.url));
const { fits, eyes } = JSON.parse(readFileSync(content('wardrobe.json')));

test('the shared swatches match the brush chart and every fit names a paint', async () => {
  for (const { eyes: key } of Object.values(fits)) assert.ok(eyes[key], key);
  for (const [id, palette] of Object.entries(eyes)) {
    const { data, raw } = eyePixels(palette);
    const texture = await sharp(content('eyes/' + id + '.png'))
      .raw()
      .toBuffer({ resolveWithObject: true });
    assert.equal(texture.info.width, raw.width);
    assert.equal(texture.info.height, raw.height);
    assert.deepEqual(texture.data, data, id);
  }
});

for (const name of Object.keys(fits)) {
  test(name + ' has both eyes in slot 4, apart from the moving face and fittings', async () => {
    const root = (await new NodeIO().read(content(name + '.glb'))).getRoot();
    const model = (id) =>
      root
        .listMeshes()
        .find((m) => m.getName() === id)
        .listPrimitives()[0];
    const pair = model('eyes');
    const slot = root.listMaterials()[4];
    assert.equal(slot.getName(), 'eyes');
    assert.equal(pair.getMaterial(), slot);
    assert.equal(slot.getBaseColorTexture(), null);
    assert.equal(
      root
        .listNodes()
        .find((n) => n.getName() === 'Eyes')
        .getSkin(),
      root.listSkins()[0],
    );
    assert.ok(model('face').listTargets().length);
    assert.notEqual(model('figure').getMaterial(), slot);
    // Each globe must span the pupil and surrounding whites horizontally
    // and vertically. A single eye or an atlas UV would miss this range.
    const positions = pair.getAttribute('POSITION');
    const uv = pair.getAttribute('TEXCOORD_0');
    for (const side of [-1, 1]) {
      const coords = [[], []];
      for (let i = 0; i < positions.getCount(); i++) {
        if (positions.getElement(i, [])[0] * side <= 0) continue;
        const [u, v] = uv.getElement(i, []);
        coords[0].push(u);
        coords[1].push(v);
      }
      for (const axis of coords) assert.ok(Math.min(...axis) < 0.1 && Math.max(...axis) > 0.9);
    }
  });
}
