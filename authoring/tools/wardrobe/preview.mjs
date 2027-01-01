import {
  AnimationMixer,
  Color,
  DirectionalLight,
  DoubleSide,
  Group,
  HemisphereLight,
  MeshStandardMaterial,
  NearestFilter,
  NoColorSpace,
  OrthographicCamera,
  RepeatWrapping,
  Quaternion,
  Scene,
  Vector3,
  SRGBColorSpace,
  TextureLoader,
  WebGLRenderer,
} from 'three';
import { prepareTrace } from './traces.mjs';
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
  const texture = (name, data = false) =>
    cached(name + '.png', async (path) => {
      const tex = await images.loadAsync(path);
      tex.colorSpace = data ? NoColorSpace : SRGBColorSpace;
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
          transparent: slot === 'scalp' || slot === 'fans',
          depthWrite: slot !== 'scalp' && slot !== 'fans',
        });
        const trace = ['skin','figure','eyes'].includes(slot) ? prepareTrace(m.material) : null;
        surfaces.push([m, slot, trace]);
      });
      return { kind, scene, mixer, surfaces, clips: animations.map((a) => mixer.clipAction(a)) };
    });
  async function fit(book, look, frames) {
    const { face, hair, ink, eyes, cut, colour, skeletal } = look;
    const hat = book.hats[look.hat];
    const pattern = book.cuts[cut].pattern;
    const folder = skeletal ? 'operator/' : '';
    const { horns, fleece, working } = look;
    const [marks, wrist, sun, enamel] = await Promise.all([
      (working === 'stars' || working === 'eclipse') && texture('village/hours/' + working + '-' + face, true),
      working === 'stars' && texture('village/hours/hand-' + (pattern ?? cut), true),
      working === 'wanderer' && piece('hours/sun-' + book.faces[face].frame, 'sun'),
      working === 'wanderer' && texture('village/hours/sun'),
    ]);
    const fur = book.fleeces[fleece];
    const body = skeletal ? 'operator/bone' : fur ? 'wind/' + face : face;
    const tide = look.tide;
    const river = book.soundings[tide];
    const facePaint = river ? 'soundings/' + face + '-' + tide
      : look.glaze ? 'porcelain/' + face + '-' + look.glaze : body;
    const eyePaint = fur ? 'village/wind/' + fleece + '-eyes'
      : river ? 'village/soundings/' + tide + '-eyes' : 'eyes/' + eyes;
    const sleeve = 'village/wind/hands/' + (pattern ?? cut);
    const leather = look.leather ?? book.cuts[cut].shoes ?? 'caravan';
    const last = ['parasol', 'rose-fan'].includes(cut) ? cut : book.faces[face].frame;
    const [head, locks, coat, paint, dry, fabric, iris, beard, headwear, hatCloth, trims, crank, fins, membrane, crest, hornPaint,
      boots, hide, hands, upper] =
      await Promise.all([
        piece(body, 'face'),
        !skeletal && piece(face + '-' + hair, 'hair'),
        piece(folder + cut, 'cut'),
        texture('village/' + facePaint),
        !skeletal && texture('village/' + face + '-dry'),
        texture('village/' + (pattern ?? cut)),
        !skeletal && texture(eyePaint),
        !skeletal && look.beard !== 'none' && piece('groom/' + look.beard, 'beard'),
        look.rank
          ? piece('operator/kit/' + look.name, 'kit')
          : hat && piece((skeletal ? folder : 'hats/') + look.hat, 'hat'),
        hat && texture('village/hats/' + look.hat),
        pattern && texture('village/' + (book.cuts[cut].trims ?? 'trims')),
        skeletal && !look.rank && piece('operator/crank', 'tool'),
        river && piece('soundings/fans-' + book.faces[face].frame, 'fan'),
        river && texture('village/soundings/' + tide + '-fans'),
        fur && piece('wind/' + horns + '-' + book.faces[face].frame, 'horn'),
        fur && texture('village/wind/' + horns),
        fur && piece('wind/kit-' + last, 'boots'),
        fur && texture('village/wind/' + leather + '-leather'),
        fur && texture(sleeve + '-' + fleece),
        fur && texture(sleeve + '-upper'),
      ]);
    const pieces = [head, locks, coat, beard, headwear, crank, fins, crest, boots, sun].filter(Boolean);
    // Match the Wind Road pose in OrchardSitter, without disturbing a
    // cached model for the next wearer. Work in the frame's own axes.
    const offsets = [];
    if (fur) {
      const spread = book.faces[face].frame === 'f' ? .108 : .054;
      const angles = { neck_01: 0, head: 0 };
      if (last === 'm' || last === 'f') Object.assign(angles, { upperarm_l: spread, upperarm_r: -spread });
      for (const part of pieces) {
        for (const [key, angle] of Object.entries(angles)) {
          const joint = part.scene.getObjectByName(key);
          if (joint) offsets.push({ joint, angle, position: new Vector3(), rotation: new Quaternion() });
        }
      }
    }
    const scale = skeletal ? 1 : look.height / (100 * frames[book.faces[face].frame].statureM);
    const [outer, shirt, legs, facing = legs] = book.colours[colour];
    const hairDye = fur?.ink ?? river?.ink ?? book.inks[ink];
    const tone = fur?.skin ?? river?.skin ?? (look.glaze ? book.porcelain[look.glaze].skin : book.faces[face].skin);
    const base = new Color(book.faces[book.cuts[cut].base].skin),
      skin = new Color(tone);
    skin.setRGB(skin.r / base.r, skin.g / base.g, skin.b / base.b);
    const paintSlots = {
      bone: paint,
      crank: trims,
      figure: paint,
      'wandering-sun': enamel,
      fans: membrane,
      horns: hornPaint,
      cloven: hide,
      skin: hands || fabric,
      details: upper || fabric,
      eyes: iris,
      hair: dry,
      scalp: dry,
      beard: dry,
      millinery: hatCloth,
      crown: hatCloth,
      band: hatCloth,
      notions: trims,
      facing: trims,
      panel: trims,
      legs: book.cuts[cut].boundLegs ? trims : fabric,
    };
    const whiskers = beard && new Color(hairDye).lerp(new Color(tone), 0.07);
    const tint = {
      hair: hairDye,
      scalp: hairDye,
      beard: whiskers,
      outer,
      shirt,
      legs,
      skin: fur ? 0xffffff : skin,
      crown: outer,
      band: facing,
      facing,
      panel: outer,
    };
    // Models are shared. Bind dye and pose at draw time so painting one
    // small card never changes the active figure's next walk frame.
    return (canvas, mode, angle = 0, time = 1) => {
      if (closed) return;
      const portrait = mode === 'face' || mode === 'barber' || mode === 'hat';
      const { width, height } = canvas;
      if (gl.domElement.width !== width || gl.domElement.height !== height)
        gl.setSize(width, height, false);
      // Keep the floor fixed and leave room for the silk crown at the
      // highest point of a stride. The comparison includes a bare head.
      let level = 0.98,
        half = 1.05;
      if (mode === 'hand') {
        half = .18;
      } else if (mode === 'boots') {
        level = .19;
        half = .475 * scale;
      } else if (mode === 'salute') {
        level = 1.387;
        half = 0.783;
      } else if (mode === 'wind') {
        level = 1.24;
        half = 0.706;
      } else if (portrait && skeletal) {
        half = look.rank ? 0.31 : 0.249;
        level = look.rank ? 1.595 : 1.58;
      } else if (portrait) {
        const barber = mode === 'barber';
        const brim = mode === 'hat' || !!hat;
        const eyes = book.faces[face].frame === 'f' ? 1.45 : 1.59;
        const below = barber ? 0.292 : brim ? 0.254 : 0.228;
        const above = cut === 'wind-banner' && !barber ? 0.48 : brim ? 0.33 : 0.228;
        level = (eyes + (above - below) / 2) * scale;
        half = ((above + below) / 2) * scale;
        // Leave room for the swept tips at three quarters as well as head on.
        if (horns) {
          const radius = horns === 'swift' ? .364 : .342;
          half = Math.max(half, (.255 + (radius - .255) * Math.abs(Math.sin(angle))) * scale * height / width);
        }
      } else if (mode === 'detail' && (cut === 'windward' || cut === 'wind-banner')) {
        level = 1.4 * scale;
        half = 0.61 * scale;
      } else if (mode === 'detail') {
        // On the terraces the smallest work hangs below the sash.
        // Include the tips of the counting cords as well as the yoke.
        const terrace = book.cuts[cut].trims === 'terrace';
        level = terrace ? 1.12 * scale : look.height * 0.00725;
        half = (terrace ? 0.445 : 0.383) * scale;
      } else if (mode === 'torso') {
        half = look.rank ? 0.586 : look.height * (hat ? 0.00322 : 0.00293);
        level = look.height * 0.00462 + half;
      } else if (cut === 'parasol') {
        level = 1.11 * scale;
        half = 1.22 * scale;
      } else if (cut === 'wind-banner') {
        level = 0.97 * scale;
        half = 1.07 * scale;
      }
      if (portrait && sun) half = Math.max(half, .26 * scale * height / width);
      camera.left = -(camera.right = (half * width) / height);
      camera.bottom = -(camera.top = half);
      camera.position.set(0, level, 4);
      camera.rotation.set(0, 0, 0);
      camera.updateProjectionMatrix();
      dummy.clear();
      dummy.scale.setScalar(scale);
      dummy.rotation.y = angle;
      for (const item of pieces) {
        if (item === crank && mode !== 'wind') continue;
        dummy.add(item.scene);
        for (const [mesh, slot, trace] of item.surfaces) {
          if (skeletal && item === head && mesh.morphTargetDictionary) {
            mesh.morphTargetInfluences.fill(0);
            const shape = mesh.morphTargetDictionary[face];
            if (shape != null) mesh.morphTargetInfluences[shape] = 1;
          } else if (item.kind !== 'face' && mesh.morphTargetDictionary) {
            const key =
              item.kind === 'hat'
                ? hat.fit === 'sewn'
                  ? face + '-' + hair
                  : face
                : item.kind === 'beard'
                  ? face
                  : look.build;
            const index = mesh.morphTargetDictionary[key];
            mesh.morphTargetInfluences.fill(0);
            if (index != null) mesh.morphTargetInfluences[index] = 1;
            if (item === boots) {
              if (leather === 'festival') mesh.morphTargetInfluences[mesh.morphTargetDictionary.curl] = 1;
              if (look.nails === 'filed' || look.nails === 'hook')
                mesh.morphTargetInfluences[mesh.morphTargetDictionary[look.nails]] = 1;
            }
            if (horns && item.kind === 'hat' && mesh.morphTargetDictionary['horn-seat'] != null)
              mesh.morphTargetInfluences[mesh.morphTargetDictionary['horn-seat']] = 1;
            if (item.kind === 'hair' && hat?.fit === 'block')
              mesh.morphTargetInfluences[mesh.morphTargetDictionary['hat-seat']] = 1;
            if (item.kind === 'hair' && ['canal','road','strand'].includes(book.cuts[cut].trims) && mesh.morphTargetDictionary.jacket != null)
              mesh.morphTargetInfluences[mesh.morphTargetDictionary.jacket] = 1;
            if (item.kind === 'cut' && mesh.morphTargetDictionary['fold-parasol'] != null)
              mesh.morphTargetInfluences[mesh.morphTargetDictionary['fold-parasol']] = portrait || mode === 'detail' ? 1 : 0;
          }
          const material = mesh.material;
          material.alphaTest = fur && slot === 'details' ? .5 : 0;
          material.roughness = look.glaze && (slot === 'figure' || slot === 'skin') ? 0.36 : 0.93;
          if (!material.map) material.needsUpdate = true;
          material.map = paintSlots[slot] ?? fabric;
          material.color.set(tint[slot] ?? 0xffffff);
          if (trace) {
            const mask = slot === 'figure' ? marks : slot === 'skin' ? wrist : null;
            const kind = mask ? (working === 'eclipse' ? 2 : 1) : slot === 'eyes' && working === 'eclipse' ? 3 : 0;
            trace(kind, mask || null, time);
          }
          if (item === sun) {
            material.emissiveMap = enamel;
            material.emissive.setScalar(.65);
          }
        }
        const next =
          mode === 'salute' ? 3 : mode === 'walk' ? 1 : mode === 'wind' && item !== crank ? 2 : 0;
        if (next !== item.current) {
          item.mixer.stopAllAction();
          item.clips[next].play();
          item.current = next;
        }
        item.mixer.setTime(time);
      }
      for (const { joint, angle, position, rotation } of offsets) {
        position.copy(joint.position);
        rotation.copy(joint.quaternion);
        const parent = joint.parent.getWorldQuaternion(new Quaternion()).invert();
        const axis = new Vector3(0, angle ? 0 : 1, angle ? 1 : 0)
          .applyQuaternion(dummy.quaternion).applyQuaternion(parent);
        if (angle) joint.quaternion.premultiply(new Quaternion().setFromAxisAngle(axis, angle));
        else joint.position.addScaledVector(axis, .016);
      }
      if (mode === 'hand') {
        const joint = coat.scene.getObjectByName('middle_01_l');
        const center = joint.getWorldPosition(new Vector3());
        camera.position.set(center.x, center.y, 4);
      }
      if (mode === 'boots') {
        const l = boots.scene.getObjectByName('ball_l').getWorldPosition(new Vector3());
        const r = boots.scene.getObjectByName('ball_r').getWorldPosition(new Vector3());
        const mid = l.lerp(r, .5);
        camera.position.set(mid.x, 1.86, 4);
        camera.lookAt(mid.x, level, mid.z);
      }
      gl.render(scene, camera);
      for (const { joint, position, rotation } of offsets) {
        joint.position.copy(position);
        joint.quaternion.copy(rotation);
      }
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
