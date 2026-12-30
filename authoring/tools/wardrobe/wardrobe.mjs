// Project-relative Studio routes work in the main checkout and in a worktree.
const title = (s) => s[0].toUpperCase() + s.slice(1);

export async function mount(container, ctx) {
  const path = ctx.apiBase + '/packs?path=' + encodeURIComponent(ctx.config.recipes);
  const portraits = ctx.apiBase + '/plugin-assets/' + ctx.pluginId + '/' + ctx.config.portraits;
  async function request(options) {
    const res = await fetch(path, { cache: 'no-store', ...options });
    const body = await res.json();
    // A rejected write must leave the pending choices available for retry.
    if (!res.ok) throw Error(body.error || res.statusText);
    return body.data;
  }
  const host = document.createElement('div');
  const root = host.attachShadow({ mode: 'open' });
  const $ = (s) => root.querySelector(s);
  let book = await request();
  const pending = new Map();
  const cards = new Map();
  let preview = '',
    saving = false;
  root.innerHTML = `
    <link rel="stylesheet" href="${new URL('wardrobe.css', import.meta.url)}">
    <main>
      <header>
        <div><small>Wardrobe &nbsp; / &nbsp; Rural Europe</small><h1>Orchard Cross</h1></div>
        <div class="controls"><button id="undo">Revert</button><button id="save">Save recipes</button></div>
      </header>
      <nav aria-label="Compare one paint on every fit"><b>Compare eyes</b></nav>
      <p role="status"></p>
      <section></section>
      <footer>In-game portraits &nbsp; · &nbsp; Grouped skin, 4 mm features &nbsp; · &nbsp; 9 mm cloth</footer>
    </main>`;

  function swatch(group, id, label, choose) {
    const button = document.createElement('button');
    button.type = 'button';
    button.dataset.paint = id;
    button.title = label;
    button.setAttribute('aria-label', label);
    if (id) button.style.setProperty('--ink', book.eyes[id][1]);
    button.onclick = choose;
    group.append(button);
    return button;
  }

  const paints = Object.keys(book.eyes).sort();
  for (const id of ['', ...paints]) {
    const label = id ? title(id) : 'Individual';
    swatch($('nav'), id, label, () => {
      preview = id;
      refresh();
    }).textContent = label;
  }

  for (const [id, fit] of Object.entries(book.fits)) {
    const card = document.createElement('article');
    card.innerHTML = `
      <div class="image"><a target="_blank" rel="noopener"><img loading="lazy"></a><span hidden>No capture for this pairing</span></div>
      <div class="caption"><h2></h2><small></small></div>
      <div class="paint"><strong></strong><div class="colors" role="group"></div></div>
      <code></code>`;
    const name = title(id);
    card.querySelector('h2').textContent = name;
    card.querySelector('small').textContent = fit.trade;
    card.querySelector('code').textContent = 'chaos.orchard ' + id + ' portrait';
    const row = card.querySelector('.colors');
    row.setAttribute('aria-label', name + ' eye paint');
    for (const key of paints) {
      swatch(row, key, name + ' · ' + title(key), () => {
        preview = '';
        if (key === book.fits[id].eyes) pending.delete(id);
        else pending.set(id, key);
        refresh();
      });
    }
    const image = card.querySelector('img');
    image.onerror = () => {
      image.hidden = true;
      card.querySelector('span').hidden = false;
    };
    cards.set(id, card);
    $('section').append(card);
  }

  function select(group, key) {
    for (const button of group.querySelectorAll('button')) {
      button.setAttribute('aria-pressed', button.dataset.paint === key);
      button.disabled = saving;
    }
  }

  function refresh(message) {
    select($('nav'), preview);
    for (const [id, card] of cards) {
      const key = preview || pending.get(id) || book.fits[id].eyes;
      select(card, key);
      card.classList.toggle('edited', pending.has(id));
      card.querySelector('strong').textContent = title(key);
      const img = card.querySelector('img');
      if (img.dataset.key === key) continue;
      img.dataset.key = key;
      img.hidden = false;
      card.querySelector('span').hidden = true;
      img.alt = title(id) + ' with ' + key + ' eyes';
      card.querySelector('a').href = img.src = portraits + '/' + id + '-' + key + '.webp';
    }
    $('#save').disabled = saving || !pending.size || !!preview;
    $('#undo').disabled = saving || (!pending.size && !preview);
    $('p[role=status]').textContent =
      message ||
      (preview
        ? 'Preview only. Pick a swatch under a portrait to change that recipe.'
        : pending.size
          ? 'Unsaved changes for ' + [...pending.keys()].map(title).join(', ')
          : 'Select a portrait to see its original pixels. Use the swatches below it to change its recipe.');
  }
  $('#undo').onclick = () => {
    preview = '';
    pending.clear();
    refresh();
  };
  $('#save').onclick = async () => {
    saving = true;
    refresh('Saving…');
    let message;
    try {
      // Read again so a change to one pair of eyes preserves other fits and dyes.
      const latest = await request();
      for (const [id, key] of pending) latest.fits[id].eyes = key;
      await request({
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(latest),
      });
      book = latest;
      pending.clear();
      message = 'Recipes saved. The next game build will use these eyes.';
    } catch (error) {
      message = 'Could not save recipes. ' + error.message;
    } finally {
      saving = false;
      refresh(message);
    }
  };
  refresh();
  const studies = $('main');
  const roll = document.createElement('main');
  const tabs = document.createElement('div');
  tabs.className = 'tabs';
  tabs.innerHTML = '<button>Village cast</button><button>Eye studies</button>';
  root.prepend(tabs, roll);
  function showCast(active) {
    roll.hidden = !active;
    studies.hidden = active;
    tabs.children[0].setAttribute('aria-pressed', active);
    tabs.children[1].setAttribute('aria-pressed', !active);
  }
  tabs.children[0].onclick = () => showCast(true);
  tabs.children[1].onclick = () => showCast(false);
  showCast(true);
  container.append(host);
  let close;
  try {
    const { castEditor } = await import('./cast.mjs');
    close = await castEditor(roll, ctx, book.eyes);
  } catch (error) {
    roll.textContent = 'Cannot open the village fitting. ' + error.message;
  }
  return () => {
    close?.();
    host.remove();
  };
}
