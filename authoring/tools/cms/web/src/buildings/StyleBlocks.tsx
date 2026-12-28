import { BlockView, type Sheet } from './StyleGallery';
import { memberships, type Block } from './styleTypes';

interface Props {
  sheet: Sheet;
  id: string;
  palette: string;
  patch: (changes: Partial<Block>)=>void;
  side: (metres:number)=>void;
  toggle: (setId:string)=>void;
  remove: ()=>void;
}

export function StyleBlocks({sheet, id, palette, patch, side, toggle, remove}: Props) {
  const {rules, report} = sheet;
  const {name, frontage} = rules.blocks[id];
  const pieces = report.inventory.buildings;
  const width = frontage.reduce((n,k)=>n+(pieces[k]?.width ?? 0),0);
  const owners = memberships(rules, 'blocks', id);
  const paint = owners[0]?.[1].palette ?? palette;
  const change = (i: number, key: string) => patch({frontage:frontage.map((k,index)=>index===i ? key : k)});
  function move(i: number, j: number) {
    const next = [...frontage];
    [next[i],next[j]]=[next[j],next[i]];
    patch({frontage:next});
  }
  return <>
    <BlockView sheet={sheet} id={id} palette={paint}/>
    <div class="ss-block-data">
      <label>Block name<input class="cb-input" value={name} onInput={e=>patch({name:e.currentTarget.value})}/></label>
      <label>All blocks · side in metres<input class="cb-input" value={rules.blockSide} type="number" step="1"
        onChange={e=>side(Number(e.currentTarget.value))}/></label>
    </div>
    <h3>Street frontage</h3>
    <p>{width.toFixed(2)} m used of {rules.blockSide} m · South-facing plots on a 4 m street. Sizes include eaves and exclude gardens.</p>
    {frontage.map((key,i)=><div class="ss-lot" key={i}>
      <span>{i+1}</span>
      <select class="cb-select" value={key} aria-label={'Building on plot '+(i+1)} onChange={e=>change(i,e.currentTarget.value)}>
        {!pieces[key] && <option value={key}>Missing · {key}</option>}
        {Object.entries(pieces).map(([k,b])=><option key={k} value={k}>{b.name} · {b.detail}</option>)}
      </select>
      <span>{pieces[key]?.width.toFixed(2)} m</span>
      <button class="cb-btn" aria-label={'Move plot '+(i+1)+' left'} disabled={i===0} onClick={()=>move(i,i-1)}>←</button>
      <button class="cb-btn" aria-label={'Move plot '+(i+1)+' right'} disabled={i===frontage.length-1} onClick={()=>move(i,i+1)}>→</button>
      <button class="cb-btn" aria-label={'Remove plot '+(i+1)} disabled={frontage.length<=1}
        onClick={()=>patch({frontage:frontage.filter((_,j)=>j!==i)})}>×</button>
    </div>)}
    <button class="cb-btn" onClick={()=>patch({frontage:[...frontage,frontage.at(-1) ?? Object.keys(pieces)[0]]})}>+ Add plot</button>
    <h3>Block membership</h3>
    <p>Assign the whole block independently. Buildings borrowed from another set stay shared.</p>
    {Object.entries(rules.sets).map(([k,s])=>{
      const outside = [...new Set(frontage.filter(key=>!s.buildings.includes(key)))];
      return <label class="ss-check" key={k}>
        <input type="checkbox" checked={s.blocks.includes(id)} onChange={()=>toggle(k)}/>
        <span>{s.name}
          {s.blocks.includes(id) && outside.length>0 && <small class="ss-mixed">
            Outside this set · {outside.map(b=>pieces[b]?.name ?? b).join(', ')}
          </small>}
        </span>
      </label>;
    })}
    <button class="cb-btn danger" onClick={remove}>Remove block</button>
  </>;
}
