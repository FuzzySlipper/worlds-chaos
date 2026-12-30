// Compare a single feature while holding the rest of a saved fit steady.
export function compare(root, ctx, { show, publish }) {
  const $ = (s) => root.querySelector(s);
  const panel = $('#samples');
  const toTitle = (s) => s.replaceAll('-', ' ').replace(/^./, (c) => c.toUpperCase());
  let field = 'build',
    angle = 0,
    active = false;
  panel.innerHTML = `
    <div class="chooser">
      <button id="back-cast">← Cast</button>
      <button id="build-view">Body presets</button><button id="barber-view">Barber</button><button id="hat-view">Hats &amp; bonnets</button>
      <select id="wearer" aria-label="Wearer"></select>
      <select id="angle" aria-label="View"><option value="0">Front</option><option value="-.72">Three-quarter</option><option value="-1.57">Profile</option><option value="3.14159">Back</option></select>
      <select id="crop" aria-label="Framing"><option value="build">Full length</option><option value="torso">Waist up</option></select>
    </div>
    <p>Choose a picture to keep that fit. <span id="weight-help">Relative weights control future casts. Zero reserves a preset for hand selection.</span></p>
    <div id="variations"></div>
    <div id="library-controls" class="controls">
      <a target="_blank" rel="noopener">Edit in Body Library ↗</a>
      <button id="refit">Publish bodies</button><span id="task" role="status"></span>
    </div>`;
  $('#library-controls a').href = '/?p=' + encodeURIComponent(ctx.projectId) + '&tab=editor-bodies';
  const wearer = $('#wearer');
  function open(tab, focus) {
    active = !!tab;
    field = tab;
    panel.hidden = !active;
    $('.studio').hidden = active;
    $('#compare-line').hidden = active;
    show(focus);
  }
  $('#back-cast').onclick = () => open(null);
  $('#barber-view').onclick = () => open('beard');
  $('#hat-view').onclick = $('#compare-hats').onclick = () => open('hat');
  $('#build-view').onclick = () => open('build');
  $('#compare-bodies').onclick = () => open('build');
  $('#compare-beards').onclick = () => open('beard');
  wearer.onchange = () => show(Number(wearer.value));
  $('#angle').onchange = (e) => {
    angle = Number(e.target.value);
    show();
  };
  $('#crop').onchange = () => show();
  $('#refit').onclick = () => publish($('#refit'), $('#task'));
  async function draw({ book, frames, cast, focus, viewer, isCurrent, changed }) {
    const grooming = field === 'beard';
    const hats = field === 'hat';
    const list = book.people.flatMap((job, i) => (grooming && job.frame !== 'm' ? [] : [i]));
    if (!list.includes(focus)) focus = list[0];
    wearer.replaceChildren(
      ...list.map(
        (i) => new Option(toTitle(cast[i].name) + ' · ' + book.people[i].trade, i, false, focus === i),
      ),
    );
    $('#build-view').setAttribute('aria-pressed', field === 'build');
    $('#barber-view').setAttribute('aria-pressed', grooming);
    $('#hat-view').setAttribute('aria-pressed', hats);
    $('#library-controls').hidden = $('#crop').hidden = field !== 'build';
    $('#weight-help').hidden = hats;
    const look = cast[focus],
      frame = frames[book.people[focus].frame];
    const rows = hats
      ? [
          { key: 'none', name: 'Bareheaded' },
          ...Object.entries(book.hats)
            .filter(([, hat]) => hat.frame === book.people[focus].frame)
            .map(([key, hat]) => ({ key, name: hat.label }))
            .sort((a, b) => a.name.localeCompare(b.name)),
        ]
      : grooming
        ? Object.keys(book.grooming).map((key) => ({
            key,
            name: key === 'none' ? 'Clean shaven' : key === 'van-dyke' ? 'Van Dyke' : toTitle(key),
          }))
        : frame.builds;
    const weights = grooming ? book.grooming : book.bodyWeights;
    const cards = $('#variations');
    cards.replaceChildren();
    cards.classList.toggle('barber', grooming);
    const share = (key) => weights[key] ?? 1;
    function updateShares() {
      const total = rows.reduce((sum, b) => sum + share(b.key), 0);
      rows.forEach(({ key }, i) => {
        cards.children[i].querySelector('output').textContent = total
          ? Number(((100 * share(key)) / total).toFixed(1)) + '%'
          : '—';
      });
    }
    for (const { key, name } of rows) {
      const item = document.createElement('div');
      item.innerHTML =
        '<button><canvas></canvas><span></span></button>' +
        (hats
          ? ''
          : '<label>Weight <input type="number" min="0" max="1000" step="1"><output></output></label>');
      const btn = item.querySelector('button'),
        input = item.querySelector('input');
      btn.setAttribute('aria-pressed', look[field] === key);
      btn.dataset.key = key;
      btn.querySelector('span').textContent = name;
      btn.title = 'Keep ' + name + ' for ' + toTitle(look.name);
      btn.onclick = () => {
        const edit = (book.edits[look.name] ??= {});
        edit[field] = key;
        open(null, focus);
      };
      cards.append(item);
      if (hats) continue;
      input.value = share(key);
      input.setAttribute('aria-label', name + ' weight');
      input.onchange = () => {
        if (input.value === '' || !input.checkValidity()) {
          input.value = share(key);
          return;
        }
        const value = Number(input.value);
        if (value === 0 && !rows.some((r) => r.key !== key && share(r.key) > 0)) {
          input.value = share(key);
          return;
        }
        weights[key] = value;
        updateShares();
        changed();
      };
    }
    if (!hats) updateShares();
    for (const [i, { key }] of rows.entries()) {
      const canvas = cards.children[i].querySelector('canvas');
      canvas.width = hats ? 452 : grooming ? 356 : 320;
      canvas.height = hats ? 492 : grooming ? 434 : 426;
      const render = await viewer.fit(book, { ...look, [field]: key }, frames);
      if (!isCurrent()) return;
      render(canvas, hats ? 'hat' : grooming ? 'barber' : $('#crop').value, angle, 1.1);
    }
  }
  return {
    get active() {
      return active;
    },
    draw,
  };
}

export async function publishBodies(api, button, note, updated, closed) {
  button.disabled = true;
  const jobUrl = api + '/tools/wardrobe-bodies/run';
  note.textContent = 'Fitting both frames to the approved bodies…';
  try {
    const result = await fetch(jobUrl, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ args: {} }),
    });
    const info = await result.json();
    const id = info.job?.id ?? info.activeJobId;
    if (!id) {
      note.textContent = info.error ?? result.statusText;
      return;
    }
    while (!closed()) {
      await new Promise((resolve) => setTimeout(resolve, 850));
      const response = await fetch(api + '/jobs/' + encodeURIComponent(id), { cache: 'no-store' });
      const { job, logs, error } = await response.json();
      if (!job) {
        note.textContent = error ?? response.statusText;
        return;
      }
      if (['running', 'queued'].includes(job.status)) continue;
      if (job.status !== 'done') {
        const last = logs?.at(-1);
        note.textContent =
          (typeof last === 'string' ? last : last?.line) || job.error || 'No changes published.';
        return;
      }
      if (closed()) return;
      await updated();
      note.textContent = 'Approved builds published. Start a new game build to see them in play.';
      return;
    }
  } catch (error) {
    note.textContent = error.message;
  } finally {
    button.disabled = false;
  }
}
