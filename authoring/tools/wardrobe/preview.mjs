import {
  AnimationMixer,
  Color,
  DirectionalLight,
  DoubleSide,
  Group,
  HemisphereLight,
  MeshStandardMaterial,
  NearestFilter,
  OrthographicCamera,
  RepeatWrapping,
  Scene,
  SRGBColorSpace,
  TextureLoader,
  WebGLRenderer,
} from 'three';
import { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';

// One WebGL context for all the cards. Draw to the visible canvases only
// when a recipe changes or while inspecting a moving garment.
export function workbench(url) {
  const gl = new WebGLRenderer({ alpha: true, antialias: false, powerPreference: 'low-power' });
  const scene = new Scene();
  const dummy = new Group();
  const fill = new HemisphereLight(0xfffaff, 0xd8b797, 1.94);
  const sun = new DirectionalLight(0xffe8cf, 1.81);
  sun.position.set(-2, 4, 4);
  const rim = new DirectionalLight(0xd5e7ff, 1.1);
  rim.position.set(2, 1, -2);
  scene.add(dummy, fill, sun, rim);
  const camera = new OrthographicCamera(-1, 1, 1, -1, 0.1, 12);
  camera.position.z = 4;
  const assets = new Map(),
    images = new TextureLoader(),
    models = new GLTFLoader();
  let closed = false;
  function cached(path, create) {
    if (!assets.has(path)) assets.set(path, create(url + path));
    return assets.get(path);
  }
  const texture = (name) =>
    cached(name + '.png', async (path) => {
      const tex = await images.loadAsync(path);
      tex.colorSpace = SRGBColorSpace;
      tex.flipY = false;
      tex.magFilter = tex.minFilter = NearestFilter;
      tex.generateMipmaps = false;
      if (name.endsWith('-dry')) tex.wrapS = tex.wrapT = RepeatWrapping;
      return tex;
    });
  const piece = (id, kind) =>
    cached('village/' + id + '.glb', async (path) => {
      const { scene, animations } = await models.loadAsync(path);
      const mixer = new AnimationMixer(scene);
      const surfaces = [];
      scene.traverse((m) => {
        if (!m.isSkinnedMesh) return;
        let slot = m.material.name;
        if (kind === 'hair') slot = m.name.includes('scalp') || slot === 'hair.scalp' ? 'scalp' : 'hair';
        if (kind === 'beard') slot = 'beard';
        m.material.dispose();
        m.material = new MeshStandardMaterial({
          side: DoubleSide,
          roughness: 0.93,
          metalness: 0,
          vertexColors: !!m.geometry.attributes.color,
          transparent: slot === 'scalp',
          depthWrite: slot !== 'scalp',
        });
        surfaces.push([m, slot]);
      });
      return { kind, scene, mixer, surfaces, clips: animations.map((a) => mixer.clipAction(a)) };
    });
  async function fit(book, look, frames) {
    const { face, hair, ink, eyes, cut, colour } = look;
    const [head, locks, coat, paint, dry, fabric, iris, beard] = await Promise.all([
      piece(face, 'face'),
      piece(face + '-' + hair, 'hair'),
      piece(cut, 'cut'),
      texture('village/' + face),
      texture('village/' + face + '-dry'),
      texture('village/' + cut),
      texture('eyes/' + eyes),
      look.beard === 'none' ? null : piece('groom/' + look.beard, 'beard'),
    ]);
    const pieces = beard ? [head, locks, coat, beard] : [head, locks, coat];
    const scale = look.height / (100 * frames[book.faces[face].frame].statureM);
    const [outer, shirt, legs] = book.colours[colour];
    const base = new Color(book.faces[book.cuts[cut].base].skin),
      skin = new Color(book.faces[face].skin);
    skin.setRGB(skin.r / base.r, skin.g / base.g, skin.b / base.b);
    const paintSlots = { figure: paint, eyes: iris, hair: dry, scalp: dry, beard: dry };
    const whiskers = new Color(book.inks[ink]).lerp(new Color(book.faces[face].skin), 0.07);
    const tint = { hair: book.inks[ink], scalp: book.inks[ink], beard: whiskers, outer, shirt, legs, skin };
    // Models are shared. Bind dye and pose at draw time so painting one
    // small card never changes the active figure's next walk frame.
    return (canvas, mode, angle = 0, time = 1) => {
      if (closed) return;
      const portrait = mode === 'face' || mode === 'barber';
      const { width, height } = canvas;
      if (gl.domElement.width !== width || gl.domElement.height !== height)
        gl.setSize(width, height, false);
      const neck = mode === 'barber' ? 0.032 : 0;
      const level = portrait
        ? ((book.faces[face].frame === 'f' ? 1.45 : 1.59) - neck) * scale
        : mode === 'torso'
          ? look.height * 0.00755
          : 0.945;
      const half = portrait ? (0.228 + neck) * scale : mode === 'torso' ? look.height * 0.00293 : 1.015;
      camera.left = -(camera.right = (half * width) / height);
      camera.bottom = -(camera.top = half);
      camera.position.y = level;
      camera.updateProjectionMatrix();
      dummy.clear();
      dummy.scale.setScalar(scale);
      dummy.rotation.y = angle;
      for (const item of pieces) {
        dummy.add(item.scene);
        for (const [mesh, slot] of item.surfaces) {
          if (item.kind !== 'face' && mesh.morphTargetDictionary) {
            const key = item.kind === 'beard' ? face : look.build;
            const index = mesh.morphTargetDictionary[key];
            mesh.morphTargetInfluences.fill(0);
            if (index != null) mesh.morphTargetInfluences[index] = 1;
          }
          const material = mesh.material;
          if (!material.map) material.needsUpdate = true;
          material.map = paintSlots[slot] ?? fabric;
          material.color.set(tint[slot] ?? 0xffffff);
        }
        const next = mode === 'walk' ? 1 : 0;
        if (next !== item.current) {
          item.mixer.stopAllAction();
          item.clips[next].play();
          item.current = next;
        }
        item.mixer.setTime(time);
      }
      gl.render(scene, camera);
      const ctx = canvas.getContext('2d');
      ctx.clearRect(0, 0, width, height);
      ctx.drawImage(gl.domElement, 0, 0);
    };
  }
  function dispose() {
    closed = true;
    for (const asset of assets.values())
      asset.then(
        (item) => {
          if (item.surfaces)
            for (const [mesh] of item.surfaces) {
              mesh.geometry.dispose();
              mesh.material.dispose();
              mesh.skeleton.dispose();
            }
          else item.dispose();
        },
        () => {},
      );
    gl.dispose();
  }
  return { fit, dispose };
}
