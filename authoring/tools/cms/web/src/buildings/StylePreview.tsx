import { useEffect, useRef, useState } from 'preact/hooks';
import * as THREE from 'three';
import { addFittings, addSolids, disposeGroup, type RoomFittings } from '../BuildingViewport';
import type { StructureBox } from '../types';

export type StyleApi = <T>(path: string, init?: RequestInit) => Promise<T>;
export type Distance = 'near' | 'mid' | 'far';
export interface Centre { x: number; z: number }
type Point = [number, number, number];

interface PieceView {
  boxes: StructureBox[];
  front: string;
  widthMetres: number;
  depthMetres: number;
  heightMetres: number;
  fittings?: RoomFittings;
  room?: { min: Point; max: Point };
}

interface Preview {
  painter: StylePainter;
  title: string;
  members: string[];
  palette: string;
  distance?: Distance;
  silhouette?: boolean;
  centres?: Centre[];
  side?: number;
  skylineHeight?: number;
}

// One offscreen context for the entire sheet. Each tile keeps a still while
// the next one renders. Repeated houses share geometry requests, even in blocks.
export class StylePainter {
  private renderer?: THREE.WebGLRenderer;
  private views = new Map<string, Promise<PieceView>>();
  private atlas?: Promise<THREE.Texture>;
  private abort = new AbortController();

  constructor(private api: StyleApi, private atlasUrl: string) {}

  dispose() {
    this.abort.abort();
    this.views.clear();
    this.renderer?.dispose();
    this.renderer?.forceContextLoss();
    this.atlas?.then(t => t.dispose()).catch(() => {});
  }

  view(piece: string, paint: string, lod: Distance) {
    const palette = piece.startsWith('home/') || piece.startsWith('household/') ? '' : paint;
    const key = new URLSearchParams({piece, palette, lod}).toString();
    let pending = this.views.get(key);
    if (!pending) {
      pending = this.api<PieceView>('/api/styles/view?' + key, {signal: this.abort.signal});
      this.views.set(key, pending);
      pending.catch(() => this.views.delete(key));
      if (this.views.size > 36) this.views.delete(this.views.keys().next().value!);
    }
    return pending;
  }

  async draw(canvas: HTMLCanvasElement, props: Preview, cancelled: () => boolean) {
    const {members, palette, distance = 'near', centres, side = 0, silhouette} = props;
    const pieces = await Promise.all(members.map(key => this.view(key, palette, distance)));
    const first = pieces[0];
    const atlas = first.fittings && !centres
      ? await (this.atlas ??= new THREE.TextureLoader().loadAsync(this.atlasUrl)) : null;
    if (cancelled() || this.abort.signal.aborted) return;
    const gl = this.renderer ??= new THREE.WebGLRenderer({alpha: true, antialias: true});
    const scene = new THREE.Scene();
    const group = new THREE.Group();
    scene.add(group);
    scene.add(new THREE.HemisphereLight(0xe6efff, 0xc69e78, 1.8));
    const sun = new THREE.DirectionalLight(0xffedd0, 2.08);
    sun.position.set(6, 11, 8);
    scene.add(sun);

    const aspect = canvas.width / canvas.height;
    const room = first.room;
    let camera: THREE.Camera;
    let horizon = 1;
    if (first.fittings && atlas) {
      addSolids(group, first.boxes);
      addFittings(group, first.fittings, atlas.clone());
      camera = new THREE.PerspectiveCamera(53, aspect, .02, 60);
      camera.position.set(...first.fittings.eye);
      camera.lookAt(...first.fittings.target);
    } else if (room) {
      // Cut just above the sills of the named storey. Keep the adjacent walls
      // in frame so empty rooms are still legible as part of the building.
      const {min, max} = room;
      const boxes = first.boxes.filter(b => b.max[1] > min[1] - .3);
      addSolids(group, boxes, Math.min(max[1], min[1] + 1.25));
      const width = Math.max(max[0]-min[0]+2.4, (max[2]-min[2]+2.4)*aspect) * .57;
      camera = new THREE.OrthographicCamera(-width, width, width/aspect, -width/aspect, .1, 160);
      const x = (min[0]+max[0])/2, z = (min[2]+max[2])/2;
      camera.position.set(x+1.5, min[1]+28, z+10);
      camera.lookAt(x, min[1], z);
    } else {
      for (const [i, b] of pieces.entries()) {
        const model = new THREE.Group();
        const pivot = new THREE.Group();
        addSolids(model, b.boxes);
        model.position.set(-b.widthMetres/2, 0, -b.depthMetres/2);
        pivot.add(model);
        // Each frontage looks towards the same street, regardless of its
        // source model's cardinal direction.
        pivot.rotation.y = b.front === 'north' ? Math.PI :
          b.front === 'east' ? -Math.PI/2 : b.front === 'west' ? Math.PI/2 : 0;
        if (centres) pivot.position.set(centres[i].x - side/2, 0, centres[i].z - side/2 + 3);
        group.add(pivot);
      }
      // The top of the frame is at .89 of the view height. Include the
      // posed ornaments, which are absent from structural dimensions.
      const top = pieces.reduce((h, b) => b.boxes.reduce((y, box) => Math.max(y, box.max[1]), h), 0);
      const height = centres ? Math.max(13.5, (side+2)/aspect, props.skylineHeight ?? 0, (top+.65)/.89)
        : Math.max(13.4, (top+1.15)/.89, first.heightMetres+2, (first.widthMetres+first.depthMetres*.42+1)/aspect);
      const width = height * aspect;
      const cy = height * .39;
      camera = new THREE.OrthographicCamera(-width/2, width/2, height/2, -height/2, .1, 200);
      camera.position.set(centres ? 0 : 17, cy + (centres ? 1.1 : 10), 50);
      camera.lookAt(0, cy, 0);
      horizon = .89;
    }
    try {
      gl.setSize(canvas.width, canvas.height, false);
      gl.render(scene, camera);
      const ctx = canvas.getContext('2d')!;
      ctx.clearRect(0, 0, canvas.width, canvas.height);
      ctx.drawImage(gl.domElement, 0, 0);
      if (silhouette) {
        ctx.globalCompositeOperation = 'source-in';
        ctx.fillStyle = '#263036';
        ctx.fillRect(0, 0, canvas.width, canvas.height);
      }
      ctx.globalCompositeOperation = 'destination-over';
      const sky = ctx.createLinearGradient(0, 0, 0, canvas.height);
      sky.addColorStop(0, '#7898a7');
      sky.addColorStop(.64, '#ddd4ba');
      sky.addColorStop(.89, '#e9c59a');
      ctx.fillStyle = horizon < 1 ? sky : '#303640';
      ctx.fillRect(0, 0, canvas.width, canvas.height * horizon);
      ctx.fillStyle = silhouette ? '#263036' : '#797966';
      ctx.fillRect(0, canvas.height * horizon, canvas.width, canvas.height);
      ctx.globalCompositeOperation = 'source-over';
    } finally {
      disposeGroup(group);
    }
  }
}

export function StylePreview(props: Preview) {
  const ref = useRef<HTMLCanvasElement>(null);
  const [status, setStatus] = useState('Loading…');
  const key = JSON.stringify([props.members, props.centres, props.side, props.skylineHeight, props.distance, props.palette, props.silhouette]);
  useEffect(() => {
    const canvas = ref.current!;
    let cancelled = false;
    setStatus('Loading…');
    const observer = new IntersectionObserver(entries => {
      if (!entries.some(item => item.isIntersecting)) return;
      observer.disconnect();
      props.painter.draw(canvas, props, () => cancelled)
        .then(() => { if (!cancelled) setStatus(''); })
        .catch(e => { if (!cancelled) setStatus(String(e)); });
    }, {rootMargin: '240px'});
    observer.observe(canvas);
    return () => { cancelled = true; observer.disconnect(); };
  }, [props.painter, key]);
  const inside = /^(household|room)\//.test(props.members[0]);
  return <div class="ss-view">
    <canvas ref={ref} width={props.centres ? 1080 : 640} height={props.centres ? 360 : inside ? 400 : 480}
      aria-label={props.title} style={{visibility:status?'hidden':'visible'}}/>
    {status && <span>{status}</span>}
  </div>;
}
