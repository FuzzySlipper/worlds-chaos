import type { Check, Drawing, Lot, Placed, Prop, Rules, Spot, TownLibrary } from './styleTypes';
import { switchKey } from './styleTypes';
import { choices, directions, edges, shape, shapeOf, shapes, turns, type Pick } from './townTools';

export const number = (label: string, value: number, change: (n: number) => void, min = 0, max = 64, step = 0.25) => (
  <label>
    {label}
    <input
      type="number"
      class="cb-input"
      value={value}
      step={step}
      min={min}
      max={max}
      onChange={(e) => {
        const n = e.currentTarget.valueAsNumber;
        if (Number.isFinite(n)) change(n);
      }}
    />
  </label>
);

function Pool({
  lot,
  rules,
  report,
  setLot,
}: {
  lot: Lot;
  rules: Rules;
  report: Check;
  setLot: (v: Partial<Lot>) => void;
}) {
  const all = report.inventory.buildings;
  const valid = choices(lot, rules, report);
  const fixed = !!lot.building;
  const scope = lot.set ? (rules.sets[lot.set]?.buildings ?? []) : Object.keys(all);
  const eligible = scope.filter((key) => all[key] && (!lot.kind || all[key].kind === lot.kind));
  return (
    <>
      <h4>Building choice</h4>
      <label class="ss-check">
        <input type="checkbox" checked={lot.enterable ?? false}
          onChange={(e) => setLot({ enterable: e.currentTarget.checked })} />
        Playable interior in the valley
      </label>
      {lot.enterable && <small>Choose furnished homes. Keep the plot name stable for saved doors and damage.</small>}
      <div class="tb-row">
        <button
          class="cb-btn"
          aria-pressed={fixed}
          onClick={() =>
            setLot({ building: valid[0] ?? eligible[0] ?? Object.keys(all)[0], kind: '', set: '', choices: [] })
          }
        >
          Fixed house
        </button>
        <button
          class="cb-btn"
          aria-pressed={!fixed}
          onClick={() =>
            setLot({
              building: '',
              set: Object.keys(rules.sets).find((k) => rules.sets[k].buildings.includes(lot.building!)) || '',
            })
          }
        >
          Pool
        </button>
      </div>
      {fixed ? (
        <label>
          House
          <select
            class="cb-select"
            value={lot.building}
            onChange={(e) => setLot({ building: e.currentTarget.value })}
          >
            {Object.entries(all).map(([key, b]) => (
              <option value={key}>
                {b.name} · {b.width.toFixed(2)} × {b.depth.toFixed(2)}
              </option>
            ))}
          </select>
        </label>
      ) : (
        <>
          <label>
            From set
            <select
              class="cb-select"
              value={lot.set ?? ''}
              onChange={(e) => setLot({ set: e.currentTarget.value, kind: '', choices: [] })}
            >
              <option value="">All sets</option>
              {Object.entries(rules.sets).map(([key, s]) => (
                <option value={key}>{s.name}</option>
              ))}
            </select>
          </label>
          <label>
            Kind
            <select
              class="cb-select"
              value={lot.kind ?? ''}
              onChange={(e) => setLot({ kind: e.currentTarget.value, choices: [] })}
            >
              <option value="">Any kind</option>
              {[...new Set(scope.map((k) => all[k]?.kind).filter(Boolean))].sort().map((k) => (
                <option>{k}</option>
              ))}
            </select>
          </label>
          <small>{valid.length} fit · With no boxes ticked, use all fitting houses from this set or kind.</small>
          <div class="tb-candidates">
            {eligible.map((k) => (
              <label class="ss-check">
                <input
                  type="checkbox"
                  checked={lot.choices?.includes(k) ?? false}
                  onChange={() => setLot({ choices: switchKey(lot.choices ?? [], k) })}
                />
                <span>
                  {all[k].name}
                  <small>
                    {all[k].width.toFixed(2)} × {all[k].depth.toFixed(2)} m{' '}
                    {all[k].width > lot.width || all[k].depth > lot.depth ? ' · too large' : ''}
                  </small>
                </span>
              </label>
            ))}
          </div>
        </>
      )}
      {fixed && all[lot.building!] && (
        <button
          class="cb-btn"
          onClick={() => {
            const b = all[lot.building!];
            setLot({ width: Math.ceil(b.width * 4) / 4, depth: Math.ceil(b.depth * 4) / 4 });
          }}
        >
          Fit plot to eaves
        </button>
      )}
    </>
  );
}
interface Props {
  b: Drawing;
  lib: TownLibrary;
  rules: Rules;
  report: Check;
  pick?: Pick;
  choose: (p?: Pick) => void;
  patch: (v: Partial<Drawing>) => void;
  library: (v: Partial<TownLibrary>) => void;
  remove: () => void;
  duplicate: () => void;
}
export function TownInspect({ b, lib, rules, report, pick, choose, patch, library, remove, duplicate }: Props) {
  const p = pick && b[pick.layer][pick.index];
  if (pick && p) {
    function update(value: Partial<Placed & Lot & Prop & Spot>) {
      patch({ [pick!.layer]: b[pick!.layer].map((o, i) => (i === pick!.index ? { ...o, ...value } : o)) });
    }
    return (
      <>
        <div class="tb-row">
          <button class="cb-btn" onClick={() => choose()}>
            ← Block
          </button>
          <h3>{pick.layer === 'plots' ? 'Plot' : pick.layer === 'props' ? 'Prop' : 'Spot'}</h3>
        </div>
        <label>
          Name
          <input class="cb-input" value={p.name} onChange={(e) => update({ name: e.currentTarget.value.trim() })} />
        </label>
        <div class="tb-pair">
          {number('East · m', p.x, (x) => update({ x }))}
          {number('South · m', p.z, (z) => update({ z }))}
        </div>
        <label>
          Facing
          <select
            class="cb-select"
            value={p.facing}
            onChange={(e) => update({ facing: Number(e.currentTarget.value) })}
          >
            {directions.map((d, i) => (
              <option value={i}>{d}</option>
            ))}
          </select>
        </label>
        {pick.layer === 'plots' ? (
          <>
            <div class="tb-pair">
              {number('Width · m', (p as Lot).width, (width) => update({ width }), 1)}
              {number('Depth · m', (p as Lot).depth, (depth) => update({ depth }), 1)}
            </div>
            <Pool lot={p as Lot} rules={rules} report={report} setLot={update} />
          </>
        ) : pick.layer === 'props' ? (
          <label>
            Prop
            <select
              class="cb-select"
              value={(p as Prop).kind}
              onChange={(e) => update({ kind: e.currentTarget.value })}
            >
              {Object.entries(report.propSizes).map(([key, size]) => (
                <option value={key}>
                  {key} · {size.width} × {size.depth} m
                </option>
              ))}
            </select>
          </label>
        ) : (
          <>
            <label>
              Activity
              <input
                class="cb-input"
                value={(p as Spot).use}
                onChange={(e) => update({ use: e.currentTarget.value })}
              />
            </label>
            <label>
              For whom
              <input
                class="cb-input"
                value={(p as Spot).who}
                onChange={(e) => update({ who: e.currentTarget.value })}
              />
            </label>
          </>
        )}
        <div class="tb-row">
          <button class="cb-btn" onClick={() => update({ facing: (p.facing + 1) % 4 })}>
            Rotate
          </button>
          <button class="cb-btn" onClick={duplicate}>
            Duplicate
          </button>
          <button class="cb-btn danger" onClick={remove}>
            Delete
          </button>
        </div>
      </>
    );
  }
  return (
    <>
      <h3>Block rules</h3>
      <label>
        Name
        <input class="cb-input" value={b.name} onChange={(e) => patch({ name: e.currentTarget.value })} />
      </label>
      <label>
        Use in town
        <select class="cb-select" value={b.zone ?? ''} onChange={(e) => patch({ zone: e.currentTarget.value })}>
          <option value="">Ordinary layout</option>
          <option value="market">Market square</option>
          <option value="centre">Market approach</option>
          <option value="edge">Outskirts &amp; ordinary layouts</option>
          <option value="named">Named layouts only</option>
        </select>
      </label>
      <label>
        Street shape
        <select class="cb-select" value={shapeOf(b)} onChange={(e) => patch(shape(b, e.currentTarget.value))}>
          {Object.keys(shapes).map((k) => (
            <option>{k}</option>
          ))}
        </select>
      </label>
      <div class="tb-pair">
        {directions.map((d, i) => (
          <label>
            {d}
            <select
              class="cb-select"
              value={b.sides[i]}
              onChange={(e) => patch({ sides: b.sides.map((k, j) => (i === j ? e.currentTarget.value : k)) })}
            >
              {edges.map((k) => (
                <option>{k}</option>
              ))}
            </select>
          </label>
        ))}
      </div>
      <label class="ss-check">
        <input type="checkbox" checked={!!b.square} onChange={() => patch({ square: !b.square })} /> Route around a
        square
      </label>
      <details>
        <summary>Boundary pairings</summary>
        <small>Matching edges always connect. Allow additional pairs across the catalogue.</small>
        {['open/closed', 'open/water', 'closed/water'].map((join) => (
          <label class="ss-check">
            <input
              type="checkbox"
              checked={lib.joins?.includes(join) ?? false}
              onChange={() => library({ joins: switchKey(lib.joins ?? [], join) })}
            />
            {join.replace('/', ' + ')}
          </label>
        ))}
      </details>
      <h4>Allowed orientations</h4>
      <div class="tb-turns">
        {turns.map((t) => (
          <label class="ss-check">
            <input
              type="checkbox"
              checked={b.turns.includes(t)}
              onChange={() =>
                patch({ turns: b.turns.includes(t) ? b.turns.filter((k) => k !== t) : [...b.turns, t].sort() })
              }
            />
            {t >= 4 ? '↕' : ''}
            {(t % 4) * 90}°
          </label>
        ))}
      </div>
      <small>↕ mirrors north and south before rotation. Houses stay right-handed.</small>
      <h4>Occurrences per town</h4>
      <div class="tb-pair">
        {number('Minimum', b.minimum ?? 0, (minimum) => patch({ minimum }), 0, 9, 1)}
        <label>
          Maximum
          <input
            class="cb-input"
            value={b.maximum ?? ''}
            type="number"
            min="0"
            max="9"
            placeholder="Any"
            onChange={(e) =>
              patch({ maximum: e.currentTarget.value === '' ? undefined : e.currentTarget.valueAsNumber })
            }
          />
        </label>
      </div>
      <details open>
        <summary>Style sets</summary>
        {Object.entries(rules.sets).map(([k, s]) => (
          <label class="ss-check">
            <input
              type="checkbox"
              checked={b.sets.includes(k)}
              onChange={() => patch({ sets: switchKey(b.sets, k) })}
            />
            {s.name}
          </label>
        ))}
      </details>
      <div class="tb-row">
        <button class="cb-btn" onClick={duplicate}>
          Duplicate block
        </button>
        <button class="cb-btn danger" onClick={remove}>
          Remove
        </button>
      </div>
    </>
  );
}
