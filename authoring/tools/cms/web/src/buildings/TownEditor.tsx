import { useEffect, useRef, useState } from 'preact/hooks';
import type { JSX } from 'preact';
import { BlockSizeStudy } from './BlockSizeStudy';
import { BlockMap, TownMap } from './TownMap';
import { TownInspect } from './TownInspect';
import type { StyleApi } from './StylePreview';
import {
  nextId,
  type Check,
  type Drawing,
  type Point,
  type Rules,
  type TownLibrary,
  type TownPlan,
} from './styleTypes';
import { grounds, shape, shapeOf, spun, turns, type Pick, type Tool } from './townTools';

interface Props {
  rules: Rules;
  report: Check;
  api: StyleApi;
  busy: boolean;
  error: string;
  locked: boolean;
  dirty: boolean;
  saved: string;
  change: (next: TownLibrary) => void;
  showRows: () => void;
  save: () => Promise<void>;
  reload: () => Promise<void>;
}
type Mode = 'draw' | 'town' | 'sizes';
const modes = { draw: 'Draw block', town: 'Seeded town', sizes: 'Compare sizes' };
const tools = { select: 'Move', ground: 'Ground', plots: 'Plot', props: 'Prop', spots: 'Spot' };
const snap = (v: number) => Math.round(4 * v) / 4;
type Pointer = JSX.TargetedPointerEvent<SVGSVGElement>;
interface Drag {
  pick?: Pick;
  from: Point;
  draft: Drawing;
  draw: boolean;
}

export function TownEditor({
  rules,
  report,
  api,
  busy,
  error,
  locked,
  dirty,
  saved,
  change,
  showRows,
  save,
  reload,
}: Props) {
  const lib: TownLibrary = rules.town ?? { side: 28, blocks: {} };
  const s = lib.side;
  const [mode, setMode] = useState<Mode>('draw');
  const [key, setKey] = useState(Object.keys(lib.blocks)[0] ?? '');
  const id = lib.blocks[key] ? key : (Object.keys(lib.blocks)[0] ?? '');
  const b = lib.blocks[id];
  const [tool, setTool] = useState<Tool>('select');
  const [pick, choose] = useState<Pick>();
  const [brush, setBrush] = useState('g');
  const [prop, setProp] = useState('bench');
  const [orientation, setOrientation] = useState(0);
  const [grid, setGrid] = useState(true),
    [labels, setLabels] = useState(true);
  const [draft, setDraft] = useState<Drawing>();
  const drag = useRef<Drag>();
  const [past, setPast] = useState<TownLibrary[]>([]),
    [future, setFuture] = useState<TownLibrary[]>([]);
  const [seed, setSeed] = useState(7);
  const [area, setArea] = useState(Object.keys(lib.quarters ?? {})[0] ?? '3');
  const quarter = lib.quarters?.[area];
  const allowed = quarter?.choices && new Set(Object.values(quarter.choices).flat());
  const rows = quarter ? quarter.rows.length : Number(area);
  const [tiers, setTiers] = useState(false),
    [pin, setPin] = useState(false);
  const [style, changeStyle] = useState(b?.sets[0] ?? Object.keys(rules.sets)[0]);
  function setStyle(next: string) {
    if (style === next) return;
    changeStyle(next);
    setArea(lib.quarters?.[next] ? next : next === 'winter_porte' ? 'ferry' : '3');
    setTiers(['heights', 'celestial', 'winter_porte'].includes(next));
    setPin(false);
  }
  const [plan, setPlan] = useState<TownPlan>();
  const [working, setWorking] = useState('');
  const [message, setMessage] = useState('');
  const [issues, setIssues] = useState(report.problems);
  const [creating, setCreating] = useState(false),
    [title, setTitle] = useState('');
  const [filter, setFilter] = useState('');
  const [hover, setHover] = useState<Point>();
  const pending = busy || !!working;
  const blocks = Object.entries(lib.blocks);
  function resetView() {
    drag.current = undefined;
    setDraft(undefined);
    choose(undefined);
    setTool('select');
    setHover(undefined);
  }
  function select(next: string, t = 0) {
    setKey(next);
    setOrientation(t);
    resetView();
    setMode('draw');
    setCreating(false);
    if (next !== id || t !== orientation) {
      setPlan(undefined);
      setPin(false);
      setMessage('');
    }
    const local = lib.blocks[next]?.sets[0];
    if (local && rules.sets[local]) setStyle(local);
  }
  function clearReport() {
    setPlan(undefined);
    setMessage('');
    setIssues([]);
  }
  function apply(next: TownLibrary) {
    if (JSON.stringify(next) === JSON.stringify(lib)) return;
    setPast([...past.slice(-79), lib]);
    setFuture([]);
    clearReport();
    change(next);
  }
  function library(part: Partial<TownLibrary>) {
    apply({ ...lib, ...part });
  }
  function patch(part: Partial<Drawing>) {
    library({ blocks: { ...lib.blocks, [id]: { ...b, ...part } } });
  }
  function undo(redo: boolean) {
    const list = redo ? future : past;
    if (!list.length || pending) return;
    if (redo) {
      setFuture(future.slice(0, -1));
      setPast([...past, lib]);
    } else {
      setPast(past.slice(0, -1));
      setFuture([...future, lib]);
    }
    change(list[list.length - 1]);
    clearReport();
    resetView();
  }
  useEffect(() => {
    setIssues(report.problems);
    setPlan(undefined);
    setMessage('');
  }, [saved, report]);
  useEffect(() => {
    const keys = (e: KeyboardEvent) => {
      if (mode !== 'draw' || (e.target as Element)?.closest('input,textarea,select,[contenteditable=true]')) return;
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'z') {
        e.preventDefault();
        undo(e.shiftKey);
      } else if (e.key === 'Escape') resetView();
      else if (!pending && e.key === 'Delete' && pick) {
        e.preventDefault();
        remove();
      }
    };
    window.addEventListener('keydown', keys);
    return () => window.removeEventListener('keydown', keys);
  });
  function create() {
    const name = title.trim();
    if (!name) return;
    const k = nextId(name, lib.blocks);
    const block: Drawing = shape(
      {
        name,
        sets: [filter || style],
        turns,
        sides: [],
        plots: [],
        props: [],
        spots: [],
        ground: [],
      },
      'Straight',
    );
    library({ blocks: { ...lib.blocks, [k]: block } });
    select(k);
    setTitle('');
    if (filter) setStyle(filter);
  }
  function remove() {
    if (pick) {
      const list = b[pick.layer].filter((_, i) => i !== pick.index);
      patch({ [pick.layer]: list });
      choose(undefined);
    } else if (blocks.length > 1 && confirm('Remove “' + b.name + '” from the town library?')) {
      const rest = { ...lib.blocks };
      delete rest[id];
      library({ blocks: rest });
      select(Object.keys(rest)[0]);
    }
  }
  function unique(base: string) {
    const taken = Object.fromEntries([...b.plots, ...b.props, ...b.spots].map((v) => [v.name, true]));
    return nextId(base, taken);
  }
  function duplicate() {
    if (!pick) {
      const k = nextId(id + '_copy', lib.blocks);
      library({ blocks: { ...lib.blocks, [k]: { ...b, name: b.name + ' copy', minimum: 0 } } });
      select(k);
      return;
    }
    const obj = b[pick.layer][pick.index];
    const list = [...b[pick.layer], { ...obj, x: obj.x + 0.5, z: obj.z + 0.5, name: unique(obj.name) }];
    patch({ [pick.layer]: list });
    choose({ ...pick, index: list.length - 1 });
  }
  function point(e: Pointer) {
    const a = e.currentTarget.getScreenCTM()!.inverse();
    const p = new DOMPoint(e.clientX, e.clientY).matrixTransform(a);
    return spun({ x: p.x, z: p.y }, s, orientation, true);
  }
  function stroke(old: Drawing, a: Point, z: Point) {
    const list = old.ground.length ? [...old.ground] : Array<string>(s).fill('.'.repeat(s));
    const n = Math.max(1, Math.ceil(2 * Math.hypot(a.x - z.x, a.z - z.z)));
    for (let i = 0; i <= n; i++) {
      const x = Math.floor(a.x + ((z.x - a.x) * i) / n),
        y = Math.floor(a.z + ((z.z - a.z) * i) / n);
      if (x < 0 || y < 0 || x >= s || y >= s) continue;
      list[y] = list[y].slice(0, x) + brush + list[y].slice(x + 1);
    }
    return { ...old, ground: list };
  }
  function down(e: Pointer) {
    if (pending || e.button !== 0 || drag.current) return;
    e.preventDefault();
    const from = point(e);
    if (from.x < 0 || from.z < 0 || from.x > s || from.z > s) return;
    const p = { x: snap(from.x), z: snap(from.z), facing: 0 };
    if (tool === 'props' || tool === 'plots' || tool === 'spots') {
      const obj =
        tool === 'props'
          ? { ...p, kind: prop, name: unique(prop) }
          : tool === 'spots'
            ? { ...p, name: unique('spot'), use: 'meet', who: 'resident' }
            : { ...p, name: unique('lot'), width: 10, depth: 9.5, set: b.sets[0] ?? style };
      const group = [...b[tool], obj];
      patch({ [tool]: group });
      choose({ layer: tool, index: group.length - 1 });
      setTool('select');
      return;
    }
    const item = (e.target as Element).closest<SVGGElement>('[data-layer]');
    const hit: Pick | undefined =
      item && tool === 'select'
        ? { layer: item.dataset.layer as Pick['layer'], index: Number(item.dataset.index) }
        : undefined;
    choose(hit);
    if (!hit && tool !== 'ground') return;
    e.currentTarget.setPointerCapture(e.pointerId);
    const tmp = tool === 'ground' ? stroke(b, from, from) : b;
    drag.current = { from, pick: hit, draft: tmp, draw: tool === 'ground' };
    setDraft(tmp);
  }
  function move(e: Pointer) {
    const a = point(e);
    setHover({ x: snap(a.x), z: snap(a.z) });
    const d = drag.current;
    if (!d) return;
    if (d.draw) {
      d.draft = stroke(d.draft, d.from, a);
      d.from = a;
    } else if (d.pick) {
      const { layer, index } = d.pick;
      d.draft = {
        ...b,
        [layer]: b[layer].map((v, i) =>
          i !== index ? v : { ...v, x: snap(v.x + a.x - d.from.x), z: snap(v.z + a.z - d.from.z) },
        ),
      };
    }
    setDraft(d.draft);
  }
  function commitDrag() {
    if (drag.current) patch(drag.current.draft);
    drag.current = undefined;
    setDraft(undefined);
  }
  async function check(preview = false, draw = seed) {
    setWorking(preview ? 'Laying out the town…' : 'Checking plots and routes…');
    clearReport();
    try {
      const next = await api<Check>('/api/styles/' + (preview ? 'town' : 'check'), {
        method: 'POST',
        body: JSON.stringify({
          rules, set: style, seed: draw, tiers,
          ...(quarter ? { quarter: area } : { rows, pin: pin ? id : '', turn: orientation }),
        }),
      });
      setIssues(next.problems);
      if (next.ok)
        setMessage(
          preview
            ? 'Seed ' + draw + ' · ' + next.preview!.houses.length + ' houses'
            : 'All blocks and frontages passed',
        );
      if (preview) setPlan(next.preview ?? undefined);
    } catch (e) {
      setMessage(String(e));
    } finally {
      setWorking('');
    }
  }
  const inspect = { b, lib, rules, report, pick, choose, patch, library, remove, duplicate };
  const clearPlan = () => {
    setPlan(undefined);
    setMessage('');
    setIssues([]);
  };
  const command = quarter
    ? ['chaos.market', seed, style, area, tiers].join(' ')
    : ['chaos.town.plan', seed, style, rows, tiers, pin ? id : 'auto', pin ? orientation : 0].join(' ');
  return (
    <div class="ss-layout tb-wrap">
      <aside class="ss-nav tb-nav">
        <div class="tb-row">
          <h3>Town blocks</h3>
          <small>
            {blocks.length} · {s} m
          </small>
        </div>
        <button class="cb-btn" onClick={showRows}>
          Frontages · {Object.keys(rules.blocks).length} →
        </button>
        <select
          class="cb-select"
          value={filter}
          aria-label="Filter blocks by style set"
          onChange={(e) => {
            const chosen = e.currentTarget.value;
            setFilter(chosen);
            const first = blocks.find(([, v]) => v.sets.includes(chosen));
            if (first) select(first[0]);
            if (chosen) setStyle(chosen);
            clearPlan();
          }}
        >
          <option value="">All style sets</option>
          {Object.entries(rules.sets).map(([k, v]) => (
            <option value={k}>
              {v.name} ({blocks.filter(([, block]) => block.sets.includes(k)).length})
            </option>
          ))}
        </select>
        {filter && !blocks.some(([, v]) => v.sets.includes(filter)) && (
          <small>No blocks in this set. Create one below or assign the open drawing here.</small>
        )}
        {blocks
          .filter(([, v]) => !filter || v.sets.includes(filter))
          .map(([k, v]) => (
            <button key={k} class="ss-item" aria-pressed={k === id} disabled={pending} onClick={() => select(k)}>
              <svg viewBox={'0 0 ' + s + ' ' + s} aria-hidden="true">
                <BlockMap b={v} s={s} t={0} rules={rules} report={report} small />
              </svg>
              <span>
                <strong>{v.name}</strong>
                <small>
                  {shapeOf(v)} · {v.plots.length} plots{v.zone ? ' · ' + v.zone : ''}
                </small>
              </span>
            </button>
          ))}
        {creating ? (
          <form
            onSubmit={(e) => {
              e.preventDefault();
              create();
            }}
            class="tb-new"
          >
            <input
              class="cb-input"
              value={title}
              required
              placeholder="Block name"
              aria-label="New block name"
              onInput={(e) => setTitle(e.currentTarget.value)}
            />
            <button class="cb-btn primary" disabled={pending}>
              Create
            </button>
            <button type="button" class="cb-btn" onClick={() => setCreating(false)}>
              Cancel
            </button>
          </form>
        ) : (
          <button class="cb-btn" disabled={pending} onClick={() => setCreating(true)}>
            + New block
          </button>
        )}
      </aside>
      <div class="tb-main">
        <div class="tb-bar">
          {Object.entries(modes).map(([k, n]) => (
            <button
              class="cb-btn"
              aria-pressed={mode === k}
              onClick={() => {
                resetView();
                setMode(k as Mode);
              }}
            >
              {n}
            </button>
          ))}
          <span style={{ flex: 1 }} />
          <button class="cb-btn" disabled={!past.length || pending} onClick={() => undo(false)}>
            Undo
          </button>
          <button class="cb-btn" disabled={!future.length || pending} onClick={() => undo(true)}>
            Redo
          </button>
        </div>
        {mode === 'sizes' ? (
          <BlockSizeStudy style={style} report={report} rules={rules} />
        ) : (
          <div class="tb-desk">
            {mode === 'draw' && b ? (
              <div class="tb-board">
                <div class="tb-bar">
                  <h2>{b.name}</h2>
                  <select
                    class="cb-select"
                    aria-label="View orientation"
                    value={orientation}
                    onChange={(e) => {
                      setOrientation(Number(e.currentTarget.value));
                      clearPlan();
                    }}
                  >
                    {turns.map((t) => (
                      <option value={t}>
                        {t >= 4 ? 'Mirror · ' : ''}
                        {(t % 4) * 90}°{!b.turns.includes(t) ? ' · excluded' : ''}
                      </option>
                    ))}
                  </select>
                </div>
                <div class="tb-row tb-tools">
                  {Object.entries(tools).map(([k, v]) => (
                    <button
                      class="cb-btn"
                      aria-pressed={tool === k}
                      onClick={() => {
                        setTool(k as Tool);
                        choose(undefined);
                      }}
                    >
                      {k === 'select' || k === 'ground' ? v : '+ ' + v}
                    </button>
                  ))}
                  {tool === 'props' && (
                    <select
                      aria-label="Prop to place"
                      class="cb-select"
                      value={prop}
                      onChange={(e) => setProp(e.currentTarget.value)}
                    >
                      {Object.keys(report.propSizes).map((k) => (
                        <option>{k}</option>
                      ))}
                    </select>
                  )}
                </div>
                {tool === 'ground' && (
                  <div class="tb-row tb-brush">
                    {Object.entries(grounds).map(([k, [n, c]]) => (
                      <button class="cb-btn" aria-pressed={brush === k} onClick={() => setBrush(k)}>
                        <i style={{ background: c }} />
                        {n}
                      </button>
                    ))}
                  </div>
                )}
                <div class="tb-canvas">
                  <svg
                    class={'tb-map ' + (tool === 'select' ? 'tb-select' : 'tb-paint')}
                    viewBox={[-0.5, -0.5, s + 1, s + 1].join(' ')}
                    aria-label="Edit block plan"
                    onPointerDown={down}
                    onPointerMove={move}
                    onPointerUp={commitDrag}
                    onPointerLeave={() => setHover(undefined)}
                    onLostPointerCapture={commitDrag}
                    onPointerCancel={() => resetView()}
                  >
                    <BlockMap b={draft ?? b} {...{ s, rules, report, pick, grid, labels }} t={orientation} />
                  </svg>
                </div>
                <div class="tb-bar tb-under">
                  <span>↑ North · {s} m</span>
                  <label class="ss-check">
                    <input type="checkbox" checked={grid} onChange={() => setGrid(!grid)} />
                    Grid
                  </label>
                  <label class="ss-check">
                    <input type="checkbox" checked={labels} onChange={() => setLabels(!labels)} />
                    Labels
                  </label>
                  <span>{hover ? hover.x + ' E · ' + hover.z + ' S' : '¼ m snap'}</span>
                </div>
                <div class="tb-hint">
                  {tool === 'select'
                    ? 'Drag to move. Yellow triangles mark doors, pink markers show activities.'
                    : tool === 'ground'
                      ? 'Paint one-metre tiles. Auto restores the surface for this shape.'
                      : 'Click the plan to place a ' +
                        (tool === 'props' ? prop : tool === 'plots' ? 'plot' : 'spot') +
                        '.'}
                </div>
              </div>
            ) : (
              <div class="tb-board">
                <div class="tb-bar">
                  <h2>{plan ? quarter?.name ?? rules.sets[plan.set].name : 'Town preview'}</h2>
                  {plan && (
                    <small>
                      {plan.houses.length} houses · {plan.steps.length} stairs · {plan.entrances} exits
                    </small>
                  )}
                </div>
                <div class="tb-canvas">
                  {plan ? (
                    <TownMap rules={rules} report={report} plan={plan} choose={select} />
                  ) : (
                    <div class="ss-blank">
                      {working || 'Choose a seed and lay out a town from the current drawings.'}
                    </div>
                  )}
                </div>
                {plan && <div class="tb-hint">Click a cell to open its drawing at the placed orientation.</div>}
              </div>
            )}
            <fieldset class="tb-inspect" disabled={pending}>
              {mode === 'draw' && b ? (
                <>
                  <TownInspect {...inspect} />
                  <details open>
                    <summary>Contents</summary>
                    {(['plots', 'props', 'spots'] as const).map((layer) =>
                      b[layer].map((obj, i) => (
                        <button
                          class="cb-btn"
                          aria-pressed={pick?.layer === layer && pick.index === i}
                          onClick={() => {
                            setTool('select');
                            choose({ layer, index: i });
                          }}
                        >
                          {obj.name}
                        </button>
                      )),
                    )}
                  </details>
                </>
              ) : (
                <>
                  <h3>Town rules</h3>
                  <label>
                    Style set
                    <select
                      class="cb-select"
                      value={style}
                      onChange={(e) => {
                        setStyle(e.currentTarget.value);
                        clearPlan();
                      }}
                    >
                      {Object.entries(rules.sets).map(([k, v]) => (
                        <option value={k}>{v.name}</option>
                      ))}
                    </select>
                  </label>
                  <small>
                    {blocks.filter(([k, v]) => v.sets.includes(style) && (allowed ? allowed.has(k)
                      : quarter ? v.zone && v.zone !== 'named' : !v.zone || v.zone === 'edge')).length}
                    {' '}matching drawings
                  </small>
                  <label>
                    Layout
                    <select
                      class="cb-select"
                      value={area}
                      onChange={(e) => {
                        setArea(e.currentTarget.value);
                        if (e.currentTarget.value === 'ferry') setTiers(true);
                        clearPlan();
                      }}
                    >
                      {Object.entries(lib.quarters ?? {}).filter(([, q]) => q.choices
                        ? Object.values(q.choices).flat().some((k) => lib.blocks[k]?.sets.includes(style))
                        : blocks.some(([, v]) => v.sets.includes(style) && v.zone === 'market')).map(([k, q]) => (
                        <option value={k}>District · {q.name}</option>
                      ))}
                      <option value="3">Ordinary · 3 × 3</option>
                      <option value="2">Ordinary · 3 × 2</option>
                    </select>
                  </label>
                  <label>
                    Seed
                    <input type="number" class="cb-input" value={seed} step="1" onChange={(e) => {
                      setSeed(Math.trunc(Number(e.currentTarget.value)));
                      clearPlan();
                    }} />
                  </label>
                  <label class="ss-check">
                    <input
                      type="checkbox"
                      checked={tiers}
                      onChange={() => {
                        setTiers(!tiers);
                        clearPlan();
                      }}
                    />
                    Rise 1.5 m per row
                  </label>
                  {!quarter && <label class="ss-check">
                    <input
                      type="checkbox"
                      checked={pin}
                      onChange={() => {
                        setPin(!pin);
                        clearPlan();
                      }}
                    />
                    Pin {b?.name} in cell 5
                  </label>}
                  <div class="tb-row">
                    <button class="cb-btn primary" onClick={() => check(true)}>
                      Lay out town
                    </button>
                    <button
                      class="cb-btn"
                      onClick={() => {
                        setSeed(seed + 1);
                        void check(true, seed + 1);
                      }}
                    >
                      Next seed
                    </button>
                  </div>
                  {plan && (
                    <>
                      <small>Turquoise marks a playable door in the valley.</small>
                      {quarter && area === style && (
                        <>
                          <small>Valley · local terrain and seed</small>
                          <code class="tb-command">chaos.goto {style}</code>
                        </>
                      )}
                      {area === 'ferry' && (
                        <>
                          <small>Valley · world seed, local slope, road and ferry</small>
                          <code class="tb-command">chaos.goto porte</code>
                        </>
                      )}
                      <small>{dirty ? 'Save the draft before visiting in game.' : 'Isolated block study'}</small>
                      <code class="tb-command">{command}</code>
                      <h4>Selected blocks</h4>
                      {plan.cells.map((c) => (
                        <button class="cb-btn tb-cell" onClick={() => select(c.id, c.turn)}>
                          {1 + c.x + c.z * plan.columns} · {lib.blocks[c.id].name} · {c.turn >= 4 ? '↕' : ''}
                          {(c.turn % 4) * 90}°
                        </button>
                      ))}
                      <details>
                        <summary>House list</summary>
                        {plan.houses.map((h) => (
                          <small>
                            {h.z * plan.columns + h.x + 1} · {h.plot} · {report.inventory.buildings[h.id]?.name}
                          </small>
                        ))}
                      </details>
                    </>
                  )}
                </>
              )}
            </fieldset>
          </div>
        )}
        {(issues.length > 0 || error) && (
          <div class="tb-issues" role="alert">
            {error}
            {issues.map((p) => {
              const block = p.where.split('.')[2];
              return (
                <button
                  onClick={() => {
                    if (block && lib.blocks[block]) select(block);
                  }}
                >
                  {p.where} · {p.message}
                </button>
              );
            })}
          </div>
        )}
        <div class="ss-bottom">
          <div role="status">
            {working ||
              (busy
                ? 'Checking…'
                : (message ? message + ' · ' : '') + (dirty ? 'Unsaved changes' : 'Saved · ' + s + ' m blocks'))}
          </div>
          <button
            class="cb-btn"
            disabled={pending}
            onClick={() => {
              if (!dirty || confirm('Discard unsaved edits?')) {
                setPast([]);
                setFuture([]);
                resetView();
                void reload();
              }
            }}
          >
            Reload
          </button>
          <button class="cb-btn" disabled={pending} onClick={() => check()}>
            Check
          </button>
          <button
            class="cb-btn primary"
            disabled={locked || pending || !dirty}
            title={locked ? 'Unlock main in the header to save' : ''}
            onClick={save}
          >
            Save sets &amp; blocks
          </button>
        </div>
      </div>
    </div>
  );
}
