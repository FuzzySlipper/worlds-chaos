import { compare, publishBodies } from './samples.mjs';
import { dress, jobs, fittingSet } from './dress.mjs';
import { workbench } from './dist/preview.mjs';

const label = (id) => id.replaceAll('-', ' ').replace(/^./, (c) => c.toUpperCase());

export async function castEditor(root, ctx, eyes) {
  const path = ctx.apiBase + '/packs?path=' + encodeURIComponent('content/atelier/village/roster.json');
  const url = ctx.apiBase + '/plugin-assets/' + ctx.pluginId + '/content/atelier/';
  async function read(file = path) {
    const response = await fetch(file, { cache: 'no-store' });
    const { data, error } = await response.json();
    // Don't replace a failed catalogue read with an empty cast on Save.
    if (!response.ok) throw Error(error || response.statusText);
    return data;
  }
  const loadBodies = () =>
    read(ctx.apiBase + '/packs?path=' + encodeURIComponent('content/atelier/village/bodies.json'));
  let frames = await loadBodies();
  const fittings = {};
  let rank = 'enlisted',
    issue;
  let saved = await read(),
    book = structuredClone(saved),
    set = 'rural',
    preview = 'human',
    finish,
    people = book.people,
    focus = 0,
    angle = -0.18,
    mode = 'coat';
  let version = 0,
    draw = null,
    tick,
    closed = false;
  root.innerHTML = `
  <header>
    <div><small>Wardrobe &nbsp; / &nbsp; <span id="caption"></span></small><h1 id="location"></h1></div>
    <div class="controls">
      <label>Cast seed <input type="number" min="0" max="4294967295" step="1" id="seed"></label>
      <button id="next" title="Try the next seed">Next cast</button>
      <button id="revert">Revert</button><button class="primary" id="publish">Save cast</button>
    </div>
  </header>
  <div id="towns" class="chooser" aria-label="Wardrobe set"></div>
  <div class="chooser"><label>Port shifts <select id="port-shifts"></select></label>
    <label>Fire brigades <select id="brigades"></select></label></div>
  <div id="ranks" class="chooser" hidden><button data-rank="enlisted">Enlisted</button><button data-rank="officers">Officers</button></div>
  <div id="liveries" class="chooser" hidden></div>
  <div id="glazes" class="chooser" aria-label="Ancestry fitting"></div>
  <div id="traces" class="chooser" aria-label="Traces of magic"></div>
  <div id="cobbler" class="chooser" hidden>
    <label>Shoes <select id="shoes"><option value="">By trade</option><option value="caravan">Caravan</option><option value="festival">Festival</option><option value="lancer">Lancer</option></select></label>
    <label>Fingertips <select id="nails"><option value="horn">Horn</option><option value="filed">Filed</option><option value="hook">Hook</option></select></label>
    <span>Fitting only</span>
  </div>
  <div id="compare-line" class="chooser"><button id="compare-bodies">Body presets</button><button id="compare-beards">Barber</button><button id="compare-hats">Hats &amp; bonnets</button><span>Compare fits and edit weights</span></div>
  <div id="samples" hidden></div>
  <div class="studio">
    <div class="grid"><div class="caption"><b>Residents</b><small id="count"></small></div><div id="roll"></div></div>
    <div class="model">
      <div class="modes" role="group" aria-label="Preview">
        <button data-mode="coat">Outfit</button><button data-mode="face">Portrait</button><button data-mode="detail">Details</button><button data-mode="walk">Walk</button><button data-mode="hand" hidden>Hand</button><button data-mode="boots" hidden>Boots</button><button data-mode="wind" hidden>Wind</button><button data-mode="salute" hidden>Salute</button>
      </div>
      <canvas width="640" height="888" id="model" aria-label="Fitted resident. Drag to turn."></canvas>
      <div class="turn"><button id="left" aria-label="Turn left">↶</button><button id="front">Front</button><button id="right" aria-label="Turn right">↷</button></div>
    </div>
    <div class="choices">
      <div class="caption"><h2 id="name"></h2><small id="trade"></small></div>
      <div id="fields"></div>
      <div class="cloth"></div>
      <button id="release">Release choices</button>
      <code id="command"></code>
    </div>
  </div>
  <footer role="status"></footer>`;
  const $ = (s) => root.querySelector(s);
  let viewer = workbench(url);
  const canvas = $('#model'),
    note = $('footer'),
    fields = $('#fields');
  const status = (text) => {
    note.textContent = text;
  };
  function dirty() {
    const clean = JSON.stringify(book) === JSON.stringify(saved);
    $('#revert').disabled = $('#publish').disabled = clean;
  }
  // A fitting over the current cast. Change the wardrobe or the glaze
  // without writing a new ancestry into anyone's saved choices.
  $('#shoes').onchange = $('#nails').onchange = () => refresh();
  const glazes = $('#glazes');
  function previewButton(kind, key, row = glazes) {
    const btn = document.createElement('button');
    btn.textContent = label(key);
    btn.dataset[kind] = key;
    btn.onclick = () => {
      preview = kind;
      finish = key;
      refresh();
    };
    row.append(btn);
  }
  previewButton('human', 'human');
  for (const [kind, title, recipes] of [
    ['glaze', 'Porcelain', book.porcelain],
    ['tide', 'Soundings', book.soundings],
    ['horns', 'Wind Road', book.horns],
  ]) {
    glazes.append(title);
    for (const key of ['mixed', ...Object.keys(recipes)]) previewButton(kind, key);
  }
  const traces = $('#traces');
  traces.append('Court of Hours · Traces');
  for (const key of ['plain', 'mixed', ...Object.keys(book.workings)]) previewButton('trace', key, traces);
  // The original Orchard Cross pins live next to the shared identity
  // fields. Keep hats, coats and dyes local to the active wardrobe.
  function edits(key) {
    const town = fittingSet(book, set);
    return town && ['hat', 'cut', 'colour'].includes(key) ? town.edits : book.edits;
  }
  function hasPins(id) {
    return !!edits('cut')[id] || Object.keys(book.edits[id] ?? {}).some((key) => edits(key) === book.edits);
  }
  const comparison = compare(root, ctx, {
    keep(name, field, value) {
      (edits(field)[name] ??= {})[field] = value;
    },
    show(index) {
      if (index != null) focus = index;
      refresh();
    },
    changed() {
      dirty();
      status('Save cast to keep the new weights.');
    },
    publish(button, note) {
      return publishBodies(
        ctx.apiBase,
        button,
        note,
        async () => {
          frames = await loadBodies();
          viewer.dispose();
          viewer = workbench(url);
          for (const card of cards) delete card.dataset.shown;
          refresh();
        },
        () => closed,
      );
    },
  });
  function selectSet(id) {
    const who = people[focus].id;
    if (mode === 'wind' || mode === 'salute') $('[data-mode="coat"]').click();
    set = id;
    people = jobs(book, fittingSet(book, id));
    focus = Math.max(
      0,
      people.findIndex((p) => p.id === who),
    );
    refresh();
  }
  function selector(id, entries) {
    const select = $(id);
    const empty = new Option('Choose…', '');
    empty.disabled = true;
    select.add(empty);
    for (const [name, group] of entries) select.add(new Option(group.label, name));
    select.onchange = () => selectSet(select.value);
  }
  selector('#port-shifts', Object.entries(book.fittings));
  selector(
    '#brigades',
    Object.entries(book.sets).filter(([, t]) => t.kind === 'service'),
  );
  for (const [id, name] of [
    ['rural', 'Orchard Cross'],
    ...Object.entries(book.sets)
      .filter(([, t]) => t.kind !== 'service')
      .sort(
        ([, a], [, b]) => a.district.localeCompare(b.district) || Number(!!a.livery) - Number(!!b.livery),
      )
      .map(([id, t]) => [id, t.label]),
  ]) {
    const button = document.createElement('button');
    button.textContent = name;
    button.dataset.town = id;
    button.onclick = () => selectSet(id);
    $('#towns').append(button);
  }
  // Authored uniforms share the adult rig but have no interchangeable
  // skin, hair, or eye paint. Keep these studies out of the cast editor's save.
  function selectRank(key) {
    rank = key;
    people = fittings.reserve.filter((p) => p.rank === rank);
    focus = 0;
    for (const b of $('#ranks').children) b.setAttribute('aria-pressed', b.dataset.rank === rank);
  }
  for (const b of $('#ranks').children)
    b.onclick = () => {
      selectRank(b.dataset.rank);
      refresh();
    };
  async function selectFitting(key) {
    const current = ++version;
    try {
      fittings[key] ??= (
        await read(
          ctx.apiBase +
            '/packs?path=' +
            encodeURIComponent('content/atelier/village/operator/' + key + '.json'),
        )
      ).map((p) => ({ ...p, id: p.name, height: 174, skeletal: true }));
      if (closed || current !== version) return;
      if (comparison.active) $('#back-cast').click();
      if (mode === 'wind' || mode === 'salute') $('[data-mode="coat"]').click();
      set = key;
      if (key === 'reserve') {
        issue = book.sets.works_reserve.livery;
        selectRank(rank);
      } else people = fittings[key];
      focus = 0;
      refresh();
    } catch (error) {
      status('Cannot load this fitting. ' + error.message);
    }
  }
  let previous = $('[data-town=works_reserve]');
  for (const [id, title] of [
    ['shift', 'Second shift'],
    ['reserve', 'Sixth Regiment'],
  ]) {
    const button = document.createElement('button');
    button.dataset.town = id;
    button.textContent = title;
    previous.after(button);
    previous = button;
    button.onclick = () => selectFitting(id);
  }
  const cards = book.people.map(() => {
    const b = document.createElement('button');
    b.type = 'button';
    b.innerHTML = '<canvas width="172" height="178"></canvas><span></span>';
    b.onclick = () => {
      focus = cards.indexOf(b);
      refresh();
    };
    $('#roll').append(b);
    return b;
  });
  let saluteStart = 0;
  const moving = () => preview === 'trace' || !['coat', 'face', 'boots', 'hand'].includes(mode);
  const paint = () => {
    if (!draw || closed) return;
    draw(
      canvas,
      mode,
      angle,
      moving() ? performance.now() / 1000 - (mode === 'salute' ? saluteStart : 0) : 1.1,
    );
  };
  function animate() {
    if (closed || !moving()) return;
    if (root.getClientRects().length) paint();
    tick = requestAnimationFrame(animate);
  }
  for (const button of root.querySelectorAll('[data-mode]'))
    button.onclick = () => {
      if (button.dataset.mode === 'wind' && mode !== 'wind') angle = 1.11;
      if (button.dataset.mode !== 'wind' && mode === 'wind') angle = -0.18;
      if (mode === 'hand' || mode === 'boots') angle = -.18;
      mode = button.dataset.mode;
      if (mode === 'hand') angle = -1.4;
      if (mode === 'boots') angle = -.43;
      if (mode === 'salute') saluteStart = performance.now() / 1000;
      for (const item of root.querySelectorAll('[data-mode]'))
        item.setAttribute('aria-pressed', item === button);
      cancelAnimationFrame(tick);
      paint();
      if (moving()) animate();
    };
  $('[data-mode="coat"]').click();
  $('#left').onclick = () => {
    angle -= Math.PI / 4;
    paint();
  };
  $('#right').onclick = () => {
    angle += Math.PI / 4;
    paint();
  };
  $('#front').onclick = () => {
    angle = 0;
    paint();
  };
  canvas.onpointerdown = (e) => canvas.setPointerCapture(e.pointerId);
  canvas.onpointermove = (e) => {
    if (canvas.hasPointerCapture(e.pointerId)) {
      angle += e.movementX * 0.015;
      paint();
    }
  };

  function options(job, look) {
    const town = fittingSet(book, set);
    $('#name').textContent = label(job.id);
    $('#trade').textContent = job.trade;
    $('#release').disabled = !hasPins(job.id);
    const group = town?.source ? set : (town?.livery ?? set);
    let command = town ? 'chaos.dress ' + group : 'chaos.cast';
    if (preview !== 'human') {
      const study = preview === 'glaze' ? 'porcelain' : preview;
      command = 'chaos.' + study + ' ' + group + ' ' + finish;
    }
    $('#command').textContent = command + ' ' + book.seed + ' ' + job.id;
    $('#command').title = 'The game reads saved choices on build';
    fields.replaceChildren();
    function pin(key, value) {
      const store = edits(key);
      const edit = store[job.id] ?? {};
      // A hairstyle is a mesh made for an individual skull.
      if (key === 'hair' && value != null) edit.face = look.face;
      if (key === 'face' && value !== look.face) delete edit.hair;
      if (value == null) delete edit[key];
      else edit[key] = value;
      if (Object.keys(edit).length) store[job.id] = edit;
      else delete store[job.id];
      refresh();
    }
    function field(key, caption, choices, describe = label) {
      const row = document.createElement('div');
      const id = 'wear-' + key;
      row.innerHTML = '<label></label><select></select><button>↺</button>';
      const name = row.querySelector('label'),
        select = row.querySelector('select'),
        reset = row.querySelector('button');
      name.htmlFor = select.id = id;
      name.textContent = caption;
      reset.type = 'button';
      const pinned = edits(key)[job.id]?.[key] != null;
      reset.title = pinned
        ? 'Let seed choose ' + caption.toLowerCase()
        : key === 'hair'
          ? 'Keep this hair and face'
          : 'Keep this ' + caption.toLowerCase();
      reset.textContent = pinned ? '↺' : '○';
      reset.setAttribute('aria-label', reset.title);
      row.classList.toggle('pinned', pinned);
      reset.onclick = () => pin(key, pinned ? null : look[key]);
      for (const value of choices)
        select.add(new Option(describe(value), value, false, value === look[key]));
      select.onchange = () => pin(key, key === 'height' ? Number(select.value) : select.value);
      fields.append(row);
    }
    const sameFrame = (table) =>
      Object.keys(table)
        .filter((k) => table[k].frame === job.frame)
        .sort();
    const head = book.faces[look.face];
    field('face', 'Face', sameFrame(book.faces));
    field('hair', 'Hair', head.hair);
    field('hat', 'Hat', ['none', ...sameFrame(book.hats)], (k) =>
      k === 'none' ? 'Bareheaded' : book.hats[k].label,
    );
    if (!look.horns && !look.tide) field('ink', 'Hair dye', Object.keys(book.inks).sort());
    if (!look.horns && job.frame === 'm')
      field('beard', 'Whiskers', Object.keys(book.grooming), (k) =>
        k === 'none' ? 'Clean shaven' : k === 'van-dyke' ? 'Van Dyke' : label(k),
      );
    if (!look.horns && !look.tide) field('eyes', 'Eyes', Object.keys(eyes).sort());
    const bodies = frames[job.frame].builds;
    field(
      'build',
      'Build',
      bodies.map((b) => b.key),
      (k) => bodies.find((b) => b.key === k).name,
    );
    field(
      'height',
      'Height',
      Array.from({ length: 19 }, (_, i) => (job.frame === 'f' ? 155 : 166) + i),
      (v) => v + ' cm',
    );
    field(
      'cut',
      'Clothes',
      sameFrame(book.cuts).filter((k) => !!book.cuts[k].uniform === !!town?.livery),
      (v) => book.cuts[v].label,
    );
    if (!town?.livery) field('colour', 'Cloth dye', Object.keys(book.colours).sort());
    swatchesFor(look);
  }
  function swatchesFor(look) {
    const colours = $('.cloth');
    colours.replaceChildren();
    for (const [i, hex] of book.colours[look.colour].entries()) {
      const swatch = document.createElement('i');
      swatch.title = ['Coat', 'Shirt', 'Trousers or skirt', 'Facings or neckwear'][i] + ' · ' + hex;
      swatch.style.background = hex;
      colours.append(swatch);
    }
  }
  function operator(look) {
    $('#name').textContent = look.trade;
    $('#trade').textContent = look.rank ? label(look.rank) : 'Engine hall';
    $('#command').textContent = look.rank
      ? 'chaos.reserve ' + look.colour + ' ' + look.id
      : 'chaos.shift ' + look.id + ' portrait';
    $('#command').title = 'Study this worker in the game';
    fields.replaceChildren();
    for (const item of [
      book.cuts[look.cut].label,
      look.kit ?? book.hats[look.hat]?.label ?? 'Bareheaded',
      label(look.colour),
    ]) {
      const line = document.createElement('p');
      line.textContent = item;
      fields.append(line);
    }
    swatchesFor(look);
  }
  async function refresh(message) {
    const current = ++version;
    const regiment = set === 'reserve';
    const town = regiment ? { ...book.sets.works_reserve, livery: issue } : fittingSet(book, set);
    $('#port-shifts').value = town?.source ? set : '';
    $('#brigades').value = town?.kind === 'service' ? set : '';
    if (town) $('#location').textContent = town.label;
    const operators = set === 'shift' || regiment;
    const cast = regiment
      ? people.map((p) => ({ ...p, colour: issue }))
      : operators
        ? people
        : dress(book, book.seed, eyes, frames, town,
            preview === 'glaze' && finish, preview === 'tide' && finish, preview === 'horns' && finish);
    glazes.hidden = operators;
    traces.hidden = operators;
    if (preview === 'trace' && !operators) {
      for (const look of cast) {
        const key = finish === 'mixed'
          ? Object.keys(book.workings).find(k => book.workings[k].includes(look.name))
          : finish;
        if (key && key !== 'plain') look.working = key;
      }
    }
    const cobbler = preview === 'horns' && !operators;
    const reading = preview === 'trace' && !operators;
    for (const b of root.querySelectorAll('#cobbler,[data-mode="boots"]')) b.hidden = !cobbler;
    $('[data-mode="hand"]').hidden = !cobbler && !reading;
    if (cobbler) {
      for (const look of cast) {
        look.leather = $('#shoes').value || book.cuts[look.cut].shoes || 'caravan';
        look.nails = $('#nails').value;
      }
    } else if (mode === 'boots' || (mode === 'hand' && !reading)) {
      $('[data-mode="coat"]').click();
    }
    for (const b of [...glazes.children, ...traces.children])
      b.setAttribute('aria-pressed', b.dataset[preview] === (finish ?? 'human'));
    $('header .controls').hidden = $('#release').hidden = operators;
    $('#compare-line').hidden = comparison.active || operators;
    $('#ranks').hidden = $('[data-mode="salute"]').hidden = !regiment;
    $('[data-mode="wind"]').hidden = set !== 'shift';
    $('#caption').textContent = operators
      ? 'Municipal necromancy'
      : {
          rural: 'Rural Europe',
          winter_porte: 'Northern empire',
          utilitarian: 'European utilitarian',
          celestial: 'School of magic',
          necromancers: 'Municipal necromancy',
          heights: 'Painted terraces',
          still_current: 'Reedbank Street',
          long_caravan: 'Wind Road',
          colonial: 'Survey Strand',
        }[town?.district ?? 'rural'];
    for (const b of $('#towns').children) {
      b.setAttribute('aria-pressed', b.dataset.town === set);
      if (b.dataset.town === set) $('#location').textContent = b.textContent;
    }
    const swatches = $('#liveries');
    swatches.hidden = !town?.livery || town.liveries.length === 1;
    if (town?.livery) {
      swatches.replaceChildren('Regimental colours');
      for (const dye of town.liveries) {
        const b = document.createElement('button');
        const [coat, , legs, band] = book.colours[dye];
        b.style.setProperty('--stripes', coat + ' 54%,' + band + ' 54% 71%,' + legs + ' 71%');
        b.dataset.livery = dye;
        b.textContent = label(dye);
        b.setAttribute('aria-pressed', town.livery === dye);
        b.onclick = () => {
          if (regiment) issue = dye;
          else if (town.source) book.fittings[set].livery = dye;
          else town.livery = dye;
          refresh();
        };
        swatches.append(b);
      }
    }
    $('#roll').classList.toggle('unit', operators || !!town?.livery);
    const changed = JSON.stringify(book) !== JSON.stringify(saved);
    dirty();
    $('#count').textContent = cast.length + ' fits';
    $('#seed').value = book.seed;
    for (const [i, card] of cards.entries()) {
      card.hidden = i >= cast.length;
      if (card.hidden) continue;
      const person = people[i];
      card.title = person.trade;
      card.querySelector('span').textContent = town?.livery || operators ? person.trade : label(person.id);
      card.setAttribute('aria-pressed', i === focus);
      card.classList.toggle('pinned', hasPins(person.id));
    }
    if (operators) operator(cast[focus]);
    else options(people[focus], cast[focus]);
    status(
      regiment
        ? 'Drag to turn. These uniform previews start in the saved Works Reserve colours. Choose Salute to inspect the fit at the brim.'
        : operators
          ? 'Drag to turn. Choose Wind to see one revolution every four seconds. These four fittings are separate from the saved cast.'
          : (message ??
            (changed
              ? 'Unsaved cast. Use ↺ to hand a field back to the seed.'
              : 'Drag to turn. Faces, hair and builds follow the wearer across sets. Clothing and hats stay in this set.')),
    );
    draw = null;
    try {
      if (comparison.active) {
        await comparison.draw({
          book: { ...book, people },
          frames,
          cast,
          focus,
          viewer,
          isCurrent: () => current === version && !closed,
          changed: dirty,
        });
        return;
      }
      for (const i of new Set([focus, ...cast.keys()])) {
        const look = cast[i],
          card = cards[i],
          key = set + JSON.stringify(look);
        if (card.dataset.shown === key && i !== focus) continue;
        const render = await viewer.fit(book, look, frames);
        if (current !== version || closed) return;
        if (card.dataset.shown !== key) {
          const tile = card.querySelector('canvas');
          tile.width = town?.livery ? 324 : 172;
          tile.height = town?.livery ? 422 : 178;
          render(tile, town?.livery ? 'torso' : 'face', -0.06, 0.8);
          card.dataset.shown = key;
        }
        if (i === focus) {
          draw = render;
          cancelAnimationFrame(tick);
          if (moving()) animate();
          else paint();
        }
      }
    } catch (error) {
      if (current === version) status('Preview unavailable. ' + error.message);
    }
  }
  $('#seed').onchange = (e) => {
    if (e.target.value === '' || !e.target.checkValidity()) {
      e.target.value = book.seed;
      return;
    }
    book.seed = Number(e.target.value);
    refresh();
  };
  $('#next').onclick = () => {
    book.seed = (book.seed + 1) >>> 0;
    refresh();
  };
  $('#revert').onclick = () => {
    book = structuredClone(saved);
    refresh();
  };
  $('#release').onclick = () => {
    const id = people[focus].id;
    const person = book.edits[id];
    delete edits('cut')[id];
    if (person && book.edits[id]) {
      for (const k of Object.keys(person)) if (edits(k) === book.edits) delete person[k];
      if (!Object.keys(person).length) delete book.edits[id];
    }
    refresh();
  };
  $('#publish').onclick = async () => {
    root.inert = true;
    try {
      const latest = await read();
      if (book.seed !== saved.seed) latest.seed = book.seed;
      function merge(before, after, out) {
        for (const { id } of book.people) {
          if (JSON.stringify(before.edits[id]) === JSON.stringify(after.edits[id])) continue;
          if (after.edits[id]) out.edits[id] = after.edits[id];
          else delete out.edits[id];
        }
        if (before.livery !== after.livery) out.livery = after.livery;
      }
      merge(saved, book, latest);
      for (const id of Object.keys(book.sets)) merge(saved.sets[id], book.sets[id], latest.sets[id]);
      for (const id of Object.keys(book.fittings))
        merge(saved.fittings[id], book.fittings[id], latest.fittings[id]);
      for (const field of ['bodyWeights', 'grooming'])
        for (const [key, value] of Object.entries(book[field])) {
          if (saved[field][key] !== value) latest[field][key] = value;
        }
      const response = await fetch(path, {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(latest),
      });
      if (!response.ok) {
        status('Save failed. Your changes are still here. ' + response.statusText);
        return;
      }
      saved = latest;
      book = structuredClone(saved);
      refresh('Cast saved. The next game build will use these recipes.');
    } catch (error) {
      status('Could not save the cast. ' + error.message);
    } finally {
      root.inert = false;
    }
  };
  refresh();
  return () => {
    closed = true;
    cancelAnimationFrame(tick);
    viewer.dispose();
  };
}
