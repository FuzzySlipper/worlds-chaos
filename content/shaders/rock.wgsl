// Weathered stone. The silhouette and collision still come from individual
// cubes. Light turns across an outcrop, with shorter facets at a broken edge.
#import rusty::types::Surface
#import rusty::material::{material, product_map_a, product_sampler_a, product_map_b, product_sampler_b}
#import rusty::view::frame
#import rusty::shade::standard_shade

fn rnd(at: vec3<f32>) -> f32 {
    let cell = bitcast<vec3<u32>>(vec3<i32>(floor(at)));
    var h = cell.x * 0x9E3779B1u ^ cell.y * 0x85EBCA77u ^ cell.z * 0xC2B2AE3Du;
    h = (h ^ (h >> 15u)) * 0x2C1B3C6Du;
    h = (h ^ (h >> 12u)) * 0x297A2D39u;
    return f32(h >> 16u) / 65535. - .5;
}

// Interpolate on tetrahedra, like the several planes of a fracture.
fn plane(p: vec3<f32>) -> f32 {
    let cell = floor(p);
    let f = fract(p);
    let k = step(f.yzx, f);
    let a = min(k, 1. - k.zxy);
    let b = max(k, 1. - k.zxy);
    let far = max(max(f.x, f.y), f.z);
    let fine = min(min(f.x, f.y), f.z);
    let middle = f.x + f.y + f.z - far - fine;
    return (1.-far)*rnd(cell) + (far-middle)*rnd(cell+a) + (middle-fine)*rnd(cell+b) + fine*rnd(cell+1.);
}

// RockLightMap packs the local volume in horizontal slices. Read between
// two slices without ever filtering into the next tile at the edges.
fn ledge(c: vec2<f32>, y: f32) -> vec4<f32> {
    let grid = material.parameters[3].yz;
    // Integer indexing avoids sampling the adjacent row at slice boundaries.
    let slice = u32(y);
    let columns = u32(grid.x);
    let tile = vec2<u32>(slice % columns, slice / columns);
    let at = (vec2<f32>(tile) + c) / grid;
    return textureSampleLevel(product_map_a, product_sampler_a, at, 0.);
}

fn local_stone(uv: vec3<f32>) -> vec4<f32> {
    let side = material.parameters[3].x;
    let v = clamp(uv, vec3<f32>(1. / side), vec3<f32>(1. - 1. / side));
    let h = v.y * side - .5;
    let d = mix(ledge(v.xz, floor(h)), ledge(v.xz, floor(h)+1.), fract(h));
    return vec4<f32>(d.xyz * 2. - 1., d.w);
}

fn stone_normal(p: vec2<f32>) -> vec3<f32> {
    let y = 1. - abs(p.x) - abs(p.y);
    let b = select(p, sign(p)*(1.-abs(p.yx)), y < 0.);
    return normalize(vec3<f32>(b.x, y, b.y));
}

fn shade(surface: Surface) -> vec4<f32> {
    let hill = material.parameters[0];
    let detail = material.parameters[1];
    let dark = material.parameters[2].x;
    let moss = material.parameters[2].y;
    let ochre = material.parameters[2].z;
    let n = surface.normal;
    let p = surface.world_position + hill.xyz;
    let offset = p - detail.xyz;
    let uv = offset.xz * hill.w + .5;
    let field = select(0., 1.-smoothstep(.36, .5, max(abs(uv.x-.5), abs(uv.y-.5))), hill.w > 0.);
    let broad = textureSampleLevel(product_map_b, product_sampler_b, uv, 0.).xy * 2. - 1.;
    let slope = normalize(vec3<f32>(broad.x, sqrt(max(.0001, 1. - dot(broad,broad))), broad.y));
    let delta = abs(offset) * detail.w;
    let edge = max(delta.x, max(delta.y, delta.z));
    let distance = length(surface.world_position - frame.camera.xyz);
    let close = select(0., (1.-smoothstep(.36,.47,edge)) * (1.-smoothstep(5.,9.,distance)), detail.w > 0.);
    var g = vec4<f32>(0.);
    if close > 0. {
        g = local_stone((floor(offset * 48.) + .5) / 48. * detail.w + .5);
    }
    let guide = normalize(mix(slope, stone_normal(g.xy), close * .77));
    let crest = clamp(1.6 * close * g.z, -1., 1.);

    // Strokes at about 2 cm, anchored to the country across chunk and origin
    // changes. Fade fine marks before a pixel contains more than one.
    let across = length(fwidth(surface.world_position));
    let sharp = 1. - smoothstep(.023,.078,across);
    let middle = 1. - smoothstep(.09,.39,across);
    let far = 1. - smoothstep(.32,1.4,across);
    // Keep the stroke placement of the chosen rock study. This is one
    // noise offset for the entire country, independent of the moving maps.
    let grainOrigin = vec3<f32>(1984., 0., 480.);
    let q = floor((p - grainOrigin - n*.0008)*48.)/48.;
    let x = dot(q.xz,vec2<f32>(.893,.45));
    let z = dot(q.xz,vec2<f32>(-.45,.893));
    let joint = vec3<f32>(x+q.y*.28, q.y+z*.31-x*.09, z+q.y*.10);
    let dab = rnd(joint*vec3<f32>(6.,20.,10.))*sharp;
    let tooth = rnd(joint*vec3<f32>(18.,40.,26.))*sharp;
    let dirt = plane(joint * vec3<f32>(3.7,7.1,3.2)) * middle;
    let mass = plane(joint * vec3<f32>(.39,.62,.44)) * far;
    let slice = plane(joint * vec3<f32>(.86,2.05,1.4)) * far;
    let stepper = joint+vec3<f32>(mass+.12*dirt,.37*mass+.067*dirt+.022*dab,.71*mass);
    let ridge = plane(stepper*vec3<f32>(.84,5.6,1.88))*middle;
    let streak = plane(stepper*vec3<f32>(2.6,18.,3.6))*sharp;
    let seamField = plane(stepper*vec3<f32>(.54,1.62,.84))+.18*mass+.073*dirt+.023*dab;
    let splitLevel = abs(seamField)-.012+.014*slice;
    let trace = smoothstep(-.08,.23,-ridge*.7-slice+.24*mass);
    let split = (1.-smoothstep(-.007,.009,splitLevel))*trace*middle;
    let lip = (1.-smoothstep(.003,.019,abs(seamField-.022)))*trace*middle;
    let stain = .26*mass+.28*slice+.36*ridge+.14*streak+.12*dirt+.05*dab+.04*tooth;
    let layer = mix(stain,round(stain*9.)/9.,.82);
    let tone = mix(.05*dab+.08*mass,layer,1.53);

    // Let a concave corner keep some of its own light. A face under an
    // overhang follows the close volume but never the hillside above it.
    let face = smoothstep(-.45,.36,dot(guide,n));
    let cut = .24*ridge+.18*slice;
    let tilt = normalize(guide + vec3<f32>(cut,-cut*.5,cut*.82));
    let planeN = normalize(mix(tilt,round(tilt*4.)*.25,.85*middle));
    let steer = .94 * field * mix(smoothstep(-.45,.2,n.y),1.,close);
    let newN = normalize(mix(n,planeN,steer*mix(.70,1.,face)));
    let light = max(dot(newN,frame.sun.xyz),0.);
    let shadow = clamp((1.-surface.occlusion)*.93 + max(-crest,0.)*.58,0.,1.);
    let ridges = smoothstep(.12,.46,crest + dirt*.39 + dab*.13);
    let grain = .3*streak+.21*dab+.22*dirt+.10*tooth;
    let fissure = min(1.,split * 1.08);
    let weight = clamp(.54*mass + .38*layer + .23*crest + .35*ochre,0.,1.);
    let outcrop = mix(vec3<f32>(.164,.165,.18),vec3<f32>(.31,.20,.117),weight);
    let chalk = mix(surface.base.rgb*(1.+dark*1.3),outcrop,.57);
    var base = mix(chalk,vec3<f32>(.213,.176,.143),moss);

    // Bands of rock interrupted by sharper strokes of the same hue.
    let chisel = plane(stepper*vec3<f32>(1.57,10.,.92))*middle;
    let flecks = round((ridge*.58+chisel*.42+grain*.38)*4.)*.25;
    let violet = vec3<f32>(.68,.80,1.08);
    let rust = vec3<f32>(1.14,.92,.70);
    let iron = clamp((mass-.04)*2.15+.43*flecks+.16*ochre,0.,1.);
    base *= mix(vec3<f32>(1.),rust,iron);
    let under = clamp(-.75*mass+.6*shadow-.16*layer,0.,1.);
    base *= mix(vec3<f32>(1.),violet,under);
    let wash = clamp(.81+.73*tone+.075*crest+.11*ridges+.25*flecks,.34,1.48);
    base *= wash * (1.-.16*dark) * (1.+.23*lip*1.08-.53*fissure);
    let chalkline = smoothstep(.32,.47,grain+.25*layer+.25*crest + .1*ridge);
    base = mix(base,vec3<f32>(.52,.382,.212),chalkline*.36);

    // Moss cells seed broken patches in sheltered joints.
    let ledgeUp = max(0.,guide.y);
    let outlying = smoothstep(.17,.41,plane(joint*vec3<f32>(.74,.5,.71))+.25*mass-.2*ridge-.32*crest);
    let plant = min(.72,g.w*close*2.7 + moss*.17 + outlying*.27);
    let stainMoss = max(plant,.09+max(0.,-crest)*.31+max(0.,mass)*.22+outlying*.19);
    let fleck = smoothstep(.47,.53,stainMoss+grain*.88 + .22*slice+.13*ridge+.04*ledgeUp);
    let leaf = mix(vec3<f32>(.04,.052,.026),vec3<f32>(.143,.153,.051),smoothstep(-.19,.27,grain+.07*ledgeUp));
    let green = min(.94,smoothstep(.12,.6,stainMoss)*.39+fleck*.68);
    base = mix(base,leaf,green);

    var s = surface;
    s.normal = newN;
    s.base = vec4<f32>(base,1.);
    s.roughness = .965;
    s.occlusion = mix(surface.occlusion,1.,.5);
    let raw = standard_shade(s).rgb;
    let cap = base*vec3<f32>(1.18,1.10,1.1) + vec3<f32>(.01,.012,.015);
    let over = max(raw-cap,vec3<f32>(0.));
    let lit = min(raw,cap)+over/(1.+28.*over);
    let sun = clamp(frame.sun_color.w/4.5,0.,1.);
    let bounce = vec3<f32>(.219,.265,.36) * (.7+.30*planeN.y);
    let glaze = vec3<f32>(.89,.73,.50)*sun;
    let incident = mix(light,max(0.,dot(planeN,frame.sun.xyz)),steer*.84);
    let flash = smoothstep(.37,.61,crest-.36*shadow+grain*.86+.18*slice+.25*ridge) * (.6+.4*light);
    let bright = .15 * flash + .12*chalkline;
    let fill = base * (bounce*(.49+.51*sun) + glaze*(incident + bright)) * (.93+.1*crest-.48*shadow);
    let result = mix(lit,fill,1.14*(.22 + .54*steer));
    let cool = vec3<f32>(.83,.94,1.21);
    var color = result * mix(cool,vec3<f32>(1.045,1.,.94),smoothstep(.02,.16,result.g));
    color = mix(color, color*vec3<f32>(.48,.56,.71),shadow*.49);

    // Broken bands of warm sunlight and cool shade.
    let val = dot(color,vec3<f32>(.27,.58,.15));
    let k = clamp(sqrt(max(0.,val))*1.68,0.,1.);
    let steps = mix(k,round(k*10.)/10.,.92);
    let blue = mix(vec3<f32>(.013,.012,.026),vec3<f32>(.113,.094,.097),smoothstep(.095,.55,steps));
    let gold = mix(vec3<f32>(.33,.238,.134),vec3<f32>(.62,.51,.31),smoothstep(.82,1.,steps));
    let pigment = mix(blue,gold,smoothstep(.48,.88,steps));
    color = mix(color,pigment,.47*(1.-green));
    let tip = smoothstep(.36,.63,crest-.5*shadow+grain+.3*chisel+.2*ridge) * smoothstep(.1,.7,light);
    color *= 1.+.16*tip;
    let coolStone = mix(vec3<f32>(.037,.032,.046),vec3<f32>(.169,.136,.115),smoothstep(.15,.66,steps));
    let stainToSun = mix(coolStone,vec3<f32>(.45,.345,.22),smoothstep(.58,.95,steps));
    color = mix(color,stainToSun,.36*(1.-green));
    return vec4<f32>(color,1.);
}
