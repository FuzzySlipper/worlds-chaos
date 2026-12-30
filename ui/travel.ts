export const TRAVEL_INTENT = 'chaos.travel';
export const TRAVEL_CONTRACT = 'chaos.travel.v1';

export interface TravelFacts {
  readonly route: string;
  readonly roadName?: string;
  readonly origin: string;
  readonly destination: string;
  readonly direction: 'forward' | 'backward';
  readonly phase: string;
  readonly phaseLabel: string;
  readonly clock: string;
  readonly clockNow: number;
  readonly clockPace: number;
  readonly weather: string;
  readonly place: string;
  readonly bank: string;
  readonly convoy: string;
  readonly packGrain: number;
  readonly facingYaw: number;
  readonly metres: number;
  readonly targetMetres: number;
  readonly length: number;
  readonly fraction: number;
  readonly targetFraction: number;
  readonly elapsedSeconds: number;
  readonly elapsedDistance: number;
  readonly remainingMetres: number;
  readonly expectedRemaining: number;
  readonly distanceText: string;
  readonly elapsedText: string;
  readonly remainingText: string;
  readonly playback: number;
  readonly speedText: string;
  readonly canResume: boolean;
  readonly canHalt: boolean;
  readonly canWait: boolean;
  readonly canReverse: boolean;
  readonly canStepDown: boolean;
  readonly arrived: boolean;
  readonly blocked: boolean;
  readonly steppingDown: boolean;
  readonly hasMeetingOffer?: boolean;
  readonly meetingPrompt?: string | null;
  readonly canMeet?: boolean;
  readonly canPass?: boolean;
  readonly status: string;
  readonly isGrainRoadOnly?: boolean;
  readonly legIndex?: number;
  readonly legCount?: number;
  readonly controls: string;
}

export interface TravelRequest {
  readonly act: 'halt' | 'resume' | 'wait' | 'reverse' | 'speed' | 'meet' | 'pass' | 'step-down' | 'map';
  readonly seconds?: number;
  readonly playback?: number;
}

export interface MountedTravel {
  readonly element: HTMLElement;
  isOpen(): boolean;
  show(facts: TravelFacts | null): void;
  dispose(): void;
}

const STYLE = `
  .chaos-travel {
    position: fixed;
    inset: 0;
    display: flex;
    flex-direction: column;
    align-items: center;
    justify-content: flex-end;
    padding: 28px 24px 36px;
    box-sizing: border-box;
    pointer-events: none;
    color: #efe5cf;
    font: 13.5px/1.4 Georgia, 'Times New Roman', serif;
    user-select: none;
    z-index: 7;
  }
  .chaos-travel[hidden] { display: none !important; }

  .chaos-travel .card {
    pointer-events: auto;
    width: min(820px, 94vw);
    padding: 16px 20px 14px;
    background: rgb(20 24 28 / 0.92);
    border: 1.5px solid rgb(206 165 88 / 0.72);
    border-radius: 6px;
    box-shadow: 0 10px 30px rgb(0 0 0 / 0.58), inset 0 0 0 1px rgb(244 226 184 / 0.12);
    display: flex;
    flex-direction: column;
    gap: 10px;
  }

  .chaos-travel .head {
    display: flex;
    align-items: baseline;
    justify-content: space-between;
    gap: 14px;
    flex-wrap: wrap;
  }
  .chaos-travel .route-wrap {
    display: flex;
    align-items: center;
    gap: 10px;
  }
  .chaos-travel .route {
    margin: 0;
    font-size: 18px;
    font-weight: 700;
    color: #f6dfaa;
    letter-spacing: 0.02em;
  }
  .chaos-travel .badge {
    padding: 2px 9px;
    border-radius: 999px;
    font: 600 11.5px/1.4 system-ui, sans-serif;
    letter-spacing: 0.03em;
    text-transform: uppercase;
    background: rgb(46 58 68 / 0.95);
    border: 1px solid rgb(138 158 176 / 0.5);
    color: #d9e6f0;
  }
  .chaos-travel .badge.blocked {
    background: rgb(118 46 32 / 0.92);
    border-color: rgb(232 132 104 / 0.78);
    color: #ffe3d8;
  }
  .chaos-travel .badge.arrived {
    background: rgb(46 92 54 / 0.92);
    border-color: rgb(146 212 152 / 0.75);
    color: #e4fbe6;
  }
  .chaos-travel .badge.loading {
    background: rgb(88 70 36 / 0.92);
    border-color: rgb(228 190 108 / 0.78);
    color: #fff0cb;
  }

  .chaos-travel .meta {
    display: flex;
    gap: 12px;
    font: 12.5px/1.35 system-ui, sans-serif;
    color: #c8d2da;
    font-variant-numeric: tabular-nums;
  }

  .chaos-travel .track-wrap {
    display: flex;
    flex-direction: column;
    gap: 5px;
  }
  .chaos-travel .endpoints {
    display: flex;
    justify-content: space-between;
    font: 600 12px/1.2 system-ui, sans-serif;
    color: #d9c89f;
  }
  .chaos-travel .track {
    position: relative;
    height: 10px;
    border-radius: 999px;
    background: rgb(38 45 52 / 0.95);
    border: 1px solid rgb(134 114 76 / 0.55);
    overflow: visible;
  }
  .chaos-travel .fill {
    position: absolute;
    top: 0;
    bottom: 0;
    border-radius: 999px;
    background: linear-gradient(90deg, #b8883c, #e5bf74);
  }
  .chaos-travel .target-pin {
    position: absolute;
    top: -3px;
    width: 4px;
    height: 14px;
    margin-left: -2px;
    border-radius: 2px;
    background: #e56a4e;
    box-shadow: 0 0 6px rgb(229 106 78 / 0.7);
  }
  .chaos-travel .marker {
    position: absolute;
    top: 50%;
    width: 14px;
    height: 14px;
    margin: -7px 0 0 -7px;
    border-radius: 50%;
    background: #fff3cf;
    border: 2px solid #9e6a22;
    box-shadow: 0 0 8px rgb(245 212 132 / 0.75);
  }
  .chaos-travel .distance {
    display: flex;
    justify-content: space-between;
    gap: 10px;
    flex-wrap: wrap;
    font: 12px/1.3 system-ui, sans-serif;
    color: #b7c2cb;
    font-variant-numeric: tabular-nums;
  }

  .chaos-travel .status {
    margin: 0;
    padding: 7px 10px;
    border-radius: 4px;
    background: rgb(30 37 44 / 0.9);
    border-left: 3px solid #d4a652;
    color: #f6e7c4;
    font: 13px/1.38 system-ui, sans-serif;
  }
  .chaos-travel .status.blocked {
    border-left-color: #e06d52;
    background: rgb(56 30 26 / 0.9);
    color: #ffdcd2;
  }

  .chaos-travel .actions {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 10px;
    flex-wrap: wrap;
  }
  .chaos-travel .group {
    display: flex;
    align-items: center;
    gap: 6px;
    flex-wrap: wrap;
  }
  .chaos-travel .speed-label {
    font: 11.5px/1 system-ui, sans-serif;
    color: #aeb8c0;
    margin-right: 2px;
  }
  .chaos-travel button {
    padding: 6px 11px;
    border-radius: 4px;
    border: 1px solid rgb(120 132 142 / 0.6);
    background: rgb(38 48 58 / 0.95);
    color: #f2eee4;
    font: 600 12.5px/1.2 system-ui, sans-serif;
    cursor: pointer;
  }
  .chaos-travel button:hover:not(:disabled) {
    background: rgb(52 64 76 / 0.98);
    border-color: #d8a657;
  }
  .chaos-travel button:disabled {
    opacity: 0.42;
    cursor: default;
  }
  .chaos-travel button[hidden] {
    display: none !important;
  }
  .chaos-travel button.active {
    background: rgb(92 72 38 / 0.95);
    border-color: #e3b868;
    color: #fff2ce;
  }
  .chaos-travel button.primary {
    background: rgb(146 106 42 / 0.96);
    border-color: #f0ca7c;
    color: #16130d;
  }
  .chaos-travel button.primary:hover:not(:disabled) {
    background: rgb(174 128 54 / 0.98);
  }

  .chaos-travel .controls {
    font: 11.5px/1.3 system-ui, sans-serif;
    color: rgb(214 220 226 / 0.78);
    text-align: center;
  }
`;

export function mountTravel(
  root: HTMLElement,
  options: {
    ask: (request: TravelRequest) => void;
    opened: (isOpen: boolean) => void;
  },
): MountedTravel {
  const doc = root.ownerDocument;
  const style = doc.createElement('style');
  style.textContent = STYLE;

  const container = doc.createElement('div');
  container.className = 'chaos-travel';
  container.hidden = true;
  container.addEventListener('mousedown', (e) => {
    if ((e.target as HTMLElement | null)?.closest('button')) e.preventDefault();
  });

  const card = doc.createElement('div');
  card.className = 'card';
  card.setAttribute('data-rusty-ui-interactive', '');

  const head = doc.createElement('div');
  head.className = 'head';
  const routeWrap = doc.createElement('div');
  routeWrap.className = 'route-wrap';
  const routeEl = doc.createElement('h2');
  routeEl.className = 'route';
  const badgeEl = doc.createElement('span');
  badgeEl.className = 'badge';
  routeWrap.append(routeEl, badgeEl);

  const metaEl = doc.createElement('div');
  metaEl.className = 'meta';
  const clockEl = doc.createElement('span');
  const weatherEl = doc.createElement('span');
  metaEl.append(clockEl, weatherEl);
  head.append(routeWrap, metaEl);

  const trackWrap = doc.createElement('div');
  trackWrap.className = 'track-wrap';
  const endpoints = doc.createElement('div');
  endpoints.className = 'endpoints';
  const leftEnd = doc.createElement('span');
  leftEnd.textContent = 'Northbank (0 m)';
  const rightEnd = doc.createElement('span');
  rightEnd.textContent = 'Redgate';
  endpoints.append(leftEnd, rightEnd);

  const track = doc.createElement('div');
  track.className = 'track';
  const fill = doc.createElement('div');
  fill.className = 'fill';
  const targetPin = doc.createElement('div');
  targetPin.className = 'target-pin';
  const marker = doc.createElement('div');
  marker.className = 'marker';
  track.append(fill, targetPin, marker);

  const distanceRow = doc.createElement('div');
  distanceRow.className = 'distance';
  const elapsedEl = doc.createElement('span');
  const remainingEl = doc.createElement('span');
  const convoyEl = doc.createElement('span');
  distanceRow.append(elapsedEl, remainingEl, convoyEl);
  trackWrap.append(endpoints, track, distanceRow);

  const statusEl = doc.createElement('p');
  statusEl.className = 'status';

  const actions = doc.createElement('div');
  actions.className = 'actions';

  const mainGroup = doc.createElement('div');
  mainGroup.className = 'group';
  const meetBtn = doc.createElement('button');
  meetBtn.type = 'button';
  meetBtn.className = 'primary';
  meetBtn.textContent = 'Meet convoy [Enter]';
  meetBtn.hidden = true;
  const passBtn = doc.createElement('button');
  passBtn.type = 'button';
  passBtn.textContent = 'Pass [Space]';
  passBtn.hidden = true;
  const haltResumeBtn = doc.createElement('button');
  haltResumeBtn.type = 'button';
  const waitBtn = doc.createElement('button');
  waitBtn.type = 'button';
  waitBtn.textContent = 'Wait [W]';
  const reverseBtn = doc.createElement('button');
  reverseBtn.type = 'button';
  reverseBtn.textContent = 'Turn back [R]';
  const stepDownBtn = doc.createElement('button');
  stepDownBtn.type = 'button';
  stepDownBtn.textContent = 'Stand here [E]';
  const mapBtn = doc.createElement('button');
  mapBtn.type = 'button';
  mapBtn.textContent = 'Relief Map [M]';
  mainGroup.append(meetBtn, passBtn, haltResumeBtn, waitBtn, reverseBtn, stepDownBtn, mapBtn);

  const speedGroup = doc.createElement('div');
  speedGroup.className = 'group';
  const speedLabel = doc.createElement('span');
  speedLabel.className = 'speed-label';
  speedLabel.textContent = 'Speed';
  speedGroup.append(speedLabel);
  const speedPresets = [1, 4, 16, 60];
  const speedButtons = speedPresets.map((pb) => {
    const btn = doc.createElement('button');
    btn.type = 'button';
    btn.textContent = `${pb}×`;
    btn.addEventListener('click', () => {
      btn.blur();
      options.ask({ act: 'speed', playback: pb });
    });
    speedGroup.append(btn);
    return { pb, btn };
  });

  actions.append(mainGroup, speedGroup);

  const controlsEl = doc.createElement('div');
  controlsEl.className = 'controls';

  card.append(head, trackWrap, statusEl, actions, controlsEl);
  container.append(card);
  root.append(style, container);

  let current: TravelFacts | null = null;
  let open = false;

  meetBtn.addEventListener('click', () => {
    meetBtn.blur();
    if (!current || current.steppingDown || !current.canMeet) return;
    options.ask({ act: 'meet' });
  });
  passBtn.addEventListener('click', () => {
    passBtn.blur();
    if (!current || current.steppingDown || !current.canPass) return;
    options.ask({ act: 'pass' });
  });
  haltResumeBtn.addEventListener('click', () => {
    haltResumeBtn.blur();
    if (!current || current.steppingDown) return;
    if (current.canHalt) options.ask({ act: 'halt' });
    else if (current.canResume) options.ask({ act: 'resume' });
  });
  waitBtn.addEventListener('click', () => {
    waitBtn.blur();
    if (!current || current.steppingDown) return;
    if (current.canWait) options.ask({ act: 'wait' });
    else options.ask({ act: 'halt' });
  });
  reverseBtn.addEventListener('click', () => {
    reverseBtn.blur();
    if (!current || current.steppingDown) return;
    options.ask({ act: 'reverse' });
  });
  stepDownBtn.addEventListener('click', () => {
    stepDownBtn.blur();
    if (!current || current.steppingDown) return;
    options.ask({ act: 'step-down' });
  });
  mapBtn.addEventListener('click', () => {
    mapBtn.blur();
    if (!current || current.steppingDown) return;
    options.ask({ act: 'map' });
  });

  return {
    element: container,
    isOpen: () => open,
    show(facts: TravelFacts | null) {
      current = facts;
      const nextOpen = facts !== null;
      if (open !== nextOpen) {
        open = nextOpen;
        options.opened(open);
      }
      container.hidden = !nextOpen;
      if (!facts) return;

      const hasOffer = facts.hasMeetingOffer === true;
      const roadTitle = facts.roadName && facts.roadName.length > 0 ? facts.roadName : 'Grain Road';
      routeEl.textContent = `${roadTitle} · ${facts.route}`;
      badgeEl.textContent = facts.phaseLabel;
      badgeEl.className = `badge ${facts.steppingDown || hasOffer ? 'loading' : facts.blocked ? 'blocked' : facts.arrived ? 'arrived' : ''}`;
      clockEl.textContent = facts.clock;
      weatherEl.textContent = `${facts.weather} · ${facts.speedText}`;
      if (facts.isGrainRoadOnly === false) {
        leftEnd.textContent = facts.origin;
        rightEnd.textContent = `${facts.destination} (${Math.round(facts.elapsedDistance + facts.remainingMetres)} m)`;
      } else {
        leftEnd.textContent = 'Northbank (0 m)';
        rightEnd.textContent = `Redgate (${Math.round(facts.length)} m)`;
      }

      const pct = Math.max(0, Math.min(100, facts.fraction * 100));
      const targetPct = Math.max(0, Math.min(100, facts.targetFraction * 100));
      marker.style.left = `${pct.toFixed(2)}%`;
      targetPin.style.left = `${targetPct.toFixed(2)}%`;
      const lo = Math.min(pct, targetPct);
      const hi = Math.max(pct, targetPct);
      fill.style.left = `${lo.toFixed(2)}%`;
      fill.style.width = `${Math.max(0.5, hi - lo).toFixed(2)}%`;

      elapsedEl.textContent = `${facts.elapsedText} (${facts.bank})`;
      remainingEl.textContent = facts.remainingText;
      convoyEl.textContent = facts.convoy;
      statusEl.textContent = facts.status || `On the grain road (${facts.bank}).`;
      statusEl.className = `status${facts.blocked ? ' blocked' : ''}`;

      meetBtn.hidden = !hasOffer;
      meetBtn.disabled = !(facts.canMeet === true);
      passBtn.hidden = !hasOffer || facts.canPass !== true;
      passBtn.disabled = !(facts.canPass === true);

      haltResumeBtn.hidden = hasOffer;
      if (facts.canHalt) {
        haltResumeBtn.textContent = 'Pause [Space]';
        haltResumeBtn.disabled = false;
      } else {
        haltResumeBtn.textContent = 'Resume [Space]';
        haltResumeBtn.disabled = !facts.canResume;
      }
      waitBtn.textContent = facts.canWait ? 'Wait [W]' : 'Stop waiting [W]';
      waitBtn.disabled = facts.steppingDown;
      reverseBtn.disabled = !facts.canReverse;
      stepDownBtn.hidden = hasOffer;
      stepDownBtn.disabled = !facts.canStepDown;
      stepDownBtn.className = facts.arrived || facts.blocked ? 'primary' : '';
      mapBtn.disabled = facts.steppingDown;

      for (const item of speedButtons) {
        item.btn.disabled = facts.steppingDown;
        item.btn.classList.toggle('active', Math.abs(facts.playback - item.pb) < 0.01);
      }
      controlsEl.textContent = facts.controls;
    },
    dispose() {
      if (open) {
        open = false;
        options.opened(false);
      }
      style.remove();
      container.remove();
    },
  };
}
