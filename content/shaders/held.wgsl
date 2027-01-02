// The first-person arms and everything they hold. Their sheets carry the paint; this lights it in whole steps, as a
// brush would: darker by multiplying, lighter by drawing it towards a bright tone. Metal (the sheet's blue channel) glints.
// A material whose first parameter is 1 is the casting spark, which has no sheet.
#import rusty::types::Surface
#import rusty::material::material
#import rusty::shade::standard_shade
#import rusty::view::frame
#import rusty::finish::light_nearest

const CREAM = vec3<f32>(1.,.93,.78);

struct Spell { edge: vec3<f32>, core: vec3<f32>, glow: vec3<f32>, charge: f32 }

// Casting packs the spell and its strength into a negative W.
fn spell(w: f32) -> Spell {
    let band = floor(-w * .5);
    let charge = -w - 2. * band;
    if band == 1. { return Spell(vec3<f32>(.035,.48,1.),vec3<f32>(.7,.96,1.),vec3<f32>(.45,2.6,4.3),charge); }
    if band == 2. { return Spell(vec3<f32>(.41,.085,1.),vec3<f32>(.96,.73,1.),vec3<f32>(2.4,.86,4.5),charge); }
    if band == 3. { return Spell(vec3<f32>(1.,.47,.04),vec3<f32>(1.,.98,.73),vec3<f32>(4.1,2.7,.6),charge); }
    return Spell(vec3<f32>(1.,.19,.022),vec3<f32>(1.,.91,.58),vec3<f32>(4.1,1.74,.53),charge);
}

fn shade(s: Surface) -> vec4<f32> {
    let light = standard_shade(s);
    let lit = s.instance_parameter;
    if material.parameters[0].x == 1. {
        let magic = spell(lit.w);
        let rgb = mix(magic.edge,magic.core,smoothstep(.34,1.04,s.uv.y));
        return vec4<f32>(rgb * (1. + s.uv.y * .47) * min(1.,magic.charge * 3.),light.a);
    }

    let n = s.normal;
    let look = normalize(frame.camera.xyz - s.world_position);
    let key = normalize(vec3<f32>(-.67,.80,-.28));
    let reflected = reflect(-look,n);
    let facing_key = dot(n,key);
    let gloss = max(0.,dot(reflected,key));
    var steps = -1.62 + n.y * 1.34 + max(0.,facing_key) * 3.42 + min(0.,facing_key) * .68;
    if s.metalness > .5 {
        let glint = dot(reflected,vec3<f32>(-.31,.83,.16));
        steps += 2.8 * pow(gloss,12.) + 1.45 * max(0.,glint)
          + 2.48 * max(0.,1. - abs(glint - .48) * 8.)
          + 1.72 * max(0.,1. - abs(glint - .845) * 9.)
          + pow(1. - abs(dot(n,look)),4.) * 2.4 + .35;
    } else {
        // The rougher the paint, the less it shines.
        steps += pow(gloss,5.) * mix(1.22,.6,s.roughness);
    }
    steps = round(steps);
    let paint = pow(max(s.base.rgb,vec3<f32>(0.)),vec3<f32>(1. / 2.2));
    // Leather, cloth and wood keep some of their own hue as they catch the light. Metal goes to cream.
    let hue = paint / max(max(paint.r,max(paint.g,paint.b)),.01);
    let bright = select(mix(CREAM,hue * vec3<f32>(1.,.96,.7),.6),CREAM,s.metalness > .5);
    let painted = select(mix(bright,paint,pow(.82,max(steps,0.))),paint * pow(1.24,steps),steps < 0.);
    let dye = pow(painted,vec3<f32>(2.2));

    let accent = clamp(light.rgb / max(s.base.rgb,vec3<f32>(.025)),vec3<f32>(.2),vec3<f32>(1.65));
    var rgb = light_nearest(dye) * mix(vec3<f32>(1.),accent,.18);
    if lit.w < 0. {
        // The spark between the hands.
        let magic = spell(lit.w);
        let direction = lit.xyz - s.world_position;
        let near = max(0.,1. - length(direction) / .33);
        let facing = max(0.,dot(n,direction / max(.001,length(direction))));
        rgb += (dye + vec3<f32>(.095)) * magic.glow * near * near * (.14 + 1.18 * facing) * magic.charge;
    }
    if lit.w > 0. {
        // The muzzle's light on the painted facets, stronger further along the barrel.
        let from_cap = s.world_position - lit.xyz;
        let away = length(from_cap);
        let axis = from_cap / max(away,.001);
        let along = clamp(away / .66,0.,1.);
        let facing = max(0.,dot(n,axis));
        let glint = select(0.,1.6 * pow(max(0.,dot(reflected,axis)),8.),s.metalness > .5);
        let wash = (.14 + 1.4 * along * along) * (.36 + 1.5 * facing + glint);
        rgb += (dye + vec3<f32>(.12)) * vec3<f32>(1.55,.58,.12) * (round(wash * 8.) / 8.) * lit.w;
        // A brief copper glint remains visible on the cheek of the hammer
        // even when the gun itself hides the little burst behind it.
        let heat = max(0.,1. - away / .024);
        rgb += vec3<f32>(5.,1.7,.29) * heat * heat * smoothstep(.22,.96,lit.w);
    }
    return vec4<f32>(rgb,light.a);
}
