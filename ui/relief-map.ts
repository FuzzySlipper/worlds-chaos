export const RELIEF_MAP_INTENT = 'chaos.map';
export const RELIEF_MAP_CONTRACT = 'chaos.map.v1';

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
  readonly modeLabel?: string;
  readonly costText?: string;
  readonly controls: string;
}

export interface ReliefMapLabelFacts {
  readonly id: string;
  readonly name: string;
  readonly kind: string;
  readonly x: number;
  readonly y: number;
  readonly priority: boolean;
  readonly picked: boolean;
}

export interface ReliefMapRouteOptionFacts {
  readonly index: number;
  readonly label: string;
  readonly summary: string;
  readonly distanceMetres: number;
  readonly expectedSeconds: number;
  readonly stretchText: string;
  readonly selected: boolean;
  readonly hasKnownBlocker: boolean;
  readonly isFieldRoute?: boolean;
  readonly weatherNote?: string | null;
  readonly costSummary?: string | null;
}

export interface ReliefMapPreviewFacts {
  readonly onGrainRoad: boolean;
  readonly isFieldRoute?: boolean;
  readonly canSetOut: boolean;
  readonly hasKnownBlocker: boolean;
  readonly refusal: string | null;
  readonly knownBlockNotice: string | null;
  readonly origin: string;
  readonly destination: string;
  readonly direction: 'forward' | 'backward';
  readonly fromMetres: number;
  readonly toMetres: number;
  readonly approachMetres: number;
  readonly stretchMetres: number;
  readonly expectedSeconds: number;
  readonly stretchText: string;
  readonly routeSummary?: string | null;
  readonly weatherNote?: string | null;
  readonly costSummary?: string | null;
  readonly travelMode?: 'foot' | 'wagon';
  readonly selectedOption?: number;
  readonly options?: readonly ReliefMapRouteOptionFacts[];
  readonly actionLabel: string;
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
  readonly activeDestination?: boolean;
  readonly preview?: ReliefMapPreviewFacts | null;
}

export interface ReliefMapHoverFacts {
  readonly name: string;
  readonly kind: string;
  readonly distance: string;
  readonly travelTime: string;
  readonly knowledgeAge: string;
  readonly canReach: boolean;
  readonly x: number;
  readonly y: number;
}

export interface ReliefMapReportFacts {
  readonly source: string;
  readonly observedAt: string;
  readonly learnedAt: string;
  readonly summary: string;
  readonly knowledgeAge?: string;
}

export interface ReliefMapMoverFacts {
  readonly id: string;
  readonly name: string;
  readonly kind: string;
  readonly summary: string;
  readonly knowledgeAge?: string;
  readonly inSightNow?: boolean;
  readonly sightingKind?: string;
  readonly source?: string;
  readonly observedAt?: string;
  readonly learnedAt?: string;
  readonly uncertaintyMetres?: number;
  readonly escorting?: boolean;
}

export interface ReliefMapLostTrailFacts {
  readonly id: string;
  readonly name: string;
  readonly place: string;
  readonly checkedAt: string;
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
  readonly followingTraveller?: boolean;
  readonly edgePanEnabled?: boolean;
  readonly travelMode?: 'foot' | 'wagon';
  readonly travelModeLabel?: string;
  readonly canToggleTravelMode?: boolean;
  readonly fieldSurveyPercent?: number;
  readonly travellerX: number;
  readonly travellerZ: number;
  readonly travellerScreen: { readonly x: number; readonly y: number } | null;
  readonly weather: string;
  readonly status: string;
  readonly picked: ReliefMapPickedFacts | null;
  readonly hover?: ReliefMapHoverFacts | null;
  readonly travel?: TravelFacts | null;
  readonly quickNorthbank?: ReliefMapPreviewFacts | null;
  readonly quickRedgate?: ReliefMapPreviewFacts | null;
  readonly focusedAction?: string | null;
  readonly labels: readonly ReliefMapLabelFacts[];
  readonly reports: readonly ReliefMapReportFacts[];
  readonly movers: readonly ReliefMapMoverFacts[];
  readonly lostTrail?: ReliefMapLostTrailFacts | null;
  readonly canEscortWagon?: boolean;
  readonly escortingWagon?: boolean;
  readonly controls: string;
}

export interface ReliefMapRequest {
  readonly act:
    | 'close'
    | 'back'
    | 'recenter'
    | 'north'
    | 'edge-pan'
    | 'travel-mode'
    | 'escort-wagon'
    | 'escort-party'
    | 'zoom'
    | 'preset'
    | 'pick'
    | 'pick-center'
    | 'clear'
    | 'route-option'
    | 'route-next'
    | 'set-out'
    | 'go-northbank'
    | 'go-redgate'
    | 'halt'
    | 'resume'
    | 'wait'
    | 'reverse'
    | 'speed'
    | 'meet'
    | 'pass'
    | 'step-down'
    | 'hover-place'
    | 'hover-clear'
    | 'pointer-leave';
  readonly id?: string;
  readonly steps?: number;
  readonly focus?: boolean;
  readonly playback?: number;
  readonly optionIndex?: number;
  readonly x?: number;
  readonly y?: number;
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
  .chaos-relief-map .trip-bar,
  .chaos-relief-map .legend {
    pointer-events: auto;
    background: rgb(22 25 28 / 0.90);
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
    padding: 0;
    flex: none;
    display: flex;
    align-items: center;
    justify-content: center;
    border-radius: 50%;
    border: 1px solid rgb(206 168 92 / 0.62);
    background: rgb(14 17 20 / 0.85);
    cursor: pointer;
  }
  .chaos-relief-map .compass-wrap:hover {
    border-color: #f3d285;
    background: rgb(36 40 46 / 0.94);
  }
  .chaos-relief-map .compass-svg {
    width: 32px;
    height: 32px;
    transition: transform 0.08s linear;
    pointer-events: none;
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
    flex-wrap: wrap;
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
  .chaos-relief-map .btn:hover:not(:disabled) {
    background: rgb(58 64 70 / 0.96);
    border-color: #e2be72;
  }
  .chaos-relief-map .btn:disabled {
    opacity: 0.42;
    cursor: default;
  }
  .chaos-relief-map .btn.active {
    background: rgb(92 72 38 / 0.95);
    border-color: #e3b868;
    color: #fff2ce;
  }
  .chaos-relief-map .btn.primary {
    background: rgb(146 106 42 / 0.96);
    border-color: #f0ca7c;
    color: #16130d;
  }
  .chaos-relief-map .btn.primary:hover:not(:disabled) {
    background: rgb(174 128 54 / 0.98);
  }
  .chaos-relief-map .btn.close {
    background: rgb(88 40 34 / 0.9);
    border-color: rgb(206 116 98 / 0.7);
  }
  .chaos-relief-map .btn.focused {
    outline: 2px solid #ffe08a;
    outline-offset: 2px;
    box-shadow: 0 0 10px rgb(255 224 138 / 0.65);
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

  .chaos-relief-map .hover-tip {
    position: fixed;
    pointer-events: none;
    z-index: 9;
    min-width: 170px;
    max-width: 280px;
    padding: 7px 10px;
    border-radius: 4px;
    background: rgb(18 22 26 / 0.93);
    border: 1px solid rgb(206 168 92 / 0.78);
    box-shadow: 0 6px 18px rgb(0 0 0 / 0.55);
    font-family: system-ui, sans-serif;
    color: #f2e8d4;
  }
  .chaos-relief-map .hover-tip[hidden] { display: none !important; }
  .chaos-relief-map .hover-head {
    display: flex;
    align-items: baseline;
    justify-content: space-between;
    gap: 8px;
  }
  .chaos-relief-map .hover-name {
    font: 700 13px/1.2 Georgia, serif;
    color: #fae4b4;
  }
  .chaos-relief-map .hover-kind {
    font-size: 10px;
    text-transform: uppercase;
    letter-spacing: 0.05em;
    color: #d6c5a3;
    opacity: 0.9;
  }
  .chaos-relief-map .hover-travel {
    margin: 3px 0 0;
    font-size: 12px;
    color: #e4eef4;
    font-variant-numeric: tabular-nums;
  }
  .chaos-relief-map .hover-travel.blocked {
    color: #ffcabd;
  }
  .chaos-relief-map .hover-age {
    margin: 2px 0 0;
    font-size: 11px;
    color: #b7b0a2;
  }

  .chaos-relief-map .intel-card {
    position: fixed;
    top: 86px;
    right: 22px;
    width: 288px;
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
  .chaos-relief-map .quick-row {
    display: flex;
    gap: 6px;
    flex-wrap: wrap;
    margin-top: 8px;
    padding-top: 6px;
    border-top: 1px solid rgb(196 158 84 / 0.25);
  }
  .chaos-relief-map .quick-row[hidden],
  .chaos-relief-map .btn[hidden],
  .chaos-relief-map .picked-preview[hidden],
  .chaos-relief-map .traveller-tag[hidden] {
    display: none !important;
  }
  .chaos-relief-map .mover-card {
    margin: 5px 0 6px; padding: 6px 8px;
    background: rgba(255, 240, 200, 0.06);
    border: 1px solid rgba(208, 173, 108, 0.28);
    border-radius: 4px;
  }
  .chaos-relief-map .mover-card.is-live {
    background: rgba(224, 156, 52, 0.14);
    border-color: rgba(224, 156, 52, 0.55);
  }
  .chaos-relief-map .mover-card.is-lost {
    background: rgba(168, 118, 92, 0.10);
    border-color: rgba(168, 118, 92, 0.35);
  }
  .chaos-relief-map .mover-head {
    display: flex; align-items: center; justify-content: space-between; gap: 6px;
    margin-bottom: 3px;
  }
  .chaos-relief-map .mover-badge {
    font-size: 9px; text-transform: uppercase; letter-spacing: 0.08em;
    padding: 1px 5px; border-radius: 3px;
    background: rgba(208, 173, 108, 0.18); color: #f0d7a2;
  }
  .chaos-relief-map .mover-card.is-live .mover-badge {
    background: rgba(224, 156, 52, 0.32); color: #ffe5aa;
  }
  .chaos-relief-map .mover-card.is-lost .mover-badge {
    background: rgba(186, 98, 82, 0.28); color: #f1beb3;
  }
  .chaos-relief-map .mover-actions {
    display: flex; gap: 5px; margin-top: 5px; flex-wrap: wrap;
  }
  .chaos-relief-map .mover-actions button {
    font-size: 11px; padding: 3px 7px;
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
    width: min(390px, 46vw);
    padding: 11px 14px;
    font-family: system-ui, sans-serif;
  }
  .chaos-relief-map .picked-card.above-trip {
    bottom: 186px;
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
    margin: 5px 0 0;
    font-size: 11.5px;
    color: #c2beb4;
    font-variant-numeric: tabular-nums;
  }
  .chaos-relief-map .picked-preview {
    margin-top: 7px;
    padding: 6px 8px;
    border-radius: 4px;
    background: rgb(32 38 44 / 0.88);
    border-left: 3px solid #d4a652;
    font-size: 12px;
    color: #f5e5be;
  }
  .chaos-relief-map .picked-preview.warn {
    border-left-color: #e06d52;
    background: rgb(54 30 26 / 0.88);
    color: #ffdcd2;
  }
  .chaos-relief-map .route-options {
    display: flex;
    flex-direction: column;
    gap: 4px;
    margin-top: 6px;
  }
  .chaos-relief-map .route-options[hidden] { display: none !important; }
  .chaos-relief-map .route-opt-btn {
    display: flex;
    justify-content: space-between;
    align-items: center;
    gap: 8px;
    width: 100%;
    padding: 4px 7px;
    background: rgb(26 32 38 / 0.92);
    border: 1px solid rgb(138 148 158 / 0.45);
    border-radius: 3px;
    color: #d8e2ea;
    font: 600 11.5px/1.25 system-ui, sans-serif;
    text-align: left;
    cursor: pointer;
  }
  .chaos-relief-map .route-opt-btn:hover {
    border-color: #e2be72;
    background: rgb(42 50 58 / 0.95);
  }
  .chaos-relief-map .route-opt-btn.selected {
    background: rgb(82 62 32 / 0.95);
    border-color: #f0ca7c;
    color: #fff3d2;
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
  .chaos-relief-map .picked-actions {
    display: flex;
    gap: 6px;
    align-items: center;
  }

  .chaos-relief-map .trip-bar {
    position: fixed;
    left: 50%;
    bottom: 46px;
    transform: translateX(-50%);
    width: min(860px, 94vw);
    padding: 10px 14px;
    display: flex;
    flex-direction: column;
    gap: 7px;
    font-family: system-ui, sans-serif;
  }
  .chaos-relief-map .trip-bar[hidden] { display: none; }
  .chaos-relief-map .trip-head {
    display: flex;
    align-items: baseline;
    justify-content: space-between;
    gap: 12px;
    flex-wrap: wrap;
  }
  .chaos-relief-map .trip-title {
    display: flex;
    align-items: center;
    gap: 8px;
    font: 700 14.5px/1.2 Georgia, serif;
    color: #f6dfaa;
  }
  .chaos-relief-map .trip-badge {
    padding: 1.5px 8px;
    border-radius: 999px;
    font: 600 10.5px/1.35 system-ui, sans-serif;
    text-transform: uppercase;
    letter-spacing: 0.04em;
    background: rgb(46 58 68 / 0.95);
    border: 1px solid rgb(138 158 176 / 0.5);
    color: #d9e6f0;
  }
  .chaos-relief-map .trip-badge.blocked {
    background: rgb(118 46 32 / 0.92);
    border-color: rgb(232 132 104 / 0.78);
    color: #ffe3d8;
  }
  .chaos-relief-map .trip-badge.arrived {
    background: rgb(46 92 54 / 0.92);
    border-color: rgb(146 212 152 / 0.75);
    color: #e4fbe6;
  }
  .chaos-relief-map .trip-badge.loading {
    background: rgb(88 70 36 / 0.92);
    border-color: rgb(228 190 108 / 0.78);
    color: #fff0cb;
  }
  .chaos-relief-map .trip-metrics {
    display: flex;
    justify-content: space-between;
    gap: 10px;
    flex-wrap: wrap;
    font-size: 12px;
    color: #c8d2da;
    font-variant-numeric: tabular-nums;
  }
  .chaos-relief-map .trip-status {
    margin: 0;
    font-size: 12px;
    color: #f2e0b4;
  }
  .chaos-relief-map .trip-status.blocked {
    color: #ffcfc2;
  }
  .chaos-relief-map .trip-controls {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 8px;
    flex-wrap: wrap;
  }
  .chaos-relief-map .trip-group {
    display: flex;
    align-items: center;
    gap: 5px;
    flex-wrap: wrap;
  }

  .chaos-relief-map .legend {
    position: fixed;
    left: 50%;
    bottom: 12px;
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
  // Keep full-screen map container out of Engine's interactive UI selector (never role="dialog" or
  // data-rusty-ui-interactive) so mouse wheel, drag, hover, and clicks reach the relief camera directly.
  container.setAttribute('role', 'region');
  container.setAttribute('aria-label', 'Valley Relief Map');
  container.hidden = true;
  // Prevent HUD button clicks from stealing DOM keyboard focus away from gameplay shortcuts.
  container.addEventListener('mousedown', (e) => {
    if ((e.target as HTMLElement | null)?.closest('button')) e.preventDefault();
  });

  // Projected map labels layer.
  const labelsLayer = doc.createElement('div');
  labelsLayer.className = 'labels';
  const travellerTag = doc.createElement('button');
  travellerTag.type = 'button';
  travellerTag.className = 'traveller-tag';
  travellerTag.textContent = '★ You';
  travellerTag.hidden = true;
  travellerTag.addEventListener('click', (e) => {
    e.stopPropagation();
    travellerTag.blur();
    options.ask({ act: 'recenter' });
  });
  container.append(labelsLayer, travellerTag);

  // Floating non-interactive hover tooltip (pointer-events: none, never blocks mouse input).
  const hoverTip = doc.createElement('div');
  hoverTip.className = 'hover-tip';
  hoverTip.hidden = true;
  const hoverHead = doc.createElement('div');
  hoverHead.className = 'hover-head';
  const hoverName = doc.createElement('span');
  hoverName.className = 'hover-name';
  const hoverKind = doc.createElement('span');
  hoverKind.className = 'hover-kind';
  hoverHead.append(hoverName, hoverKind);
  const hoverTravel = doc.createElement('p');
  hoverTravel.className = 'hover-travel';
  const hoverAge = doc.createElement('p');
  hoverAge.className = 'hover-age';
  hoverTip.append(hoverHead, hoverTravel, hoverAge);
  container.append(hoverTip);

  const actionButtons = new Map<string, HTMLButtonElement>();
  const registerBtn = (actionId: string, btn: HTMLButtonElement): HTMLButtonElement => {
    actionButtons.set(actionId, btn);
    return btn;
  };
  const mkBtn = (label: string, extraClass: string, req: ReliefMapRequest, actionId?: string): HTMLButtonElement => {
    const b = doc.createElement('button');
    b.type = 'button';
    b.className = `btn ${extraClass}`.trim();
    b.textContent = label;
    b.addEventListener('click', (e) => {
      e.stopPropagation();
      b.blur();
      options.ask(req);
    });
    if (actionId) actionButtons.set(actionId, b);
    return b;
  };

  // Top cartouche & toolbar.
  const cartouche = doc.createElement('div');
  cartouche.className = 'cartouche';
  const plate = doc.createElement('div');
  plate.className = 'plate';
  plate.setAttribute('data-rusty-ui-interactive', '');

  const compassBtn = doc.createElement('button');
  compassBtn.type = 'button';
  compassBtn.className = 'compass-wrap';
  compassBtn.setAttribute('title', 'Reset north [N]');
  compassBtn.setAttribute('aria-label', 'Reset north');
  compassBtn.addEventListener('click', (e) => {
    e.stopPropagation();
    compassBtn.blur();
    options.ask({ act: 'north' });
  });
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
  compassBtn.append(compassSvg);

  const titleGroup = doc.createElement('div');
  titleGroup.className = 'title-group';
  const titleEl = doc.createElement('h2');
  const subtitleEl = doc.createElement('p');
  subtitleEl.className = 'subtitle';
  titleGroup.append(titleEl, subtitleEl);
  plate.append(compassBtn, titleGroup);

  const toolbar = doc.createElement('div');
  toolbar.className = 'toolbar';
  toolbar.setAttribute('data-rusty-ui-interactive', '');
  const recenterBtn = mkBtn('Recenter [C]', '', { act: 'recenter' });
  const travelModeBtn = mkBtn('Mode: On foot', 'active', { act: 'travel-mode' });
  const edgePanBtn = mkBtn('Edge pan: On', 'active', { act: 'edge-pan' });
  const pickCenterBtn = mkBtn('Survey [P]', '', { act: 'pick-center' }, 'pick-center');
  const closeBtn = mkBtn('Fold Map [M]', 'close', { act: 'close' }, 'close');
  toolbar.append(
    mkBtn('Country', '', { act: 'preset', id: 'country' }),
    mkBtn('Approach', '', { act: 'preset', id: 'approach' }),
    recenterBtn,
    travelModeBtn,
    edgePanBtn,
    pickCenterBtn,
    mkBtn('−', '', { act: 'zoom', steps: -1 }),
    mkBtn('+', '', { act: 'zoom', steps: 1 }),
    closeBtn,
  );
  cartouche.append(plate, toolbar);
  container.append(cartouche);

  // Top-right player-only dispatches, weather & quick grain-road departures.
  const intelCard = doc.createElement('div');
  intelCard.className = 'intel-card';
  intelCard.setAttribute('data-rusty-ui-interactive', '');
  const intelHead = doc.createElement('h3');
  intelHead.className = 'card-head';
  intelHead.textContent = 'Survey & Dispatches';
  const weatherEl = doc.createElement('p');
  weatherEl.className = 'intel-line';
  const surveyEl = doc.createElement('p');
  surveyEl.className = 'intel-muted';
  surveyEl.hidden = true;
  const statusEl = doc.createElement('p');
  statusEl.className = 'intel-muted';
  const moversWrap = doc.createElement('div');
  const reportsWrap = doc.createElement('div');
  const quickRow = doc.createElement('div');
  quickRow.className = 'quick-row';
  const quickNbBtn = mkBtn('To Northbank', 'primary', { act: 'go-northbank' }, 'go-northbank');
  const quickRgBtn = mkBtn('To Redgate', 'primary', { act: 'go-redgate' }, 'go-redgate');
  quickRow.append(quickNbBtn, quickRgBtn);
  intelCard.append(intelHead, weatherEl, surveyEl, moversWrap, reportsWrap, quickRow, statusEl);
  container.append(intelCard);

  // Bottom-left picked destination / route-choice / refusal card.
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
  const pickedPreview = doc.createElement('div');
  pickedPreview.className = 'picked-preview';
  pickedPreview.hidden = true;
  const pickedPreviewText = doc.createElement('div');
  const routeOptionsWrap = doc.createElement('div');
  routeOptionsWrap.className = 'route-options';
  routeOptionsWrap.hidden = true;
  pickedPreview.append(pickedPreviewText, routeOptionsWrap);
  const pickedFoot = doc.createElement('div');
  pickedFoot.className = 'picked-foot';
  const pickedNote = doc.createElement('span');
  const pickedActions = doc.createElement('div');
  pickedActions.className = 'picked-actions';
  const setOutBtn = mkBtn('Set out [Enter]', 'primary', { act: 'set-out' }, 'set-out');
  const clearBtn = mkBtn('Clear pin', '', { act: 'clear' }, 'clear');
  pickedActions.append(setOutBtn, clearBtn);
  pickedFoot.append(pickedNote, pickedActions);
  pickedCard.append(pickedTop, pickedDetail, pickedMetrics, pickedPreview, pickedFoot);
  container.append(pickedCard);

  // Active trip control bar (single unified trip interface on the relief map).
  const tripBar = doc.createElement('div');
  tripBar.className = 'trip-bar';
  tripBar.setAttribute('data-rusty-ui-interactive', '');
  tripBar.hidden = true;

  const tripHead = doc.createElement('div');
  tripHead.className = 'trip-head';
  const tripTitleWrap = doc.createElement('div');
  tripTitleWrap.className = 'trip-title';
  const tripRouteEl = doc.createElement('span');
  const tripBadgeEl = doc.createElement('span');
  tripBadgeEl.className = 'trip-badge';
  tripTitleWrap.append(tripRouteEl, tripBadgeEl);
  const tripMetaEl = doc.createElement('span');
  tripMetaEl.style.cssText = 'font-size:12px;color:#c8d2da;font-variant-numeric:tabular-nums';
  tripHead.append(tripTitleWrap, tripMetaEl);

  const tripMetrics = doc.createElement('div');
  tripMetrics.className = 'trip-metrics';
  const tripElapsedEl = doc.createElement('span');
  const tripRemainingEl = doc.createElement('span');
  const tripConvoyEl = doc.createElement('span');
  tripMetrics.append(tripElapsedEl, tripRemainingEl, tripConvoyEl);

  const tripStatusEl = doc.createElement('p');
  tripStatusEl.className = 'trip-status';

  const tripControls = doc.createElement('div');
  tripControls.className = 'trip-controls';
  const tripMainGroup = doc.createElement('div');
  tripMainGroup.className = 'trip-group';
  const tripMeetBtn = mkBtn('Meet convoy [Enter]', 'primary', { act: 'meet' }, 'meet');
  tripMeetBtn.hidden = true;
  const tripPassBtn = mkBtn('Pass [Space]', '', { act: 'pass' }, 'pass');
  tripPassBtn.hidden = true;
  const tripPauseBtn = doc.createElement('button');
  tripPauseBtn.type = 'button';
  tripPauseBtn.className = 'btn';
  const tripWaitBtn = mkBtn('Wait [T]', '', { act: 'wait' }, 'wait');
  const tripReverseBtn = mkBtn('Turn back [U]', '', { act: 'reverse' }, 'reverse');
  const tripStandBtn = mkBtn('Stand here [L]', '', { act: 'step-down' }, 'step-down');
  tripMainGroup.append(tripMeetBtn, tripPassBtn, tripPauseBtn, tripWaitBtn, tripReverseBtn, tripStandBtn);

  const tripSpeedGroup = doc.createElement('div');
  tripSpeedGroup.className = 'trip-group';
  const speedPresets = [1, 4, 16, 60];
  const speedBtns = speedPresets.map((pb) => {
    const btn = mkBtn(`${pb}×`, '', { act: 'speed', playback: pb }, `speed:${pb}`);
    tripSpeedGroup.append(btn);
    return { pb, btn };
  });
  tripControls.append(tripMainGroup, tripSpeedGroup);

  tripBar.append(tripHead, tripMetrics, tripStatusEl, tripControls);
  container.append(tripBar);

  // Bottom context-sensitive controls legend.
  const legend = doc.createElement('div');
  legend.className = 'legend';
  container.append(legend);

  root.append(style, container);

  let open = false;
  let currentTravel: TravelFacts | null = null;
  let lastReportsJson = '';
  let lastMoversJson = '';
  const labelSlots = new Map<string, { btn: HTMLButtonElement; label: ReliefMapLabelFacts }>();
  const moverSlots = new Map<string, {
    card: HTMLDivElement;
    nameEl: HTMLElement;
    badge: HTMLSpanElement;
    meta: HTMLSpanElement;
    body: HTMLParagraphElement;
    goBtn: HTMLButtonElement;
    escortBtn: HTMLButtonElement;
    id: string;
  }>();
  let lostTrailSlot: {
    card: HTMLDivElement;
    nameEl: HTMLElement;
    body: HTMLParagraphElement;
  } | null = null;
  const routeOptionSlots: { btn: HTMLButtonElement; left: HTMLSpanElement; right: HTMLSpanElement; optionIndex: number }[] = [];

  tripPauseBtn.addEventListener('click', (e) => {
    e.stopPropagation();
    tripPauseBtn.blur();
    if (!currentTravel || currentTravel.steppingDown) return;
    if (currentTravel.canHalt) options.ask({ act: 'halt' });
    else if (currentTravel.canResume) options.ask({ act: 'resume' });
  });

  // Escape closes picked pin or relief map without ending/resuming an active trip.
  const onKeyDown = (event: KeyboardEvent): void => {
    if (!open || event.repeat) return;
    if (event.code === 'Escape') {
      event.preventDefault();
      event.stopPropagation();
      options.ask({ act: 'back' });
    }
  };
  doc.addEventListener('keydown', onKeyDown, true);

  // Suppress the browser context menu while right-dragging to orbit over the relief map.
  const onContextMenu = (event: MouseEvent): void => {
    if (!open) return;
    const target = event.target as Element | null;
    if (target && typeof target.closest === 'function'
      && target.closest('input,textarea,[contenteditable="true"],.rusty-live-debug-panel'))
      return;
    event.preventDefault();
  };
  doc.addEventListener('contextmenu', onContextMenu);

  // Clear edge panning and hover tooltip when the cursor leaves the viewport window.
  const onMouseLeave = (): void => {
    if (!open) return;
    options.ask({ act: 'pointer-leave' });
  };
  doc.addEventListener('mouseleave', onMouseLeave);

  const renderLabels = (labels: readonly ReliefMapLabelFacts[]): void => {
    const sorted = [...labels].sort((a, b) => {
      if (a.picked !== b.picked) return a.picked ? -1 : 1;
      if (a.priority !== b.priority) return a.priority ? -1 : 1;
      return a.name.localeCompare(b.name);
    });
    const placed: { x: number; y: number }[] = [];
    const visible: { label: ReliefMapLabelFacts; sx: number; sy: number }[] = [];
    const visibleIds = new Set<string>();
    for (const label of sorted) {
      const sx = label.x * 100;
      const sy = (1 - label.y) * 100;
      if (sy < 11 || sy > 88 || sx < 4 || sx > 96) continue;
      if (!label.picked && placed.some((p) => Math.abs(p.x - sx) < 7.5 && Math.abs(p.y - sy) < 3.4))
        continue;
      placed.push({ x: sx, y: sy });
      visible.push({ label, sx, sy });
      visibleIds.add(label.id);
    }

    for (const [id, slot] of labelSlots) {
      if (!visibleIds.has(id)) {
        slot.btn.remove();
        labelSlots.delete(id);
      }
    }

    for (const { label, sx, sy } of visible) {
      let slot = labelSlots.get(label.id);
      if (!slot) {
        const el = doc.createElement('button');
        el.type = 'button';
        const created = { btn: el, label };
        el.addEventListener('click', (e) => {
          e.stopPropagation();
          el.blur();
          options.ask({ act: 'pick', id: created.label.id, focus: false });
        });
        el.addEventListener('mouseenter', () => {
          options.ask({ act: 'hover-place', id: created.label.id, x: created.label.x, y: created.label.y });
        });
        el.addEventListener('mouseleave', () => {
          options.ask({ act: 'hover-clear' });
        });
        labelSlots.set(label.id, created);
        labelsLayer.append(el);
        slot = created;
      }
      slot.label = label;
      const cls = `map-label${label.priority ? ' priority' : ''}${label.kind === 'bridge' ? ' bridge' : ''}${label.picked ? ' picked' : ''}`;
      if (slot.btn.className !== cls) slot.btn.className = cls;
      const left = `${sx.toFixed(2)}%`;
      const top = `${sy.toFixed(2)}%`;
      if (slot.btn.style.left !== left) slot.btn.style.left = left;
      if (slot.btn.style.top !== top) slot.btn.style.top = top;
      if (slot.btn.textContent !== label.name) slot.btn.textContent = label.name;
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
          currentTravel = null;
          hoverTip.hidden = true;
          lastReportsJson = '';
          lastMoversJson = '';
          labelSlots.clear();
          labelsLayer.replaceChildren();
          moverSlots.clear();
          lostTrailSlot = null;
          moversWrap.replaceChildren();
        }
      }
      if (!facts) return;

      const tr = facts.travel ?? null;
      currentTravel = tr;

      titleEl.textContent = facts.title;
      subtitleEl.textContent = `${facts.clock} · ${facts.scale} (~${facts.spanMetres} m across) · Focus (${facts.focusX.toFixed(0)}, ${facts.focusZ.toFixed(0)})`;
      compassSvg.style.transform = `rotate(${(-facts.yawDegrees).toFixed(1)}deg)`;
      weatherEl.textContent = `Local weather: ${facts.weather} · Standing (${facts.travellerX.toFixed(0)}, ${facts.travellerZ.toFixed(0)})`;
      const surveyPct = facts.fieldSurveyPercent ?? 100;
      surveyEl.hidden = surveyPct >= 100;
      if (surveyPct < 100) surveyEl.textContent = `Surveying open country… ${surveyPct} %`;
      statusEl.textContent = facts.status;
      legend.textContent = facts.controls;

      const edgeOn = facts.edgePanEnabled !== false;
      edgePanBtn.textContent = edgeOn ? 'Edge pan: On' : 'Edge pan: Off';
      edgePanBtn.classList.toggle('active', edgeOn);
      const isWagon = facts.travelMode === 'wagon';
      travelModeBtn.textContent = `Mode: ${facts.travelModeLabel ?? (isWagon ? 'By wagon' : 'On foot')}`;
      travelModeBtn.classList.toggle('active', isWagon);
      travelModeBtn.disabled = facts.canToggleTravelMode === false;
      recenterBtn.classList.toggle('active', facts.followingTraveller === true);

      pickCenterBtn.disabled = tr?.steppingDown === true;
      closeBtn.hidden = tr !== null;
      closeBtn.disabled = tr?.steppingDown === true;

      // Floating hover tooltip without clicking.
      const hov = facts.hover ?? null;
      if (hov) {
        hoverTip.hidden = false;
        hoverName.textContent = hov.name;
        hoverKind.textContent = hov.kind;
        hoverTravel.textContent = `${hov.distance} · ${hov.travelTime}`;
        hoverTravel.className = `hover-travel${hov.canReach ? '' : ' blocked'}`;
        hoverAge.textContent = hov.knowledgeAge;
        const hx = Math.max(2, Math.min(98, hov.x * 100));
        const hy = Math.max(4, Math.min(96, (1 - hov.y) * 100));
        hoverTip.style.left = `${hx.toFixed(2)}%`;
        hoverTip.style.top = `${hy.toFixed(2)}%`;
        const flipX = hov.x > 0.72 ? 'calc(-100% - 14px)' : '16px';
        const flipY = hov.y > 0.78 ? '18px' : 'calc(-100% - 12px)';
        hoverTip.style.transform = `translate(${flipX}, ${flipY})`;
      } else {
        hoverTip.hidden = true;
      }

      // Quick grain-road endpoint buttons when on foot on the grain road.
      const qNb = facts.quickNorthbank ?? null;
      const qRg = facts.quickRedgate ?? null;
      const showQuick = tr === null && (qNb?.canSetOut === true || qRg?.canSetOut === true);
      quickRow.hidden = !showQuick;
      if (showQuick) {
        quickNbBtn.hidden = !(qNb?.canSetOut === true);
        if (qNb?.canSetOut) quickNbBtn.textContent = `To Northbank (${Math.round(qNb.stretchMetres)} m)`;
        quickRgBtn.hidden = !(qRg?.canSetOut === true);
        if (qRg?.canSetOut) quickRgBtn.textContent = `To Redgate (${Math.round(qRg.stretchMetres)} m)`;
      }

      // Update mover cards in place by id so live observedAt ticks during 16x/60x travel never
      // destroy/recreate the Go / Follow / Escort buttons mid-click.
      const moversSig = JSON.stringify({
        lostTrail: facts.lostTrail
          ? { id: facts.lostTrail.id, name: facts.lostTrail.name, summary: facts.lostTrail.summary }
          : null,
        movers: facts.movers.map((m) => ({
          id: m.id,
          name: m.name,
          stateKey: m.sightingKind ?? (m.inSightNow === false ? 'last_seen' : 'live'),
          escorting: m.escorting ?? false,
          source: m.source ?? '',
          knowledgeAge: m.knowledgeAge ?? '',
          summary: m.summary,
        })),
      });
      if (moversSig !== lastMoversJson) {
        lastMoversJson = moversSig;
        if (facts.lostTrail) {
          if (!lostTrailSlot) {
            const card = doc.createElement('div');
            card.className = 'mover-card is-lost';
            const head = doc.createElement('div');
            head.className = 'mover-head';
            const nameEl = doc.createElement('strong');
            const badge = doc.createElement('span');
            badge.className = 'mover-badge';
            badge.textContent = 'Lost trail';
            head.append(nameEl, badge);
            const body = doc.createElement('p');
            body.className = 'intel-muted';
            card.append(head, body);
            lostTrailSlot = { card, nameEl, body };
            moversWrap.prepend(card);
          }
          lostTrailSlot.nameEl.textContent = facts.lostTrail.name;
          lostTrailSlot.body.textContent = facts.lostTrail.summary;
        } else if (lostTrailSlot) {
          lostTrailSlot.card.remove();
          lostTrailSlot = null;
        }

        const liveMoverIds = new Set<string>();
        for (const m of facts.movers) {
          liveMoverIds.add(m.id);
          const stateKey = m.sightingKind ?? (m.inSightNow === false ? 'last_seen' : 'live');
          const badgeText = stateKey === 'live'
            ? (m.escorting ? (m.kind === 'band' ? 'Seen now · Trailing' : 'Seen now · Escorting') : 'Seen now')
            : stateKey === 'report'
              ? 'Dated report'
              : stateKey === 'trail'
                ? (m.kind === 'band' ? 'Road tracks' : 'Wheel tracks')
                : 'Last seen';
          let slot = moverSlots.get(m.id);
          if (!slot) {
            const card = doc.createElement('div');
            const head = doc.createElement('div');
            head.className = 'mover-head';
            const nameEl = doc.createElement('strong');
            const badge = doc.createElement('span');
            badge.className = 'mover-badge';
            head.append(nameEl, badge);
            const meta = doc.createElement('span');
            meta.className = 'report-meta';
            const body = doc.createElement('p');
            body.className = 'intel-line';
            const actions = doc.createElement('div');
            actions.className = 'mover-actions';
            const goBtn = mkBtn('Check spot', '', { act: 'pick', id: m.id, focus: true });
            const escortBtn = mkBtn(
              m.kind === 'band' ? 'Follow / Trail' : 'Follow / Escort',
              'primary',
              m.id === 'grain-wagon' ? { act: 'escort-wagon' } : { act: 'escort-party', id: m.id },
            );
            actions.append(goBtn, escortBtn);
            card.append(head, meta, body, actions);
            moversWrap.append(card);
            slot = { card, nameEl, badge, meta, body, goBtn, escortBtn, id: m.id };
            moverSlots.set(m.id, slot);
          }
          slot.card.className = `mover-card${stateKey === 'live' ? ' is-live' : ''}`;
          slot.nameEl.textContent = m.name;
          slot.badge.textContent = badgeText;
          slot.meta.textContent = m.source
            ? `${m.source} · ${m.knowledgeAge ?? ''}`
            : (m.knowledgeAge ?? '');
          slot.body.textContent = m.summary;
          slot.goBtn.textContent = stateKey === 'live' ? 'Go to spot' : stateKey === 'trail' ? 'Go to tracks' : 'Check spot';
          const showEscort = stateKey === 'live' || m.escorting === true;
          slot.escortBtn.hidden = !showEscort;
          slot.escortBtn.textContent = m.escorting
            ? (m.kind === 'band' ? 'Stop trailing' : 'Stop escort')
            : (m.kind === 'band' ? 'Follow / Trail' : 'Follow / Escort');
          slot.escortBtn.className = `btn ${m.escorting ? 'active' : 'primary'}`;
        }
        for (const [id, slot] of moverSlots) {
          if (!liveMoverIds.has(id)) {
            slot.card.remove();
            moverSlots.delete(id);
          }
        }
      }

      const reportsSig = JSON.stringify(facts.reports);
      if (reportsSig !== lastReportsJson) {
        lastReportsJson = reportsSig;
        reportsWrap.replaceChildren();
        if (facts.reports.length === 0) {
          const empty = doc.createElement('p');
          empty.className = 'intel-muted';
          empty.textContent = 'No dated dispatches received.';
          reportsWrap.append(empty);
        } else {
          for (const rep of facts.reports.slice(0, 4)) {
            const box = doc.createElement('div');
            box.className = 'report-item';
            const meta = doc.createElement('span');
            meta.className = 'report-meta';
            meta.textContent = rep.knowledgeAge
              ? `${rep.source} · ${rep.knowledgeAge} (${rep.observedAt})`
              : `${rep.source} · observed ${rep.observedAt}`;
            box.append(meta, doc.createTextNode(rep.summary));
            reportsWrap.append(box);
          }
        }
      }

      // Picked card: no intermediate confirmation card when a single-route click immediately launched travel;
      // stays visible when multiple routes exist to choose between, when a click was refused, or when surveyed manually.
      pickedCard.classList.toggle('above-trip', tr !== null);
      if (facts.picked) {
        const p = facts.picked;
        const prev = p.preview ?? null;
        const opts = prev?.options ?? [];
        const hideSingleRouteActive = tr !== null
          && p.activeDestination === true
          && prev?.canSetOut === true
          && opts.length <= 1;
        pickedCard.hidden = hideSingleRouteActive;

        if (!hideSingleRouteActive) {
          pickedName.textContent = p.name;
          pickedKind.textContent = p.kind;
          pickedDetail.textContent = p.detail;
          pickedMetrics.textContent =
            `${p.distance} (${p.wind}) · Elev ${p.worldY.toFixed(1)} m · World (${p.worldX.toFixed(1)}, ${p.worldZ.toFixed(1)})`;

          if (prev) {
            pickedPreview.hidden = false;
            if (prev.canSetOut) {
              pickedPreview.className = `picked-preview${prev.hasKnownBlocker ? ' warn' : ''}`;
              const approachNote = prev.approachMetres > 0.1 ? ` (incl. ${prev.approachMetres.toFixed(1)} m onto road)` : '';
              const viaNote = prev.routeSummary ? ` · ${prev.routeSummary}` : '';
              const condBits = [prev.weatherNote, prev.costSummary].filter((s): s is string => Boolean(s && s.length > 0)).join(' · ');
              const condNote = condBits ? ` · ${condBits}` : '';
              pickedPreviewText.textContent = prev.hasKnownBlocker && prev.knownBlockNotice
                ? `${prev.stretchText}${viaNote}${approachNote}${condNote} — Note: ${prev.knownBlockNotice}`
                : prev.knownBlockNotice
                  ? `${prev.stretchText}${viaNote}${approachNote}${condNote} (${prev.knownBlockNotice})`
                  : `${prev.stretchText}${viaNote}${approachNote}${condNote}`;
              const showOpts = opts.length > 1;
              routeOptionsWrap.hidden = !showOpts;
              if (!showOpts) {
                if (routeOptionSlots.length > 0) {
                  routeOptionSlots.length = 0;
                  routeOptionsWrap.replaceChildren();
                }
              } else {
                while (routeOptionSlots.length > opts.length) {
                  routeOptionSlots.pop()!.btn.remove();
                }
                for (let i = 0; i < opts.length; i++) {
                  const opt = opts[i];
                  if (!opt) continue;
                  let slot = routeOptionSlots[i];
                  if (!slot) {
                    const btn = doc.createElement('button');
                    btn.type = 'button';
                    const left = doc.createElement('span');
                    const right = doc.createElement('span');
                    btn.append(left, right);
                    slot = { btn, left, right, optionIndex: opt.index };
                    const bound = slot;
                    btn.addEventListener('click', (e) => {
                      e.stopPropagation();
                      btn.blur();
                      options.ask({ act: 'route-option', optionIndex: bound.optionIndex });
                    });
                    routeOptionSlots.push(slot);
                    routeOptionsWrap.append(btn);
                  }
                  slot.optionIndex = opt.index;
                  slot.btn.className = `route-opt-btn${opt.selected ? ' selected' : ''}`;
                  const optDetail = [opt.weatherNote, opt.costSummary].filter((s): s is string => Boolean(s && s.length > 0)).join(' · ');
                  slot.left.textContent = optDetail ? `${opt.label} · ${optDetail}` : opt.label;
                  slot.right.textContent = opt.stretchText;
                }
              }
              const alreadyHeadingThere = tr !== null && p.activeDestination === true;
              setOutBtn.hidden = alreadyHeadingThere;
              setOutBtn.textContent = tr?.hasMeetingOffer === true ? 'Go here' : prev.actionLabel;
              setOutBtn.disabled = tr?.steppingDown === true;
              pickedNote.textContent = alreadyHeadingThere
                ? 'Click a route to switch'
                : tr
                  ? (prev.isFieldRoute ? 'Reroute across country' : 'Reroute on map')
                  : (showOpts
                      ? `${opts.length} ways available`
                      : (prev.isFieldRoute ? 'Across-country walk ready' : 'Road route ready'));
            } else {
              pickedPreview.className = 'picked-preview warn';
              pickedPreviewText.textContent = prev.refusal ?? 'Cannot reach this spot';
              routeOptionsWrap.hidden = true;
              if (routeOptionSlots.length > 0) {
                routeOptionSlots.length = 0;
                routeOptionsWrap.replaceChildren();
              }
              setOutBtn.hidden = true;
              pickedNote.textContent = '';
            }
          } else {
            pickedPreview.hidden = true;
            routeOptionsWrap.hidden = true;
            if (routeOptionSlots.length > 0) {
              routeOptionSlots.length = 0;
              routeOptionsWrap.replaceChildren();
            }
            setOutBtn.hidden = true;
            pickedNote.textContent = 'Surveyed waypoint';
          }
        }
      } else {
        pickedCard.hidden = true;
      }

      // Active trip control bar.
      tripBar.hidden = tr === null;
      if (tr) {
        const hasOffer = tr.hasMeetingOffer === true;
        const roadTitle = tr.roadName && tr.roadName.length > 0 ? tr.roadName : 'Grain Road';
        tripRouteEl.textContent = `${roadTitle} · ${tr.route}`;
        tripBadgeEl.textContent = tr.phaseLabel;
        tripBadgeEl.className = `trip-badge ${tr.steppingDown || hasOffer ? 'loading' : tr.blocked ? 'blocked' : tr.arrived ? 'arrived' : ''}`;
        tripMetaEl.textContent = [tr.modeLabel, tr.clock, tr.weather, tr.speedText].filter(Boolean).join(' · ');
        tripElapsedEl.textContent = `${tr.elapsedText} (${tr.bank})${tr.costText ? ` · ${tr.costText}` : ''}`;
        tripRemainingEl.textContent = tr.remainingText;
        tripConvoyEl.textContent = tr.convoy;
        tripStatusEl.textContent = tr.status || (tr.roadName ? `${tr.roadName} (${tr.bank}).` : `On the way (${tr.bank}).`);
        tripStatusEl.className = `trip-status${tr.blocked ? ' blocked' : ''}`;

        tripMeetBtn.hidden = !hasOffer;
        tripMeetBtn.textContent = tr.phaseLabel === 'Outriders ahead' ? 'Confront [Enter]' : 'Meet convoy [Enter]';
        tripMeetBtn.disabled = !(tr.canMeet === true);
        tripPassBtn.hidden = !hasOffer || tr.canPass !== true;
        tripPassBtn.disabled = !(tr.canPass === true);

        tripPauseBtn.hidden = hasOffer;
        if (!hasOffer) {
          if (tr.canHalt) {
            tripPauseBtn.textContent = 'Pause [Space]';
            tripPauseBtn.disabled = false;
            registerBtn('halt', tripPauseBtn);
            actionButtons.delete('resume');
          } else {
            tripPauseBtn.textContent = 'Resume [Space]';
            tripPauseBtn.disabled = !tr.canResume;
            registerBtn('resume', tripPauseBtn);
            actionButtons.delete('halt');
          }
        }
        tripWaitBtn.textContent = tr.canWait ? 'Wait [T]' : 'Stop waiting [T]';
        tripWaitBtn.disabled = tr.steppingDown;
        tripReverseBtn.disabled = !tr.canReverse;
        tripStandBtn.hidden = hasOffer;
        tripStandBtn.disabled = !tr.canStepDown;
        tripStandBtn.className = `btn${tr.arrived || tr.blocked ? ' primary' : ''}`;

        for (const item of speedBtns) {
          item.btn.disabled = tr.steppingDown;
          item.btn.classList.toggle('active', Math.abs(tr.playback - item.pb) < 0.01);
        }
      }

      // Highlight controller-focused action button.
      const focused = facts.focusedAction ?? null;
      for (const [id, btn] of actionButtons)
        btn.classList.toggle('focused', focused === id && !btn.hidden && !btn.disabled);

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
      doc.removeEventListener('contextmenu', onContextMenu);
      doc.removeEventListener('mouseleave', onMouseLeave);
      if (open) {
        open = false;
        options.opened(false);
      }
      style.remove();
      container.remove();
    },
  };
}
