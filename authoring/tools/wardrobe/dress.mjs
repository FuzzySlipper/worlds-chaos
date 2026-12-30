// Match OrchardCast.Dress so the Studio preview can change seed without
// loading the game. Edits are pinned independently of the seed.
export function dress(catalog, seed, eyes) {
  const { people, faces, edits } = catalog;
  function rank(name) {
    let h = seed ^ 2166136261;
    for (const c of name) h = Math.imul(h ^ c.charCodeAt(0), 16777619);
    h = Math.imul(h ^ (h >>> 16), 0x7feb352d);
    h = Math.imul(h ^ (h >>> 15), 0x846ca68b);
    return (h ^ (h >>> 16)) >>> 0;
  }
  const worn = new Set(Object.values(edits).map((e) => e.face));
  const used = new Set(Object.values(edits).map((e) => e.cut));
  const byName = new Map();
  for (const job of people.toSorted((a, b) => (a.id < b.id ? -1 : 1))) {
    const pin = edits[job.id] || {};
    function pick(field, list, taken) {
      const score = (key) => rank([job.id, field, key].join('/'));
      return (
        pin[field] ??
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
    const cut = pick('cut', job.cuts, used);
    used.add(cut);
    byName.set(job.id, {
      name: job.id,
      face,
      cut,
      hair: pick('hair', faces[face].hair),
      ink: pick('ink', faces[face].inks),
      colour: pick('colour', job.colours),
      eyes: pick('eyes', Object.keys(eyes)),
      height: pin.height ?? (job.frame === 'f' ? 155 : 166) + (rank(job.id + '/height') % 19),
    });
  }
  return people.map((job) => byName.get(job.id));
}
