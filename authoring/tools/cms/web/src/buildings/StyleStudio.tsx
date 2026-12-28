import { useEffect, useMemo, useRef, useState } from 'preact/hooks';
import type { BuildingProblem, PaletteEntry } from '../types';
import { StylePainter, type StyleApi, type Distance } from './StylePreview';
import { StyleBlocks } from './StyleBlocks';
import { TownEditor } from './TownEditor';
import { Assignment, CompareSets, Gallery, PieceDetail } from './StyleGallery';
import { blankSet, memberships, nextId, switchKey, type Check, type Member, type Rules, type Style, type StyleDoc } from './styleTypes';

const endpoint = '/api/styles';
const modes = {collection: 'Collection', skylines: 'Skylines', assign: 'Assign', edit: 'Set details'};
type Mode = keyof typeof modes;
export function styleMode(value: string): Mode {
  return Object.hasOwn(modes,value) ? value as Mode : 'collection';
}
const distances = {near:'Native',mid:'50 cm',far:'2 m'};
const count = (n: number, item: string) => n+' '+item+(n===1?'':'s');
const layoutKey = (r: Rules) => JSON.stringify([r.blockSide, r.blocks, r.town, r.sets]);

interface Props {
  active: boolean;
  mode: Mode;
  setMode: (mode: Mode)=>void;
  blocks: boolean;
  frontages:boolean;
  switchBlocks:(legacy:boolean)=>void;
  api: StyleApi;
  atlas: string;
  locked: boolean;
  palettes: Record<string, PaletteEntry>;
  focus?: Member;
  revision: number;
  onDirty: (dirty: boolean)=>void;
}

function errorMessage(e: unknown) {
  const issues = (e as {issues?: BuildingProblem[]}).issues ?? [];
  return [String(e), ...issues.map(p=>p.where+' · '+p.message)].join(' ');
}

function SetDetails({set, palettes, patch, remove}:
  {set: Style; palettes: Props['palettes']; patch: (p: Partial<Style>)=>void; remove?: ()=>void}) {
  return <div class="ss-settings">
    <label>Name<input class="cb-input" value={set.name} onInput={e=>patch({name:e.currentTarget.value})}/></label>
    <label>From a distance<textarea class="cb-input" rows={3} value={set.skyline} onInput={e=>patch({skyline:e.currentTarget.value})}/></label>
    <label>Inside<textarea class="cb-input" rows={3} value={set.inside} onInput={e=>patch({inside:e.currentTarget.value})}/></label>
    <label>Palette for role-based buildings<select class="cb-select" value={set.palette} onChange={e=>patch({palette:e.currentTarget.value})}>
      {Object.entries(palettes).map(([key,p])=><option value={key} key={key}>{p.name}</option>)}
    </select></label>
    <p>{palettes[set.palette]?.description} Cottages keep their painted materials. Membership and palette choices here leave the source models unchanged.</p>
    {remove && <button class="cb-btn danger" onClick={remove}>Remove set</button>}
  </div>;
}

export function StyleStudio({active, blocks, frontages, switchBlocks, api, atlas, locked, palettes, focus, revision, onDirty, mode, setMode}: Props) {
  const drawing=blocks&&!frontages;
  const [doc, setDoc] = useState<StyleDoc>();
  const [draft, setDraft] = useState<Rules>();
  const [report,setReport] = useState<Check>();
  const [setId, setIdNow] = useState('');
  const [blockId, setBlock] = useState('');
  const [member, setMember] = useState<Member>();
  const [creating, setCreating] = useState(false);
  const [name, setName] = useState('');
  const [distance, setDistance] = useState<Distance>('near');
  const [silhouette, setSilhouette] = useState(false);
  const [blind, setBlind] = useState(false);
  const [busy, setBusy] = useState(false);
  const [checking, setChecking] = useState(false);
  const [error, setError] = useState('');
  const painter = useMemo(()=>active && doc ? new StylePainter(api,atlas) : undefined, [active,revision,doc,atlas]);
  useEffect(()=>()=>painter?.dispose(),[painter]);
  const seen = useRef(-1);
  const lastLayout = useRef('');
  const dirty = !!draft && JSON.stringify(draft) !== JSON.stringify(doc?.rules);
  useEffect(()=>onDirty(dirty),[dirty]);

  function accept(next: StyleDoc) {
    setDoc(next);
    setDraft(next.rules);
    setReport(next);
    lastLayout.current = layoutKey(next.rules);
    seen.current = revision;
    if (!next.rules.sets[setId]) setIdNow(Object.keys(next.rules.sets)[0]);
    if (!next.rules.blocks[blockId]) setBlock(Object.keys(next.rules.blocks)[0] ?? '');
  }
  async function load() {
    setError('');
    setBusy(true);
    try {
      const next = await api<StyleDoc>(endpoint);
      accept(next);
    } catch (e) { setError(errorMessage(e)); }
    finally { setBusy(false); }
  }
  useEffect(()=>{
    if (active && (!doc || (!dirty && seen.current!==revision))) void load();
  },[active,revision]);

  useEffect(()=>{
    setCreating(false);
    if (!blocks && focus) {
      setMember(focus);
    } else {
      setMember(undefined);
    }
  },[focus,blocks,mode]);

  const signature = draft ? layoutKey(draft) : '';
  useEffect(()=>{
    if (!dirty && doc) {
      setReport(doc);
      lastLayout.current = layoutKey(doc.rules);
    }
    if (!active || drawing || !dirty || !draft || (signature===lastLayout.current && seen.current===revision)) {
      setChecking(false);
      return;
    }
    const controller = new AbortController();
    setChecking(true);
    const timer = setTimeout(async ()=>{
      try {
        const result = await api<Check>(endpoint+'/check', {method:'POST',signal:controller.signal,body:JSON.stringify({rules:draft})});
        if (!controller.signal.aborted) {
          lastLayout.current = signature;
          seen.current = revision;
          setReport(result);
        }
      } catch(e) { if (!controller.signal.aborted) setError(errorMessage(e)); }
      finally { if (!controller.signal.aborted) setChecking(false); }
    },280);
    return ()=>{ clearTimeout(timer); controller.abort(); };
  },[signature,revision,active,dirty,drawing]);

  async function save() {
    setBusy(true);
    setError('');
    try {
      accept(await api<StyleDoc>(endpoint,{method:'PUT',body:JSON.stringify({rules:draft,sha256:doc?.sha256})}));
    } catch(e) { setError(errorMessage(e)); }
    finally { setBusy(false); }
  }

  if (!active) return null;
  if (!draft || !doc || !report || !painter || !draft.sets[setId]) return <div class="ss-blank">
    {error || 'Reading the building catalogue…'} {error && <button class="cb-btn" onClick={load}>Retry</button>}
  </div>;
  const rules = draft;
  const set = rules.sets[setId];
  const sheet = {rules, report, painter, distance, silhouette};
  const isSkyline = !blocks && mode==='skylines';
  function change(next: Rules) { setDraft(next); setError(''); }
  function editSet(id: string, patch: Partial<Style>) {
    change({...rules,sets:{...rules.sets,[id]:{...rules.sets[id],...patch}}});
  }
  function toggle(id: string, {group,key}: Member) {
    editSet(id,{[group]:switchKey(rules.sets[id][group],key)});
  }
  function showSet(id: string) {
    setIdNow(id);
    setMember(undefined);
    setCreating(false);
    if (mode==='skylines' && !creating) setMode('collection');
  }
  function create() {
    const label = name.trim();
    if (!label) return;
    const id = nextId(label, blocks ? rules.blocks : rules.sets);
    if (blocks) {
      const first = set.buildings[0] ?? Object.keys(sheet.report.inventory.buildings)[0];
      change({...rules, blocks:{...rules.blocks,[id]:{name:label,frontage:[first]}},
        sets:{...rules.sets,[setId]:{...set,blocks:[...set.blocks,id]}}});
      setBlock(id);
    } else {
      change({...rules,sets:{...rules.sets,[id]:blankSet(label,set.palette)}});
      showSet(id);
      setMode('assign');
    }
    setCreating(false);
  }
  function removeBlock() {
    if (!confirm('Remove this block and its memberships? Each building will remain available.')) return;
    const remaining = {...rules.blocks};
    delete remaining[blockId];
    const sets = Object.fromEntries(Object.entries(rules.sets).map(([id,s])=>
      [id,{...s,blocks:s.blocks.filter(k=>k!==blockId)}]));
    setBlock(Object.keys(remaining)[0] ?? '');
    change({...rules,blocks:remaining,sets});
  }
  function removeSet() {
    if (!confirm('Remove this set? Its buildings, interiors and blocks will remain available.')) return;
    const sets = {...rules.sets};
    delete sets[setId];
    change({...rules,sets});
    showSet(Object.keys(sets)[0]);
    setMode('collection');
  }
  const header = blocks ? rules.blocks[blockId]?.name ?? 'Blocks' : isSkyline ? 'Compare skylines' :
    member ? 'Set membership' : set.name;
  const showViews = blocks || mode==='skylines' || mode==='collection' && member?.group!=='interiors';
  if(drawing) return <TownEditor rules={rules} report={report} api={api} busy={busy} error={error} locked={locked}
    dirty={dirty} saved={doc.sha256} change={town=>change({...rules,town})} showRows={()=>switchBlocks(true)}
    save={save} reload={load} />;
  return <div class="ss-layout">
    <aside class="ss-nav">
      {blocks && <button class="cb-btn" onClick={()=>switchBlocks(false)}>← Town blocks</button>}
      <h3>{blocks ? 'Frontages' : 'Style sets'}</h3>
      {blocks ? Object.entries(rules.blocks).map(([id,b])=>
        <button type="button" key={id} class="ss-item" aria-pressed={id===blockId} onClick={()=>{setBlock(id); setCreating(false);}}>
          <strong>{b.name}</strong><small>{count(b.frontage.length,'plot')} · {count(memberships(rules,'blocks',id).length,'set')}</small>
        </button>) :
        Object.entries(rules.sets).map(([id,s])=>
          <button type="button" key={id} class="ss-item" aria-pressed={!isSkyline && !member && id===setId} onClick={()=>showSet(id)}>
            <strong>{s.name}</strong>
            <span class="ss-swatches">{['roof','wall','wall_upper','shutter','beam'].map(key=>
              <i key={key} style={{background:palettes[s.palette]?.roles[key]?.color}}/>)}</span>
            <small>{count(s.buildings.length,'building')} · {count(s.interiors.length,'interior')} · {count(s.blocks.length,'block')}</small>
          </button>)}
      {creating ? <form onSubmit={e=>{e.preventDefault();create();}} class="ss-create">
        <input autoFocus class="cb-input" aria-label="New name" placeholder="Name" value={name} onInput={e=>setName(e.currentTarget.value)}/>
        <button type="submit" class="cb-btn primary" disabled={busy || !name.trim()}>Create</button>
        <button type="button" class="cb-btn" onClick={()=>setCreating(false)}>Cancel</button>
      </form> : <button class="cb-btn" onClick={()=>{setCreating(true); setName('');}}>+ New {blocks?'block':'set'}</button>}
      <small>{blocks ? 'New blocks join '+set.name+'.' : 'Swatches show the role palette. Choose a piece to see all its sets.'}</small>
      {isSkyline && <small>All frontages use the same scale. Hide names to change their order, then reveal to check.</small>}
    </aside>
    <div class="ss-work">
      {!blocks && <div class="ss-tabs">
        {(Object.keys(modes) as Mode[]).map(k=><button class="cb-btn" key={k} aria-pressed={mode===k && !member}
          onClick={()=>{setMode(k);setMember(undefined);}}>{modes[k]}</button>)}
      </div>}
      <div class="ss-bar">
        <h2>{header}</h2>
        {showViews && <>
          {isSkyline && <label><input type="checkbox" checked={blind} onChange={e=>setBlind(e.currentTarget.checked)}/> Hide names</label>}
          <label><input type="checkbox" checked={silhouette} onChange={e=>setSilhouette(e.currentTarget.checked)}/> Silhouette</label>
          <select class="cb-select" aria-label="Exterior resolution" value={distance} onChange={e=>setDistance(e.currentTarget.value as Distance)}>
            {Object.entries(distances).map(([key,label])=><option key={key} value={key}>{label}</option>)}
          </select>
        </>}
      </div>
      <fieldset class="ss-content" disabled={busy} key={blocks?blockId:mode+(member?.key??'')}>
        {blocks ? (rules.blocks[blockId] ? <StyleBlocks sheet={sheet} id={blockId} palette={set.palette}
          patch={patch=>change({...rules,blocks:{...rules.blocks,[blockId]:{...rules.blocks[blockId],...patch}}})}
          side={blockSide=>change({...rules,blockSide})} toggle={id=>toggle(id,{group:'blocks',key:blockId})}
          remove={removeBlock}/> : <div class="ss-blank">Create a block to arrange a frontage.</div>)
        : member ? <PieceDetail sheet={sheet} set={set} member={member} toggle={id=>toggle(id,member)} back={()=>setMember(undefined)}/>
        : mode==='skylines' ? <CompareSets sheet={sheet} blind={blind}/>
        : mode==='edit' ? <SetDetails set={set} palettes={palettes} patch={patch=>editSet(setId,patch)}
            remove={Object.keys(rules.sets).length>1 ? removeSet : undefined}/>
        : mode==='assign' ? <Assignment sheet={sheet} set={set} toggle={m=>toggle(setId,m)}/>
        : <Gallery set={set} sheet={sheet} select={setMember}/>}
      </fieldset>
      <div class="ss-bottom">
        <div role="status">{error || (!checking && report.problems.map(p=>p.where+' · '+p.message).join(' ')) ||
          (busy?'Checking…':checking?'Checking plots…':dirty?'Unsaved changes':'Saved · '+rules.blockSide+' m blocks')}</div>
        <button class="cb-btn" disabled={busy} onClick={()=>{if(!dirty || confirm('Discard unsaved style and block edits?')) void load();}}>Reload</button>
        <button class="cb-btn primary" disabled={locked || busy || !dirty || checking}
          title={locked?'Unlock main in the header to save':''} onClick={save}>Save sets &amp; blocks</button>
      </div>
    </div>
  </div>;
}
