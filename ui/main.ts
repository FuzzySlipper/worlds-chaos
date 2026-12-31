import {
  createLiveDebugHttpTransport,
  mountDeveloperShell,
  mountLiveDebugPanel,
} from '@rusty-engine/live-debug';
import { addOptionsMenu } from '@rusty-engine/options-menu';
import type { RustyApplicationUiMount } from '@rusty-engine/product-ui';
import { linkHere } from './worlds/words-line.js';
import { mountDeveloperMenu, type DeveloperMenu } from './worlds/worlds-developer.js';
import { mountEscape, type EscapeLayer } from './worlds/worlds-escape.js';
import { HOTBAR_CONTRACT, HOTBAR_INTENT, mountHotbar, type HotbarFacts } from './worlds/worlds-hotbar.js';
import { worldsNotice, type WorldsNoticeFacts } from './worlds/worlds-notice.js';
import { mountPack, PACK_CONTRACT, PACK_INTENT, type PackFacts } from './worlds/worlds-pack.js';
import { makePicture, type ShownPicture } from './worlds/worlds-pictures.js';
import { createCursorFollower, createIncarnationGate, createKeptRedrawGate } from './projection-state.js';
import { mountReliefMap, RELIEF_MAP_CONTRACT, RELIEF_MAP_INTENT, type ReliefMapFacts } from './relief-map.js';
import { mountTravel, TRAVEL_CONTRACT, TRAVEL_INTENT, type TravelFacts } from './travel.js';
import { engravings, glyph } from './spell-art.js';
import { mountFolio, SPELL_INTENT, SPELL_CONTRACT, type SpellFacts } from './spell-folio.js';

const DEVELOPER_KEY = 'Backquote';
const CONSOLE_FOCUS_INTENT = 'chaos.console';
const CONSOLE_FOCUS_CONTRACT = 'chaos.console.v1';

interface HotbarHudSlot {
  readonly place: number;
  readonly key: string;
  readonly text: string;
  readonly badge: string;
  readonly picture: string;
  readonly whyNot: string;
  readonly chosen: boolean;
  readonly empty: boolean;
}

interface Facts {
  readonly worlds: WorldsNoticeFacts;
  readonly mode?: string;
  readonly time: string;
  readonly place: string;
  readonly convoy: string;
  readonly notice: string;
  readonly prompt: string;
  readonly saving?: string;
  readonly controls?: string;
  readonly open?: boolean;
  readonly pack?: PackFacts | null;
  readonly filling?: HotbarFacts | null;
  readonly reliefMap?: ReliefMapFacts | null;
  readonly spells?: SpellFacts | null;
  readonly spellShortcut?: { id: string; key: string } | null;
  readonly travel?: TravelFacts | null;
  readonly hotbar?: readonly HotbarHudSlot[];
}

const STYLE = `
  .chaos-hotbar {
    position: fixed;
    left: 50%;
    bottom: 42px;
    transform: translateX(-50%);
    display: grid;
    grid-template-columns: repeat(10, minmax(86px, 104px));
    gap: 6px;
    padding: 7px 9px;
    background: rgb(16 22 28 / 0.84);
    border: 1px solid rgb(216 166 87 / 0.35);
    border-radius: 7px;
    box-shadow: 0 4px 18px rgb(0 0 0 / 0.45);
    pointer-events: none;
    color: #f2eee4;
    font: 12px/1.25 system-ui, sans-serif;
    text-shadow: 0 1px 2px #000;
  }
  .chaos-hotbar[hidden], .chaos-hotbar .slot[hidden] { display: none; }
  .chaos-hotbar.spells { grid-template-columns: repeat(4, minmax(70px, 100px)); }
  .chaos-hotbar .spell-shortcut {
    position: absolute; right: calc(100% + 16px); top: 50%; transform: translateY(-50%);
    display: grid; justify-items: center; gap: 2px; color: #ffedc7;
    font: 600 13px/1.25 Georgia, serif; text-shadow: 0 1px 3px black, 0 0 5px black;
  }
  .chaos-hotbar .spell-shortcut[hidden] { display: none; }
  .spell-shortcut svg { width: 54px; height: 54px; filter: drop-shadow(0 3px 4px #000a); }
  .spell-shortcut kbd {
    position: absolute; top: 34px; right: -5px; padding: 1px 5px; border-radius: 3px;
    color: #ffe1a1; background: #172c2e; font: bold 12px system-ui; border: 1px solid #c39e61;
  }
  @media (max-width: 1120px) {
    .chaos-hotbar .spell-shortcut {
      right: auto; left: 7px; top: auto; bottom: calc(100% + 4px);
      transform: none; display: flex; gap: 5px; font-size: 14px;
    }
    .spell-shortcut svg { width: 36px; height: 36px; }
    .spell-shortcut kbd { position: static; }
  }
  .chaos-hotbar .slot {
    display: flex;
    flex-direction: column;
    justify-content: space-between;
    gap: 2px;
    min-height: 70px;
    padding: 4px 6px;
    box-sizing: border-box;
    border-radius: 5px;
    background: rgb(28 36 44 / 0.88);
    border: 1.5px solid rgb(74 88 100 / 0.55);
    overflow: hidden;
  }
  .chaos-hotbar .slot-icon {
    display: flex;
    align-items: center;
    justify-content: center;
    height: 32px;
  }
  .chaos-hotbar .slot-icon .picture {
    width: 30px;
    height: 30px;
    object-fit: contain;
    image-rendering: pixelated;
  }
  .chaos-hotbar .slot.empty .slot-icon { opacity: 0.25; }
  .chaos-hotbar .slot.empty {
    background: rgb(18 24 30 / 0.62);
    border-color: rgb(60 70 80 / 0.38);
    color: #7d858c;
  }
  .chaos-hotbar .slot.cannot {
    opacity: 0.48;
  }
  .chaos-hotbar .slot.chosen {
    border-color: #d8a657;
    background: rgb(64 52 34 / 0.92);
    box-shadow: inset 0 0 0 1px rgb(245 217 150 / 0.35), 0 0 10px rgb(216 166 87 / 0.3);
    opacity: 1;
  }
  .chaos-hotbar .slot-top {
    display: flex;
    justify-content: space-between;
    align-items: baseline;
    gap: 4px;
  }
  .chaos-hotbar .slot-key {
    font-size: 11px;
    font-weight: 700;
    color: #d8a657;
  }
  .chaos-hotbar .slot.empty .slot-key { color: #7e878f; }
  .chaos-hotbar .slot-badge {
    font-size: 10px;
    color: #b7c2cb;
    white-space: nowrap;
  }
  .chaos-hotbar .slot-name {
    font-size: 12px;
    font-weight: 600;
    color: #f5f1e6;
    white-space: nowrap;
    overflow: hidden;
    text-overflow: ellipsis;
  }
  .chaos-hotbar .slot.empty .slot-name {
    font-weight: 400;
    color: #6b747c;
  }

  .worlds-pack {
    display: flex;
    flex-direction: column;
    justify-content: safe center;
    overflow: auto;
    align-items: center;
    gap: 10px;
    padding: 18px 24px 11.5em;
    box-sizing: border-box;
    color: #f2eee4;
    font: max(14px, 1.35vh)/1.38 system-ui, sans-serif;
    background: rgb(8 12 16 / 0.56);
    cursor: default;
  }
  .worlds-pack[hidden], .worlds-pack [hidden] { display: none !important; }
  .worlds-pack .filters {
    display: flex;
    flex-wrap: wrap;
    justify-content: center;
    gap: 6px;
    max-width: min(89em, 95vw);
  }
  .worlds-pack .filter.on { border-color: #d8a657; background: #3b4652; color: #f5d996; }
  .worlds-pack .sides {
    display: flex;
    gap: 16px;
    align-items: flex-start;
    max-width: 100%;
  }
  .worlds-pack .side, .worlds-pack .foot {
    background: rgb(16 22 28 / 0.94);
    border: 1px solid #3f4b55;
    border-radius: 7px;
    padding: 12px 14px;
    box-sizing: border-box;
    box-shadow: 0 8px 28px rgb(0 0 0 / 0.45);
  }
  .worlds-pack .side { width: min(44em, 47vw); }
  .worlds-pack .sides:has(> .open[hidden]) .side.own { width: min(60em, 92vw); }
  .worlds-pack .side.chosen { border-color: #d8a657; }
  .worlds-pack .head {
    display: flex;
    align-items: baseline;
    gap: 10px;
    margin-bottom: 8px;
  }
  .worlds-pack .load {
    height: 5px;
    margin: -2px 0 8px;
    background: #181f26;
    border-radius: 3px;
    overflow: hidden;
  }
  .worlds-pack .full { height: 100%; background: #7d9b6a; }
  .worlds-pack .load.over .full { background: #c0573c; }
  .worlds-pack .title { flex: 1; margin: 0; font-size: 1.08em; color: #f5d996; }
  .worlds-pack .holds, .worlds-pack .about, .worlds-pack .keys { color: #a9b1b8; font-size: 0.84em; }
  .worlds-pack .places {
    display: grid;
    grid-auto-rows: 1fr;
    gap: 6px;
    max-height: 44vh;
    overflow: auto;
  }
  .worlds-pack .places[data-nothing]:not([data-nothing=""])::after {
    content: attr(data-nothing);
    color: #939ca3;
    padding: 8px 4px;
  }
  .worlds-pack .place {
    display: grid;
    grid-template-columns: minmax(0, 1fr) auto;
    gap: 3px 6px;
    align-content: start;
    min-height: 6.8em;
    padding: 6px 8px;
    box-sizing: border-box;
    overflow: hidden;
    background: #222b33;
    border: 2px solid transparent;
    border-radius: 5px;
    cursor: pointer;
  }
  .worlds-pack .list .place { min-height: 0; }
  .worlds-pack .place .picture {
    grid-column: 1;
    grid-row: 1;
    width: 38px;
    height: 38px;
    align-self: center;
    object-fit: contain;
    image-rendering: pixelated;
  }
  .worlds-pack .place .count {
    grid-column: 2;
    grid-row: 1;
    align-self: start;
    color: #f5d996;
    font-weight: 700;
    font-size: 0.88em;
    white-space: nowrap;
    font-variant-numeric: tabular-nums;
  }
  .worlds-pack .place .text { grid-column: 1 / -1; grid-row: 2; font-weight: 600; color: #f2eee4; font-size: 0.85em; line-height: 1.25; min-width: 0; overflow-wrap: break-word; }
  .worlds-pack .place .about { grid-column: 1 / -1; grid-row: 3; font-size: 0.74em; color: #a9b4bd; line-height: 1.25; min-width: 0; overflow-wrap: break-word; }
  .worlds-pack .place:not(.pictured) .text { grid-column: 1; grid-row: 1; }
  .worlds-pack .place:not(.pictured) .about { grid-row: 2; }
  .worlds-pack .place .mark { grid-column: 1 / -1; min-height: 1.1em; color: #d8a657; font-size: 0.78em; line-height: 1.2; }
  .worlds-pack .place .mark:empty { display: none; }
  .worlds-pack .place .about.why { color: #e8b9a0; }
  .worlds-pack .place.empty { background: #181f26; }
  .worlds-pack .place.takes { border-color: #5d8a5a; }
  .worlds-pack .place.cannot { opacity: 0.45; }
  .worlds-pack .place.carried { opacity: 0.5; border-style: dashed; border-color: #a9a69d; }
  .worlds-pack .place.faded { opacity: 0.32; }
  .worlds-pack .place.chosen { border-color: #d8a657; opacity: 1; }
  .worlds-pack .place.faded.chosen { opacity: 0.55; }
  .worlds-pack .foot {
    display: grid;
    grid-template-columns: auto 1fr auto;
    gap: 6px 12px;
    align-items: center;
    padding: 10px 14px;
    width: min(89em, 95vw);
  }
  .worlds-pack .said { grid-column: 1 / -1; min-height: 1.35em; margin: 0; color: #f0be9d; }
  .worlds-pack .keys { grid-column: 1 / -1; min-height: 1.4em; margin: 0; }
  .worlds-pack .amount, .worlds-pack .uses { display: flex; flex-wrap: wrap; gap: 6px; align-items: center; }
  .worlds-pack .amount .picture { width: 22px; height: 22px; object-fit: contain; image-rendering: pixelated; }
  .worlds-pack .many { min-width: 2em; text-align: center; }
  .worlds-pack [role=button] {
    padding: 4px 11px;
    background: #2c3742;
    border: 1px solid #4d5b67;
    border-radius: 4px;
    color: #f2eee4;
    cursor: pointer;
  }
  .worlds-pack [role=button]:hover { background: #374552; }
  .worlds-pack .use.doing { border-color: #d8a657; }
  .worlds-pack .use.minded { color: #e8b9a0; }
  .worlds-pack .use.holding { background: #6b4a2a; }
  .worlds-pack .use.cannot { color: #9099a1; opacity: 0.6; }
  .worlds-pack .close { grid-column: 3; }
  .worlds-pack .in-hand, .worlds-hotbar .in-hand {
    display: inline-flex;
    align-items: center;
    gap: 6px;
    transform: translate(12px, 12px);
    padding: 4px 9px;
    background: #d8a657;
    color: #14191d;
    font-weight: 600;
    border-radius: 4px;
    box-shadow: 0 3px 10px rgb(0 0 0 / 0.45);
  }
  .worlds-pack .in-hand .picture, .worlds-hotbar .in-hand .picture {
    width: 24px;
    height: 24px;
    object-fit: contain;
    image-rendering: pixelated;
  }
  .worlds-pack .in-hand .why:not(:empty) { display: block; color: #6e1a0c; font-size: 0.85em; font-weight: 400; }

  .worlds-hotbar {
    display: flex;
    flex-direction: column;
    justify-content: flex-end;
    align-items: center;
    padding: 12px;
    box-sizing: border-box;
    color: #f2eee4;
    font: max(14px, 1.35vh)/1.35 system-ui, sans-serif;
    cursor: default;
  }
  .worlds-hotbar[hidden], .worlds-hotbar [hidden] { display: none !important; }
  .worlds-hotbar.open { background: rgb(8 12 16 / 0.48); }
  .worlds-hotbar .panel {
    width: min(89em, 96vw);
    max-height: 100%;
    overflow: auto;
    box-sizing: border-box;
    padding: 8px 12px;
    background: rgb(16 22 28 / 0.95);
    border: 1px solid #3f4b55;
    border-radius: 7px;
    box-shadow: 0 6px 24px rgb(0 0 0 / 0.5);
  }
  .worlds-hotbar .row { display: flex; align-items: center; gap: 10px; margin-top: 6px; }
  .worlds-hotbar .name { flex: 0 0 5.5em; margin: 0; font-size: 0.85em; font-weight: 600; color: #c7b081; text-transform: capitalize; }
  .worlds-hotbar .row.chosen .name { color: #f5d996; }
  .worlds-hotbar .places {
    flex: 1;
    display: grid;
    grid-auto-flow: column;
    grid-auto-columns: minmax(0, 1fr);
    gap: 5px;
  }
  .worlds-hotbar .place {
    display: grid;
    grid-template-columns: auto 1fr;
    gap: 2px 4px;
    align-content: start;
    min-height: 4.5em;
    padding: 4px 6px;
    box-sizing: border-box;
    overflow: hidden;
    background: #222b33;
    border: 2px solid transparent;
    border-radius: 5px;
    cursor: pointer;
    font-size: 0.78em;
    line-height: 1.2;
  }
  .worlds-hotbar .place .label { grid-column: 1; grid-row: 1; display: block; color: #d8a657; font-size: 0.9em; font-weight: 700; }
  .worlds-hotbar .place .picture {
    grid-column: 2;
    grid-row: 1;
    justify-self: center;
    width: 24px;
    height: 24px;
    object-fit: contain;
    image-rendering: pixelated;
  }
  .worlds-hotbar .place .text { grid-column: 1 / -1; grid-row: 2; min-width: 0; overflow-wrap: break-word; }
  .worlds-hotbar .place.empty { background: #181f26; }
  .worlds-hotbar .place.takes { border-color: #5d8a5a; }
  .worlds-hotbar .place.cannot { opacity: 0.45; }
  .worlds-hotbar .place.carried { opacity: 0.5; border-style: dashed; border-color: #a9a69d; }
  .worlds-hotbar .place.chosen, .worlds-hotbar .place.under { border-color: #d8a657; opacity: 1; }
  .worlds-hotbar .about:not([hidden]) {
    display: grid;
    grid-template-columns: 1fr auto auto;
    gap: 4px 8px;
    align-items: center;
  }
  .worlds-hotbar .held:not([hidden]) { display: flex; align-items: center; gap: 6px; }
  .worlds-hotbar .held .picture { width: 22px; height: 22px; object-fit: contain; image-rendering: pixelated; }
  .worlds-hotbar .said { min-height: 1.35em; margin: 0; color: #f0be9d; }
  .worlds-hotbar .keys { grid-column: 1 / -1; margin: 0; color: #a9b1b8; font-size: 0.84em; }
  .worlds-hotbar:not(.open) [role=button], .worlds-hotbar:not(.open) .keys { display: none; }
  .worlds-hotbar [role=button] {
    padding: 3px 10px;
    background: #2c3742;
    border: 1px solid #4d5b67;
    border-radius: 4px;
    color: #f2eee4;
    cursor: pointer;
  }
`;

export const mountProductUi: RustyApplicationUiMount = (root, context) => {
  const document = root.ownerDocument;
  const style = document.createElement('style');
  style.textContent = STYLE;

  const panel = document.createElement('div');
  panel.style.cssText = 'position:fixed;top:24px;left:28px;max-width:740px;pointer-events:none;color:#f2eee4;font:14px/1.42 system-ui;text-shadow:0 1px 3px #000';

  const notice = worldsNotice(document);
  const time = document.createElement('p');
  time.style.cssText = 'margin:4px 0 0;font-weight:600';
  const place = document.createElement('p');
  place.style.cssText = 'margin:2px 0 0;opacity:0.94';
  const convoy = document.createElement('p');
  convoy.style.cssText = 'margin:2px 0 0;color:#cbe5ff';
  const last = document.createElement('p');
  last.style.cssText = 'margin:6px 0 0;color:#f5d996';
  panel.append(notice.element, time, place, convoy, last);

  const controls = document.createElement('div');
  controls.style.cssText = 'position:fixed;bottom:14px;left:28px;pointer-events:none;color:rgba(242,238,228,0.82);font:12.5px/1.35 system-ui;text-shadow:0 1px 3px #000';

  const reticle = document.createElement('div');
  reticle.style.cssText = 'position:fixed;top:50%;left:50%;width:6px;height:6px;margin:-4.5px 0 0 -4.5px;border-radius:50%;background:rgba(255,253,245,0.96);border:1.5px solid rgba(10,12,16,0.92);box-shadow:0 0 3px rgba(0,0,0,0.8);pointer-events:none';

  const prompt = document.createElement('div');
  prompt.style.cssText = 'position:fixed;top:calc(50% + 18px);left:50%;transform:translateX(-50%);pointer-events:none;color:#fff8e7;font:15px system-ui;text-shadow:0 1px 4px #000;white-space:nowrap';

  const saveSign = document.createElement('div');
  saveSign.setAttribute('role', 'status');
  saveSign.hidden = true;
  saveSign.style.cssText = 'position:fixed;top:24px;right:28px;max-width:440px;padding:6px 12px;border-radius:4px;background:rgba(16,22,28,0.82);border:1px solid rgba(216,166,87,0.65);color:#f5d996;font:13px/1.35 system-ui;pointer-events:none;text-shadow:0 1px 2px #000;z-index:10';

  const hudHotbar = document.createElement('div');
  hudHotbar.className = 'chaos-hotbar';
  hudHotbar.hidden = true;
  const plates = document.createElement('div');
  plates.innerHTML = engravings();
  root.append(plates);
  const shortcut = document.createElement('div');
  shortcut.className = 'spell-shortcut';
  shortcut.hidden = true;
  hudHotbar.append(shortcut);
  interface HudSlotCell {
    readonly cell: HTMLElement;
    readonly key: HTMLElement;
    readonly badge: HTMLElement;
    readonly picture: ShownPicture;
    readonly name: HTMLElement;
  }
  const hudCells: HudSlotCell[] = [];
  const ensureHudCells = (count: number): void => {
    while (hudCells.length < count) {
      const cell = document.createElement('div');
      cell.className = 'slot';
      const top = document.createElement('div');
      top.className = 'slot-top';
      const key = document.createElement('span');
      key.className = 'slot-key';
      const badge = document.createElement('span');
      badge.className = 'slot-badge';
      top.append(key, badge);
      const iconWrap = document.createElement('div');
      iconWrap.className = 'slot-icon';
      const picture = makePicture(iconWrap);
      const name = document.createElement('div');
      name.className = 'slot-name';
      cell.append(top, iconWrap, name);
      hudHotbar.append(cell);
      hudCells.push({ cell, key, badge, picture, name });
    }
    for (let i = 0; i < hudCells.length; i++) {
      const ui = hudCells[i];
      if (ui) ui.cell.hidden = i >= count;
    }
  };
  let lastHotbarJson = '';

  root.append(style, panel, controls, reticle, prompt, saveSign, hudHotbar);

  const shown = new Set<string>();
  const cursorFollow = createCursorFollower(context.ui);
  const follow = (): void => {
    cursorFollow.sync(shown.size > 0);
  };
  const opened = (name: string) => (isOpen: boolean): void => {
    if (isOpen) shown.add(name);
    else shown.delete(name);
  };

  const filling = mountHotbar(root, {
    ask: (data) => context.intents?.claim(HOTBAR_INTENT, { kind: 'product-payload', contract: HOTBAR_CONTRACT, data: { ...data } }),
    opened: opened('filling'),
  });
  const pack = mountPack(root, {
    ask: (data) => context.intents?.claim(PACK_INTENT, { kind: 'product-payload', contract: PACK_CONTRACT, data: { ...data } }),
    opened: opened('pack'),
    onto: filling,
  });
  const restoreFocus = (): void => {
    if (context.ui.interactionMode() === 'gameplay' && context.ui.active())
      context.ui.focusGameplay();
  };

  const reliefMap = mountReliefMap(root, {
    ask: (data) => {
      context.intents?.claim(RELIEF_MAP_INTENT, { kind: 'product-payload', contract: RELIEF_MAP_CONTRACT, data: { ...data } });
      restoreFocus();
    },
    opened: opened('map'),
  });
  const travel = mountTravel(root, {
    ask: (data) => {
      context.intents?.claim(TRAVEL_INTENT, { kind: 'product-payload', contract: TRAVEL_CONTRACT, data: { ...data } });
      restoreFocus();
    },
    opened: opened('travel'),
  });

  const folio = mountFolio(root, {
    ask: data => context.intents?.claim(SPELL_INTENT, { kind: 'product-payload', contract: SPELL_CONTRACT, data: { ...data } }),
    opened: opened('spells'),
  });

  // Mounted before the options menu so Escape steps back through open overlays first.
  const escapeLayers: EscapeLayer[] = [];
  const escape = mountEscape(root, {
    layers: escapeLayers,
    paused: () => menu.isOpen(),
    ui: context.ui,
    input: context.input,
  });

  const menu = addOptionsMenu(root, { context });

  const setConsoleFocus = (active: boolean): void => {
    context.intents?.claim(CONSOLE_FOCUS_INTENT, {
      kind: 'product-payload',
      contract: CONSOLE_FOCUS_CONTRACT,
      data: { active },
    });
  };

  const devMenu: DeveloperMenu = mountDeveloperMenu(root, {
    mountShell: mountDeveloperShell,
    mountConsole: mountLiveDebugPanel,
    link: linkHere(createLiveDebugHttpTransport()),
    panels: [
      { kind: 'metrics', title: 'Renderer' },
      { kind: 'scene', title: 'Scene' },
    ],
    focusGame: (clicked: boolean) => {
      setConsoleFocus(false);
      if (menu.isOpen()) return;
      context.ui.setCursorMode(shown.size > 0 ? 'unlocked' : 'pointer-lock');
      context.ui.setInteractionMode('gameplay');
      if (!clicked && context.ui.active()) context.ui.focusGameplay();
    },
    leaveGame: () => {
      setConsoleFocus(true);
      context.ui.setInteractionMode('interface');
    },
  });

  escapeLayers.push(
    { back: () => devMenu.hasKeys() && devMenu.close() },
    { back: () => devMenu.close() },
    filling,
    pack,
  );

  const onKeyDown = (event: KeyboardEvent): void => {
    if (event.repeat) return;
    if (event.code === DEVELOPER_KEY && !menu.isOpen()) {
      event.preventDefault();
      event.stopPropagation();
      void devMenu.toggle();
    }
  };
  document.addEventListener('keydown', onKeyDown, true);

  const incarnationGate = createIncarnationGate();
  const packRedraw = createKeptRedrawGate<PackFacts, 'sides'>('sides');
  const fillingRedraw = createKeptRedrawGate<HotbarFacts, 'lies'>('lies');
  const stop = context.projection?.subscribe((envelope) => {
    // A same-incarnation control fence (desktop-shell pointer-lock handoff,
    // pause, or resume) publishes null right before replaying the latest
    // projection. Ignore that transient null so open overlays keep their
    // KeptPart cache and cursor mode; reset only when a new runtime instance
    // or generation starts.
    if (envelope === null) return;
    if (envelope.stream !== 'chaos') return;
    if (incarnationGate.observe(envelope.runtime) === 'reset') {
      pack.show(null);
      filling.show(null);
      reliefMap.show(null);
      travel.show(null);
      folio.show(null);
      hudHotbar.hidden = true;
      lastHotbarJson = '';
      packRedraw.reset();
      fillingRedraw.reset();
    }
    const facts = envelope.value as unknown as Facts;
    notice.show(facts.worlds);
    const isParty = facts.mode === 'party';
    const isMap = facts.mode === 'map' || facts.reliefMap != null;
    const isSpells = facts.mode === 'spells';
    const isTravel = facts.mode === 'travel' || facts.travel != null;
    const isOpen = facts.open === true;

    packRedraw.apply(facts.pack ?? null, () => pack.element.hidden, (value) => pack.show(value));
    fillingRedraw.apply(facts.filling ?? null, () => filling.element.hidden, (value) => filling.show(value));
    reliefMap.show(facts.reliefMap ?? null);
    travel.show(facts.travel ?? null);
    folio.show(facts.spells ?? null);
    follow();

    panel.hidden = isParty || isMap || isTravel || isSpells || isOpen;
    reticle.hidden = isParty || isMap || isTravel || isSpells || cursorFollow.isFree() || isOpen;
    prompt.hidden = isOpen || isMap || isTravel || isSpells;
    controls.hidden = isOpen || isMap || isTravel || isSpells;
    time.textContent = facts.time;
    place.textContent = facts.place;
    convoy.textContent = facts.convoy;
    last.textContent = facts.notice;
    prompt.textContent = facts.prompt;
    const savingText = facts.saving ?? '';
    saveSign.textContent = savingText;
    saveSign.hidden = savingText.length === 0;
    controls.textContent = facts.controls ?? '';

    const slots = facts.hotbar ?? [];
    hudHotbar.hidden = isParty || isMap || isTravel || isSpells || isOpen || facts.filling != null || slots.length === 0;
    if (!hudHotbar.hidden) {
      const spell = facts.spellShortcut;
      shortcut.hidden = !spell;
      if (spell && (shortcut.dataset.id !== spell.id || shortcut.dataset.key !== spell.key)) {
        shortcut.dataset.id = spell.id;
        shortcut.dataset.key = spell.key;
        shortcut.innerHTML = glyph(spell.id);
        const key = document.createElement('kbd');
        key.textContent = spell.key;
        shortcut.append(key, spell.id.charAt(0).toUpperCase() + spell.id.slice(1));
      }
      const json = JSON.stringify(slots);
      if (json !== lastHotbarJson) {
        lastHotbarJson = json;
        ensureHudCells(slots.length);
        hudHotbar.classList.toggle('spells', slots.length === 4);
        for (let i = 0; i < slots.length; i++) {
          const slot = slots[i];
          const ui = hudCells[i];
          if (!slot || !ui) continue;
          ui.cell.classList.toggle('empty', slot.empty);
          ui.cell.classList.toggle('chosen', slot.chosen);
          ui.cell.classList.toggle('cannot', !slot.empty && slot.whyNot !== '');
          if (slot.whyNot !== '') ui.cell.title = slot.whyNot;
          else ui.cell.removeAttribute('title');
          ui.key.textContent = slot.key;
          ui.badge.textContent = slot.badge;
          ui.picture.show(slot.empty ? '' : (slot.picture ?? ''));
          ui.name.textContent = slot.empty ? '—' : slot.text;
        }
      }
    }
  });

  return {
    dispose() {
      setConsoleFocus(false);
      stop?.();
      document.removeEventListener('keydown', onKeyDown, true);
      escape.dispose();
      pack.dispose();
      filling.dispose();
      reliefMap.dispose();
      travel.dispose();
      folio.dispose();
      devMenu.dispose();
      menu.dispose();
      style.remove();
      panel.remove();
      controls.remove();
      reticle.remove();
      prompt.remove();
      saveSign.remove();
      hudHotbar.remove();
      plates.remove();
    },
  };
};
