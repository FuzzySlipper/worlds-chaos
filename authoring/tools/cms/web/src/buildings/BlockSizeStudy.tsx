import { useState } from 'preact/hooks';
import type { Check, Rules } from './styleTypes';

export function BlockSizeStudy({ report, rules, style }: { report: Check; rules: Rules; style: string }) {
  const houses = report.inventory.buildings;
  const [example, setExample] = useState('home/packet');
  const [side, setSide] = useState(28);
  const model = houses[example] ?? Object.values(houses)[0];
  return (
    <div class="tb-measure">
      <h2>Compare block sizes</h2>
      <div class="tb-row">
        <label>
          Building{' '}
          <select class="cb-select" value={example} onChange={(e) => setExample(e.currentTarget.value)}>
            {Object.entries(houses).map(([key, o]) => (
              <option value={key}>
                {o.name} · {o.width} × {o.depth} m
              </option>
            ))}
          </select>
        </label>
        <label>
          Compare 24 m with{' '}
          <select class="cb-select" value={side} onChange={(e) => setSide(Number(e.currentTarget.value))}>
            {[26, 28, 30, 32, 36].map((s) => (
              <option value={s}>{s} m</option>
            ))}
          </select>
        </label>
      </div>
      <p>Same scale throughout. Each road is 4 m wide with 1 m of paving on either side. Footprints include eaves.</p>
      <div class="tb-comparison">
        {[24, side].map((s) => {
          const lot = (s - 6) / 2;
          const fits = (k: string) => houses[k].depth <= lot;
          const corner = (k: string) => fits(k) && houses[k].width <= lot;
          const keys = Object.keys(houses);
          const members = rules.sets[style]?.buildings.filter((k) => houses[k]) ?? [];
          const m = s / 2,
            offset = (side - s) / 2,
            ok = model.width <= lot && model.depth <= lot;
          return (
            <section>
              <h3>
                {s} m block · {lot} m deep plots
              </h3>
              <svg viewBox={[-1, -1, side + 2, side + 2].join(' ')} role="img" aria-label={s + ' metre comparison'}>
                <g transform={'translate(' + offset + ' ' + offset + ')'}>
                  <rect width={s} height={s} fill="#70886b" />
                  {['', 'rotate(90 ' + m + ' ' + m + ')'].map((transform) => (
                    <g transform={transform}>
                      <rect x={lot} width="6" height={s} fill="#dbcaac" />
                      <rect x={lot + 1} width="4" height={s} fill="#85818a" />
                    </g>
                  ))}
                  <rect x={lot + 1} y={lot + 1} width="4" height="4" fill="#85818a" />
                  {[0, 1, 2, 3].map((i) => (
                    <g transform={'rotate(' + i * 90 + ' ' + m + ' ' + m + ')'}>
                      <rect
                        x={(lot - model.width) / 2}
                        y={lot - model.depth}
                        width={model.width}
                        height={model.depth}
                        fill="#365959"
                        stroke={ok ? '#e3c294' : '#fe755b'}
                        stroke-width=".19"
                      />
                      <path
                        d={
                          'M0 ' +
                          (lot - model.depth) +
                          'L' +
                          lot / 2 +
                          ' ' +
                          (lot - model.depth / 2) +
                          'L' +
                          lot +
                          ' ' +
                          (lot - model.depth)
                        }
                        stroke="#c2ae8b"
                        fill="none"
                        stroke-width=".1"
                      />
                      <path d={'M' + (lot / 2 - 1) + ' ' + lot + 'h2l-1 .8z'} fill="#fed178" />
                      <rect
                        width={lot}
                        height={lot}
                        fill="none"
                        stroke="#fff1c5"
                        stroke-width=".12"
                        stroke-dasharray=".36 .18"
                      />
                    </g>
                  ))}
                </g>
              </svg>
              <strong>
                {ok
                  ? 'Fits with ' + (lot - Math.max(model.width, model.depth)) + ' m to spare'
                  : 'Over by ' + (Math.max(model.width, model.depth) - lot) + ' m'}{' '}
                at the corner
              </strong>
              <p>
                {keys.filter(fits).length}/{keys.length} fit a street side · {keys.filter(corner).length}/
                {keys.length} fit a corner
              </p>
              <small>
                {rules.sets[style]?.name} · {members.filter(corner).length}/{members.length} fit a corner
              </small>
            </section>
          );
        })}
      </div>
      <h4>Full catalogue</h4>
      <table>
        <thead>
          <tr>
            <th>Building</th>
            <th>Width × depth</th>
            <th>24 m</th>
            <th>{side} m</th>
          </tr>
        </thead>
        <tbody>
          {Object.entries(houses).map(([key, h]) => (
            <tr>
              <td>
                <button class="cb-btn" aria-pressed={example === key} onClick={() => setExample(key)}>
                  {h.name}
                </button>
              </td>
              <td>
                {h.width} × {h.depth}
              </td>
              {[24, side].map((s) => (
                <td>{h.depth > (s - 6) / 2 ? 'Too deep' : h.width > (s - 6) / 2 ? 'Street only' : 'Both'}</td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
