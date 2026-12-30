import { compass, diagram, flourish, glyph } from './spell-art.js';
import { spellStyle } from './spell-style.js';

export const SPELL_INTENT = 'chaos.spells';
export const SPELL_CONTRACT = 'chaos.spells.v1';

interface Spell {
  id: string; slot: number; hand: string; requiresBoth: boolean; power: number;
  cost: number; damage: number; reach: number; radius: number;
  every: number; longest: number;
  facing: number; warning: number;
}
export interface SpellFacts {
  mode: 'book' | 'wheel'; selected: string; inspected: string; point: number;
  focus: number; maximum: number; spells: Spell[];
  grip: 'Free' | 'One' | 'Pair' | 'Support'; weapon: string;
  bookKey: string; wheelKey: string; handKey: string; drawKey: string; castKey: string; controller: boolean;
}
interface Request {
  act: 'close' | 'browse' | 'assign' | 'select' | 'hand' | 'remove';
  id?: string; slot?: number;
}
interface Options {
  ask(request: Request): void;
  opened(value: boolean): void;
}

const title = (name: string) => name.charAt(0).toUpperCase() + name.slice(1);
const number = (value: number) => Number(value.toFixed(2)).toString();
const form = (s: Spell) => s.every ? (s.facing ? 'Sustained ward' : 'Sustained ray') : s.radius ? 'Explosive projectile' : 'Quick projectile';
const payment = (s: Spell) => `${number(s.cost)} focus${s.every ? ' / beat' : ''}`;
function effect(s: Spell): string {
  if (s.facing) return `Stops spells in a ${s.facing}° arc for up to ${number(s.longest)} s. Bullets and blades pass through.`;
  if (s.every) return `Deals ${number(s.damage)} damage every ${number(s.every)} s. Keep the ray on a foe to stagger them.`;
  if (s.radius) return `Bursts on impact for up to ${number(s.damage)} damage. The blast can ignite timber and hurt you.`;
  return `A swift dart of light. Deals ${number(s.damage)} damage to the first target it strikes.`;
}

export function mountFolio(root: HTMLElement, options: Options) {
  const doc = root.ownerDocument;
  const layer = doc.createElement('div');
  layer.hidden = true;
  layer.className = 'coa-folio';
  layer.setAttribute('role', 'dialog');
  const style = doc.createElement('style');
  style.textContent = spellStyle;
  root.append(style, layer);
  const wheelSlots = Array.from({ length: 8 }, (_, i) => {
    const angle = i * Math.PI / 4;
    return `<button class="slot" data-slot="${i + 1}" style="left:${50 + Math.sin(angle) * 30.7}%;top:${50 - Math.cos(angle) * 30.7}%"></button>`;
  });
  layer.innerHTML = `
    <div class="desk">
      <button class="close" aria-label="Close spellbook">Close <kbd></kbd></button>
      <div class="tome">
        <section class="leaf index">
          <div class="ribbon" aria-hidden="true"></div>
          <h1>Spellbook</h1>
          <div class="divider">${flourish()}</div>
          <div class="counter small"><span>Learned spells</span><span class="known"></span></div>
          <div class="entries"></div>
          <div class="well"><span class="small">Focus</span><div class="meter"><span></span></div><span class="reading"></span></div>
        </section>
        <section class="leaf detail">
          <div class="plate"></div>
          <h2></h2>
          <p class="description"></p>
          <div class="figures"></div>
          <div class="hand-title small">Casting hand</div>
          <div class="hands">${['Left', 'Both', 'Right'].map(hand => `<button data-hand="${hand}">${hand}</button>`).join('')}</div>
          <p class="grip"></p>
          <button class="select"></button>
        </section>
      </div>
      <aside class="folio-right">
        <h2>Quick wheel</h2>
        <div class="divider">${flourish()}</div>
        <div class="compass">
          ${compass()}${wheelSlots.join('')}
          <div class="hub" aria-live="polite"><strong></strong><span></span><em></em></div>
        </div>
        <p class="assign-hint"></p>
        <button class="remove"></button>
      </aside>
      <div class="footer"></div>
    </div><div class="dragging" hidden></div>`;

  const get = <T extends Element = HTMLElement>(selector: string) => layer.querySelector<T>(selector)!;
  const desk = get('.desk');
  const entries = get('.entries');
  const plate = get('.plate');
  const wheel = get('.compass');
  const buttons = Array.from(layer.querySelectorAll<HTMLButtonElement>('.slot'));
  const sectors = Array.from(layer.querySelectorAll<SVGElement>('.segment'));
  const remove = get<HTMLButtonElement>('.remove');
  const ghost = get('.dragging');
  const footer = get('.footer');
  let current: SpellFacts | null = null;
  let drag: { id: string; pointer: number; x: number; y: number; active: boolean } | undefined;
  let last = '';
  function size() {
    const w = layer.clientWidth, h = layer.clientHeight;
    const scale = Math.min(w / (current?.mode === 'wheel' ? 780 : 1270), h / 706, 1.8);
    desk.style.transform = `translate(-50%, -50%) scale(${scale})`;
  }
  const resize = new ResizeObserver(size);
  resize.observe(layer);
  function hint(key: string, text: string) {
    const label = doc.createElement('span'), keycap = doc.createElement('kbd');
    keycap.textContent = key;
    label.append(keycap, text);
    footer.append(label);
  }
  function sector(x: number, y: number): number {
    const rect = wheel.getBoundingClientRect();
    const dx = (x - rect.left) / rect.width - .5, dy = (y - rect.top) / rect.height - .5;
    const radius = Math.hypot(dx, dy);
    if (radius < .19 || radius > .49) return 0;
    return 1 + (Math.round(Math.atan2(dx, -dy) * 4 / Math.PI) + 8) % 8;
  }
  function hover(slot: number) {
    sectors.forEach((s, i) => s.classList.toggle('dropping', i + 1 === slot));
  }
  function start(e: PointerEvent, id: string) {
    if (e.button !== 0 || current?.mode !== 'book') return;
    drag = { id, pointer: e.pointerId, x: e.clientX, y: e.clientY, active: false };
  }
  function clearDrag() {
    if (drag && layer.hasPointerCapture(drag.pointer)) layer.releasePointerCapture(drag.pointer);
    drag = undefined;
    ghost.hidden = true;
    hover(0);
  }
  // Keyboard actions still belong to the game after a click or drag.
  layer.addEventListener('pointerdown', e => {
    if ((e.target as Element).closest('button')) e.preventDefault();
  });
  layer.addEventListener('pointermove', e => {
    if (current?.mode !== 'book') return;
    hover(sector(e.clientX, e.clientY));
    if (!drag || drag.pointer !== e.pointerId) return;
    if (!drag.active && Math.hypot(e.clientX - drag.x, e.clientY - drag.y) > 6) {
      drag.active = true;
      layer.setPointerCapture(e.pointerId);
      ghost.innerHTML = glyph(drag.id);
      ghost.hidden = false;
    }
    if (drag.active) {
      ghost.style.left = e.clientX + 'px';
      ghost.style.top = e.clientY + 'px';
    }
  });
  layer.addEventListener('pointerup', e => {
    if (!drag || e.pointerId !== drag.pointer) return;
    const slot = sector(e.clientX, e.clientY);
    if (drag.active && slot) options.ask({ act: 'assign', id: drag.id, slot });
    clearDrag();
  });
  layer.addEventListener('pointercancel', clearDrag);
  layer.addEventListener('pointerleave', () => hover(0));
  wheel.addEventListener('click', e => {
    if (current?.mode !== 'book') return;
    const button = (e.target as Element).closest<HTMLElement>('[data-slot]');
    const slot = button ? Number(button.dataset.slot) : sector(e.clientX, e.clientY);
    if (slot) options.ask({ act: 'assign', id: current.inspected, slot });
  });
  wheel.addEventListener('contextmenu', e => {
    e.preventDefault();
    const slot = sector(e.clientX, e.clientY);
    if (slot && current?.mode === 'book') options.ask({ act: 'remove', slot });
  });
  for (const [i, button] of buttons.entries()) {
    button.onpointerdown = e => {
      const spell = current?.spells.find(s => s.slot === i + 1);
      if (spell) start(e, spell.id);
    };
  }
  // Handle Escape before the Engine options menu sees the same key.
  function onKeyDown(event: KeyboardEvent) {
    if (!current || event.code !== 'Escape') return;
    event.preventDefault();
    event.stopImmediatePropagation();
    if (!event.repeat) options.ask({ act: 'close' });
  }
  doc.addEventListener('keydown', onKeyDown, true);
  get('.close').onclick = () => options.ask({ act: 'close' });
  get('.select').onclick = () => options.ask({ act: 'select' });
  remove.onclick = () => {
    const selected = current?.spells.find(s => s.id === current?.inspected);
    if (selected?.slot) options.ask({ act: 'remove', slot: selected.slot });
  };
  const hands = Array.from(layer.querySelectorAll<HTMLButtonElement>('[data-hand]'));
  for (const button of hands) button.onclick = () => options.ask({ act: 'hand', id: button.dataset.hand! });
  function catalogue(f: SpellFacts, picked: Spell) {
    const list = f.spells;
    get('.known').textContent = String(list.length).padStart(2, '0');
    if (entries.childElementCount !== list.length) {
      entries.replaceChildren();
      for (const s of list) {
        const b = doc.createElement('button');
        b.className = 'entry';
        b.innerHTML = glyph(s.id) + '<span><strong></strong><em></em></span><span class="assigned"></span>';
        b.querySelector('strong')!.textContent = title(s.id);
        b.onclick = () => options.ask({ act: 'browse', id: s.id });
        b.onpointerdown = e => start(e, s.id);
        entries.append(b);
      }
    }
    list.forEach((s, i) => {
      const b = entries.children[i]!;
      b.classList.toggle('picked', s === picked);
      b.setAttribute('aria-pressed', String(s === picked));
      b.querySelector('em')!.textContent = form(s);
      b.querySelector('.assigned')!.textContent = s.slot ? String(s.slot) : '';
    });
    get('.meter span').style.width = 100 * Math.min(1, f.focus / Math.max(1, f.maximum)) + '%';
    get('.reading').textContent = `${Math.floor(f.focus)} / ${f.maximum}`;
    if (plate.dataset.spell !== picked.id) {
      plate.dataset.spell = picked.id;
      plate.innerHTML = diagram(picked.id);
      entries.querySelector('.picked')?.scrollIntoView({ block: 'nearest' });
    }
    get('.detail h2').textContent = title(picked.id);
    get('.description').textContent = effect(picked);
    const range = picked.radius ? ['Blast', number(picked.radius) + ' m'] : picked.every ?
      ['Duration', number(picked.longest) + ' s'] : ['Range', number(picked.reach) + ' m'];
    get('.figures').innerHTML = [[picked.every ? 'Focus / beat' : 'Focus', number(picked.cost)],
    ['Cast time', number(picked.warning) + ' s'], range].map(([label, value]) =>
      `<span><small>${label}</small><b>${value}</b></span>`).join('');
    for (const b of hands) {
      b.disabled = picked.requiresBoth || f.grip !== 'Free' && !(f.grip === 'One' && b.dataset.hand !== 'Both');
      b.setAttribute('aria-pressed', String(picked.hand === b.dataset.hand));
    }
    get('.grip').textContent = grip(f, picked);
    get('.hand-title').textContent = 'Casting hand  ·  ' + picked.power + '%';
    get('.select').textContent = 'Select ' + title(picked.id);
    remove.disabled = !picked.slot;
    remove.textContent = 'Remove from slot ' + picked.slot;
    get('.close kbd').textContent = f.bookKey;
  }
  function needsStow(f: SpellFacts, s: Spell): boolean {
    return s.requiresBoth && (f.grip === 'One' || f.grip === 'Support');
  }
  function grip(f: SpellFacts, s?: Spell): string {
    if (s && needsStow(f, s)) return 'Both hands required · ' + f.drawKey + ' to put weapon away';
    if (s?.requiresBoth) return 'Both hands required';

    switch (f.grip) {
      case 'One': return f.weapon + ' · Choose either hand';
      case 'Pair': return 'Empty hands · Both hands';
      case 'Support': return f.weapon + ' · Left hand only';
      case 'Free': return 'Spell hands drawn · Any hand';
    }
  }
  function show(f: SpellFacts | null) {
    if (!f) {
      if (!current) return;
      clearDrag(); current = null; last = ''; layer.hidden = true; options.opened(false); return;
    }
    const signature = JSON.stringify(f);
    if (signature === last) return;
    last = signature;
    const book = f.mode === 'book';
    const was = current?.mode;
    current = f;
    if (was !== f.mode) {
      clearDrag();
      layer.hidden = false;
      layer.classList.toggle('wheel', !book);
      layer.setAttribute('aria-label', book ? 'Spellbook' : 'Quick wheel');
      options.opened(book);
      size();
    }
    const inspected = f.spells.find(s => s.id === f.inspected) ?? f.spells[0]!;
    if (book) catalogue(f, inspected);
    const active = book ? inspected : f.spells.find(s => f.point ? s.slot === f.point : s.id === f.selected);
    for (const [i, b] of buttons.entries()) {
      const s = f.spells.find(one => one.slot === i + 1);
      if (b.dataset.spell !== (s?.id ?? '-')) {
        b.dataset.spell = s?.id ?? '-';
        b.innerHTML = (s ? glyph(s.id) : '<span class="plus">+</span>') + `<span class="number">${i + 1}</span>`;
      }
      const label = `Slot ${i + 1} · ${s ? title(s.id) : 'Empty'}`;
      b.setAttribute('aria-label', label);
      b.title = book ? label + ' · Assign ' + title(inspected.id) : label;
      const selected = i + 1 === f.point;
      b.classList.toggle('over', selected);
      sectors[i]!.classList.toggle('over', selected);
      sectors[i]!.classList.toggle('occupied', !!s);
    }
    get('.hub strong').textContent = active ? title(active.id) : 'Empty';
    get('.hub span').textContent = active ? payment(active) : 'Slot ' + f.point;
    get('.hub em').textContent = active ? (active.hand === 'Both' ? 'Both hands' : active.hand + ' hand') : 'Keep current';
    get('.folio-right h2').textContent = book ? 'Quick wheel' : 'Focus  ·  ' + Math.floor(f.focus) + ' / ' + f.maximum;
    get('.assign-hint').textContent = book ?
      (f.controller ? 'Choose a slot with the bumpers. Press X to assign the spell.' :
        'Drag a spell or click a slot to assign it. Right‑click to clear a slot.') :
      (!f.point ? (f.controller ? 'Tilt the right stick to choose a spell' : 'Move the mouse or press 1–8 to choose a spell') :
        active && active.cost > f.focus ? 'Not enough focus to cast' : grip(f, active));
    footer.replaceChildren();
    if (book) {
      hint('↑ ↓', 'Browse');
      hint(f.controller ? 'X' : '1–8', 'Assign');
      hint(f.controller ? 'Y' : 'Del', 'Clear');
      hint(f.controller ? 'A' : 'Enter', 'Select');
      if (needsStow(f, inspected)) hint(f.drawKey, 'Draw both hands');
      else if (f.grip !== 'Free') hint(f.castKey, 'Cast after selection');
    } else {
      hint(f.wheelKey, 'Release to select');
      if (f.point && active && !active.requiresBoth && (f.grip === 'Free' || f.grip === 'One')) hint(f.handKey, 'Change hand');
      hint(f.controller ? 'B' : 'RMB', 'Cancel');
      hint(f.bookKey, 'Spellbook');
    }
  }
  return {
    show,
    dispose() {
      doc.removeEventListener('keydown', onKeyDown, true);
      resize.disconnect();
      style.remove();
      layer.remove();
    }
  };
}
