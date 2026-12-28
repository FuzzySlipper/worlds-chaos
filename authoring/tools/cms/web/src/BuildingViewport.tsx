import { useEffect, useRef } from 'preact/hooks';
import * as THREE from 'three';
import { OrbitControls } from 'three/examples/jsm/controls/OrbitControls.js';
import type { ChaosEditableMeta, StructureBox } from './types';

export interface RoomFittings {
  positions: number[];
  uv: number[];
  indices: number[];
  boxes: StructureBox[];
  eye: [number, number, number];
  target: [number, number, number];
}

export interface ViewportProps {
  fittings?: RoomFittings;
  atlas?: string;
  boxes: StructureBox[];
  unsupportedBoxes?: StructureBox[];
  cubeSize: number;
  widthMetres: number;
  heightMetres: number;
  depthMetres: number;
  meta: ChaosEditableMeta | null;
  cutawayY: number; // 0..1 fraction of height
  cutawayZ: number; // 0..1 fraction of depth
  showOverlays: boolean;
  blastMode: boolean;
  cameraPreset: string;
  onBlastClick?: (point: [number, number, number]) => void;
}

function disposeGroup(group: THREE.Group): void {
  while (group.children.length > 0) {
    const child = group.children[0];
    group.remove(child);
    child.traverse((obj) => {
      if (obj instanceof THREE.Mesh || obj instanceof THREE.LineSegments) {
        obj.geometry?.dispose();
        const mat = obj.material;
        if (Array.isArray(mat)) mat.forEach((m) => m.dispose());
        else { mat?.map?.dispose(); mat?.dispose(); }
      }
    });
  }
}

export function BuildingViewport(props: ViewportProps) {
  const hostRef = useRef<HTMLDivElement>(null);
  const stateRef = useRef<{
    scene: THREE.Scene;
    camera: THREE.PerspectiveCamera;
    renderer: THREE.WebGLRenderer;
    controls: OrbitControls;
    buildingGroup: THREE.Group;
    overlayGroup: THREE.Group;
    blastMode: boolean;
    onBlastClick?: (p: [number, number, number]) => void;
    center: THREE.Vector3;
  } | null>(null);

  useEffect(() => {
    const host = hostRef.current;
    if (!host) return;

    const scene = new THREE.Scene();
    scene.background = new THREE.Color(0x11141c);

    const camera = new THREE.PerspectiveCamera(44, Math.max(1, host.clientWidth) / Math.max(1, host.clientHeight), 0.1, 400);
    const renderer = new THREE.WebGLRenderer({ antialias: true });
    renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, 2));
    renderer.setSize(host.clientWidth, host.clientHeight);
    host.appendChild(renderer.domElement);

    const controls = new OrbitControls(camera, renderer.domElement);
    controls.enableDamping = true;
    controls.dampingFactor = 0.08;

    // Warm sun + cool skylight raking across facades
    const hemi = new THREE.HemisphereLight(0xe1ecff, 0xbaa08a, 1.85);
    scene.add(hemi);
    const sun = new THREE.DirectionalLight(0xfff1d6, 1.35);
    sun.position.set(18, 28, 22);
    scene.add(sun);
    const rim = new THREE.DirectionalLight(0xffedcd, 1.45);
    rim.position.set(-16, 10, -18);
    scene.add(rim);

    // 1 m reference ground grid
    const grid = new THREE.GridHelper(32, 32, 0x3a4358, 0x222836);
    grid.position.y = -0.005;
    scene.add(grid);

    const buildingGroup = new THREE.Group();
    const overlayGroup = new THREE.Group();
    scene.add(buildingGroup);
    scene.add(overlayGroup);

    const state = {
      scene,
      camera,
      renderer,
      controls,
      buildingGroup,
      overlayGroup,
      blastMode: props.blastMode,
      onBlastClick: props.onBlastClick,
      center: new THREE.Vector3(4, 3, 4),
    };
    stateRef.current = state;

    const raycaster = new THREE.Raycaster();
    const onPointerDown = (ev: PointerEvent) => {
      if (!state.blastMode || !state.onBlastClick || ev.button !== 0) return;
      const rect = renderer.domElement.getBoundingClientRect();
      const ndc = new THREE.Vector2(
        ((ev.clientX - rect.left) / rect.width) * 2 - 1,
        -((ev.clientY - rect.top) / rect.height) * 2 + 1,
      );
      raycaster.setFromCamera(ndc, camera);
      const hits = raycaster.intersectObjects(buildingGroup.children, true);
      if (hits.length > 0) {
        const pt = hits[0].point;
        state.onBlastClick([Number(pt.x.toFixed(2)), Number(pt.y.toFixed(2)), Number(pt.z.toFixed(2))]);
      }
    };
    renderer.domElement.addEventListener('pointerdown', onPointerDown);

    const ro = new ResizeObserver(() => {
      const w = Math.max(1, host.clientWidth);
      const h = Math.max(1, host.clientHeight);
      camera.aspect = w / h;
      camera.updateProjectionMatrix();
      renderer.setSize(w, h);
    });
    ro.observe(host);

    let raf = 0;
    const tick = () => {
      raf = requestAnimationFrame(tick);
      controls.update();
      renderer.render(scene, camera);
    };
    tick();

    return () => {
      cancelAnimationFrame(raf);
      ro.disconnect();
      renderer.domElement.removeEventListener('pointerdown', onPointerDown);
      controls.dispose();
      disposeGroup(buildingGroup);
      disposeGroup(overlayGroup);
      renderer.dispose();
      host.replaceChildren();
      stateRef.current = null;
    };
  }, []);

  useEffect(() => {
    if (stateRef.current) {
      stateRef.current.blastMode = props.blastMode;
      stateRef.current.onBlastClick = props.onBlastClick;
    }
  }, [props.blastMode, props.onBlastClick]);

  // Rebuild voxel box meshes whenever geometry/cutaway/blast changes
  useEffect(() => {
    const st = stateRef.current;
    if (!st) return;
    disposeGroup(st.buildingGroup);

    const maxY = props.heightMetres * props.cutawayY + 0.001;
    const maxZ = props.depthMetres * props.cutawayZ + 0.001;

    const addBoxBatch = (items: StructureBox[], overrideColor?: number, opacity = 1) => {
      // Group by colour to minimize material draw calls
      const byColor = new Map<string, StructureBox[]>();
      for (const b of items) {
        if (b.min[1] >= maxY || b.min[2] >= maxZ) continue;
        const key = overrideColor !== undefined ? String(overrideColor) : b.color;
        let list = byColor.get(key);
        if (!list) {
          list = [];
          byColor.set(key, list);
        }
        list.push(b);
      }

      const unitGeo = new THREE.BoxGeometry(1, 1, 1);
      const mat4 = new THREE.Matrix4();
      const pos = new THREE.Vector3();
      const scale = new THREE.Vector3();
      const quat = new THREE.Quaternion();

      for (const [colKey, groupBoxes] of byColor) {
        const mat = new THREE.MeshStandardMaterial({
          color: overrideColor !== undefined ? overrideColor : new THREE.Color(colKey),
          roughness: 0.88,
          metalness: 0.06,
          transparent: opacity < 1,
          opacity,
        });
        const inst = new THREE.InstancedMesh(unitGeo.clone(), mat, groupBoxes.length);
        groupBoxes.forEach((b, idx) => {
          const y1 = Math.min(b.max[1], maxY);
          const z1 = Math.min(b.max[2], maxZ);
          const sx = Math.max(0.01, b.max[0] - b.min[0]);
          const sy = Math.max(0.01, y1 - b.min[1]);
          const sz = Math.max(0.01, z1 - b.min[2]);
          pos.set((b.min[0] + b.max[0]) * 0.5, (b.min[1] + y1) * 0.5, (b.min[2] + z1) * 0.5);
          scale.set(sx, sy, sz);
          mat4.compose(pos, quat, scale);
          inst.setMatrixAt(idx, mat4);
        });
        inst.instanceMatrix.needsUpdate = true;
        st.buildingGroup.add(inst);
      }
      unitGeo.dispose();
    };

    addBoxBatch(props.boxes);
    if (props.fittings && props.atlas) {
      const { boxes, positions, uv, indices } = props.fittings;
      addBoxBatch(boxes);
      const atlas = new THREE.TextureLoader().load(props.atlas);
      atlas.colorSpace = THREE.SRGBColorSpace;
      atlas.magFilter = THREE.NearestFilter;
      atlas.minFilter = THREE.NearestMipmapLinearFilter;
      atlas.flipY = false;
      const geo = new THREE.BufferGeometry();
      geo.setAttribute('position', new THREE.Float32BufferAttribute(positions, 3));
      geo.setAttribute('uv', new THREE.Float32BufferAttribute(uv, 2));
      const visible: number[] = [];
      for (let i = 0; i < indices.length; i += 6) {
        if (positions[indices[i] * 3 + 1] <= maxY) visible.push(...indices.slice(i,i+6));
      }
      geo.setIndex(visible);
      const paint = new THREE.MeshBasicMaterial({ map:atlas, alphaTest:.45, side:THREE.DoubleSide });
      st.buildingGroup.add(new THREE.Mesh(geo, paint));
    }
    if (props.unsupportedBoxes && props.unsupportedBoxes.length > 0) {
      addBoxBatch(props.unsupportedBoxes, 0xe8483e, 0.9);
    }

    st.center.set(props.widthMetres * 0.5, props.heightMetres * 0.45, props.depthMetres * 0.5);
  }, [props.boxes, props.fittings, props.atlas, props.unsupportedBoxes, props.cutawayY, props.cutawayZ, props.widthMetres, props.heightMetres, props.depthMetres]);

  // Rebuild architectural overlays (plot, front arrow, doors + doorsteps, rooms, spots + facing arrows)
  useEffect(() => {
    const st = stateRef.current;
    if (!st) return;
    disposeGroup(st.overlayGroup);
    if (!props.showOverlays || !props.meta) return;

    const c = props.cubeSize;
    const meta = props.meta;

    // Plot outline rectangle on y=0.02
    const pw = meta.plot?.[0] ?? props.widthMetres;
    const pd = meta.plot?.[1] ?? props.depthMetres;
    const plotGeo = new THREE.EdgesGeometry(new THREE.BoxGeometry(pw, 0.04, pd));
    const plotLine = new THREE.LineSegments(plotGeo, new THREE.LineBasicMaterial({ color: 0x5eead4 }));
    plotLine.position.set(props.widthMetres * 0.5, 0.03, props.depthMetres * 0.5);
    st.overlayGroup.add(plotLine);

    // Doors (emerald clearance frame + doorstep sphere)
    for (const d of meta.doors ?? []) {
      const alongX = d.side === 'north' || d.side === 'south';
      const wM = d.width * c;
      const hM = d.height * c;
      const thickM = 0.45;
      const dx = alongX ? wM : thickM;
      const dz = alongX ? thickM : wM;
      const cx = d.at[0] * c + (alongX ? wM * 0.5 : 0.15);
      const cy = d.at[1] * c + hM * 0.5;
      const cz = d.at[2] * c + (alongX ? 0.15 : wM * 0.5);

      const dGeo = new THREE.EdgesGeometry(new THREE.BoxGeometry(dx, hM, dz));
      const dLine = new THREE.LineSegments(dGeo, new THREE.LineBasicMaterial({ color: d.kind === 'gate' ? 0xffb703 : 0x34d399 }));
      dLine.position.set(cx, cy, cz);
      st.overlayGroup.add(dLine);

      // Doorstep marker
      const step = new THREE.Mesh(
        new THREE.CylinderGeometry(0.24, 0.24, 0.08, 12),
        new THREE.MeshBasicMaterial({ color: 0x34d399 }),
      );
      step.position.set(d.doorstep[0] * c, d.doorstep[1] * c + 0.06, d.doorstep[2] * c);
      st.overlayGroup.add(step);
    }

    // Rooms (subtle cyan wireframes)
    for (const r of meta.rooms ?? []) {
      const rw = Math.max(0.1, (r.max[0] - r.min[0]) * c);
      const rh = Math.max(0.1, (r.max[1] - r.min[1]) * c);
      const rd = Math.max(0.1, (r.max[2] - r.min[2]) * c);
      const rGeo = new THREE.EdgesGeometry(new THREE.BoxGeometry(rw, rh, rd));
      const rLine = new THREE.LineSegments(rGeo, new THREE.LineBasicMaterial({ color: 0x60a5fa, transparent: true, opacity: 0.45 }));
      rLine.position.set((r.min[0] + r.max[0]) * 0.5 * c, (r.min[1] + r.max[1]) * 0.5 * c, (r.min[2] + r.max[2]) * 0.5 * c);
      st.overlayGroup.add(rLine);
    }

    // Spots (person-sized capsule/pillar + facing arrow)
    for (const sp of meta.spots ?? []) {
      const color = sp.goodFor === 'sleep' ? 0xa78bfa : sp.goodFor === 'shoot' ? 0xf87171 : 0xfbbf24;
      const sx = (sp.at[0] + 0.5) * c;
      const sy = sp.at[1] * c;
      const sz = (sp.at[2] + 0.5) * c;
      const pillar = new THREE.Mesh(
        new THREE.CylinderGeometry(0.18, 0.18, 1.55, 10),
        new THREE.MeshBasicMaterial({ color, transparent: true, opacity: 0.72 }),
      );
      pillar.position.set(sx, sy + 0.78, sz);
      st.overlayGroup.add(pillar);

      const dir = new THREE.Vector3(
        sp.facing === 'east' ? 1 : sp.facing === 'west' ? -1 : 0,
        0,
        sp.facing === 'south' ? 1 : sp.facing === 'north' ? -1 : 0,
      );
      if (dir.lengthSq() > 0) {
        const arrow = new THREE.ArrowHelper(dir, new THREE.Vector3(sx, sy + 1.1, sz), 0.85, color, 0.25, 0.18);
        st.overlayGroup.add(arrow);
      }
    }
  }, [props.showOverlays, props.meta, props.cubeSize, props.widthMetres, props.depthMetres]);

  // Camera framing presets
  useEffect(() => {
    const st = stateRef.current;
    if (!st) return;
    const span = Math.max(props.widthMetres, props.heightMetres, props.depthMetres, 6);
    const cx = props.widthMetres * 0.5;
    const cy = props.heightMetres * 0.44;
    const cz = props.depthMetres * 0.5;
    st.controls.target.set(cx, cy, cz);

    switch (props.cameraPreset) {
      case 'desk':
        if (props.fittings) {
          st.controls.target.set(...props.fittings.target);
          st.camera.position.set(...props.fittings.eye);
        }
        break;
      case 'cottage':
        st.camera.position.set(cx - span * .92, cy + span * .52, cz - span * 1.42);
        break;
      case 'interior':
        st.controls.target.set(cx, .8, cz);
        st.camera.position.set(cx - span * .2, span * 1.48, cz - span * .48);
        break;
      case 'north':
        st.camera.position.set(cx, cy + .6, cz - span * 1.65);
        break;
      case 'front':
        st.camera.position.set(cx, cy + 0.8, cz + span * 1.55);
        break;
      case 'back':
        st.camera.position.set(cx, cy + 0.8, cz - span * 1.55);
        break;
      case 'side':
        st.camera.position.set(cx + span * 1.55, cy + 0.8, cz);
        break;
      case 'top':
        st.camera.position.set(cx, cy + span * 1.7, cz + 0.05);
        break;
      default: // iso 3/4 street angle
        st.camera.position.set(cx + span * 1.1, cy + span * 0.72, cz + span * 1.25);
        break;
    }
    st.controls.update();
  }, [props.cameraPreset, !!props.fittings, props.widthMetres, props.heightMetres, props.depthMetres]);

  return (
    <div
      ref={hostRef}
      style={{
        width: '100%',
        height: '100%',
        cursor: props.blastMode ? 'crosshair' : 'grab',
      }}
    />
  );
}
