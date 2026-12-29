import type { Check, Drawing, Lot, Point, Rules, Size, TownPlan } from './styleTypes';
import { choices, facing, grounds, spun, surface, type Pick } from './townTools';

const sepia = '#493930',
  cream = '#ffebc1';
const roofs: Record<string, string> = {
  baths: '#496071', packet: '#42685d', customs: '#bd774d', yali: '#964537',
  mercer: '#ad6b38', chandler: '#365262', coffee: '#813d37',
};
function shapePath(b: Drawing, s: number) {
  const paths: Record<string, string> = {};
  for (let z = 0; z < s; z++)
    for (let x = 0; x < s; ) {
      const k = surface(b, x, z, s);
      let n = x + 1;
      while (n < s && surface(b, n, z, s) === k) n++;
      paths[k] = (paths[k] || '') + 'M' + x + ' ' + z + 'h' + (n - x) + 'v1H' + x + 'Z';
      x = n;
    }
  return paths;
}
function Tile({ b, s, t, grid }: { b: Drawing; s: number; t: number; grid?: boolean }) {
  const mid = s / 2;
  return (
    <g
      transform={
        'translate(' +
        mid +
        ' ' +
        mid +
        ') rotate(' +
        (t % 4) * 90 +
        ') scale(1 ' +
        (t >= 4 ? -1 : 1) +
        ') translate(' +
        -mid +
        ' ' +
        -mid +
        ')'
      }
    >
      <rect width={s} height={s} fill="#a88466" />
      {Object.entries(shapePath(b, s)).map(([k, d]) => (
        <path fill={grounds[k]?.[1] ?? '#f9565e'} d={d} />
      ))}
      {grid && (
        <path
          d={Array.from({ length: s - 1 }, (_, i) => 'M0 ' + (i + 1) + 'h' + s + 'M' + (i + 1) + ' 0v' + s).join('')}
          stroke="#35343f"
          opacity=".2"
          stroke-width=".045"
        />
      )}
      {b.sides.map((e, i) => (
        <g transform={'rotate(' + 90 * i + ' ' + mid + ' ' + mid + ')'}>
          {e === 'street' ? (
            <path d={'M' + (mid - 1) + ' 0h2l-1 1z'} fill="#efe3ba" opacity=".9" />
          ) : (
            <rect
              x=".05"
              width={s - 0.1}
              height=".18"
              fill={e === 'water' ? '#76daeb' : e === 'closed' ? '#564534' : '#94ae86'}
            />
          )}
        </g>
      ))}
      <rect width={s} height={s} stroke="#2c2f38" stroke-width=".08" fill="none" />
    </g>
  );
}
function ObjectGlyph({ kind, w, d, small }: { kind: string; w: number; d: number; small: boolean }) {
  const base = { x: -w / 2, y: -d / 2, width: w, height: d };
  if (kind === 'tree')
    return (
      <g>
        <ellipse cx=".33" cy=".45" rx="1.35" ry="1.2" fill="#3e352969" />
        <circle r="1.17" fill="#2d5446" stroke="#273f34" stroke-width=".1" />
        <circle cx="-.25" cy="-.23" r=".93" fill="#537653" />
        <circle cx="-.45" cy="-.4" r=".54" fill="#789552" />
      </g>
    );
  if (kind === 'well')
    return (
      <g>
        <circle r="1.5" fill="#6d5443" />
        <circle r="1.38" fill="#dccdb1" />
        <circle r=".99" fill="#36576c" />
        <path d="M-1.43 0H1.43" stroke="#513c2b" stroke-width=".29" />
        <circle r=".3" fill="#c28748" />
      </g>
    );
  if (kind === 'lamp') return <circle r={small ? 0.48 : 0.36} fill="#ffd263" stroke="#463332" stroke-width=".2" />;
  return (
    <g>
      <rect
        {...base}
        fill={kind === 'stall' ? '#963e32' : kind === 'bench' ? '#85582e' : '#684a38'}
        stroke={sepia}
        stroke-width=".1"
      />
      {kind === 'stall' ? (
        [0, 1, 2].map((i) => <rect x={-1.2 + i} y={-d / 2} width=".44" height={d} fill="#ffdd9e" />)
      ) : (
        <path d={'M' + -w * 0.45 + ' 0h' + w * 0.9} stroke="#d6a679" stroke-width=".14" />
      )}
      {kind === 'cart' &&
        [-1, 1].map((s) => <rect x={s * w * 0.5 - 0.12} y="-.6" width=".24" height="1.2" fill="#231f20" />)}
    </g>
  );
}
function Roof({ w, d, kind, door }: { w: number; d: number; kind: string; door: number }) {
  const h = d / 2,
    l = w / 2,
    k = kind === 'mercer' || kind === 'chandler' || kind === 'coffee' ? 0 : Math.min(l * 0.64, h * 0.74);
  return (
    <g>
      <rect x={-l + 0.23} y={-h + 0.4} width={w} height={d} fill="#392d295c" />
      <rect
        x={-l}
        y={-h}
        width={w}
        height={d}
        rx=".09"
        fill={roofs[kind] ?? '#756053'}
        stroke={sepia}
        stroke-width=".13"
      />
      <path d={'M' + -l + ' ' + -h + 'l' + k + ' ' + h + 'H' + (l - k) + 'L' + l + ' ' + -h + 'Z'} fill="#fff3c927" />
      <path d={'M' + -l + ' ' + h + 'l' + k + ' ' + -h + 'H' + (l - k) + 'L' + l + ' ' + h + 'Z'} fill="#11122339" />
      <path
        d={
          'M' +
          -l +
          ' ' +
          h +
          'l' +
          k +
          ' ' +
          -h +
          'l' +
          -k +
          ' ' +
          -h +
          'M' +
          (k - l) +
          ' 0H' +
          (l - k) +
          'L' +
          l +
          ' ' +
          h +
          'M' +
          (l - k) +
          ' 0L' +
          l +
          ' ' +
          -h
        }
        stroke="#35283099"
        stroke-width=".12"
        fill="none"
      />
      {kind === 'customs' && (
        <g>
          <rect x="-2" y="-2" width="4" height="4" rx=".65" fill={sepia} />
          <circle r="1.8" fill="#c59952" />
          <circle r="1.47" fill="#376058" />
          <circle r=".44" fill="#ebb96b" />
        </g>
      )}
      {kind === 'yali' && (
        <rect x={-l * 0.6} y={-h} width={w * 0.6} height="1.45" fill="#50716b" stroke={sepia} stroke-width=".15" />
      )}
      <path
        d={'M' + (door - 0.7) + ' ' + (-h + 0.2) + 'h1.4l-.7 -1.02z'}
        fill="#ffdc75"
        stroke="#62402a"
        stroke-width=".1"
      />
    </g>
  );
}
interface MapProps {
  b: Drawing;
  s: number;
  t: number;
  rules: Rules;
  report: Check;
  pick?: Pick;
  grid?: boolean;
  small?: boolean;
  labels?: boolean;
  houses?: Map<string, string>;
}
export function BlockMap({ b, s, t, rules, report, pick, grid, labels, small, houses }: MapProps) {
  return (
    <g>
      <Tile {...{ b, s, t, grid }} />
      {(['plots', 'props', 'spots'] as const).map((layer) =>
        b[layer].map((p, i) => {
          const on = pick?.layer === layer && pick.index === i;
          const a = spun(p, s, t),
            dir = facing(p.facing, t);
          const lot = b.plots[i],
            prop = b.props[i],
            spot = b.spots[i];
          const size: Size =
            layer === 'plots' ? lot : layer === 'props' ? report.propSizes[prop.kind] : { width: 1.2, depth: 1.2 };
          const { width: w, depth: d } = size;
          const keys = layer === 'plots' ? choices(lot, rules, report) : [];
          const key = houses?.get(p.name) ?? keys[0];
          const piece = report.inventory.buildings[key];
          const fits = piece && piece.width <= w && piece.depth <= d;
          const label =
            layer === 'plots'
              ? houses || lot.building || keys.length === 1
                ? (piece?.name ?? 'Missing')
                : keys.length + ' choices'
              : layer === 'props'
                ? prop.kind
                : spot.use;
          const short = label
            .replace('Merchant’s waterside house', 'Merchant')
            .replace('Mercer’s shop', 'Mercer')
            .replace('Imperial customs house', 'Customs');
          return (
            <g data-layer={layer} data-index={i} transform={'translate(' + a.x + ' ' + a.z + ')'}>
              <title>
                {p.name} · {label} · {p.x}, {p.z} m
              </title>
              <g transform={'rotate(' + dir * 90 + ')'}>
                {layer === 'plots' ? (
                  <>
                    <rect
                      x={-w / 2}
                      y={-d / 2}
                      width={w}
                      height={d}
                      stroke={fits ? '#fcf1d1' : '#f75360'}
                      stroke-width={fits ? 0.1 : 0.28}
                      fill={fits ? '#f4dfb330' : '#94272894'}
                      stroke-dasharray=".38 .16"
                    />
                    {piece && <Roof w={piece.width} d={piece.depth} kind={piece.kind} door={piece.door} />}
                    {lot.enterable && piece && (
                      <circle cx={piece.door} cy={-piece.depth / 2} r=".62" stroke="#192c33" stroke-width=".16" fill="#72ffe7">
                        <title>Playable interior</title>
                      </circle>
                    )}
                  </>
                ) : layer === 'props' ? (
                  <ObjectGlyph kind={prop.kind} w={w} d={d} small={!!small} />
                ) : (
                  <>
                    <circle r=".48" stroke="#3d293d" stroke-width=".1" fill="#ef97c7" />
                    <path d="M-.3 -.35L0 -.91L.3 -.35" fill="#ffb5d8" stroke="#492d4d" stroke-width=".08" />
                  </>
                )}
                {on && (
                  <rect
                    x={-w / 2 - 0.16}
                    y={-d / 2 - 0.16}
                    width={w + 0.32}
                    height={d + 0.32}
                    rx=".22"
                    fill="none"
                    stroke="#ffda66"
                    stroke-width=".21"
                  />
                )}
                {layer !== 'plots' && (
                  <rect
                    x={-Math.max(w, 1) / 2}
                    y={-Math.max(d, 1) / 2}
                    width={Math.max(w, 1)}
                    height={Math.max(d, 1)}
                    fill="transparent"
                  />
                )}
              </g>
              {labels && layer === 'plots' && (
                <g pointer-events="none">
                  <rect x="-3.04" y="-.79" width="6.08" height="1.58" rx=".28" fill="#232530e8" />
                  <text text-anchor="middle" y=".29" font-size=".82" font-weight="600" fill={cream}>
                    {short.length > 12 ? short.slice(0, 10) + '…' : short}
                  </text>
                </g>
              )}
            </g>
          );
        }),
      )}
    </g>
  );
}
export function TownMap({
  rules,
  report,
  plan,
  choose,
}: {
  rules: Rules;
  report: Check;
  plan: TownPlan;
  choose: (id: string, t: number) => void;
}) {
  const s = plan.side;
  return (
    <svg
      class="tb-map"
      role="img"
      aria-label={'Town from seed ' + plan.seed}
      viewBox={'-1 -1 ' + (plan.columns * s + 2) + ' ' + (plan.rows * s + 2)}
    >
      {plan.cells.map((c) => (
        <g
          transform={'translate(' + c.x * s + ' ' + c.z * s + ')'}
          class="tb-town-cell"
          onClick={() => choose(c.id, c.turn)}
        >
          <BlockMap
            b={rules.town!.blocks[c.id]}
            t={c.turn}
            {...{ s, rules, report }}
            small
            houses={new Map(plan.houses.filter((h) => h.x === c.x && h.z === c.z).map((h) => [h.plot, h.id]))}
          />
          <rect class="tb-glow" width={s} height={s} stroke-width=".42" fill="transparent" />
          <rect x=".36" y=".36" width={plan.tiers ? 10.6 : 3.1} height="2.9" rx=".35" fill="#1e222ce6" />
          <text x="1.11" y="2.45" font-size="1.88" fill={cream}>
            {1 + c.x + c.z * plan.columns}
            {plan.tiers ? ' · +' + c.y + ' m' : ''}
          </text>
        </g>
      ))}
      {plan.walls.map((w) => (
        <polyline
          points={w.line.map((p) => p.x + ',' + p.z).join(' ')}
          fill="none"
          stroke="#483341"
          stroke-width=".71"
          pointer-events="none"
        />
      ))}
      {plan.steps.map((p) => (
        <g
          transform={'translate(' + p.foot.x + ' ' + p.foot.z + ') rotate(' + p.facing * 90 + ')'}
          pointer-events="none"
        >
          <rect x={-p.width / 2} y={-p.run} width={p.width} height={p.run} fill="#ffdf8f" />
          {[1, 2, 3, 4].map((i) => (
            <path d={'M-2 ' + (-i * p.run) / 5 + 'h4'} stroke="#694834" stroke-width=".22" />
          ))}
        </g>
      ))}
    </svg>
  );
}
