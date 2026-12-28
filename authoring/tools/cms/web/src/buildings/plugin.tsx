import { render } from 'preact';
import { useEffect, useMemo, useRef, useState } from 'preact/hooks';
import type { StudioPluginContext } from '@asset-studio/plugin-kit';
import css from '../../style.css';
import styleSetsCss from './style-sets.css';
import townCss from './town.css';
import { BuildingViewport } from '../BuildingViewport';
import { CottageEditor } from './CottageEditor';
import { StyleStudio, styleMode } from './StyleStudio';
import type { Member } from './styleTypes';
import type {
  BlastResult,
  BuildingDetailResponse,
  BuildingProblem,
  ChaosEditableMeta,
  CompareResponse,
  DoorSpec,
  LodResponse,
  OverviewResponse,
  SpotSpec,
} from '../types';

type TopTab = 'editor' | 'cottages' | 'compare' | 'blocks' | 'styles';

class UndoHistory<T> {
  private entries: T[] = [];
  private cursor = -1;

  reset(initial: T) {
    this.entries = [structuredClone(initial)];
    this.cursor = 0;
  }

  get current(): T | null {
    return this.cursor >= 0 ? this.entries[this.cursor] : null;
  }

  get canUndo(): boolean {
    return this.cursor > 0;
  }

  get canRedo(): boolean {
    return this.cursor >= 0 && this.cursor < this.entries.length - 1;
  }

  push(next: T) {
    this.entries = this.entries.slice(0, this.cursor + 1);
    this.entries.push(structuredClone(next));
    this.cursor = this.entries.length - 1;
  }

  undo(): T | null {
    if (!this.canUndo) return null;
    this.cursor -= 1;
    return this.current;
  }

  redo(): T | null {
    if (!this.canRedo) return null;
    this.cursor += 1;
    return this.current;
  }
}

function BuildingsApp({ ctx }: { ctx: StudioPluginContext }) {
  const api = (path: string) => `${ctx.extBase.replace(/\/+$/, '')}${path}`;

  const [route, setRoute] = useState(ctx.route);
  const [page, section] = route.split('/');
  const tab = ['styles','blocks','cottages','compare'].includes(page) ? page as TopTab : 'editor';
  const [styleTarget, setStyleTarget] = useState<Member>();
  const [styleDirty, setStyleDirty] = useState(false);
  const [revision, setRevision] = useState(0);
  useEffect(()=>ctx.onRouteChange(path=>{ setRoute(path); setStyleTarget(undefined); }),[ctx]);
  function setTab(page: TopTab, section?: string, target?: Member) {
    setStyleTarget(target);
    const next = section ? page+'/'+section : page;
    setRoute(next);
    if (next !== route) ctx.navigate(next);
  }
  const showMembership = (target: Member) => setTab('styles', undefined, target);
  const [overview, setOverview] = useState<OverviewResponse | null>(null);
  const [selectedId, setSelectedId] = useState<string>('townhouse_0625');
  const [palette, setPalette] = useState<string>('redgate');
  const [variant, setVariant] = useState<string>('base');
  const [lod, setLod] = useState<'near' | 'mid' | 'far'>('near');

  const [detail, setDetail] = useState<BuildingDetailResponse | null>(null);
  const [draft, setDraft] = useState<ChaosEditableMeta | null>(null);
  const [dirty, setDirty] = useState(false);
  const [sha, setSha] = useState<string>('');
  const [allowMain, setAllowMain] = useState(false);
  const [problems, setProblems] = useState<BuildingProblem[]>([]);
  const [status, setStatus] = useState<string>('');
  const [busy, setBusy] = useState(false);

  // Viewport controls
  const [cutawayY, setCutawayY] = useState(1);
  const [cutawayZ, setCutawayZ] = useState(1);
  const [showOverlays, setShowOverlays] = useState(true);
  const [cameraPreset, setCameraPreset] = useState('iso');
  const [blastMode, setBlastMode] = useState(false);
  const [blastRadius, setBlastRadius] = useState(2.0);
  const [blastResult, setBlastResult] = useState<BlastResult | null>(null);

  // LOD & Compare data
  const [lodData, setLodData] = useState<LodResponse | null>(null);
  const [compareData, setCompareData] = useState<CompareResponse | null>(null);

  const historyRef = useRef(new UndoHistory<ChaosEditableMeta>());

  async function fetchJson<T>(path: string, init?: RequestInit): Promise<T> {
    const res = await fetch(api(path), {
      ...init,
      headers: {
        'Content-Type': 'application/json',
        ...(allowMain ? { 'X-Studio-Allow-Main-Edit': 'true' } : {}),
        ...(init?.headers ?? {}),
      },
    });
    const body = await res.json().catch(() => ({}));
    if (!res.ok) {
      const err = new Error(body.error || `HTTP ${res.status}`) as Error & { status?: number; issues?: BuildingProblem[] };
      err.status = res.status;
      err.issues = body.issues;
      throw err;
    }
    return body as T;
  }

  const loadOverview = async () => {
    try {
      const data = await fetchJson<OverviewResponse>('/api/buildings');
      setOverview(data);
      if (data.buildings.length > 0 && !data.buildings.some((b) => b.id === selectedId)) {
        setSelectedId(data.buildings[0].id);
      }
    } catch (e) {
      setStatus(String(e instanceof Error ? e.message : e));
    }
  };

  const loadBuilding = async (id: string, pal: string, varName: string, lodMode: 'near' | 'mid' | 'far', resetDraft: boolean) => {
    setBusy(true);
    setBlastResult(null);
    try {
      const qs = new URLSearchParams({ palette: pal, variant: varName, lod: lodMode });
      const data = await fetchJson<BuildingDetailResponse>(`/api/buildings/${encodeURIComponent(id)}?${qs}`);
      setDetail(data);
      setProblems(data.problems ?? []);
      setSha(data.sha256);
      if (resetDraft) {
        historyRef.current.reset(data.chaosEditable);
        setDraft(structuredClone(data.chaosEditable));
        setDirty(false);
      }
      const lods = await fetchJson<LodResponse>(`/api/buildings/${encodeURIComponent(id)}/lod?palette=${encodeURIComponent(pal)}&variant=${encodeURIComponent(varName)}`);
      setLodData(lods);
      setStatus('');
    } catch (e) {
      setStatus(String(e instanceof Error ? e.message : e));
    } finally {
      setBusy(false);
    }
  };

  useEffect(() => {
    void loadOverview();
  }, []);

  useEffect(() => {
    if (!selectedId) return;
    void loadBuilding(selectedId, palette, variant, lod, true);
  }, [selectedId]);

  useEffect(() => {
    if (!selectedId || !detail) return;
    void loadBuilding(selectedId, palette, variant, lod, false);
  }, [palette, variant, lod]);

  useEffect(() => {
    if (tab === 'compare') {
      void fetchJson<CompareResponse>(`/api/buildings/compare?palette=${encodeURIComponent(palette)}`)
        .then(setCompareData)
        .catch((e) => setStatus(String(e)));
    }
  }, [tab, palette]);

  // Keyboard undo/redo & save shortcuts
  useEffect(() => {
    if (tab !== 'editor') return;
    const onKey = (ev: KeyboardEvent) => {
      const tag = (ev.target as HTMLElement | null)?.tagName;
      if (tag === 'INPUT' || tag === 'SELECT' || tag === 'TEXTAREA') return;
      if ((ev.ctrlKey || ev.metaKey) && ev.key.toLowerCase() === 'z') {
        ev.preventDefault();
        const next = ev.shiftKey ? historyRef.current.redo() : historyRef.current.undo();
        if (next) {
          setDraft(structuredClone(next));
          setDirty(true);
        }
      } else if ((ev.ctrlKey || ev.metaKey) && ev.key.toLowerCase() === 's') {
        ev.preventDefault();
        void handleSave();
      }
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  });

  const pushDraft = (mutate: (next: ChaosEditableMeta) => void) => {
    if (!draft) return;
    const next = structuredClone(draft);
    mutate(next);
    historyRef.current.push(next);
    setDraft(next);
    setDirty(true);
    setStatus('Unsaved metadata changes.');
  };

  const handleCheck = async () => {
    if (!draft || !selectedId) return;
    setBusy(true);
    setStatus('Running BuildingCheck…');
    try {
      const res = await fetchJson<{ ok: boolean; problems: BuildingProblem[] }>(
        `/api/buildings/${encodeURIComponent(selectedId)}/check`,
        { method: 'POST', body: JSON.stringify({ chaos: draft }) },
      );
      setProblems(res.problems ?? []);
      setStatus(res.ok ? 'BuildingCheck passed (0 errors).' : `BuildingCheck found ${res.problems.length} issue(s).`);
    } catch (e) {
      setStatus(String(e instanceof Error ? e.message : e));
    } finally {
      setBusy(false);
    }
  };

  const handleSave = async () => {
    if (!draft || !selectedId) return;
    setBusy(true);
    setStatus('Checking and saving…');
    try {
      const res = await fetchJson<{ saved: boolean; file: string; sha256: string; problems: BuildingProblem[] }>(
        `/api/buildings/${encodeURIComponent(selectedId)}`,
        { method: 'PUT', body: JSON.stringify({ chaos: draft, sha256: sha, allowMain }) },
      );
      setSha(res.sha256);
      setProblems(res.problems ?? []);
      setDirty(false);
      setStatus(`Saved ${res.file} (passed BuildingCheck).`);
      ctx.toast(`Saved ${res.file}`);
      setRevision(n=>n+1);
      void loadOverview();
    } catch (e) {
      const err = e as Error & { issues?: BuildingProblem[] };
      if (err.issues && err.issues.length > 0) setProblems(err.issues);
      setStatus(err.message);
    } finally {
      setBusy(false);
    }
  };

  const handleBlastAt = async (pt: [number, number, number]) => {
    if (!selectedId) return;
    setBusy(true);
    setStatus(`Simulating blast at (${pt[0]}, ${pt[1]}, ${pt[2]}) r=${blastRadius} m…`);
    try {
      const res = await fetchJson<BlastResult>(`/api/buildings/${encodeURIComponent(selectedId)}/blast`, {
        method: 'POST',
        body: JSON.stringify({ x: pt[0], y: pt[1], z: pt[2], radius: blastRadius, palette, variant }),
      });
      setBlastResult(res);
      setStatus(
        `Blast carved ${res.removedByBlast.toLocaleString()} cubes · ${res.unsupportedCollapseCubes.toLocaleString()} unsupported · roof ${Math.round(res.roofShelterFraction * 100)}%`,
      );
    } catch (e) {
      setStatus(String(e instanceof Error ? e.message : e));
    } finally {
      setBusy(false);
    }
  };

  const currentItem = useMemo(
    () => overview?.buildings.find((b) => b.id === selectedId) ?? null,
    [overview, selectedId],
  );

  const inGameCommand = useMemo(() => {
    if (!selectedId) return '';
    return variant && variant !== 'base'
      ? `chaos.building ${selectedId} ${palette} ${variant}`
      : `chaos.building ${selectedId} ${palette}`;
  }, [selectedId, palette, variant]);

  const boxesToShow = blastResult ? blastResult.supportedBoxes : (detail?.boxes ?? []);
  const designId = selectedId + (variant && variant !== 'base' ? '/' + variant : '');
  const unsupportedToShow = blastResult ? blastResult.unsupportedBoxes : [];

  return (
    <div class="chaos-buildings-root">
      <header class="cb-topbar">
        <div class="cb-tabs">
          <button type="button" class={`cb-btn ${tab === 'editor' ? 'active' : ''}`} onClick={() => setTab('editor')}>
            Buildings
          </button>
          <button type="button" class={`cb-btn ${tab === 'cottages' ? 'active' : ''}`} onClick={() => setTab('cottages')}>
            Cottage rules
          </button>
          <button type="button" class={`cb-btn ${tab === 'styles' ? 'active' : ''}`} onClick={() => setTab('styles')}>
            Style sets{styleDirty ? ' •' : ''}
          </button>
          <button type="button" class={`cb-btn ${tab === 'blocks' ? 'active' : ''}`} onClick={() => setTab('blocks')}>
            Town blocks{styleDirty ? ' •' : ''}
          </button>
          <button type="button" class={`cb-btn ${tab === 'compare' ? 'active' : ''}`} onClick={() => setTab('compare')}>
            Cube sizes
          </button>
        </div>

        <div class="cb-row">
          {overview?.editing.mainCheckoutGuard && !allowMain && (
            <button type="button" class="cb-btn danger" onClick={() => setAllowMain(true)} title="Main checkout save guard active">
              Locked on main — Unlock
            </button>
          )}
          {overview?.editing && (
            <span class="cb-badge">
              {overview.editing.worktree ? `worktree: ${overview.editing.branch}` : `branch: ${overview.editing.branch}`}
            </span>
          )}
          <button
            type="button"
            class="cb-btn"
            onClick={() => ctx.openPlugin('voxel-lab', selectedId ? `${selectedId}` : '')}
            hidden={tab !== 'editor'}
            title="Open this building file in Asset Studio's Voxel Lab to sculpt cubes and reliefs directly"
          >
            Sculpt Cubes in Voxel Lab ↗
          </button>
        </div>
      </header>

      <CottageEditor atlas={api('/api/cottages/atlas')} active={tab === 'cottages'} api={fetchJson}
        onSaved={()=>setRevision(n=>n+1)} onMembership={showMembership}
        locked={!!overview?.editing.mainCheckoutGuard && !allowMain} />
      <StyleStudio atlas={api('/api/cottages/atlas')} active={tab === 'styles' || tab === 'blocks'}
        frontages={section==='frontages'} switchBlocks={legacy=>setTab('blocks',legacy?'frontages':undefined)}
        mode={styleMode(section)} setMode={mode=>setTab('styles',mode)}
        blocks={tab==='blocks'} api={fetchJson} locked={!overview || overview.editing.mainCheckoutGuard && !allowMain}
        palettes={overview?.palettes ?? {}} focus={styleTarget} revision={revision} onDirty={setStyleDirty}/>
      {tab === 'editor' && (
        <div class="cb-layout">
          {/* Left sidebar: building catalog + palette + variant + LOD */}
          <aside class="cb-sidebar">
            <div class="cb-card">
              <h4>Authored Buildings</h4>
              {(overview?.buildings ?? []).map((b) => {
                const errCount = b.problems.filter((p) => p.severity === 'error').length;
                return (
                  <button
                    key={b.id}
                    type="button"
                    class={`cb-building-item ${b.id === selectedId ? 'selected' : ''}`}
                    onClick={() => {
                      setSelectedId(b.id);
                      setVariant('base');
                      setPalette(b.palette);
                      setLod('near');
                    }}
                  >
                    <div class="cb-row" style={{ justifyContent: 'space-between' }}>
                      <strong>{b.name}</strong>
                      <span class={`cb-badge ${errCount > 0 ? 'err' : 'ok'}`}>{errCount > 0 ? `${errCount} err` : 'OK'}</span>
                    </div>
                    <div class="cb-row" style={{ fontSize: '11px', color: '#9ba7be' }}>
                      <span>{(b.cube * 100).toFixed(2)} cm</span>
                      <span>·</span>
                      <span>{b.kind}</span>
                      <span>·</span>
                      <span>{b.doorsCount}d / {b.spotsCount}s</span>
                    </div>
                  </button>
                );
              })}
            </div>

            <div class="cb-card">
              <h4>Town Palette (Role → Look)</h4>
              <select class="cb-select" value={palette} onChange={(e) => setPalette((e.target as HTMLSelectElement).value)}>
                {Object.entries(overview?.palettes ?? {}).map(([id, pal]) => (
                  <option key={id} value={id}>
                    {pal.name} ({pal.wealth})
                  </option>
                ))}
              </select>
              {overview?.palettes[palette] && (
                <div style={{ fontSize: '11px', color: '#9ba7be' }}>{overview.palettes[palette].description}</div>
              )}
            </div>

            {currentItem && currentItem.variants.length > 0 && (
              <div class="cb-card">
                <h4>Parametric Variant</h4>
                <select class="cb-select" value={variant} onChange={(e) => setVariant((e.target as HTMLSelectElement).value)}>
                  <option value="base">Base Authored File</option>
                  {currentItem.variants.map((v) => (
                    <option key={v} value={v}>
                      {v}
                    </option>
                  ))}
                </select>
              </div>
            )}

            <div class="cb-card">
              <h4>Style sets</h4>
              <button class="cb-btn" onClick={()=>showMembership({group:'buildings',key:'model/'+designId})}>Building membership</button>
              {detail?.meta?.rooms?.map(r=><button key={r.id} class="cb-btn"
                onClick={()=>showMembership({group:'interiors',key:'room/'+designId+'/'+r.id})}>{r.name} · interior</button>)}
            </div>
            <div class="cb-card">
              <h4>Distance Ring LOD</h4>
              <div class="cb-row">
                {(['near', 'mid', 'far'] as const).map((ring) => (
                  <button
                    key={ring}
                    type="button"
                    class={`cb-btn ${lod === ring ? 'active' : ''}`}
                    onClick={() => setLod(ring)}
                    style={{ flex: 1 }}
                  >
                    {ring === 'near' ? 'Near' : ring === 'mid' ? '50 cm' : '2 m'}
                  </button>
                ))}
              </div>
              {lodData && (
                <div style={{ fontSize: '11px', color: '#9ba7be', display: 'flex', flexDirection: 'column', gap: '3px' }}>
                  {lodData.rings.map((r) => (
                    <div key={r.ring}>
                      <strong>{r.ring}</strong> ({r.cube * 100} cm, &gt;{r.distanceHintMetres} m) ·{' '}
                      {r.solidCubes.toLocaleString()} cubes · {Math.round(r.silhouetteRetention * 100)}% silhouette
                    </div>
                  ))}
                </div>
              )}
            </div>

            <div class="cb-card">
              <h4>Judge in Running Game</h4>
              <div class="cb-code">{inGameCommand}</div>
              <div class="cb-row">
                <button
                  type="button"
                  class="cb-btn"
                  style={{ flex: 1 }}
                  onClick={() => {
                    void navigator.clipboard?.writeText(inGameCommand);
                    ctx.toast(`Copied: ${inGameCommand}`);
                  }}
                >
                  Copy Command
                </button>
                <button
                  type="button"
                  class="cb-btn"
                  onClick={() => {
                    const cmd = `chaos.street ${detail && detail.cube < 0.1 ? '0625' : '125'} poor_quarter rich_quarter 10`;
                    void navigator.clipboard?.writeText(cmd);
                    ctx.toast(`Copied: ${cmd}`);
                  }}
                >
                  Copy Street
                </button>
              </div>
            </div>
          </aside>

          {/* Center: Interactive 3D Viewport + Cutaway + Blast + Cost Readout */}
          <main class="cb-main">
            <div class="cb-viewport-wrap">
              {detail && (
                <BuildingViewport
                  boxes={boxesToShow}
                  unsupportedBoxes={unsupportedToShow}
                  cubeSize={detail.cube}
                  widthMetres={detail.metrics.widthMetres}
                  heightMetres={detail.metrics.heightMetres}
                  depthMetres={detail.metrics.depthMetres}
                  meta={draft}
                  cutawayY={cutawayY}
                  cutawayZ={cutawayZ}
                  showOverlays={showOverlays}
                  blastMode={blastMode}
                  cameraPreset={cameraPreset}
                  onBlastClick={(pt) => void handleBlastAt(pt)}
                />
              )}

              <div class="cb-viewport-overlay">
                <div class="cb-overlay-group">
                  {['iso', 'front', 'side', 'back', 'top'].map((view) => (
                    <button
                      key={view}
                      type="button"
                      class={`cb-btn ${cameraPreset === view ? 'active' : ''}`}
                      onClick={() => setCameraPreset(view)}
                    >
                      {view.toUpperCase()}
                    </button>
                  ))}
                  <button
                    type="button"
                    class={`cb-btn ${showOverlays ? 'active' : ''}`}
                    onClick={() => setShowOverlays(!showOverlays)}
                  >
                    Overlays: {showOverlays ? 'ON' : 'OFF'}
                  </button>
                </div>

                <div class="cb-overlay-group">
                  <button
                    type="button"
                    class={`cb-btn ${blastMode ? 'danger' : ''}`}
                    onClick={() => setBlastMode(!blastMode)}
                    title="Click any face on the building to shoot a shell hole and test structural support"
                  >
                    {blastMode ? 'Blast Mode ON (Click Building)' : 'Shoot Hole'}
                  </button>
                  {blastResult && (
                    <button type="button" class="cb-btn" onClick={() => setBlastResult(null)}>
                      Repair
                    </button>
                  )}
                </div>
              </div>
            </div>

            {/* Cutaway & blast sliders */}
            <div class="cb-metrics-bar" style={{ borderTop: '1px solid #2b3140', alignItems: 'center' }}>
              <label class="cb-row">
                <span>Cut Y:</span>
                <input
                  type="range"
                  min={0.1}
                  max={1}
                  step={0.02}
                  value={cutawayY}
                  onInput={(e) => setCutawayY(Number((e.target as HTMLInputElement).value))}
                />
                <span>{Math.round(cutawayY * 100)}%</span>
              </label>
              <label class="cb-row">
                <span>Cut Front (Z):</span>
                <input
                  type="range"
                  min={0.15}
                  max={1}
                  step={0.02}
                  value={cutawayZ}
                  onInput={(e) => setCutawayZ(Number((e.target as HTMLInputElement).value))}
                />
                <span>{Math.round(cutawayZ * 100)}%</span>
              </label>
              <label class="cb-row">
                <span>Blast Radius:</span>
                <input
                  type="range"
                  min={0.75}
                  max={3.5}
                  step={0.25}
                  value={blastRadius}
                  onInput={(e) => setBlastRadius(Number((e.target as HTMLInputElement).value))}
                />
                <span>{blastRadius.toFixed(2)} m</span>
              </label>
            </div>

            {/* Cost readout bar (Guideline 11) */}
            {detail && (
              <div class="cb-metrics-bar">
                <span>
                  Size: <strong>{detail.metrics.widthMetres} × {detail.metrics.depthMetres} × {detail.metrics.heightMetres} m</strong> ({(detail.cube * 100).toFixed(2)} cm)
                </span>
                <span>
                  Cubes: <strong>{detail.metrics.solidCubes.toLocaleString()}</strong>
                </span>
                <span>
                  Greedy Faces: <strong>{detail.metrics.greedyFaces.toLocaleString()}</strong>
                </span>
                <span>
                  Build: <strong>{detail.metrics.buildMs} ms</strong>
                </span>
                <span>
                  Street of 20: <strong>{detail.metrics.streetOf20.solidCubes.toLocaleString()} cubes / {detail.metrics.streetOf20.greedyFaces.toLocaleString()} faces</strong>
                </span>
              </div>
            )}
          </main>

          {/* Right Inspector: Undo/Redo, Check/Save, Blast Summary, Metadata Editor */}
          <aside class="cb-inspector">
            <div class="cb-card">
              <h4>Save &amp; Validate (Game Check)</h4>
              <div class="cb-row">
                <button
                  type="button"
                  class="cb-btn"
                  disabled={!historyRef.current.canUndo || busy}
                  onClick={() => {
                    const prev = historyRef.current.undo();
                    if (prev) {
                      setDraft(structuredClone(prev));
                      setDirty(true);
                    }
                  }}
                >
                  Undo
                </button>
                <button
                  type="button"
                  class="cb-btn"
                  disabled={!historyRef.current.canRedo || busy}
                  onClick={() => {
                    const next = historyRef.current.redo();
                    if (next) {
                      setDraft(structuredClone(next));
                      setDirty(true);
                    }
                  }}
                >
                  Redo
                </button>
                <button type="button" class="cb-btn" disabled={busy} onClick={() => void handleCheck()}>
                  Check
                </button>
                <button type="button" class="cb-btn primary" disabled={busy || !dirty} onClick={() => void handleSave()}>
                  Save
                </button>
              </div>
              {status && <div style={{ fontSize: '12px', color: '#cbd5e1' }}>{status}</div>}
              {problems.map((p, idx) => (
                <div key={idx} class={`cb-problem ${p.severity === 'warning' ? 'warning' : ''}`}>
                  <strong>{p.where}</strong>: {p.message}
                </div>
              ))}
            </div>

            {blastResult && (
              <div class="cb-card">
                <h4>Blast Damage Report</h4>
                <div>Removed: <strong>{blastResult.removedByBlast.toLocaleString()}</strong> cubes</div>
                <div>Supported remaining: <strong>{blastResult.supportedRemainingCubes.toLocaleString()}</strong></div>
                <div>Unsupported (falls, red): <strong style={{ color: '#f87171' }}>{blastResult.unsupportedCollapseCubes.toLocaleString()}</strong></div>
                <div>Roof shelter intact: <strong>{Math.round(blastResult.roofShelterFraction * 100)}%</strong></div>
                <div>Surviving spots: <strong>{blastResult.survivingSpots.join(', ') || 'none'}</strong></div>
                {blastResult.lostSpots.length > 0 && (
                  <div style={{ color: '#fca5a5' }}>Lost spots: {blastResult.lostSpots.join(', ')}</div>
                )}
              </div>
            )}

            {draft && (
              <>
                <div class="cb-card">
                  <h4>Plot &amp; Grid</h4>
                  <div class="cb-grid-2">
                    <div class="cb-field">
                      <label>Kind</label>
                      <input
                        class="cb-input"
                        value={draft.kind}
                        onInput={(e) => pushDraft((d) => { d.kind = (e.target as HTMLInputElement).value; })}
                      />
                    </div>
                    <div class="cb-field">
                      <label>Front Side</label>
                      <select
                        class="cb-select"
                        value={draft.front}
                        onChange={(e) => pushDraft((d) => { d.front = (e.target as HTMLSelectElement).value; })}
                      >
                        {['north', 'east', 'south', 'west'].map((s) => <option key={s} value={s}>{s}</option>)}
                      </select>
                    </div>
                    <div class="cb-field">
                      <label>Plot Width (m)</label>
                      <input
                        type="number"
                        step="0.25"
                        class="cb-input"
                        value={draft.plot[0]}
                        onInput={(e) => pushDraft((d) => { d.plot[0] = Number((e.target as HTMLInputElement).value); })}
                      />
                    </div>
                    <div class="cb-field">
                      <label>Plot Depth (m)</label>
                      <input
                        type="number"
                        step="0.25"
                        class="cb-input"
                        value={draft.plot[1]}
                        onInput={(e) => pushDraft((d) => { d.plot[1] = Number((e.target as HTMLInputElement).value); })}
                      />
                    </div>
                    <div class="cb-field">
                      <label>Default Palette</label>
                      <select
                        class="cb-select"
                        value={draft.palette}
                        onChange={(e) => pushDraft((d) => { d.palette = (e.target as HTMLSelectElement).value; })}
                      >
                        {Object.keys(overview?.palettes ?? {}).map((id) => <option key={id} value={id}>{id}</option>)}
                      </select>
                    </div>
                    <div class="cb-field">
                      <label>Block Side (m)</label>
                      <input
                        type="number"
                        step="1"
                        class="cb-input"
                        value={draft.blockMetres}
                        onInput={(e) => pushDraft((d) => { d.blockMetres = Number((e.target as HTMLInputElement).value); })}
                      />
                    </div>
                  </div>
                </div>

                <div class="cb-card">
                  <div class="cb-row" style={{ justifyContent: 'space-between' }}>
                    <h4>Doors &amp; Gates ({draft.doors.length})</h4>
                    <button
                      type="button"
                      class="cb-btn"
                      onClick={() => pushDraft((d) => {
                        const next: DoorSpec = {
                          id: `door_${d.doors.length + 1}`,
                          name: `Door ${d.doors.length + 1}`,
                          kind: 'door',
                          side: d.front,
                          at: [8, 1, 8],
                          width: 8,
                          height: 16,
                          doorstep: [12, 1, 12],
                        };
                        d.doors.push(next);
                      })}
                    >
                      + Door
                    </button>
                  </div>
                  {draft.doors.map((door, idx) => (
                    <div key={door.id + idx} style={{ borderTop: '1px solid #2a3040', paddingTop: '6px', display: 'flex', flexDirection: 'column', gap: '4px' }}>
                      <div class="cb-row">
                        <input
                          class="cb-input"
                          value={door.id}
                          onInput={(e) => pushDraft((d) => { d.doors[idx].id = (e.target as HTMLInputElement).value; })}
                        />
                        <select
                          class="cb-select"
                          style={{ width: '90px' }}
                          value={door.kind}
                          onChange={(e) => pushDraft((d) => { d.doors[idx].kind = (e.target as HTMLSelectElement).value; })}
                        >
                          <option value="door">door</option>
                          <option value="gate">gate</option>
                        </select>
                        <button type="button" class="cb-btn" onClick={() => pushDraft((d) => { d.doors.splice(idx, 1); })}>×</button>
                      </div>
                      <div style={{ fontSize: '11px', color: '#9ba7be' }}>
                        side={door.side} · clear={(door.width * (detail?.cube ?? 0.125)).toFixed(2)}×{(door.height * (detail?.cube ?? 0.125)).toFixed(2)} m · step=[{door.doorstep.join(',')}]
                      </div>
                    </div>
                  ))}
                </div>

                <div class="cb-card">
                  <div class="cb-row" style={{ justifyContent: 'space-between' }}>
                    <h4>Spots ({draft.spots.length})</h4>
                    <button
                      type="button"
                      class="cb-btn"
                      onClick={() => pushDraft((d) => {
                        const next: SpotSpec = {
                          id: `spot_${d.spots.length + 1}`,
                          name: `Spot ${d.spots.length + 1}`,
                          goodFor: 'work',
                          forWhom: 'resident',
                          storey: d.storeys[0]?.id ?? 'ground',
                          at: [16, d.storeys[0]?.y ?? 1, 16],
                          facing: d.front,
                          indoor: true,
                        };
                        d.spots.push(next);
                      })}
                    >
                      + Spot
                    </button>
                  </div>
                  {draft.spots.map((sp, idx) => (
                    <div key={sp.id + idx} style={{ borderTop: '1px solid #2a3040', paddingTop: '6px', display: 'flex', flexDirection: 'column', gap: '4px' }}>
                      <div class="cb-row">
                        <input
                          class="cb-input"
                          value={sp.id}
                          onInput={(e) => pushDraft((d) => { d.spots[idx].id = (e.target as HTMLInputElement).value; })}
                        />
                        <input
                          class="cb-input"
                          style={{ width: '80px' }}
                          value={sp.goodFor}
                          title="goodFor (sleep, work, shoot, rest)"
                          onInput={(e) => pushDraft((d) => { d.spots[idx].goodFor = (e.target as HTMLInputElement).value; })}
                        />
                        <button type="button" class="cb-btn" onClick={() => pushDraft((d) => { d.spots.splice(idx, 1); })}>×</button>
                      </div>
                      <div class="cb-grid-3">
                        <input type="number" class="cb-input" value={sp.at[0]} onInput={(e) => pushDraft((d) => { d.spots[idx].at[0] = Number((e.target as HTMLInputElement).value); })} />
                        <input type="number" class="cb-input" value={sp.at[1]} onInput={(e) => pushDraft((d) => { d.spots[idx].at[1] = Number((e.target as HTMLInputElement).value); })} />
                        <input type="number" class="cb-input" value={sp.at[2]} onInput={(e) => pushDraft((d) => { d.spots[idx].at[2] = Number((e.target as HTMLInputElement).value); })} />
                      </div>
                      <div class="cb-row">
                        <input
                          class="cb-input"
                          value={sp.forWhom}
                          title="forWhom (resident, guest, keeper, defender)"
                          onInput={(e) => pushDraft((d) => { d.spots[idx].forWhom = (e.target as HTMLInputElement).value; })}
                        />
                        <select
                          class="cb-select"
                          style={{ width: '90px' }}
                          value={sp.facing}
                          onChange={(e) => pushDraft((d) => { d.spots[idx].facing = (e.target as HTMLSelectElement).value; })}
                        >
                          {['north', 'east', 'south', 'west'].map((s) => <option key={s} value={s}>{s}</option>)}
                        </select>
                      </div>
                    </div>
                  ))}
                </div>
              </>
            )}
          </aside>
        </div>
      )}

      {tab === 'compare' && (
        <div class="cb-compare-wrap">
          <div class="cb-card">
            <h4>Architecture at 6.25 cm · Land at 12.5 cm</h4>
            <p style={{ margin: 0, color: '#cbd5e1' }}>
              Same 7.5 × 7.0 × 8.0 m hollow 2-storey town house built in both scales. Use <code>chaos.compare {palette}</code> in the running game to walk beside both houses under real sunlight and half-cube relief.
            </p>
            {compareData && (
              <table class="cb-table">
                <thead>
                  <tr>
                    <th>Scale</th>
                    <th>Single House Cubes</th>
                    <th>Single House Greedy Faces</th>
                    <th>Street of 20 Cubes</th>
                    <th>Street of 20 Faces</th>
                    <th>Notes</th>
                  </tr>
                </thead>
                <tbody>
                  <tr>
                    <td><strong>12.5 cm</strong> (Ring 0)</td>
                    <td>{compareData.house125.solidCubes.toLocaleString()}</td>
                    <td>{compareData.house125.greedyFaces.toLocaleString()}</td>
                    <td>{compareData.streetOf20.scale125.solidCubes.toLocaleString()}</td>
                    <td>{compareData.streetOf20.scale125.greedyFaces.toLocaleString()}</td>
                    <td>Lives directly in land Ring 0/1/2 with 6.25 cm relief &amp; unified craters/LOD</td>
                  </tr>
                  <tr>
                    <td><strong>6.25 cm</strong> (Session)</td>
                    <td>{compareData.house0625.solidCubes.toLocaleString()} ({compareData.cubeRatio}×)</td>
                    <td>{compareData.house0625.greedyFaces.toLocaleString()} ({compareData.faceRatio}×)</td>
                    <td>{compareData.streetOf20.scale0625.solidCubes.toLocaleString()}</td>
                    <td>{compareData.streetOf20.scale0625.greedyFaces.toLocaleString()}</td>
                    <td>Architecture target in a separate SpatialSession with 3.125 cm relief</td>
                  </tr>
                </tbody>
              </table>
            )}
          </div>
        </div>
      )}

    </div>
  );
}

/** Asset Studio `tab` slot entry point. */
export function mount(container: HTMLElement, ctx: StudioPluginContext) {
  const styleEl = document.createElement('style');
  styleEl.textContent = css + styleSetsCss + townCss;
  container.appendChild(styleEl);

  const root = document.createElement('div');
  root.style.height = '100%';
  container.appendChild(root);

  render(<BuildingsApp ctx={ctx} />, root);

  return () => {
    render(null, root);
    root.remove();
    styleEl.remove();
  };
}
