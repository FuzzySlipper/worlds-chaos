/** Runtime identity carried on every projection envelope. */
export interface ProjectionRuntime {
  readonly instanceId: string;
  readonly generation: string;
  readonly controlRevision: string;
}

/**
 * Classifies projection envelopes so transient `null` notifications from
 * same-incarnation control fences (such as desktop-shell pointer-lock handoff,
 * pause, or resume) never tear down open overlays, wipe `KeptPart` caches, or
 * bounce cursor mode back to pointer lock. Only a new runtime instance or
 * generation resets mounted overlay state.
 */
export function createIncarnationGate(): {
  observe(runtime: ProjectionRuntime | null): 'ignore' | 'keep' | 'reset';
} {
  let incarnation = '';
  return {
    observe(runtime) {
      if (runtime === null) return 'ignore';
      const next = `${runtime.instanceId}:${runtime.generation}`;
      const decision = incarnation !== '' && incarnation !== next ? 'reset' : 'keep';
      incarnation = next;
      return decision;
    },
  };
}

/**
 * Skips redundant DOM redraws for overlays backed by `KeptPart` (`worlds-pack`
 * and `worlds-hotbar`) when the game republishes unchanged state with a `null`
 * kept payload while the overlay is already visible. Always delivers non-null
 * payloads (so `keepPart` acknowledges the revision), initial opens, closures,
 * and any state delta.
 */
export function createKeptRedrawGate<T extends object, K extends keyof T>(
  keptKey: K,
): {
  apply(
    sent: T | null,
    isHidden: () => boolean,
    show: (value: T | null) => void,
  ): boolean;
  reset(): void;
} {
  let lastJson = '';
  return {
    apply(sent, isHidden, show) {
      if (sent === null) {
        const changed = lastJson !== '' || !isHidden();
        if (changed) show(null);
        lastJson = '';
        return changed;
      }
      const hasPart = sent[keptKey] !== null;
      const json = hasPart ? '' : JSON.stringify(sent);
      if (!hasPart && !isHidden() && json === lastJson) return false;
      show(sent);
      lastJson = isHidden() ? '' : (json || JSON.stringify({ ...sent, [keptKey]: null }));
      return true;
    },
    reset() {
      lastJson = '';
    },
  };
}

/** Cursor-mode sync port used by gameplay overlays. */
export interface CursorFollowPort {
  active(): boolean;
  interactionMode(): string;
  setCursorMode(mode: 'pointer-lock' | 'unlocked' | 'confined'): void;
  focusGameplay(): void;
}

/**
 * Keeps gameplay cursor mode aligned with whether any overlay is open.
 * Always updates `setCursorMode` (even while in interface mode, so closing an
 * overlay while paused never leaves the cursor stuck unlocked on resume), and
 * focuses gameplay only while active in gameplay mode.
 */
export function createCursorFollower(ui: CursorFollowPort): {
  readonly isFree: () => boolean;
  readonly sync: (wantsFree: boolean) => boolean;
} {
  let free = false;
  return {
    isFree: () => free,
    sync(wantsFree) {
      if (free === wantsFree) return false;
      free = wantsFree;
      ui.setCursorMode(free ? 'unlocked' : 'pointer-lock');
      if (ui.interactionMode() === 'gameplay' && ui.active()) ui.focusGameplay();
      return true;
    },
  };
}
