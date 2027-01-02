// Chaos and Opportunity: the first-person tab in Asset Studio. It shows Chaos's own gloves playing the clips of
// content/atelier/arms, and edits their keys. Save runs `authoring/tools/arms/bake.py save`, which writes the keys and bakes
// the arms the game loads. The game plays them with `range.arms clips`.

const KEYS = 'authoring/motion/arms';
const ATELIER = 'content/atelier';
// As bake.py has them: any bend plays, and the panel says which of them hurt.
const WRIST = { flexion: 180, extension: 180, radial: 90, ulnar: 90 };

const weapon = (id, label, rest, more) => ({
  id,
  label,
  glb: `${ATELIER}/bare/${id}.glb`,
  weaponRig: `${KEYS}/rigs/${id}.weapon-rig.json`,
  autoGrip: false,
  defaultAnimation: rest,
  ...more,
});
const WEAPONS = [
  weapon('carbine', 'Carbine', 'carbine_idle', { recipe: 'longarm', default: true }),
  weapon('flint-rifle', 'Flintlock rifle', 'flintrifle_idle', { recipe: 'longarm' }),
  weapon('pistol', 'Revolver', 'revolver_idle', { recipe: 'pistol' }),
  weapon('flint-pistol', 'Flintlock pistol', 'flintpistol_idle', { recipe: 'pistol' }),
  weapon('sword', 'Sabre', 'sabre_idle', { recipe: 'sword' }),
  weapon('pickaxe', 'Pickaxe', 'pickaxe_idle', { recipe: 'axe' }),
  weapon('sledgehammer', 'Sledgehammer', 'sledge_idle', { recipe: 'axe' }),
  { id: 'hands', label: 'Bare hands (fists, spells, bombs)', glb: null, defaultAnimation: 'fists_idle' },
];
// Which weapon a clip's name begins with.
const HOLDS = { carbine: 'carbine', flintrifle: 'flint-rifle', revolver: 'pistol', flintpistol: 'flint-pistol', sabre: 'sword', pickaxe: 'pickaxe', sledge: 'sledgehammer' };

const CUES = {
  contact: 'the blow lands',
  link: 'the next cut may begin',
  fire: 'the shot goes off',
  release: 'the spell leaves the hand',
  feed: 'the charge goes in',
  rammed: 'the charge is rammed home',
  capped: 'the cap is on',
  eject: 'the empty cases drop',
  seat: 'the fresh rounds are seated',
  catch: 'the left hand takes hold',
  gather: 'the left hand slides back',
};

export async function mount(container, ctx) {
  const file = async (path) => {
    const got = await fetch(`${ctx.apiBase}/plugin-assets/${encodeURIComponent(ctx.pluginId)}/${path}`, { cache: 'no-store' });
    if (!got.ok) throw new Error(`HTTP ${got.status} reading ${path}`);
    return got.text();
  };
  const ask = async (path, body) => {
    const got = await fetch(`${ctx.apiBase}/${path}`, body && { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) });
    const said = await got.json().catch(() => ({}));
    if (!got.ok) throw new Error(said.error ?? `HTTP ${got.status}`);
    return said;
  };
  const pathOf = (clip) => `${KEYS}/${clip}.motion.json`;

  const names = (await ask(`motions?dir=${encodeURIComponent(KEYS)}`)).motions.map((m) => m.id);
  const specs = await Promise.all(names.map(async (id) => JSON.parse(await file(pathOf(id)))));
  const items = specs.map(({ name, weapon: rig }) => {
    const clip = name.replace(/\.left$/, '');
    const both = names.includes(clip) && names.includes(`${clip}.left`);
    const hand = name.endsWith('.left') ? ' (left hand)' : both && rig === 'right-hand' ? ' (right hand)' : '';
    return {
      id: name,
      label: clip.replaceAll('_', ' ') + hand,
      kind: 'embedded',
      clipName: clip,
      weaponId: HOLDS[clip.split('_')[0]] ?? 'hands',
      edit: { weaponRig: `${KEYS}/rigs/${rig}.weapon-rig.json`, wrist: WRIST, easesSides: both ? [rig === 'left-hand' ? 'L' : 'R'] : undefined },
    };
  });

  /** What each open clip's file said, to notice when somebody else changes it. */
  const opened = new Map();
  const clipSpecs = {
    async open({ id }) {
      const text = await file(pathOf(id));
      opened.set(id, text);
      return JSON.parse(text);
    },
    async save({ id }, spec) {
      if ((await file(pathOf(id))) !== opened.get(id)) throw new Error(`the keys of ${id} have changed on disk since you opened it. Reload the page to start from them.`);
      let { job, logs } = await ask('tools/arms-clip-save/run', { args: { clip: id, spec: JSON.stringify(spec) } });
      while (job.status === 'queued' || job.status === 'running') {
        await new Promise((r) => setTimeout(r, 400));
        ({ job, logs } = await ask(`jobs/${job.id}`));
      }
      // bake.py says why in its last line.
      if (job.status !== 'done') throw new Error(logs?.at(-1) || job.error || job.status);
      opened.set(id, await file(pathOf(id)));
    },
    keyNote(key) {
      const cue = Object.keys(CUES).find((c) => key[c]);
      if (cue) return `At this moment ${CUES[cue]}. The game's code times it, so change the pose here but leave the key's time.`;
      if (key.sights) return 'Shots go to the middle of the view from here. Keep the sights on it.';
      return undefined;
    },
  };
  const camera = { fovDeg: 55.1, nearM: 0.02, aspect: 16 / 9, eyeAnchorM: [0, 0, 0], fpsOffset: [0, 0, 0], crosshair: true, safeZone: false };
  return ctx.mountMotionWorkspace(container, {
    title: 'Chaos FPS Studio',
    ...ctx.config,
    camera,
    characters: [{ id: 'gloves', label: 'Redgate gloves', glb: `${ATELIER}/arms/arms.glb`, camera, default: true }],
    weapons: WEAPONS,
    animations: { includeEmbedded: true, default: 'carbine_idle', items, clipSpecs },
  });
}
