// Place the paint on the resting figure. Each material has one physical
// pitch for all its marks, independent of how much UV space it gets.
import { SurfaceRules } from '@src/paint/strokes';
import { paintStyle, resolveDials } from '@src/paint/style';
import { mapTexels, openCanvas, stampStrokes, fillGround, finishTexture } from '@src/paint/texels';
import { surfaceCells } from './cells.mjs';
import { whiskerPaint } from './beard.mjs';
import { workCloth } from './trades.mjs';
import { paintFolds } from './folds.mjs';

// In Studio these generators yield between batches to let the editor
// redraw. In the offline bake we complete each pass before the next.
function complete(pass) {
  while (!pass.next().done) {}
}

function sheetSize(s) {
  if (s.kind === 'skin' || s.slot === 'top' || s.id === 'garment.waistcoat') return 2048;
  return s.id === 'garment.boots.sole' ? 512 : 1024;
}

export function paintResident(figure, settings, mm, clothMm = mm, beard = false) {
  const { scene, reliefs, sheets } = figure;
  const style = paintStyle(settings.style);
  const painter = {
    style,
    dials: resolveDials(settings, scene.frame),
    seed: settings.seed,
    frame: scene.frame,
  };
  const surfaces = [];
  let strokes = 0,
    texels = 0;
  for (const [i, s] of scene.surfaces.entries()) {
    // Keep the same high-resolution UV carrier through the wardrobe packer.
    const size = sheetSize(s);
    const relief = reliefs[i];
    const map = mapTexels(s, relief, size);
    const { samples, spread } = surfaceCells(map, s.kind === 'cloth' ? clothMm : mm);
    const garment = settings.garments?.[s.slot];
    const canvas = openCanvas(samples);
    let count = 0;
    if (s.kind === 'cloth' && !garment) {
      // The separate lapels, pocket flaps and button strip cast short
      // shadows on the surface beneath them.
      const pieces = scene.surfaces.findIndex((part) => part.id === s.id + '.pieces');
      paintFolds(s, relief, samples, canvas, reliefs[pieces]);
    } else {
      const rules = new SurfaceRules(
        s,
        relief,
        samples,
        painter,
        s.faced && garment ? { trims: garment.trims } : garment,
        sheets,
      );
      for (const layer of [0, 1, 2]) complete(rules.layer(layer));
      complete(rules.inlay());
      rules.lines();
      const mask = rules.mask();
      const order = rules.strokes.order();
      stampStrokes(samples, canvas, rules.strokes, order, 0, order.length, style.dry, mask);
      rules.finish(canvas);
      fillGround(samples, canvas, s.index, rules.ground());
      if (s.kind === 'skin' && beard) whiskerPaint(samples, canvas, scene.frame);
      count = order.length;
    }
    workCloth(s.id, samples, canvas.rgb);
    const image = finishTexture(map, spread(canvas), Math.round(size / 128));
    surfaces.push({ id: s.id, size, ...image, strokes: count });
    strokes += count;
    texels += samples.count;
  }
  return { surfaces, report: { style: settings.style, mm, clothMm, strokes, texels } };
}
