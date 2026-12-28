import { useEffect, useRef, useState } from 'preact/hooks';
import { StylePreview, type StylePainter, type Distance } from './StylePreview';
import { groups, kinds, memberships, type Check, type Group, type Member, type Rules, type Style } from './styleTypes';

export interface Sheet {
  rules: Rules;
  report: Check;
  painter: StylePainter;
  distance: Distance;
  silhouette: boolean;
}

export function BlockView({sheet, id, palette}: {sheet: Sheet; id: string; palette: string}) {
  const {rules, painter, distance, silhouette, report} = sheet;
  const block = rules.blocks[id];
  const centres = report.layouts?.[id];
  // Leave room above the tallest shell for the brass rings, at the same scale across sets.
  const skylineHeight = Object.values(report.inventory.buildings).reduce((high,b)=>Math.max(high,(b.height+2)/.89),0);
  if (!block) return <span>Missing block {id}</span>;
  if (!centres || centres.length !== block.frontage.length) return <div class="ss-blank">
    {report.problems.length ? 'Check the block layout below.' : 'Checking the plots…'}</div>;
  return <StylePreview {...{painter, centres, distance, silhouette, palette, skylineHeight}} title="Block elevation"
    members={block.frontage} side={rules.blockSide} />;
}

function PieceView({sheet, member, set}: {sheet: Sheet; member: Member; set: Style}) {
  const {report, painter, distance, silhouette} = sheet;
  const {key, group} = member;
  if (group === 'blocks') return <BlockView sheet={sheet} id={key} palette={set.palette}/>;
  const piece = report.inventory[group][key];
  if (!piece) return <span class="cb-problem">Missing {key}</span>;
  const exterior = group === 'buildings';
  return <StylePreview painter={painter} members={[key]} title={piece.name} palette={set.palette}
    distance={exterior ? distance : 'near'} silhouette={exterior && silhouette}/>;
}

export function CompareSets({sheet, blind}: {sheet: Sheet; blind: boolean}) {
  const [offset, setOffset] = useState(0);
  const wasBlind = useRef(false);
  const rows = Object.entries(sheet.rules.sets).flatMap(([id, set]) =>
    set.blocks.map(key => ({key, id, set})));
  // Keep the order stable on reveal so the names appear beside the same views.
  useEffect(()=>{
    if (blind && !wasBlind.current && rows.length>1)
      setOffset(n=>(n+1+Math.floor(Math.random()*(rows.length-1)))%rows.length);
    wasBlind.current = blind;
  },[blind,rows.length]);
  if (!rows.length) return <div class="ss-blank">Assign a block to a set to compare its skyline.</div>;
  const start = offset % rows.length;
  const order = [...rows.slice(start), ...rows.slice(0, start)];
  return <div class="ss-skylines">
    {order.map(({id, key, set}, index) => <section key={id+':'+key}>
      <div>
        <strong>{blind ? 'Study ' + (index+1) : set.name}</strong>
        {!blind && <><div class="ss-sub">{sheet.rules.blocks[key]?.name}</div>
          <p>{set.skyline}</p></>}
      </div>
      <BlockView sheet={sheet} id={key} palette={set.palette}/>
    </section>)}
    {Object.values(sheet.rules.sets).filter(s => !s.blocks.length).map(s =>
      <small key={s.name}>{blind ? 'One set' : s.name} has no assigned blocks.</small>)}
  </div>;
}

interface GalleryProps {sheet: Sheet; set: Style; select: (member: Member) => void}
export function Gallery({sheet, set, select}: GalleryProps) {
  const {rules, report} = sheet;
  const [filter, setFilter] = useState<Group|'all'>('all');
  return <>
    <div class="ss-sections">
      <button class="cb-btn" aria-pressed={filter==='all'} onClick={()=>setFilter('all')}>Everything</button>
      {kinds.map(k=><button key={k} class="cb-btn" aria-pressed={filter===k} onClick={()=>setFilter(k)}>
        {groups[k]} · {set[k].length}</button>)}
    </div>
    {(['blocks','buildings','interiors'] as const).map(group=>{
      if (filter!=='all' && filter!==group) return null;
      const items = group==='blocks' ? rules.blocks : report.inventory[group];
      return <section class="ss-section" key={group}>
        <h3>{groups[group]}</h3>
        {group==='blocks' && set.skyline && <p>{set.skyline}</p>}
        {group==='interiors' && set.inside && <p>{set.inside}</p>}
        {group==='interiors' && set.interiors.some(key=>key.startsWith('household/')) &&
          <small>Households share the reference room for comparison. Named rooms show a cutaway.</small>}
        {!set[group].length && <div class="ss-blank">Choose Assign to add {groups[group].toLowerCase()}.</div>}
        <div class={'ss-grid ss-'+group}>
          {set[group].map(key=>{
            const item = items[key];
            const count = memberships(rules,group,key).length;
            const block = rules.blocks[key];
            const external = group==='blocks' && block?.frontage.some(k=>!set.buildings.includes(k));
            return <button key={key} type="button" class="ss-tile" onClick={()=>select({group,key})}>
              <PieceView sheet={sheet} member={{key,group}} set={set}/>
              <span class="ss-caption"><strong>{item?.name ?? key}</strong>
                {count>1 && <small>Shared · {count}</small>}
                {external && <small class="ss-mixed">Mixed frontage</small>}
                <span>{group==='blocks' ? block?.frontage.map(k=>report.inventory.buildings[k]?.name ?? k).join('  ·  ')
                    : report.inventory[group][key]?.detail}</span>
              </span>
            </button>;
          })}
        </div>
      </section>;
    })}
  </>;
}

export function Assignment({sheet, set, toggle}: {sheet: Sheet; set: Style; toggle: (member: Member)=>void}) {
  const [search, setSearch] = useState('');
  const [group, setGroup] = useState<Group>('buildings');
  const [unassigned, setUnassigned] = useState(false);
  const {rules,report} = sheet;
  const items = group==='blocks' ? rules.blocks : report.inventory[group];
  const keys = [...new Set([...Object.keys(items), ...set[group]])].filter(k =>
    (!unassigned || memberships(rules,group,k).length===0)
    && [items[k]?.name,k,group==='blocks' ? '' : report.inventory[group][k]?.detail]
      .join(' ').toLowerCase().includes(search.trim().toLowerCase()));
  return <>
    <div class="ss-sections">
      {kinds.map(k=><button key={k} class="cb-btn" aria-pressed={group===k}
        onClick={()=>setGroup(k)}>{groups[k]} · {set[k].length}</button>)}
    </div>
    <div class="ss-search">
      <input class="cb-input" type="search" placeholder="Find a name, ID or trade" value={search}
        onInput={e=>setSearch(e.currentTarget.value)} aria-label="Search pieces"/>
      <label><input type="checkbox" checked={unassigned} onChange={e=>setUnassigned(e.currentTarget.checked)}/> Unassigned only</label>
    </div>
    <p>Check the pieces that belong in {set.name}. A piece can appear in several sets.</p>
    {keys.map(key=>{
      const other = memberships(rules,group,key).filter(([,s])=>s!==set).map(([,s])=>s.name);
      return <label class="ss-check" key={group+key}>
        <input type="checkbox" checked={set[group].includes(key)} onChange={()=>toggle({group,key})}/>
        <span><strong>{items[key]?.name ?? 'Missing piece'}</strong><small>{key}</small></span>
        <small>{other.join(' · ')}</small>
      </label>;
    })}
    {!keys.length && <div class="ss-blank">No matching {groups[group].toLowerCase()}.</div>}
  </>;
}

export function PieceDetail({sheet, member, set, toggle, back}:
  {sheet: Sheet; member: Member; set: Style; toggle:(id:string)=>void; back:()=>void}) {
  const {key,group} = member;
  const {rules,report} = sheet;
  const item = group==='blocks' ? rules.blocks[key] : report.inventory[group][key];
  const preview = set[group].includes(key) ? set : memberships(rules,group,key)[0]?.[1];
  const fixedPaint = key.startsWith('home/') || key.startsWith('household/');
  return <div class="ss-detail">
    <PieceView sheet={sheet} set={preview ?? {...set, palette:''}} member={member}/>
    <div>
    <button class="cb-btn" onClick={back}>← Collection</button>
    <h3>{item?.name ?? key}</h3>
    <small>{key}</small>
    {!fixedPaint && <small>Palette · {preview?.palette ?? 'Model default'}</small>}
    <h4>Included in</h4>
    {Object.entries(rules.sets).map(([id, s])=><label class="ss-check" key={id}>
      <input type="checkbox" checked={s[group].includes(key)} onChange={()=>toggle(id)}/>{s.name}
    </label>)}
    {group==='buildings' && report.inventory.buildings[key]?.interior && <p>
      The {report.inventory.buildings[key].interior?.split('/')[1]} household has its own memberships.
    </p>}
    </div>
  </div>;
}
