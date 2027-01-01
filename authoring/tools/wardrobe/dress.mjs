// Match OrchardCast.Dress so the Studio preview can change seed without
// loading the game. Edits are pinned independently of the seed.
// Extra trades borrow a model from the normal twelve without changing
// their home clothes. Their own outfit pins live in the fitting record.
export function fittingSet(book, key) {
  const fitting = book.fittings?.[key];
  if (!fitting) return book.sets[key];
  const source = book.sets[fitting.source];
  return {
    ...source,
    ...fitting,
    roles: Object.fromEntries(Object.entries(fitting.slots).map(([id, slot]) => [id, source.roles[slot]])),
  };
}

export function jobs(catalog, town) {
  if (!town) return catalog.people;
  return catalog.people.filter((p) => town.roles[p.id]).map((p) => ({ ...p, ...town.roles[p.id] }));
}

export function dress(catalog, seed, eyes, frames, town, glaze, tide, horns) {
  const { people, faces, edits } = catalog;
  function rank(name) {
    let h = seed ^ 2166136261;
    for (const c of name) h = Math.imul(h ^ c.charCodeAt(0), 16777619);
    h = Math.imul(h ^ (h >>> 16), 0x7feb352d);
    h = Math.imul(h ^ (h >>> 15), 0x846ca68b);
    return (h ^ (h >>> 16)) >>> 0;
  }
  function weighted(channel, fixed, keys, weights) {
    if (keys.includes(fixed)) return fixed;
    const weight = (key) => Math.max(0, weights[key] ?? 1);
    const total = keys.reduce((sum, key) => sum + weight(key), 0);
    if (!total) return keys[0];
    let draw = rank(channel) % total;
    for (const key of keys) if ((draw -= weight(key)) < 0) return key;
    return keys[0];
  }
  const worn = new Set(Object.values(edits).map((e) => e.face));
  const clothing = town?.edits ?? edits;
  const used = new Set(Object.values(clothing).map((e) => e.cut));
  const byName = new Map();
  for (const job of people.toSorted((a, b) => (a.id < b.id ? -1 : 1))) {
    const pin = edits[job.id] || {};
    function pick(field, list, taken) {
      const score = (key) => rank([job.id, field, key].join('/'));
      return (
        (field === 'cut' || field === 'colour' ? clothing[job.id]?.[field] : pin[field]) ??
        list.toSorted(
          (a, b) =>
            (taken && Number(taken.has(a)) - Number(taken.has(b))) ||
            score(a) - score(b) ||
            (a < b ? -1 : 1),
        )[0]
      );
    }
    const face = pick(
      'face',
      Object.keys(faces).filter((k) => faces[k].frame === job.frame),
      worn,
    );
    worn.add(face);
    // Reserve the full cast's faces even when previewing just a section.
    const role = town?.roles[job.id];
    if (town && !role) continue;
    const crest = horns === 'mixed' ? Object.keys(catalog.horns).find(k => catalog.horns[k].includes(face)) : horns;
    const fleece = crest && Object.keys(catalog.fleeces).find(k => catalog.fleeces[k].faces.includes(face));
    const cut = pick('cut', role?.cuts ?? job.cuts, used);
    const hats = role?.hats ?? job.hats;
    used.add(cut);
    byName.set(job.id, {
      name: job.id,
      face,
      ...(fleece && { horns: crest, fleece }),
      ...(tide && {
        tide: tide === 'mixed'
          ? Object.keys(catalog.soundings).find((key) => catalog.soundings[key].faces.includes(face))
          : tide,
      }),
      ...(glaze && {
        glaze:
          glaze === 'mixed'
            ? Object.keys(catalog.porcelain).find((key) => catalog.porcelain[key].faces.includes(face))
            : glaze,
      }),
      cut,
      hair: pick('hair', faces[face].hair),
      ink: pick('ink', faces[face].inks),
      colour: town?.livery ?? pick('colour', role?.colours ?? job.colours),
      eyes: pick('eyes', Object.keys(eyes)),
      hat: clothing[job.id]?.hat ?? hats[rank(job.id + '/hat') % hats.length],
      height: pin.height ?? (job.frame === 'f' ? 155 : 166) + (rank(job.id + '/height') % 19),
      build: weighted(
        job.id + '/body-shape',
        pin.build,
        frames[job.frame].builds.map((b) => b.key),
        catalog.bodyWeights,
      ),
      beard:
        !fleece && job.frame === 'm'
          ? weighted(job.id + '/facial', pin.beard, Object.keys(catalog.grooming).sort(), catalog.grooming)
          : 'none',
    });
  }
  return people.flatMap((job) => byName.get(job.id) ?? []);
}
