import assert from 'node:assert/strict';
import test from 'node:test';

import {
  createCursorFollower,
  createIncarnationGate,
  createKeptRedrawGate,
} from '../src/Chaos/obj/ui/projection-state.js';
import { mountReliefMap } from '../src/Chaos/obj/ui/relief-map.js';
import { keepPart } from '../src/Chaos/obj/ui/worlds/worlds-kept.js';

test('desktop-shell pointer-lock handoff rebind does not flicker pack or bounce cursor lock', () => {
  const gate = createIncarnationGate();
  const packRedraw = createKeptRedrawGate('sides');
  const claims = [];
  const kept = keepPart((req) => claims.push(req));
  const cursorModes = [];
  let focusCalls = 0;
  const cursorFollow = createCursorFollower({
    active: () => true,
    interactionMode: () => 'gameplay',
    setCursorMode: (mode) => cursorModes.push(mode),
    focusGameplay: () => { focusCalls += 1; },
  });

  let packHidden = true;
  let shownCount = 0;
  const showPack = (sent) => {
    shownCount += 1;
    if (sent === null) {
      kept.forget();
      packHidden = true;
      return;
    }
    const sides = kept.take(sent.revision, sent.sides);
    if (!sides) return;
    packHidden = false;
  };

  const deliver = (envelope) => {
    if (envelope === null) return;
    if (gate.observe(envelope.runtime) === 'reset') {
      showPack(null);
      packRedraw.reset();
    }
    packRedraw.apply(envelope.pack, () => packHidden, showPack);
    cursorFollow.sync(!packHidden);
  };

  // Initial world frame (controlRevision 1)
  deliver({ runtime: { instanceId: '1', generation: '1', controlRevision: '1' }, pack: null });
  assert.equal(packHidden, true);
  assert.deepEqual(cursorModes, []);

  // Chest opens: sends revision 1 with full sides -> unlocks pointer once
  deliver({
    runtime: { instanceId: '1', generation: '1', controlRevision: '1' },
    pack: { revision: 1, sides: { open: 'chest', own: 'pack' }, chosen: 0 },
  });
  assert.equal(packHidden, false);
  assert.deepEqual(cursorModes, ['unlocked']);
  assert.equal(focusCalls, 1);
  assert.deepEqual(claims, [{ act: 'have', revision: 1 }]);

  // Desktop window releases lock -> route_window_input(false) bumps controlRevision 1 -> 2,
  // emitting transient null followed by replayed projection with sides: null (already acked).
  deliver(null);
  assert.equal(packHidden, false, 'transient null must not hide open pack');
  assert.deepEqual(cursorModes, ['unlocked'], 'transient null must not bounce back to pointer-lock');

  deliver({
    runtime: { instanceId: '1', generation: '1', controlRevision: '2' },
    pack: { revision: 1, sides: null, chosen: 0 },
  });
  assert.equal(packHidden, false);
  assert.deepEqual(cursorModes, ['unlocked']);
  assert.equal(focusCalls, 1);
  assert.deepEqual(claims, [{ act: 'have', revision: 1 }], 'KeptPart cache stayed intact without sending want');

  // Repeated identical 60 FPS projections skip redundant DOM redraws
  const showsBeforeIdle = shownCount;
  for (let i = 0; i < 60; i++) {
    deliver({
      runtime: { instanceId: '1', generation: '1', controlRevision: '2' },
      pack: { revision: 1, sides: null, chosen: 0 },
    });
  }
  assert.equal(shownCount, showsBeforeIdle, 'identical sides:null frames must not trigger redundant DOM redraws');

  // Selection change does trigger a single redraw
  deliver({
    runtime: { instanceId: '1', generation: '1', controlRevision: '2' },
    pack: { revision: 1, sides: null, chosen: 3 },
  });
  assert.equal(shownCount, showsBeforeIdle + 1);

  // Actual game restart (generation 1 -> 2) resets KeptPart and closes stale overlay
  deliver({
    runtime: { instanceId: '1', generation: '2', controlRevision: '3' },
    pack: null,
  });
  assert.equal(packHidden, true);
  assert.deepEqual(cursorModes, ['unlocked', 'pointer-lock']);
  assert.equal(focusCalls, 2);

  // If the restarted game sends revision 1 with sides: null, KeptPart was cleanly forgotten and asks for it
  deliver({
    runtime: { instanceId: '1', generation: '2', controlRevision: '3' },
    pack: { revision: 1, sides: null, chosen: 0 },
  });
  assert.deepEqual(claims, [{ act: 'have', revision: 1 }, { act: 'want' }]);
});

test('cursor follower updates gameplay cursor mode while paused without stealing focus', () => {
  let mode = 'gameplay';
  const cursorModes = [];
  let focusCalls = 0;
  const follower = createCursorFollower({
    active: () => true,
    interactionMode: () => mode,
    setCursorMode: (next) => cursorModes.push(next),
    focusGameplay: () => { focusCalls += 1; },
  });

  assert.equal(follower.sync(true), true);
  assert.deepEqual(cursorModes, ['unlocked']);
  assert.equal(focusCalls, 1);

  // Overlay closes while paused in options menu -> cursorMode still returns to pointer-lock,
  // but focusGameplay is not called while in interface mode.
  mode = 'interface';
  assert.equal(follower.sync(false), true);
  assert.deepEqual(cursorModes, ['unlocked', 'pointer-lock']);
  assert.equal(focusCalls, 1);
  assert.equal(follower.isFree(), false);
});

// Mirrors Rusty Engine's RUSTY_APPLICATION_INTERACTIVE_UI_SELECTOR in application-host.
const ENGINE_INTERACTIVE_TAGS = new Set(['a', 'button', 'input', 'select', 'textarea', 'summary', 'dialog']);
function matchesEngineInteractiveSelector(el) {
  if (!el || typeof el.tagName !== 'string') return false;
  if (ENGINE_INTERACTIVE_TAGS.has(el.tagName.toLowerCase())) return true;
  if (el.getAttribute('contenteditable') === 'true') return true;
  if (el.hasAttribute('data-rusty-ui-interactive')) return true;
  if (el.getAttribute('role') === 'dialog') return true;
  if (el.getAttribute('aria-modal') === 'true') return true;
  return false;
}

function closestEngineInteractive(el) {
  let cur = el;
  while (cur) {
    if (matchesEngineInteractiveSelector(cur)) return cur;
    cur = cur.parentElement;
  }
  return null;
}

function createMockDocument() {
  const docListeners = new Map();
  class MockElement {
    constructor(tagName, ownerDocument) {
      this.tagName = tagName.toUpperCase();
      this.ownerDocument = ownerDocument;
      this.attributes = new Map();
      this.children = [];
      this.parentElement = null;
      this.className = '';
      this.textContent = '';
      this.hidden = false;
      this.disabled = false;
      this.style = {};
      this.listeners = new Map();
      this.classList = {
        toggle: (name, force) => {
          const parts = new Set(this.className.split(/\s+/).filter(Boolean));
          const has = parts.has(name);
          const next = force === undefined ? !has : Boolean(force);
          if (next) parts.add(name);
          else parts.delete(name);
          this.className = [...parts].join(' ');
          return next;
        },
        contains: (name) => this.className.split(/\s+/).includes(name),
      };
    }
    setAttribute(name, value) {
      this.attributes.set(name.toLowerCase(), String(value));
      if (name.toLowerCase() === 'class') this.className = String(value);
    }
    getAttribute(name) {
      return this.attributes.has(name.toLowerCase()) ? this.attributes.get(name.toLowerCase()) : null;
    }
    hasAttribute(name) {
      return this.attributes.has(name.toLowerCase());
    }
    append(...nodes) {
      for (const node of nodes) {
        if (typeof node === 'object' && node !== null) {
          node.parentElement = this;
          this.children.push(node);
        }
      }
    }
    replaceChildren(...nodes) {
      for (const child of this.children) child.parentElement = null;
      this.children = [];
      this.append(...nodes);
    }
    remove() {
      if (!this.parentElement) return;
      const idx = this.parentElement.children.indexOf(this);
      if (idx >= 0) this.parentElement.children.splice(idx, 1);
      this.parentElement = null;
    }
    addEventListener(type, fn) {
      if (!this.listeners.has(type)) this.listeners.set(type, new Set());
      this.listeners.get(type).add(fn);
    }
    removeEventListener(type, fn) {
      this.listeners.get(type)?.delete(fn);
    }
    blur() {}
    queryByClass(cls) {
      const found = [];
      const walk = (node) => {
        if (node.className && node.className.split(/\s+/).includes(cls)) found.push(node);
        for (const child of node.children) walk(child);
      };
      walk(this);
      return found;
    }
  }

  const doc = {
    createElement: (tag) => new MockElement(tag, doc),
    createElementNS: (_ns, tag) => new MockElement(tag, doc),
    createTextNode: (text) => ({ nodeType: 3, textContent: String(text) }),
    addEventListener: (type, fn) => {
      if (!docListeners.has(type)) docListeners.set(type, new Set());
      docListeners.get(type).add(fn);
    },
    removeEventListener: (type, fn) => {
      docListeners.get(type)?.delete(fn);
    },
    dispatch: (type, event) => {
      for (const fn of docListeners.get(type) ?? []) fn(event);
    },
  };
  return doc;
}

test('relief map root does not match Engine interactive UI selector and does not swallow mouse input', () => {
  const doc = createMockDocument();
  const root = doc.createElement('div');
  const requests = [];
  const openedStates = [];
  const map = mountReliefMap(root, {
    ask: (req) => requests.push(req),
    opened: (open) => openedStates.push(open),
  });

  map.show({
    title: 'Valley Relief Map',
    clock: 'Day 1 08:00',
    scale: 'Valley sector',
    spanMetres: 1920,
    yawDegrees: 0,
    pitchDegrees: -58,
    focusX: 0,
    focusZ: 0,
    travellerX: 0,
    travellerZ: 0,
    travellerScreen: { x: 0.5, y: 0.5 },
    weather: 'Clear',
    status: '',
    picked: null,
    labels: [
      { id: 'redgate', name: 'Redgate', kind: 'town', x: 0.5, y: 0.5, priority: true, picked: false },
    ],
    reports: [],
    movers: [],
    controls: 'Drag to pan · Right-drag to orbit · Wheel to zoom',
  });

  assert.equal(map.isOpen(), true);
  assert.deepEqual(openedStates, [true]);

  // Critical regression guard: the full-screen .chaos-relief-map container must NEVER carry
  // role="dialog", aria-modal="true", or data-rusty-ui-interactive, because the Engine's
  // application host promotes any matching element to pointer-events:auto and blocks all
  // mouse wheel/drag/pick events from reaching the relief camera.
  const container = map.element;
  assert.equal(container.className, 'chaos-relief-map');
  assert.equal(
    matchesEngineInteractiveSelector(container),
    false,
    `full-screen relief map container must not match Engine interactive selector (role=${container.getAttribute('role')})`,
  );
  assert.equal(closestEngineInteractive(container), null);

  // Full-screen layout wrappers and the non-interactive legend must also pass mouse events through.
  for (const cls of ['labels', 'cartouche', 'legend']) {
    const [layer] = container.queryByClass(cls);
    assert.ok(layer, `expected .${cls} layer`);
    assert.equal(
      closestEngineInteractive(layer),
      null,
      `full-screen/pass-through .${cls} must not match Engine interactive selector or sit under an interactive ancestor`,
    );
  }

  // Interactive HUD cards still opt into Engine interactive hit-testing so card clicks stay UI.
  for (const cls of ['plate', 'toolbar', 'intel-card', 'picked-card', 'trip-bar']) {
    const [card] = container.queryByClass(cls);
    assert.ok(card, `expected .${cls} card`);
    assert.equal(
      matchesEngineInteractiveSelector(card),
      true,
      `HUD card .${cls} should remain marked interactive`,
    );
  }

  // Context menu over the map canvas is suppressed while open so right-drag orbit stays clean.
  let ctxPrevented = false;
  doc.dispatch('contextmenu', { target: null, preventDefault: () => { ctxPrevented = true; } });
  assert.equal(ctxPrevented, true, 'contextmenu should be suppressed while map is open');

  map.dispose();
  let ctxAfterDispose = false;
  doc.dispatch('contextmenu', { target: null, preventDefault: () => { ctxAfterDispose = true; } });
  assert.equal(ctxAfterDispose, false, 'contextmenu listener must be removed on dispose');
});
