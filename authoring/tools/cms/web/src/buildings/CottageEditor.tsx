import { useEffect, useState } from 'preact/hooks';
import { BuildingViewport, type RoomFittings } from '../BuildingViewport';
import type { Member } from './styleTypes';
import type { BuildingMetrics, BuildingProblem, ChaosEditableMeta, StructureBox } from '../types';

interface Form {
  name: string;
  veranda?: string;
  urban?: string;
  eastBays: number;
  rearBays: number;
  turret: boolean;
  dormer: boolean;
  porch: boolean;
  shutters: boolean;
  flowerBox: boolean;
  upkeep: string;
  household: string;
}
interface Household { trade: string; means: string; textiles: string; mosaic?: boolean }
interface Rules { reference: string; homes: Record<string, Form>; households: Record<string, Household> }
interface Document { rules: Rules; sha256: string }
interface Proof {
  id: string;
  metrics: BuildingMetrics;
  cube: number;
  boxes: StructureBox[];
  fittings: RoomFittings | null;
  meta: ChaosEditableMeta;
  problems: BuildingProblem[];
}
type Api = <T>(path: string, init?: RequestInit) => Promise<T>;
const endpoint = '/api/cottages';
const options = (items: string[]) => items.map(item => <option value={item} key={item}>{item}</option>);
const elements = { turret: 'Stone turret', dormer: 'Front dormer', porch: 'Porch roof', shutters: 'Shutters', flowerBox: 'Flower boxes' };
const presets = { cottage: 'Exterior', north: 'Front', interior: 'Floor plan', desk: 'Inside' };
const detail = {near: '6.25 cm', mid: '50 cm', far: '2 m'};

function nextId(group: object, prefix: string) {
  let i = 1;
  while (Object.hasOwn(group, prefix + i)) i++;
  return prefix + i;
}

// Keep unsaved drafts while switching between the building and rule tabs.
// Only the selected home is rebuilt live. Saving checks the entire catalogue.
export function CottageEditor({active, api, locked, atlas, onMembership, onSaved}: {
  active: boolean; api: Api; locked: boolean; atlas: string; onMembership: (m:Member)=>void; onSaved: ()=>void;
}) {
  const [saved, setSaved] = useState<Document>();
  const [rules, setRules] = useState<Rules>();
  const [id, setId] = useState('');
  const [proof, setProof] = useState<Proof>();
  const [camera, setCamera] = useState('cottage');
  const [lod, setLod] = useState('near');
  const [markers, setMarkers] = useState(false);
  const [pending, setPending] = useState(false);
  const [saving, setSaving] = useState(false);
  const [problem, setProblem] = useState('');
  const [message, setMessage] = useState('');

  async function load() {
    setProblem('');
    setSaving(true);
    try {
      const doc = await api<Document>(endpoint);
      setSaved(doc);
      setRules(doc.rules);
      setId(doc.rules.reference);
      setMessage('');
    } catch (e) { setProblem(String(e)); }
    finally { setSaving(false); }
  }

  useEffect(() => { if (active && !saved) void load(); }, [active]);
  useEffect(() => {
    if (!active || !rules || !id) return;
    const abort = new AbortController();
    setProblem('');
    setPending(true);
    const timer = setTimeout(async () => {
      try {
        const result = await api<{homes: Proof[]}>(endpoint + '/preview', {
          method:'POST', body: JSON.stringify({rules, id, lod}), signal: abort.signal,
        });
        if (!abort.signal.aborted) setProof(result.homes[0]);
      } catch (e) {
        if (!abort.signal.aborted) {
          setProof(undefined);
          setProblem(String(e));
        }
      }
      finally { if (!abort.signal.aborted) setPending(false); }
    }, 280);
    return () => { clearTimeout(timer); abort.abort(); };
  }, [active, id, rules, lod]);

  if (!active) return null;
  if (!rules || !saved) return <div class="cb-card">{problem || 'Loading cottage rules…'}
    {problem && <button class="cb-btn" onClick={load}>Retry</button>}</div>;

  const home = rules.homes[id];
  const person = rules.households[home.household];
  const same = Object.values(rules.homes).filter(h => h.household === home.household).length;
  const dirty = saved.rules !== rules;
  const current = proof?.id === id ? proof : undefined;
  const metrics = current?.metrics;

  function change(next: Rules) { setRules(next); setMessage(''); }
  function form(part: Partial<Form>) {
    change({...rules!, homes: {...rules!.homes, [id]: {...home, ...part}}});
  }
  function chooseExterior(key: string) {
    const isUrban = !['bungalow','gallery','portico'].includes(key);
    if (!key) form({veranda:undefined, urban:undefined});
    else form({
      veranda:isUrban ? undefined : key, urban:isUrban ? key : undefined,
      porch:!isUrban, turret:false, dormer:false,
    });
  }
  function household(part: Partial<Household>) {
    change({...rules!, households: {...rules!.households, [home.household]: {...person, ...part}}});
  }
  function duplicate() {
    const key = nextId(rules!.homes, 'cottage');
    change({...rules!, homes: {...rules!.homes, [key]: {...home, name: home.name + ' copy'}}});
    setId(key);
  }
  function unlink() {
    const key = nextId(rules!.households, person.trade);
    change({...rules!, households: {...rules!.households, [key]: {...person}},
      homes: {...rules!.homes, [id]: {...home, household:key}}});
  }

  async function save() {
    setSaving(true);
    setProblem('');
    try {
      const result = await api<Document & {checked: number}>(endpoint, {
        method:'PUT', body: JSON.stringify({rules, sha256: saved!.sha256}),
      });
      setSaved(result); setRules(result.rules);
      onSaved();
      setMessage(`Saved · ${result.checked} homes checked`);
    } catch (e) {
      const issues = (e as {issues?: BuildingProblem[]}).issues ?? [];
      setProblem([String(e), ...issues.map(p => [p.id, p.where, p.message].join(' '))].join(' · '));
    } finally { setSaving(false); }
  }

  async function download() {
    try {
      const model = await api<object>(endpoint+'/preview', {method:'POST',body:JSON.stringify({rules,id,model:true})});
      const a = document.createElement('a');
      a.href = URL.createObjectURL(new Blob([JSON.stringify(model,null,2)],{type:'application/json'}));
      a.download = id+'.json'; a.click();
      setTimeout(()=>URL.revokeObjectURL(a.href),1000);
    } catch (e) { setProblem(String(e)); }
  }

  return <div class="cb-layout cottage-editor">
    <aside class="cb-sidebar">
      <div class="cr-heading"><strong>Cottage family</strong><span>{Object.keys(rules.homes).length}</span></div>
      <div class="cr-list">
        {Object.entries(rules.homes).map(([key, h]) => (
          <button type="button" key={key} class="cr-item" aria-pressed={key===id} onClick={()=>setId(key)}>
            <strong>{h.name}</strong>
            <span>{rules.households[h.household].trade}{rules.reference===key ? ' · reference' : h.veranda || h.urban ? ' · study' : ''}</span>
          </button>
        ))}
      </div>
      <button class="cb-btn" disabled={saving} onClick={duplicate}>Duplicate home</button>
      <div class="cb-card">
        <h4>Style sets</h4>
        <button class="cb-btn" disabled={dirty || saving} onClick={()=>onMembership({group:'buildings',key:'home/'+id})}>Building membership</button>
        <button class="cb-btn" disabled={dirty || saving} onClick={()=>onMembership({group:'interiors',key:'household/'+home.household})}>Interior membership</button>
        {dirty && <small>Save the family to compare the new design.</small>}
      </div>
      <div class="cb-card">
        <h4>In the game</h4>
        <code>chaos.home {id}</code>
        {home.veranda && <code>chaos.pair {id}</code>}
        {home.urban && <code>chaos.row {id}</code>}
        {home.urban && ['cacao','raincourt','dyeworks','signal'].includes(home.urban) && <code>chaos.fort 7</code>}
        {home.urban && ['silkyard','council','wheelwright','sailmill'].includes(home.urban) && <code>chaos.camp</code>}
        {home.urban && ['baths','packet','customs','yali'].includes(home.urban) && <><code>chaos.porte summer</code><code>chaos.porte winter</code></>}
        <small>Save first. Use <code>chaos.goto latch</code> to reach the handle. Open with E and walk in with W.</small>
      </div>
    </aside>
    <section class="cb-main">
      <div class="cr-tools">
        {Object.entries(presets).map(([k, title])=><button type="button" class={`cb-btn ${camera===k?'active':''}`}
          onClick={()=>{ setCamera(k); if (k==='desk') { setLod('near'); setMarkers(false); } }} key={k}>{title}</button>)}
        <select class="cb-select" aria-label="Preview resolution" value={lod} onChange={e=>{setLod(e.currentTarget.value); if (camera==='desk') setCamera('cottage');}}>
          {Object.entries(detail).map(([k,label])=><option key={k} value={k}>{label}</option>)}
        </select>
        <label><input type="checkbox" checked={markers} onChange={e=>setMarkers(e.currentTarget.checked)} /> Spots</label>
      </div>
      <div class="cb-viewport-wrap">
        {current && metrics && <BuildingViewport fittings={current.fittings ?? undefined} atlas={atlas} boxes={current.boxes} cubeSize={current.cube}
          widthMetres={metrics.widthMetres} heightMetres={metrics.heightMetres} depthMetres={metrics.depthMetres}
          meta={current.meta} cutawayY={camera==='interior' ? 1.83/metrics.heightMetres : 1}
          cutawayZ={1} showOverlays={markers} blastMode={false} cameraPreset={camera}/>}
        <div class="cb-viewport-overlay"><span class="cb-badge">{pending ? 'Building…' : 'Model preview · lighting and foliage in game'}</span></div>
      </div>
      {metrics && <div class="cb-metrics-bar">
        <strong>{metrics.size.join(' × ')} cells</strong>
        <span>{metrics.widthMetres} × {metrics.depthMetres} × {metrics.heightMetres} m</span>
        <span>{metrics.solidCubes.toLocaleString()} solid</span>
        <span>{metrics.greedyFaces.toLocaleString()} faces</span>
      </div>}
      <div class="cr-foot" aria-live="polite">
        {problem && <div class="cb-problem">{problem}</div>}
        {current?.problems.map(p=><div class="cb-problem" key={p.where}>{p.where} · {p.message}</div>)}
        {current && !pending && !problem && !current.problems.length && <span class="cb-badge ok">Clear routes · {current.meta.spots.map(s=>s.id).join(' / ')}</span>}
        <div class="cb-row"><span>{saving ? 'Checking…' : message || (dirty ? 'Unsaved changes' : 'Saved')}</span>
          <button type="button" class="cb-btn" disabled={saving || pending || !!problem} onClick={download}>Export model</button>
          <button type="button" class="cb-btn" disabled={saving} onClick={()=>{ if (!dirty || confirm('Discard the unsaved cottage edits?')) void load(); }}>Reload</button>
          <button type="button" class="cb-btn primary" disabled={locked || !dirty || pending || saving} onClick={save}>Save family</button>
        </div>
      </div>
    </section>
    <aside class="cb-inspector">
      <fieldset disabled={saving} class="cb-card">
        <h4>Architecture</h4>
        <label>Name<input class="cb-input" value={home.name} onInput={e=>form({name:e.currentTarget.value})}/></label>
        <label>House type<select class="cb-select" value={home.urban || home.veranda || ''}
          onChange={e=>chooseExterior(e.currentTarget.value)}>
          <option value="">European cottage</option>
          <optgroup label="19th-century colonial">
            <option value="bungalow">River bungalow</option>
            <option value="gallery">Double gallery</option>
            <option value="portico">Customs residence</option>
          </optgroup>
          <optgroup label="European utilitarian">
            <option value="lodgings">Railway lodgings</option>
            <option value="station">Station house</option>
            <option value="warehouse">Canal warehouse</option>
            <option value="works">Northlight works</option>
          </optgroup>
          <optgroup label="Necromancer works">
            <option value="pump">Drainage station</option>
            <option value="pumphall">Main engine hall</option>
            <option value="lift">Bonded freight lift</option>
            <option value="exchange">Telegraph exchange</option>
          </optgroup>
          <optgroup label="Court of Hours">
            <option value="lodge">House of Listening</option>
            <option value="astrolabe">Tower of the Wandering Star</option>
            <option value="ember">Pavilion of the Last Ember</option>
          </optgroup>
          <optgroup label="Still Current">
            <option value="silk">Indigo weaving room</option>
            <option value="post">Letter house</option>
            <option value="cistern">Water office</option>
            <option value="teahouse">Willow tea house</option>
          </optgroup>
          <optgroup label="Painted Heights">
            <option value="cacao">Cacao exchange</option>
            <option value="raincourt">Rain court</option>
            <option value="dyeworks">Dyers’ quarters</option>
            <option value="signal">Signal house</option>
          </optgroup>
          <optgroup label="The Long Caravan">
            <option value="silkyard">Silk yard</option>
            <option value="council">Hall of the Winds</option>
            <option value="wheelwright">Wheelwright’s ger</option>
            <option value="sailmill">Sail mill</option>
          </optgroup>
          <optgroup label="The Winter Porte">
            <option value="baths">Timber baths</option>
            <option value="packet">Packet station</option>
            <option value="customs">Imperial customs house</option>
            <option value="yali">Merchant’s waterside house</option>
            <option value="mercer">Mercer’s shop</option>
            <option value="chandler">Chandlery</option>
            <option value="coffee">Coffee house</option>
          </optgroup>
        </select></label>
        {home.veranda && <small>Study only · compare with <code>chaos.pair {id}</code></small>}
        {home.urban && <small>{!['lodgings','warehouse','station','works','cacao','raincourt','dyeworks','baths','yali','mercer','chandler','coffee'].includes(home.urban)
          ? 'Still pose at 6.25 cm · see motion in ' : 'Study only · compare with '}<code>chaos.row {id}</code></small>}
        <div class="cb-grid-2">
          {(['eastBays','rearBays'] as const).map(k=><label key={k}>{k==='eastBays'?'East':'Rear'} bays
            <select class="cb-select" value={home[k]} onChange={e=>form({[k]:Number(e.currentTarget.value)})}>
              {[0,1,2,3].map(n=><option key={n} value={n}>{n} · +{n*.5} m</option>)}
            </select></label>)}
        </div>
        {(!home.urban || home.urban==='lodgings') && <div class="cb-grid-2 cr-elements">
          {(Object.keys(elements) as (keyof typeof elements)[]).filter(k=>home.urban ? k==='flowerBox' : !home.veranda || k==='shutters' || k==='flowerBox').map(k=><label key={k}>
            <input type="checkbox" checked={home[k]} onChange={e=>form({[k]:e.currentTarget.checked})}/> {home.veranda && k==='flowerBox' ? 'Flower pots' : elements[k]}
          </label>)}
        </div>}
        {!home.urban && (!home.veranda || home.veranda==='gallery') && <label>Upkeep<select class="cb-select" value={home.upkeep} onChange={e=>form({upkeep:e.currentTarget.value})}>{options(['kept','lived-in','overgrown'])}</select></label>}
      </fieldset>
      <fieldset class="cb-card" disabled={saving}>
        <h4>Household</h4>
        <select aria-label="Household" class="cb-select" value={home.household} onChange={e=>form({household:e.currentTarget.value})}>
          {options(Object.keys(rules.households))}
        </select>
        {same>1 && <><small>Edits here affect {same} homes.</small><button class="cb-btn" onClick={unlink}>Make independent copy</button></>}
        <label>Trade<select class="cb-select" value={person.trade} onChange={e=>household({trade:e.currentTarget.value})}>{options(['mapmaker','herbalist','binder','potter','weaver','postmaster','waterkeeper','tea merchant','cacao factor','cistern keeper','dyer','signaller','silk merchant','route keeper','wheelwright','miller','bath keeper','purser','customs inspector','importer','mercer','chandler','coffee seller','telegrapher','weighmaster','machinist','porter'])}</select></label>
        <label>Means<select class="cb-select" value={person.means} onChange={e=>household({means:e.currentTarget.value})}>{options(['modest','comfortable','prosperous'])}</select></label>
        <label>Textiles<select class="cb-select" value={person.textiles} onChange={e=>household({textiles:e.currentTarget.value})}>{options(['none','rug','curtains','both'])}</select></label>
        <label><input type="checkbox" checked={!!person.mosaic} onChange={e=>household({mosaic:e.currentTarget.checked})}/> Glazed mosaic interior</label>
      </fieldset>
    </aside>
  </div>;
}
