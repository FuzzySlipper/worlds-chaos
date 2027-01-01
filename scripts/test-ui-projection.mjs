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
    prepend(...nodes) {
      for (let i = nodes.length - 1; i >= 0; i--) {
        const node = nodes[i];
        if (typeof node === 'object' && node !== null) {
          node.parentElement = this;
          this.children.unshift(node);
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
    yawDegrees: 24,
    pitchDegrees: -58,
    focusX: 0,
    focusZ: 0,
    followingTraveller: true,
    edgePanEnabled: true,
    fieldSurveyPercent: 40,
    travellerX: 0,
    travellerZ: 0,
    travellerScreen: { x: 0.5, y: 0.5 },
    weather: 'Clear',
    status: '',
    picked: null,
    hover: {
      name: 'Northbank',
      kind: 'town',
      distance: '2.4 km',
      travelTime: '~1h 12m',
      knowledgeAge: 'Charted survey',
      canReach: true,
      x: 0.42,
      y: 0.65,
    },
    labels: [
      { id: 'redgate', name: 'Redgate', kind: 'town', x: 0.5, y: 0.5, priority: true, picked: false },
    ],
    reports: [],
    movers: [],
    controls: 'Left-click / A go at once · Wheel zoom · Right/Mid drag orbit',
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

  // Full-screen layout wrappers, legend, and floating hover tooltip must also pass mouse events through.
  for (const cls of ['labels', 'cartouche', 'legend', 'hover-tip']) {
    const [layer] = container.queryByClass(cls);
    assert.ok(layer, `expected .${cls} layer`);
    assert.equal(
      closestEngineInteractive(layer),
      null,
      `full-screen/pass-through .${cls} must not match Engine interactive selector or sit under an interactive ancestor`,
    );
  }

  // Hover tooltip renders name, distance, travel time, and knowledge age without clicking.
  const [hoverTip] = container.queryByClass('hover-tip');
  assert.equal(hoverTip.hidden, false);
  const [hoverName] = container.queryByClass('hover-name');
  const [hoverTravel] = container.queryByClass('hover-travel');
  const [hoverAge] = container.queryByClass('hover-age');
  assert.equal(hoverName.textContent, 'Northbank');
  assert.equal(hoverTravel.textContent, '2.4 km · ~1h 12m');
  assert.equal(hoverAge.textContent, 'Charted survey');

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

  // Compass button resets north; edge-pan button toggles edge panning; no separate road-strip button exists.
  const [compassBtn] = container.queryByClass('compass-wrap');
  assert.equal(compassBtn.tagName, 'BUTTON');
  for (const fn of compassBtn.listeners.get('click') ?? []) fn({ stopPropagation() {} });
  assert.deepEqual(requests.at(-1), { act: 'north' });

  const allButtons = [];
  const collectButtons = (node) => {
    if (node.tagName === 'BUTTON') allButtons.push(node);
    for (const child of node.children) collectButtons(child);
  };
  collectButtons(container);
  assert.equal(
    allButtons.some((b) => b.textContent.toLowerCase().includes('road strip')),
    false,
    'separate road strip button must be dropped so trips stay on one map',
  );
  const edgeBtn = allButtons.find((b) => b.textContent.startsWith('Edge pan:'));
  assert.ok(edgeBtn, 'expected switchable Edge pan toolbar toggle');
  for (const fn of edgeBtn.listeners.get('click') ?? []) fn({ stopPropagation() {} });
  assert.deepEqual(requests.at(-1), { act: 'edge-pan' });

  const modeBtn = allButtons.find((b) => b.textContent.startsWith('Mode:'));
  assert.ok(modeBtn, 'expected switchable Foot/Wagon travel mode toolbar toggle');
  for (const fn of modeBtn.listeners.get('click') ?? []) fn({ stopPropagation() {} });
  assert.deepEqual(requests.at(-1), { act: 'travel-mode' });

  // Hovering a projected label sends hover-place and leaving sends hover-clear.
  const [labelBtn] = container.queryByClass('map-label');
  assert.ok(labelBtn);
  for (const fn of labelBtn.listeners.get('mouseenter') ?? []) fn({});
  assert.deepEqual(requests.at(-1), { act: 'hover-place', id: 'redgate', x: 0.5, y: 0.5 });
  for (const fn of labelBtn.listeners.get('mouseleave') ?? []) fn({});
  assert.deepEqual(requests.at(-1), { act: 'hover-clear' });

  // Survey status shows live % while fieldSurveyPercent < 100 and hides once complete.
  const [intelCard] = container.queryByClass('intel-card');
  const surveyEl = intelCard.queryByClass('intel-muted').find((n) => n.textContent.includes('Surveying open country'));
  assert.ok(surveyEl, 'expected live survey progress node');
  assert.equal(surveyEl.hidden, false, 'survey progress < 100% must show the survey line');
  assert.ok(surveyEl.textContent.includes('40 %'), 'expected live 40 % survey text');

  // Active single-route click hides intermediate confirmation card; multi-route keeps route choices visible.
  const [pickedCard] = container.queryByClass('picked-card');
  const travelSample = {
    route: 'Redgate → Northbank',
    roadName: 'Grain Road',
    origin: 'Redgate',
    destination: 'Northbank',
    direction: 'backward',
    phase: 'moving',
    phaseLabel: 'Travelling',
    clock: 'Day 1 08:05',
    clockNow: 29100,
    clockPace: 30,
    weather: 'Clear',
    place: 'Grain Road',
    bank: 'Redgate side',
    convoy: 'No convoy in sight',
    packGrain: 0,
    facingYaw: 0,
    metres: 2400,
    targetMetres: 0,
    length: 2500,
    fraction: 0.96,
    targetFraction: 0,
    elapsedSeconds: 30,
    elapsedDistance: 100,
    remainingMetres: 2400,
    expectedRemaining: 1200,
    distanceText: '2.4 km',
    elapsedText: '100 m',
    remainingText: '2.4 km left',
    playback: 1,
    speedText: '1×',
    canResume: false,
    canHalt: true,
    canWait: true,
    canReverse: true,
    canStepDown: true,
    arrived: false,
    blocked: false,
    steppingDown: false,
    status: 'Bound for Northbank.',
    controls: '',
  };
  map.show({
    title: 'Valley Relief Map',
    clock: 'Day 1 08:05',
    scale: 'Valley sector',
    spanMetres: 1920,
    yawDegrees: 0,
    pitchDegrees: -58,
    focusX: 0,
    focusZ: 0,
    followingTraveller: true,
    edgePanEnabled: false,
    fieldSurveyPercent: 100,
    travellerX: 0,
    travellerZ: 0,
    travellerScreen: { x: 0.5, y: 0.5 },
    weather: 'Clear',
    status: 'Bound for Northbank.',
    picked: {
      id: 'northbank',
      name: 'Northbank',
      kind: 'town',
      detail: 'River town',
      worldX: 0,
      worldY: 10,
      worldZ: -2400,
      mapX: 0,
      mapY: 0,
      mapZ: -75,
      distance: '2.4 km',
      wind: 'north',
      way: 'ahead',
      activeDestination: true,
      preview: {
        onGrainRoad: true,
        canSetOut: true,
        hasKnownBlocker: false,
        refusal: null,
        knownBlockNotice: null,
        origin: 'Redgate',
        destination: 'Northbank',
        direction: 'backward',
        fromMetres: 2500,
        toMetres: 0,
        approachMetres: 0,
        stretchMetres: 2500,
        expectedSeconds: 1250,
        stretchText: 'Redgate → Northbank · 2500 m',
        options: [
          { index: 0, label: 'Grain road', summary: 'Direct', distanceMetres: 2500, expectedSeconds: 1250, stretchText: '2500 m', selected: true, hasKnownBlocker: false },
        ],
        actionLabel: 'Go here [Enter]',
      },
    },
    travel: travelSample,
    labels: [],
    reports: [],
    movers: [],
    controls: '',
  });
  assert.equal(pickedCard.hidden, true, 'single-route click should not keep an intermediate card up');
  assert.equal(edgeBtn.textContent, 'Edge pan: Off');
  assert.equal(surveyEl.hidden, true, 'survey line should hide once fieldSurveyPercent reaches 100%');

  map.show({
    title: 'Valley Relief Map',
    clock: 'Day 1 08:05',
    scale: 'Valley sector',
    spanMetres: 1920,
    yawDegrees: 0,
    pitchDegrees: -58,
    focusX: 0,
    focusZ: 0,
    followingTraveller: true,
    edgePanEnabled: false,
    fieldSurveyPercent: 100,
    travellerX: 0,
    travellerZ: 0,
    travellerScreen: { x: 0.5, y: 0.5 },
    weather: 'Clear',
    status: 'Bound for Northbank.',
    picked: {
      id: 'northbank',
      name: 'Northbank',
      kind: 'town',
      detail: 'River town',
      worldX: 0,
      worldY: 10,
      worldZ: -2400,
      mapX: 0,
      mapY: 0,
      mapZ: -75,
      distance: '2.4 km',
      wind: 'north',
      way: 'ahead',
      activeDestination: true,
      preview: {
        onGrainRoad: true,
        canSetOut: true,
        hasKnownBlocker: false,
        refusal: null,
        knownBlockNotice: null,
        origin: 'Redgate',
        destination: 'Northbank',
        direction: 'backward',
        fromMetres: 2500,
        toMetres: 0,
        approachMetres: 0,
        stretchMetres: 2500,
        expectedSeconds: 1250,
        stretchText: 'Redgate → Northbank · 2500 m',
        options: [
          { index: 0, label: 'Grain road', summary: 'Direct', distanceMetres: 2500, expectedSeconds: 1250, stretchText: '2500 m', selected: true, hasKnownBlocker: false },
          { index: 1, label: 'East byway', summary: 'Detour', distanceMetres: 2900, expectedSeconds: 1450, stretchText: '2900 m', selected: false, hasKnownBlocker: false },
        ],
        actionLabel: 'Go here [Enter]',
      },
    },
    travel: travelSample,
    labels: [],
    reports: [],
    movers: [],
    controls: '',
  });
  assert.equal(pickedCard.hidden, false, 'multiple route choices must stay visible on the card');
  const routeBtns = container.queryByClass('route-opt-btn');
  assert.equal(routeBtns.length, 2);
  const secondRouteBtnBeforeTick = routeBtns[1];

  // Updating remaining distances while moving must update route buttons in-place without tearing down DOM nodes.
  map.show({
    title: 'Valley Relief Map',
    clock: 'Day 1 08:06',
    scale: 'Valley sector',
    spanMetres: 1920,
    yawDegrees: 0,
    pitchDegrees: -58,
    focusX: 0,
    focusZ: 0,
    followingTraveller: true,
    edgePanEnabled: false,
    fieldSurveyPercent: 100,
    travellerX: 0,
    travellerZ: -20,
    travellerScreen: { x: 0.5, y: 0.5 },
    weather: 'Clear',
    status: 'Bound for Northbank.',
    picked: {
      id: 'northbank',
      name: 'Northbank',
      kind: 'town',
      detail: 'River town',
      worldX: 0,
      worldY: 10,
      worldZ: -2400,
      mapX: 0,
      mapY: 0,
      mapZ: -75,
      distance: '2.38 km',
      wind: 'north',
      way: 'ahead',
      activeDestination: true,
      preview: {
        onGrainRoad: true,
        canSetOut: true,
        hasKnownBlocker: false,
        refusal: null,
        knownBlockNotice: null,
        origin: 'Redgate',
        destination: 'Northbank',
        direction: 'backward',
        fromMetres: 2480,
        toMetres: 0,
        approachMetres: 0,
        stretchMetres: 2480,
        expectedSeconds: 1240,
        stretchText: 'Redgate → Northbank · 2480 m',
        options: [
          { index: 0, label: 'Grain road', summary: 'Direct', distanceMetres: 2480, expectedSeconds: 1240, stretchText: '2480 m', selected: true, hasKnownBlocker: false },
          { index: 1, label: 'East byway', summary: 'Detour', distanceMetres: 2880, expectedSeconds: 1440, stretchText: '2880 m', selected: false, hasKnownBlocker: false },
        ],
        actionLabel: 'Go here [Enter]',
      },
    },
    travel: travelSample,
    labels: [],
    reports: [],
    movers: [],
    controls: '',
  });
  const routeBtnsAfterTick = container.queryByClass('route-opt-btn');
  assert.equal(routeBtnsAfterTick[1], secondRouteBtnBeforeTick, 'route option buttons must update in-place across live travel ticks so clicks never drop');
  for (const fn of routeBtnsAfterTick[1].listeners.get('click') ?? []) fn({ stopPropagation() {} });
  assert.deepEqual(requests.at(-1), { act: 'route-option', optionIndex: 1 });

  // Projected place label buttons must stay mounted in place across traveller-follow updates so clicks never drop.
  const showFollowLabels = (nx, ny) => {
    map.show({
      title: 'Valley Relief Map',
      clock: 'Day 1 08:07',
      scale: 'Valley sector',
      spanMetres: 1920,
      yawDegrees: 0,
      pitchDegrees: -58,
      focusX: 0,
      focusZ: -25,
      followingTraveller: true,
      edgePanEnabled: false,
      fieldSurveyPercent: 100,
      travellerX: 0,
      travellerZ: -25,
      travellerScreen: { x: 0.5, y: 0.5 },
      weather: 'Clear',
      status: 'Bound for Northbank.',
      picked: null,
      travel: travelSample,
      labels: [
        { id: 'northbank', name: 'Northbank', kind: 'town', x: nx, y: ny, priority: true, picked: false },
        { id: 'redgate', name: 'Redgate', kind: 'town', x: 0.52, y: 0.28, priority: true, picked: false },
      ],
      reports: [],
      movers: [],
      controls: '',
    });
  };
  showFollowLabels(0.45, 0.55);
  const nbLabelBefore = container.queryByClass('map-label').find((b) => b.textContent === 'Northbank');
  assert.ok(nbLabelBefore, 'expected Northbank label mounted');
  const reqCountBeforeLabelClick = requests.length;
  // Simulate mouse-down on Northbank followed by a live follow tick moving its projected coordinates slightly,
  // plus a subsequent identical-position update, then mouse-up/click on the originally pressed button!
  showFollowLabels(0.4512, 0.5488);
  assert.equal(
    container.queryByClass('map-label').find((b) => b.textContent === 'Northbank'),
    nbLabelBefore,
    'place label button must stay mounted across small coordinate shifts during traveller follow',
  );
  showFollowLabels(0.4512, 0.5488);
  assert.equal(
    container.queryByClass('map-label').find((b) => b.textContent === 'Northbank'),
    nbLabelBefore,
    'place label button must stay mounted across identical-position projection updates',
  );
  for (const fn of nbLabelBefore.listeners.get('click') ?? []) fn({ stopPropagation() {} });
  assert.equal(requests.length, reqCountBeforeLabelClick + 1);
  assert.deepEqual(requests.at(-1), { act: 'pick', id: 'northbank', focus: false });

  // #13144 Landing 1: mover cards distinguish Dated report, Wheel tracks, Seen now (+ Follow / Escort), and Lost trail.
  const showWagonState = (movers, lostTrail = null) => {
    map.show({
      title: 'The Valley · Seed 7',
      clock: '12:15',
      scale: 'Country',
      spanMetres: 8192,
      yawDegrees: 0,
      pitchDegrees: -70,
      focusX: 0,
      focusZ: 0,
      followingTraveller: false,
      edgePanEnabled: true,
      travellerX: 0,
      travellerZ: 0,
      travellerScreen: { x: 0.5, y: 0.5 },
      weather: 'Fine',
      status: '',
      picked: null,
      hover: null,
      travel: null,
      labels: [],
      reports: [],
      movers,
      lostTrail,
      controls: '',
    });
  };
  showWagonState([{
    id: 'grain-wagon',
    name: 'Grain wagon',
    kind: 'convoy',
    sightingKind: 'report',
    source: 'Factor Bram',
    summary: '14 sacks left Northbank for Redgate · observed 12:00:00, heard 12:15:00',
    knowledgeAge: 'Reported by Factor Bram · 15m old',
    inSightNow: false,
  }]);
  assert.ok(container.queryByClass('mover-badge').some((b) => b.textContent === 'Dated report'));
  const checkSpotBtn = container.queryByClass('mover-actions')[0].children.find((b) => b.textContent === 'Check spot');
  assert.ok(checkSpotBtn, 'expected Check spot button on dated report card');
  for (const fn of checkSpotBtn.listeners.get('click') ?? []) fn({ stopPropagation() {} });
  assert.deepEqual(requests.at(-1), { act: 'pick', id: 'grain-wagon', focus: true });

  showWagonState([{
    id: 'grain-wagon',
    name: 'Grain wagon',
    kind: 'convoy',
    sightingKind: 'live',
    source: 'Seen yourself',
    summary: 'Grain wagon moving south toward Redgate',
    knowledgeAge: 'In sight now',
    observedAt: '12:25:00',
    inSightNow: true,
    escorting: false,
  }]);
  assert.ok(container.queryByClass('mover-badge').some((b) => b.textContent === 'Seen now'));
  const escortBtn = container.queryByClass('mover-actions')[0].children.find((b) => !b.hidden && b.textContent === 'Follow / Escort');
  assert.ok(escortBtn, 'expected Follow / Escort button when wagon is Seen now');

  // Ticking observedAt on a live mover must preserve the exact button DOM node so clicks at 16x/60x never drop.
  showWagonState([{
    id: 'grain-wagon',
    name: 'Grain wagon',
    kind: 'convoy',
    sightingKind: 'live',
    source: 'Seen yourself',
    summary: 'Grain wagon moving south toward Redgate',
    knowledgeAge: 'In sight now',
    observedAt: '12:25:04',
    inSightNow: true,
    escorting: false,
  }]);
  const escortBtnAfterTick = container.queryByClass('mover-actions')[0].children.find((b) => !b.hidden && b.textContent === 'Follow / Escort');
  assert.strictEqual(escortBtnAfterTick, escortBtn, 'Follow / Escort button DOM node must survive live observedAt ticks');

  for (const fn of escortBtn.listeners.get('click') ?? []) fn({ stopPropagation() {} });
  assert.deepEqual(requests.at(-1), { act: 'escort-wagon' });

  showWagonState([], {
    id: 'grain-wagon',
    name: 'Grain wagon',
    place: 'Northbank',
    checkedAt: '12:24:00',
    summary: 'Trail lost at Northbank (checked 12:24:00) — wagon gone, no fresh tracks.',
  });
  assert.ok(container.queryByClass('mover-badge').some((b) => b.textContent === 'Lost trail'));

  // Ridge outriders (kind: 'band') renders Follow / Trail emitting escort-party with id 'road-band'.
  showWagonState([{
    id: 'road-band',
    name: 'Ridge outriders',
    kind: 'band',
    sightingKind: 'live',
    source: 'Seen yourself',
    summary: 'Ridge outriders riding south along Grain road toward Redgate',
    knowledgeAge: 'In sight now',
    inSightNow: true,
    escorting: false,
  }]);
  const trailBtn = container.queryByClass('mover-actions')[0].children.find((b) => !b.hidden && b.textContent === 'Follow / Trail');
  assert.ok(trailBtn, 'expected Follow / Trail button when Ridge outriders are Seen now');
  for (const fn of trailBtn.listeners.get('click') ?? []) fn({ stopPropagation() {} });
  assert.deepEqual(requests.at(-1), { act: 'escort-party', id: 'road-band' });

  // Context menu over the map canvas is suppressed while open so right-drag orbit stays clean.
  let ctxPrevented = false;
  doc.dispatch('contextmenu', { target: null, preventDefault: () => { ctxPrevented = true; } });
  assert.equal(ctxPrevented, true, 'contextmenu should be suppressed while map is open');

  // Window mouseleave emits pointer-leave so edge pan and hover clear cleanly.
  doc.dispatch('mouseleave', {});
  assert.deepEqual(requests.at(-1), { act: 'pointer-leave' });

  map.dispose();
  let ctxAfterDispose = false;
  doc.dispatch('contextmenu', { target: null, preventDefault: () => { ctxAfterDispose = true; } });
  assert.equal(ctxAfterDispose, false, 'contextmenu listener must be removed on dispose');
});
