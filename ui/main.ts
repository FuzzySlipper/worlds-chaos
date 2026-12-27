import {
  createLiveDebugHttpTransport,
  mountDeveloperShell,
  mountLiveDebugPanel,
} from '@rusty-engine/live-debug';
import { addOptionsMenu } from '@rusty-engine/options-menu';
import type { RustyApplicationUiMount } from '@rusty-engine/product-ui';
import { linkHere } from './worlds/words-line.js';
import { mountDeveloperMenu, type DeveloperMenu } from './worlds/worlds-developer.js';
import { worldsNotice, type WorldsNoticeFacts } from './worlds/worlds-notice.js';

const DEVELOPER_KEY = 'Backquote';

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
}

export const mountProductUi: RustyApplicationUiMount = (root, context) => {
  const document = root.ownerDocument;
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
  controls.style.cssText = 'position:fixed;bottom:18px;left:28px;pointer-events:none;color:rgba(242,238,228,0.82);font:13px/1.35 system-ui;text-shadow:0 1px 3px #000';

  const reticle = document.createElement('div');
  reticle.style.cssText = 'position:fixed;top:50%;left:50%;width:6px;height:6px;margin:-4.5px 0 0 -4.5px;border-radius:50%;background:rgba(255,253,245,0.96);border:1.5px solid rgba(10,12,16,0.92);box-shadow:0 0 3px rgba(0,0,0,0.8);pointer-events:none';

  const prompt = document.createElement('div');
  prompt.style.cssText = 'position:fixed;top:calc(50% + 18px);left:50%;transform:translateX(-50%);pointer-events:none;color:#fff8e7;font:15px system-ui;text-shadow:0 1px 4px #000;white-space:nowrap';

  const saveSign = document.createElement('div');
  saveSign.setAttribute('role', 'status');
  saveSign.hidden = true;
  saveSign.style.cssText = 'position:fixed;top:24px;right:28px;max-width:440px;padding:6px 12px;border-radius:4px;background:rgba(16,22,28,0.82);border:1px solid rgba(216,166,87,0.65);color:#f5d996;font:13px/1.35 system-ui;pointer-events:none;text-shadow:0 1px 2px #000;z-index:10';

  root.append(panel, controls, reticle, prompt, saveSign);
  const menu = addOptionsMenu(root, { context });

  const devMenu: DeveloperMenu = mountDeveloperMenu(root, {
    mountShell: mountDeveloperShell,
    mountConsole: mountLiveDebugPanel,
    link: linkHere(createLiveDebugHttpTransport()),
    panels: [
      { kind: 'metrics', title: 'Renderer' },
      { kind: 'scene', title: 'Scene' },
    ],
    focusGame: (clicked: boolean) => {
      if (menu.isOpen()) return;
      context.ui.setCursorMode('pointer-lock');
      context.ui.setInteractionMode('gameplay');
      if (!clicked && context.ui.active()) context.ui.focusGameplay();
    },
    leaveGame: () => {
      context.ui.setInteractionMode('interface');
      context.ui.setCursorMode('unlocked');
    },
  });

  const onKeyDown = (event: KeyboardEvent): void => {
    if (event.repeat) return;
    if (event.code === DEVELOPER_KEY && !menu.isOpen()) {
      event.preventDefault();
      event.stopPropagation();
      void devMenu.toggle();
    }
  };
  document.addEventListener('keydown', onKeyDown, true);

  const stop = context.projection?.subscribe((envelope) => {
    if (envelope?.stream !== 'chaos') return;
    const facts = envelope.value as unknown as Facts;
    notice.show(facts.worlds);
    panel.hidden = reticle.hidden = facts.mode === 'party';
    time.textContent = facts.time;
    place.textContent = facts.place;
    convoy.textContent = facts.convoy;
    last.textContent = facts.notice;
    prompt.textContent = facts.prompt;
    const savingText = facts.saving ?? '';
    saveSign.textContent = savingText;
    saveSign.hidden = savingText.length === 0;
    controls.textContent = facts.controls ?? '';
  });

  return {
    dispose() {
      stop?.();
      document.removeEventListener('keydown', onKeyDown, true);
      devMenu.dispose();
      menu.dispose();
      panel.remove();
      controls.remove();
      reticle.remove();
      prompt.remove();
      saveSign.remove();
    },
  };
};
