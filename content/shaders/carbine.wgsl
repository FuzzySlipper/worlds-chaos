// Shared by the first-person equipment and gloves. Each material has an eleven-colour scale.
// The grain follows the workpiece in local centimetres as it turns.
#import rusty::types::Surface
#import rusty::material::{material, product_map_a}
#import rusty::shade::standard_shade
#import rusty::view::frame
#import rusty::finish::light_nearest

fn walnut(p: vec2<f32>) -> f32 {
    let z = p.x;
    let flow = p.y + .31 * sin(z * .31) + .17 * sin(p.y * 2.1 + z * .12) + .062 * sin(z * 1.31);
    let knot = length(vec2<f32>((z + 7.) * .29, flow + 1.4));
    let cut = flow + .28 * exp(-knot * knot) + .19 * sin(2.2 * knot);
    let streak = sin(cut * 6.7) * .72 + sin(cut * 11.2 + z * .14) * .38;
    let dark = max(0.,sin(3.7 * cut + .6)) * .58 + .82 * exp(-knot * 2.);
    return streak + smoothstep(.68,.97,sin(15. * cut + .45)) * .46 - dark;
}

fn fleck(p: vec2<f32>) -> f32 {
    var q = fract(p.xyx * vec3<f32>(.1031, .1030, .0973));
    q += dot(q, q.yzx + 31.32);
    return fract((q.x + q.y) * q.z) - .5;
}

fn shade(s: Surface) -> vec4<f32> {
    let row = i32(material.parameters[0].x);
    let metal = row < 4;
    let wood = row == 4 || row == 5;
    let look = normalize(frame.camera.xyz - s.world_position);
    let n = s.normal;
    let key = normalize(vec3<f32>(-.67,.80,-.28));
    let reflected = reflect(-look,n);
    let dotKey = dot(n,key);
    let gloss = max(0.,dot(reflected,key));
    var value = 2.38 + n.y * 1.34 + max(0.,dotKey) * 3.42 + min(0.,dotKey) * .68;
    let grain = floor(s.uv * 8.);
    if wood {
        value += walnut(grain / 8.) + pow(gloss,5.) * 1.22 + fleck(grain)*.62;
    } else if row >= 6 && row <= 8 {
        // Broken ochre strokes on the hide, longer strokes along the wool.
        let form = floor(vec2<f32>(grain.x*.35,grain.y-.32*grain.x));
        value += fleck(grain)*.83 + fleck(form)*.57 + pow(gloss,5.)*.85;
        value -= select(.18,.62,row == 8);
    } else {
        if metal && material.parameters[0].y > 0. {
            let middle = textureLoad(product_map_a,vec2<i32>(5,row),0).r;
            let polish = log2(max(.001,s.tint.r)/middle) / log2(1.18);
            let stroke = floor(vec2<f32>(s.uv.x*1.45 + .42*s.uv.y,s.uv.y*8.));
            let scar = fleck(floor(s.uv*vec2<f32>(1.6,3.7)));
            let coarse = material.parameters[0].y;
            value += polish + coarse * (.58*fleck(grain) + .82*fleck(stroke) + .76*scar);
        } else {
            value += s.uv.y;
        }
        if metal {
            let glint = dot(reflected,vec3<f32>(-.31,.83,.16));
            value += 2.8 * pow(gloss,12.) + 1.45 * max(0.,glint)
              + 2.48 * max(0.,1. - abs(glint-.48)*8.)
              + 1.72 * max(0.,1. - abs(glint-.845)*9.)
              + pow(1. - abs(dot(n,look)),4.) * 2.4 - .43;
        } else {
            value += pow(gloss,5.) * .80;
        }
    }
    let slot = i32(clamp(round(value),0.,10.));
    let dye = textureLoad(product_map_a, vec2<i32>(slot,row),0).rgb;
    let light = standard_shade(s);
    let accent = clamp(light.rgb / max(s.base.rgb,vec3<f32>(.025)),vec3<f32>(.2),vec3<f32>(1.65));
    var rgb = light_nearest(dye) * mix(vec3<f32>(1.),accent,.18);
    // Catch the muzzle light on the painted facets. The carbine's first
    // texture coordinate runs along the barrel in centimetres.
    let flash = s.instance_parameter;
    // The casting rig packs the palette and strength into negative W.
    // The amber study and fireball use band zero.
    // Its steel slot contains only the floating spark and satellite flecks.
    if flash.w < 0. {
        let band = floor(-flash.w * .5);
        let charge = -flash.w - 2. * band;
        var edge = vec3<f32>(1., .19, .022);
        var core = vec3<f32>(1., .91, .58);
        var glow = vec3<f32>(4.1, 1.74, .53);
        if band == 1. {
            edge = vec3<f32>(.035, .48, 1.);
            core = vec3<f32>(.7, .96, 1.);
            glow = vec3<f32>(.45, 2.6, 4.3);
        } else if band == 2. {
            edge = vec3<f32>(.41, .085, 1.);
            core = vec3<f32>(.96, .73, 1.);
            glow = vec3<f32>(2.4, .86, 4.5);
        } else if band == 3. {
            edge = vec3<f32>(1., .47, .04);
            core = vec3<f32>(1., .98, .73);
            glow = vec3<f32>(4.1, 2.7, .6);
        }
        if row == 0 {
            let facet = s.uv.y;
            rgb = mix(edge,core,smoothstep(.34,1.04,facet));
            rgb *= (1. + facet * .47) * min(1., charge * 3.);
        } else {
            let direction = flash.xyz - s.world_position;
            let light = max(0., 1. - length(direction) / .33);
            let facing = max(0., dot(n,direction / max(.001,length(direction))));
            let wash = light * light * (.14 + 1.18 * facing);
            rgb += (dye + vec3<f32>(.095)) * glow * wash * charge;
        }
    }
    if flash.w > 0. {
        let from_cap = s.world_position - flash.xyz;
        let axis = from_cap / max(length(from_cap), .001);
        let along = clamp((s.uv.x + 10.) / 66., 0., 1.);
        let facing = max(0., dot(n,axis));
        let glint = select(0., 1.6 * pow(max(0.,dot(reflected,axis)), 8.), metal);
        let wash = (.14 + 1.4 * along * along) * (.36 + 1.5 * facing + glint);
        rgb += (dye + vec3<f32>(.12)) * vec3<f32>(1.55,.58,.12) * (round(wash * 8.) / 8.) * flash.w;
        // A brief copper glint remains visible on the cheek of the hammer
        // even when the gun itself hides the little burst behind it.
        let heat = max(0., 1. - length(from_cap) / .024);
        rgb += vec3<f32>(5., 1.7, .29) * heat * heat * smoothstep(.22, .96, flash.w);
    }
    return vec4<f32>(rgb,light.a);
}
