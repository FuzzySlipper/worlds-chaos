// Place the paint on the resting figure at physical brush sizes,
// independent of how much UV space each island gets.
import { SurfaceRules } from '@src/paint/strokes';
import { paintStyle, resolveDials } from '@src/paint/style';
import { STROKE, mapTexels, openCanvas, stampStrokes, fillGround, finishTexture } from '@src/paint/texels';
import { surfaceCells } from './cells.mjs';
import { whiskerPaint } from './beard.mjs';
import { defaultPortrait, portraitPainter, finishPortrait } from './portrait.mjs';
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

function paintPlanes(hand, surface, samples, canvas, rules, order, firstLine, mm, lineDry) {
  const { brush } = hand;
  // Studio's line pass uses layer 3 for freckles and stubble. Adjust
  // opacity in place so thinning them cannot reroll the brow strokes.
  const data = rules.strokes.data;
  for (let i = firstLine * STROKE; i < rules.strokes.count * STROKE; i += STROKE) {
    if (Math.floor(data[i + 18]) === 3) data[i + 11] *= brush.spots;
  }

  const ground = rules.ground();
  const base = order.filter((i) => i < firstLine);
  const lines = order.filter((i) => i >= firstLine);
  const mask = rules.mask();
  function layIn(grid) {
    const coat = openCanvas(grid);
    stampStrokes(grid, coat, rules.strokes, base, 0, base.length, brush.dry, mask);
    fillGround(grid, coat, surface.index, ground);
    return coat;
  }
  // Two impressions of the same set of strokes on the resting mesh.
  // The fine grid also holds the ink and the feature transitions.
  const fine = layIn(samples);
  const coarse = surfaceCells(samples, 2 * mm);
  const wide = coarse.spread(layIn(coarse.samples));
  stampStrokes(samples, canvas, rules.strokes, lines, 0, lines.length, lineDry, mask);
  finishPortrait(hand, samples, canvas, fine, wide);
}

export function paintResident(figure, settings, options) {
  const {
    pitchMm: mm,
    clothPitchMm: clothMm = mm,
    beard,
    portrait = defaultPortrait,
    halfSteps = false,
  } = options;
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
      paintFolds(s, relief, samples, canvas, reliefs[pieces], halfSteps);
    } else {
      const skin = s.kind === 'skin';
      const hand = skin ? portraitPainter(painter, portrait) : painter;
      const rules = new SurfaceRules(
        s,
        relief,
        samples,
        hand,
        s.faced && garment ? { trims: garment.trims } : garment,
        sheets,
      );
      for (const layer of [0, 1, 2]) complete(rules.layer(layer));
      complete(rules.inlay());
      const firstLine = rules.strokes.count;
      rules.lines();
      const order = rules.strokes.order();
      if (hand.brush?.broad) {
        paintPlanes(hand, s, samples, canvas, rules, order, firstLine, mm, style.dry);
      } else {
        stampStrokes(samples, canvas, rules.strokes, order, 0, order.length, hand.style.dry, rules.mask());
        rules.finish(canvas);
        fillGround(samples, canvas, s.index, rules.ground());
      }
      if (skin && beard) whiskerPaint(samples, canvas, scene.frame);
      count = order.length;
    }
    workCloth(s.id, samples, canvas.rgb);
    const image = finishTexture(map, spread(canvas), Math.round(size / 128));
    surfaces.push({ id: s.id, size, ...image, strokes: count });
    strokes += count;
    texels += samples.count;
  }
  return { surfaces, report: { style: settings.style, mm, clothMm, portrait, halfSteps, strokes, texels } };
}
