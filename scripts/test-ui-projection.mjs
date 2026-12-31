import assert from 'node:assert/strict';
import test from 'node:test';

import {
  createCursorFollower,
  createIncarnationGate,
  createKeptRedrawGate,
} from '../src/Chaos/obj/ui/projection-state.js';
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
