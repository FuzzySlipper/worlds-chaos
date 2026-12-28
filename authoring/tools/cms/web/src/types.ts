export interface BuildingProblem {
  id?: string;
  severity: 'error' | 'warning';
  where: string;
  message: string;
}

export interface BuildingMetrics {
  id: string;
  cube: number;
  size: [number, number, number];
  widthMetres: number;
  heightMetres: number;
  depthMetres: number;
  solidCubes: number;
  greedyFaces: number;
  greedyBoxes: number;
  buildMs: number;
  streetOf20: {
    solidCubes: number;
    greedyFaces: number;
    buildMs: number;
  };
}

export interface StructureBox {
  rotation?: [number, number, number, number] | null;
  min: [number, number, number];
  max: [number, number, number];
  slot: number;
  color: string;
}

export interface StoreySpec {
  id: string;
  name: string;
  y: number;
  height: number;
}

export interface DoorSpec {
  id: string;
  name: string;
  kind: 'door' | 'gate' | string;
  side: 'north' | 'east' | 'south' | 'west' | string;
  at: [number, number, number];
  width: number;
  height: number;
  doorstep: [number, number, number];
}

export interface RoomSpec {
  id: string;
  name: string;
  storey: string;
  min: [number, number, number];
  max: [number, number, number];
}

export interface SpotSpec {
  id: string;
  name: string;
  goodFor: string;
  forWhom: string;
  storey: string;
  at: [number, number, number];
  facing: 'north' | 'east' | 'south' | 'west' | string;
  indoor: boolean;
}

export interface ChaosEditableMeta {
  schema?: string;
  kind: string;
  description?: string;
  plot: [number, number];
  front: string;
  palette: string;
  blockMetres: number;
  hollow: boolean;
  storeys: StoreySpec[];
  doors: DoorSpec[];
  rooms: RoomSpec[];
  spots: SpotSpec[];
  parametric?: {
    widthMetres: number;
    depthMetres: number;
    storeys: number;
    roof: string;
    windowPattern: string;
    variants: Record<string, { label: string; widthMetres: number; depthMetres: number; storeys: number; roof: string; windowPattern: string }>;
  };
}

export interface BuildingListItem {
  id: string;
  name: string;
  file: string;
  sha256: string;
  cube: number;
  size: [number, number, number];
  kind: string;
  front: string;
  palette: string;
  blockMetres: number;
  doorsCount: number;
  spotsCount: number;
  storeysCount: number;
  variants: string[];
  metrics: BuildingMetrics | null;
  problems: BuildingProblem[];
}

export interface PaletteEntry {
  name: string;
  description: string;
  wealth: string;
  roles: Record<string, { slot: string; color: string }>;
}

export interface EditingStatus {
  worktree: boolean;
  branch: string;
  mainCheckoutGuard: boolean;
}

export interface OverviewResponse {
  buildings: BuildingListItem[];
  palettes: Record<string, PaletteEntry>;
  defaultPalette: string;
  editing: EditingStatus;
  blockMetresDefault: number;
}

export interface BuildingDetailResponse {
  meta: {rooms: {id: string; name: string}[]};
  id: string;
  baseId: string;
  name: string;
  variant: string;
  palette: string;
  lod: string;
  cube: number;
  size: [number, number, number];
  roleColors: Record<string, string>;
  metrics: BuildingMetrics;
  problems: BuildingProblem[];
  boxes: StructureBox[];
  file: string;
  sha256: string;
  chaosEditable: ChaosEditableMeta;
  editing: EditingStatus;
}

export interface BlastResult {
  id: string;
  palette: string;
  center: [number, number, number];
  radius: number;
  originalSolidCubes: number;
  removedByBlast: number;
  supportedRemainingCubes: number;
  unsupportedCollapseCubes: number;
  roofShelterFraction: number;
  survivingSpots: string[];
  lostSpots: string[];
  supportedBoxes: StructureBox[];
  unsupportedBoxes: StructureBox[];
}

export interface LodResponse {
  id: string;
  palette: string;
  rings: Array<{
    ring: string;
    cube: number;
    distanceHintMetres: number;
    size: [number, number, number];
    solidCubes: number;
    silhouetteRetention: number;
    boxes: StructureBox[];
  }>;
}

export interface CompareResponse {
  palette: string;
  house125: BuildingMetrics;
  house0625: BuildingMetrics;
  cubeRatio: number;
  faceRatio: number;
  streetOf20: {
    scale125: { solidCubes: number; greedyFaces: number; buildMs: number };
    scale0625: { solidCubes: number; greedyFaces: number; buildMs: number };
  };
}
