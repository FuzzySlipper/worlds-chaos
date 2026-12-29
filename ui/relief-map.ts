export const RELIEF_MAP_INTENT = 'chaos.map';
export const RELIEF_MAP_CONTRACT = 'chaos.map.v1';

export interface ReliefMapLabelFacts {
  readonly id: string;
  readonly name: string;
  readonly kind: string;
  readonly x: number;
  readonly y: number;
  readonly priority: boolean;
  readonly picked: boolean;
}

export interface ReliefMapPickedFacts {
  readonly id: string | null;
  readonly name: string;
  readonly kind: string;
  readonly detail: string;
  readonly worldX: number;
  readonly worldY: number;
  readonly worldZ: number;
  readonly mapX: number;
  readonly mapY: number;
  readonly mapZ: number;
  readonly distance: string;
  readonly wind: string;
  readonly way: string;
}

export interface ReliefMapReportFacts {
  readonly source: string;
  readonly observedAt: string;
  readonly learnedAt: string;
  readonly summary: string;
}

export interface ReliefMapMoverFacts {
  readonly id: string;
  readonly name: string;
  readonly kind: string;
  readonly summary: string;
}

export interface ReliefMapFacts {
  readonly title: string;
  readonly clock: string;
  readonly scale: string;
  readonly spanMetres: number;
  readonly yawDegrees: number;
  readonly pitchDegrees: number;
  readonly focusX: number;
  readonly focusZ: number;
  readonly travellerX: number;
  readonly travellerZ: number;
  readonly travellerScreen: { readonly x: number; readonly y: number } | null;
  readonly weather: string;
  readonly status: string;
  readonly picked: ReliefMapPickedFacts | null;
  readonly labels: readonly ReliefMapLabelFacts[];
  readonly reports: readonly ReliefMapReportFacts[];
  readonly movers: readonly ReliefMapMoverFacts[];
  readonly controls: string;
}

export interface ReliefMapRequest {
  readonly act: 'close' | 'back' | 'recenter' | 'zoom' | 'preset' | 'pick' | 'clear';
  readonly id?: string;
  readonly steps?: number;
  readonly focus?: boolean;
}

export interface MountedReliefMap {
  readonly element: HTMLElement;
  isOpen(): boolean;
  show(facts: ReliefMapFacts | null): void;
  dispose(): void;
}

const STYLE = `
  .chaos-relief-map {
    position: fixed;
    inset: 0;
    pointer-events: none;
    color: #efe5cf;
    font: 13px/1.38 Georgia, 'Times New Roman', serif;
    user-select: none;
    z-index: 6;
  }
  .chaos-relief-map[hidden] { display: none !important; }

  .chaos-relief-map .cartouche {
    position: fixed;
    top: 18px;
    left: 22px;
    right: 22px;
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 14px;
    pointer-events: none;
  }
  .chaos-relief-map .plate,
  .chaos-relief-map .toolbar,
  .chaos-relief-map .picked-card,
  .chaos-relief-map .intel-card,
  .chaos-relief-map .legend {
    pointer-events: auto;
    background: rgb(22 25 28 / 0.88);
    border: 1.5px solid rgb(196 158 84 / 0.68);
    border-radius: 5px;
    box-shadow: 0 6px 22px rgb(0 0 0 / 0.52), inset 0 0 0 1px rgb(244 226 184 / 0.12);
  }

  .chaos-relief-map .plate {
    display: flex;
    align-items: center;
    gap: 14px;
    padding: 8px 14px;
  }
  .chaos-relief-map .compass-wrap {
    width: 38px;
    height: 38px;
    flex: none;
    display: flex;
    align-items: center;
    justify-content: center;
    border-radius: 50%;
    border: 1px solid rgb(206 168 92 / 0.62);
    background: rgb(14 17 20 / 0.85);
  }
  .chaos-relief-map .compass-svg {
    width: 32px;
    height: 32px;
    transition: transform 0.08s linear;
  }
  .chaos-relief-map .title-group h2 {
    margin: 0;
    font-size: 16px;
    letter-spacing: 0.05em;
    text-transform: uppercase;
    color: #f3dcab;
  }
  .chaos-relief-map .subtitle {
    margin: 2px 0 0;
    font: 12px/1.3 system-ui, sans-serif;
    color: #c2bab0;
  }

  .chaos-relief-map .toolbar {
    display: flex;
    align-items: center;
    gap: 6px;
    padding: 6px 8px;
    font-family: system-ui, sans-serif;
  }
  .chaos-relief-map .btn {
    padding: 5px 10px;
    background: rgb(38 44 50 / 0.92);
    border: 1px solid rgb(164 136 82 / 0.55);
    border-radius: 4px;
    color: #f2e8d4;
    font-size: 12px;
    font-weight: 600;
    cursor: pointer;
    white-space: nowrap;
  }
  .chaos-relief-map .btn:hover {
    background: rgb(58 64 70 / 0.96);
    border-color: #e2be72;
  }
  .chaos-relief-map .btn.close {
    background: rgb(88 40 34 / 0.9);
    border-color: rgb(206 116 98 / 0.7);
  }

  .chaos-relief-map .labels {
    position: fixed;
    inset: 0;
    overflow: hidden;
    pointer-events: none;
  }
  .chaos-relief-map .map-label {
    position: absolute;
    transform: translate(-50%, -100%);
    pointer-events: auto;
    padding: 2px 7px;
    border-radius: 3px;
    background: rgb(20 22 24 / 0.82);
    border: 1px solid rgb(188 156 96 / 0.55);
    color: #f4ebd6;
    font: 600 11.5px/1.25 Georgia, serif;
    letter-spacing: 0.03em;
    text-shadow: 0 1px 2px #000;
    white-space: nowrap;
    cursor: pointer;
  }
  .chaos-relief-map .map-label:hover {
    border-color: #f3d285;
    background: rgb(42 36 28 / 0.94);
  }
  .chaos-relief-map .map-label.priority {
    font-size: 12.5px;
    padding: 2.5px 8px;
    border-color: rgb(218 178 96 / 0.85);
    color: #fae7be;
  }
  .chaos-relief-map .map-label.bridge {
    font: 600 10.5px/1.2 system-ui, sans-serif;
    border-color: rgb(138 176 196 / 0.65);
    color: #d6eaf5;
  }
  .chaos-relief-map .map-label.picked {
    background: rgb(118 36 28 / 0.92);
    border-color: #f4c675;
    color: #fff5df;
  }
  .chaos-relief-map .traveller-tag {
    position: absolute;
    transform: translate(-50%, 6px);
    pointer-events: auto;
    padding: 1.5px 6px;
    border-radius: 999px;
    background: rgb(146 38 28 / 0.94);
    border: 1px solid #f0cb78;
    color: #fff6df;
    font: 700 10px/1.2 system-ui, sans-serif;
    letter-spacing: 0.08em;
    text-transform: uppercase;
    box-shadow: 0 2px 8px rgb(0 0 0 / 0.55);
    cursor: pointer;
    z-index: 2;
  }

  .chaos-relief-map .intel-card {
    position: fixed;
    top: 86px;
    right: 22px;
    width: 280px;
    padding: 10px 12px;
    font-family: system-ui, sans-serif;
  }
  .chaos-relief-map .card-head {
    margin: 0 0 6px;
    font: 700 11px/1.2 Georgia, serif;
    letter-spacing: 0.08em;
    text-transform: uppercase;
    color: #d8b56d;
    border-bottom: 1px solid rgb(196 158 84 / 0.3);
    padding-bottom: 4px;
  }
  .chaos-relief-map .intel-line {
    margin: 3px 0;
    font-size: 12px;
    color: #dfd8cb;
  }
  .chaos-relief-map .intel-muted {
    margin: 4px 0 0;
    font-size: 11.5px;
    color: #9ba3ab;
  }
  .chaos-relief-map .report-item {
    margin: 5px 0 0;
    padding: 4px 6px;
    border-left: 2px solid #c9a156;
    background: rgb(32 36 40 / 0.65);
    font-size: 11.5px;
    color: #e9dec8;
  }
  .chaos-relief-map .report-meta {
    display: block;
    font-size: 10.5px;
    color: #b7ad9a;
  }

  .chaos-relief-map .picked-card {
    position: fixed;
    bottom: 52px;
    left: 22px;
    width: min(360px, 44vw);
    padding: 11px 14px;
    font-family: system-ui, sans-serif;
  }
  .chaos-relief-map .picked-card[hidden] { display: none; }
  .chaos-relief-map .picked-top {
    display: flex;
    align-items: baseline;
    justify-content: space-between;
    gap: 8px;
  }
  .chaos-relief-map .picked-name {
    margin: 0;
    font: 700 15px/1.25 Georgia, serif;
    color: #fae4b4;
  }
  .chaos-relief-map .picked-kind {
    padding: 1px 6px;
    border-radius: 3px;
    background: rgb(154 54 40 / 0.42);
    border: 1px solid rgb(214 114 94 / 0.55);
    color: #f6d4c4;
    font-size: 10.5px;
    text-transform: uppercase;
    letter-spacing: 0.05em;
  }
  .chaos-relief-map .picked-detail {
    margin: 5px 0 0;
    font-size: 12.5px;
    color: #e6dfd2;
  }
  .chaos-relief-map .picked-metrics {
    margin: 6px 0 0;
    font-size: 11.5px;
    color: #c2beb4;
    font-variant-numeric: tabular-nums;
  }
  .chaos-relief-map .picked-foot {
    margin-top: 8px;
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 8px;
    padding-top: 6px;
    border-top: 1px solid rgb(196 158 84 / 0.25);
    font-size: 11px;
    color: #a7b0b8;
  }

  .chaos-relief-map .legend {
    position: fixed;
    left: 50%;
    bottom: 14px;
    transform: translateX(-50%);
    padding: 5px 12px;
    font: 11.5px/1.3 system-ui, sans-serif;
    color: #d6cfc2;
    white-space: nowrap;
    pointer-events: none;
  }
`;

const SVG_NS = 'http://www.w3.org/2000/svg';

export function mountReliefMap(
  root: HTMLElement,
  options: {
    readonly ask: (request: ReliefMapRequest) => void;
    readonly opened: (open: boolean) => void;
  },
): MountedReliefMap {
  const doc = root.ownerDocument;
  const style = doc.createElement('style');
  style.textContent = STYLE;

  const container = doc.createElement('div');
  container.className = 'chaos-relief-map';
  container.setAttribute('role', 'dialog');
  container.setAttribute('aria-label', 'Valley Relief Map');
  container.hidden = true;

  // Projected map labels layer (behind HUD bars so controls remain clear).
  const labelsLayer = doc.createElement('div');
  labelsLayer.className = 'labels';
  const travellerTag = doc.createElement('button');
  travellerTag.type = 'button';
  travellerTag.className = 'traveller-tag';
  travellerTag.textContent = '★ You';
  travellerTag.hidden = true;
  travellerTag.addEventListener('click', (e) => {
    e.stopPropagation();
    options.ask({ act: 'recenter' });
  });
  container.append(labelsLayer, travellerTag);

  // Top cartouche & toolbar.
  const cartouche = doc.createElement('div');
  cartouche.className = 'cartouche';
  const plate = doc.createElement('div');
  plate.className = 'plate';
  plate.setAttribute('data-rusty-ui-interactive', '');

  const compassWrap = doc.createElement('div');
  compassWrap.className = 'compass-wrap';
  const compassSvg = doc.createElementNS(SVG_NS, 'svg');
  compassSvg.setAttribute('class', 'compass-svg');
  compassSvg.setAttribute('viewBox', '-16 -16 32 32');
  const ring = doc.createElementNS(SVG_NS, 'circle');
  ring.setAttribute('r', '13');
  ring.setAttribute('fill', 'none');
  ring.setAttribute('stroke', '#b99550');
  ring.setAttribute('stroke-width', '1');
  const northNeedle = doc.createElementNS(SVG_NS, 'polygon');
  northNeedle.setAttribute('points', '0,-12 3.2,0 0,-2 -3.2,0');
  northNeedle.setAttribute('fill', '#d9543e');
  const southNeedle = doc.createElementNS(SVG_NS, 'polygon');
  southNeedle.setAttribute('points', '0,12 2.8,0 0,2 -2.8,0');
  southNeedle.setAttribute('fill', '#cfc3a7');
  const northText = doc.createElementNS(SVG_NS, 'text');
  northText.setAttribute('x', '0');
  northText.setAttribute('y', '-4.5');
  northText.setAttribute('text-anchor', 'middle');
  northText.setAttribute('fill', '#fae4b4');
  northText.setAttribute('font-size', '7');
  northText.setAttribute('font-weight', '700');
  northText.textContent = 'N';
  compassSvg.append(ring, southNeedle, northNeedle, northText);
  compassWrap.append(compassSvg);

  const titleGroup = doc.createElement('div');
  titleGroup.className = 'title-group';
  const titleEl = doc.createElement('h2');
  const subtitleEl = doc.createElement('p');
  subtitleEl.className = 'subtitle';
  titleGroup.append(titleEl, subtitleEl);
  plate.append(compassWrap, titleGroup);

  const toolbar = doc.createElement('div');
  toolbar.className = 'toolbar';
  toolbar.setAttribute('data-rusty-ui-interactive', '');
  const mkBtn = (label: string, extraClass: string, req: ReliefMapRequest): HTMLButtonElement => {
    const b = doc.createElement('button');
    b.type = 'button';
    b.className = `btn ${extraClass}`.trim();
    b.textContent = label;
    b.addEventListener('click', (e) => {
      e.stopPropagation();
      options.ask(req);
    });
    return b;
  };
  toolbar.append(
    mkBtn('Country', '', { act: 'preset', id: 'country' }),
    mkBtn('Approach', '', { act: 'preset', id: 'approach' }),
    mkBtn('Recenter [C]', '', { act: 'recenter' }),
    mkBtn('−', '', { act: 'zoom', steps: -1 }),
    mkBtn('+', '', { act: 'zoom', steps: 1 }),
    mkBtn('Fold Map [M]', 'close', { act: 'close' }),
  );
  cartouche.append(plate, toolbar);
  container.append(cartouche);

  // Top-right player-only dispatches & weather slate.
  const intelCard = doc.createElement('div');
  intelCard.className = 'intel-card';
  intelCard.setAttribute('data-rusty-ui-interactive', '');
  const intelHead = doc.createElement('h3');
  intelHead.className = 'card-head';
  intelHead.textContent = 'Survey & Dispatches';
  const weatherEl = doc.createElement('p');
  weatherEl.className = 'intel-line';
  const statusEl = doc.createElement('p');
  statusEl.className = 'intel-muted';
  const moversWrap = doc.createElement('div');
  const reportsWrap = doc.createElement('div');
  intelCard.append(intelHead, weatherEl, moversWrap, reportsWrap, statusEl);
  container.append(intelCard);

  // Bottom-left picked destination / waypoint inspector.
  const pickedCard = doc.createElement('div');
  pickedCard.className = 'picked-card';
  pickedCard.setAttribute('data-rusty-ui-interactive', '');
  pickedCard.hidden = true;
  const pickedTop = doc.createElement('div');
  pickedTop.className = 'picked-top';
  const pickedName = doc.createElement('h3');
  pickedName.className = 'picked-name';
  const pickedKind = doc.createElement('span');
  pickedKind.className = 'picked-kind';
  pickedTop.append(pickedName, pickedKind);
  const pickedDetail = doc.createElement('p');
  pickedDetail.className = 'picked-detail';
  const pickedMetrics = doc.createElement('p');
  pickedMetrics.className = 'picked-metrics';
  const pickedFoot = doc.createElement('div');
  pickedFoot.className = 'picked-foot';
  const pickedNote = doc.createElement('span');
  pickedNote.textContent = 'Surveyed waypoint · no travel started';
  const clearBtn = mkBtn('Clear pin', '', { act: 'clear' });
  pickedFoot.append(pickedNote, clearBtn);
  pickedCard.append(pickedTop, pickedDetail, pickedMetrics, pickedFoot);
  container.append(pickedCard);

  // Bottom controls legend.
  const legend = doc.createElement('div');
  legend.className = 'legend';
  container.append(legend);

  root.append(style, container);

  let open = false;
  let lastLabelsJson = '';
  let lastReportsJson = '';

  // Escape closes the picked pin or relief map before reaching the options menu.
  const onKeyDown = (event: KeyboardEvent): void => {
    if (!open || event.repeat) return;
    if (event.code === 'Escape') {
      event.preventDefault();
      event.stopPropagation();
      options.ask({ act: 'back' });
    }
  };
  doc.addEventListener('keydown', onKeyDown, true);

  const renderLabels = (labels: readonly ReliefMapLabelFacts[]): void => {
    const sig = JSON.stringify(labels);
    if (sig === lastLabelsJson) return;
    lastLabelsJson = sig;
    labelsLayer.replaceChildren();

    // Draw priority/picked labels first, skipping any that collide tightly in screen space.
    const sorted = [...labels].sort((a, b) => {
      if (a.picked !== b.picked) return a.picked ? -1 : 1;
      if (a.priority !== b.priority) return a.priority ? -1 : 1;
      return a.name.localeCompare(b.name);
    });
    const placed: { x: number; y: number }[] = [];
    for (const label of sorted) {
      // Normalized bottom-left (0..1, 0..1) -> CSS top-left percentage.
      const sx = label.x * 100;
      const sy = (1 - label.y) * 100;
      if (sy < 11 || sy > 90 || sx < 4 || sx > 96) continue;
      if (!label.picked && placed.some((p) => Math.abs(p.x - sx) < 7.5 && Math.abs(p.y - sy) < 3.4))
        continue;
      placed.push({ x: sx, y: sy });

      const el = doc.createElement('button');
      el.type = 'button';
      el.className = `map-label${label.priority ? ' priority' : ''}${label.kind === 'bridge' ? ' bridge' : ''}${label.picked ? ' picked' : ''}`;
      el.style.left = `${sx.toFixed(2)}%`;
      el.style.top = `${sy.toFixed(2)}%`;
      el.textContent = label.name;
      el.addEventListener('click', (e) => {
        e.stopPropagation();
        options.ask({ act: 'pick', id: label.id, focus: false });
      });
      labelsLayer.append(el);
    }
  };

  return {
    element: container,
    isOpen: () => open,
    show(facts: ReliefMapFacts | null): void {
      const nextOpen = facts !== null;
      if (open !== nextOpen) {
        open = nextOpen;
        container.hidden = !open;
        options.opened(open);
        if (!open) {
          lastLabelsJson = '';
          lastReportsJson = '';
          labelsLayer.replaceChildren();
        }
      }
      if (!facts) return;

      titleEl.textContent = facts.title;
      subtitleEl.textContent = `${facts.clock} · ${facts.scale} (~${facts.spanMetres} m across) · Focus (${facts.focusX.toFixed(0)}, ${facts.focusZ.toFixed(0)})`;
      compassSvg.style.transform = `rotate(${(-facts.yawDegrees).toFixed(1)}deg)`;
      weatherEl.textContent = `Local weather: ${facts.weather} · Standing (${facts.travellerX.toFixed(0)}, ${facts.travellerZ.toFixed(0)})`;
      statusEl.textContent = facts.status;
      legend.textContent = facts.controls;

      const reportsSig = JSON.stringify({ reports: facts.reports, movers: facts.movers });
      if (reportsSig !== lastReportsJson) {
        lastReportsJson = reportsSig;
        moversWrap.replaceChildren();
        for (const m of facts.movers) {
          const item = doc.createElement('p');
          item.className = 'intel-line';
          item.textContent = `In sight: ${m.summary}`;
          moversWrap.append(item);
        }
        reportsWrap.replaceChildren();
        if (facts.reports.length === 0) {
          const empty = doc.createElement('p');
          empty.className = 'intel-muted';
          empty.textContent = 'No dated dispatches received.';
          reportsWrap.append(empty);
        } else {
          for (const rep of facts.reports.slice(0, 3)) {
            const box = doc.createElement('div');
            box.className = 'report-item';
            const meta = doc.createElement('span');
            meta.className = 'report-meta';
            meta.textContent = `${rep.source} · observed ${rep.observedAt}`;
            box.append(meta, doc.createTextNode(rep.summary));
            reportsWrap.append(box);
          }
        }
      }

      if (facts.picked) {
        const p = facts.picked;
        pickedCard.hidden = false;
        pickedName.textContent = p.name;
        pickedKind.textContent = p.kind;
        pickedDetail.textContent = p.detail;
        pickedMetrics.textContent =
          `${p.distance} (${p.wind}) · Elev ${p.worldY.toFixed(1)} m · World (${p.worldX.toFixed(1)}, ${p.worldZ.toFixed(1)})`;
      } else {
        pickedCard.hidden = true;
      }

      if (facts.travellerScreen) {
        const tx = facts.travellerScreen.x * 100;
        const ty = (1 - facts.travellerScreen.y) * 100;
        const visible = tx >= 3 && tx <= 97 && ty >= 10 && ty <= 92;
        travellerTag.hidden = !visible;
        if (visible) {
          travellerTag.style.left = `${tx.toFixed(2)}%`;
          travellerTag.style.top = `${ty.toFixed(2)}%`;
        }
      } else {
        travellerTag.hidden = true;
      }

      renderLabels(facts.labels);
    },
    dispose(): void {
      doc.removeEventListener('keydown', onKeyDown, true);
      if (open) {
        open = false;
        options.opened(false);
      }
      style.remove();
      container.remove();
    },
  };
}
