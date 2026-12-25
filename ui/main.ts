import { addOptionsMenu } from '@rusty-engine/options-menu';
import type { RustyApplicationUiMount } from '@rusty-engine/product-ui';
import { worldsNotice, type WorldsNoticeFacts } from './worlds/worlds-notice.js';

interface Facts {
  readonly worlds: WorldsNoticeFacts;
  readonly mode?: string;
  readonly time: string;
  readonly place: string;
  readonly convoy: string;
  readonly notice: string;
  readonly prompt: string;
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
  reticle.style.cssText = 'position:fixed;top:50%;left:50%;width:6px;height:6px;margin:-3px 0 0 -3px;border-radius:50%;background:rgba(242,238,228,0.8);box-shadow:0 0 3px #000;pointer-events:none';

  const prompt = document.createElement('div');
  prompt.style.cssText = 'position:fixed;top:calc(50% + 18px);left:50%;transform:translateX(-50%);pointer-events:none;color:#fff8e7;font:15px system-ui;text-shadow:0 1px 4px #000;white-space:nowrap';

  root.append(panel, controls, reticle, prompt);
  const menu = addOptionsMenu(root, { context });
  const stop = context.projection?.subscribe((envelope) => {
    if (envelope?.stream !== 'chaos') return;
    const facts = envelope.value as unknown as Facts;
    notice.show(facts.worlds);
    time.textContent = facts.time;
    place.textContent = facts.place;
    convoy.textContent = facts.convoy;
    last.textContent = facts.notice;
    prompt.textContent = facts.prompt;
    controls.textContent = facts.controls ?? '';
  });

  return {
    dispose() {
      stop?.();
      menu.dispose();
      panel.remove();
      controls.remove();
      reticle.remove();
      prompt.remove();
    },
  };
};
