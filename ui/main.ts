import { addOptionsMenu } from '@rusty-engine/options-menu';
import type { RustyApplicationUiMount } from '@rusty-engine/product-ui';
import { worldsNotice, type WorldsNoticeFacts } from './worlds/worlds-notice.js';

interface Facts { readonly worlds: WorldsNoticeFacts; readonly time: string }

export const mountProductUi: RustyApplicationUiMount = (root, context) => {
  const document = root.ownerDocument;
  const panel = document.createElement('div');
  panel.style.cssText = 'position:fixed;top:24px;left:28px;pointer-events:none;color:#f2eee4;font:16px system-ui;text-shadow:0 1px 3px #000';
  const notice = worldsNotice(document);
  const time = document.createElement('p');
  panel.append(notice.element, time);
  root.append(panel);
  const menu = addOptionsMenu(root, { context });
  const stop = context.projection?.subscribe((envelope) => {
    if (envelope?.stream !== 'chaos') return;
    const facts = envelope.value as unknown as Facts;
    notice.show(facts.worlds);
    time.textContent = facts.time;
  });
  return { dispose() { stop?.(); menu.dispose(); panel.remove(); } };
};
