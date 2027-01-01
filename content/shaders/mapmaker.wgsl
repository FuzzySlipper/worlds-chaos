// The grain and brush pitch already live in the paint. Carry the room's
// cool window light and warm hearth bounce across the figure in that paint.
#import rusty::types::Surface
#import rusty::view::frame
#import rusty::material::{material, product_map_a, product_sampler_a}
#import rusty::shade::standard_shade
#import rusty::finish::light_nearest

fn pool(delta: vec3<f32>, normal: vec3<f32>, reach: f32) -> f32 {
    let range2 = dot(delta,delta);
    return (.14 + .86*max(0.,dot(normal,delta)*inverseSqrt(.01+range2))) /
        (1. + range2/(reach*reach));
}

// The Court. Only the selected marks on a human face or wrist see this
// second map. Read it on the same UV as the fitted skin, including blinks.
fn working(s: Surface, base: vec3<f32>, kind:f32, daylight:f32) -> vec3<f32> {
    let tick = floor(frame.time.x * 12.) / 12.;
    let gold = vec3<f32>(1.,.791,.344);
    let pearl = vec3<f32>(1.,.983,.808);
    let pool = vec3<f32>(.400,.941,.93);
    if kind < 2.5 {
        let chart = textureSampleLevel(product_map_a, product_sampler_a, s.uv, 0.).rgb;
        if chart.r < .02 { return base; }
        let age = fract(tick / 8. - chart.g + 1.);
        let passing = floor(5.*max(0.,1.-min(age,1.-age)*6.5)+.4)/5.;
        let tone = select(gold,pool,kind < 1.5 && chart.b > .57 && chart.b < .80);
        let glint = mix(tone,pearl,passing);
        if chart.b < .19 { return base+chart.r*glint*(.18+.53*passing); }
        if chart.b < .5 {
            return mix(base, gold, .22+.56*passing);
        }
        return mix(base,glint, min(1.,chart.r*(.72+.55*passing)));
    }
    if kind < 3.5 {
        // A gold rim and a dark limb crossing the iris. Keep the
        // whites, pupil and the upper lid's shadow in place.
        let q = floor(s.uv*24.)+vec2<f32>(.5)-vec2<f32>(12.);
        let r = length(q);
        if r > 5.15 || r < 1.85 { return base; }
        let phase = round(2.6*cos(tick*.785398));
        let eclipse = length(q-vec2<f32>(phase,.6));
        let rim = select(gold,pearl, q.x < 0. && q.y < 0.);
        if r > 4.4 { return mix(base,gold,.33); }
        if eclipse > 3.65 { return mix(base,rim,.77); }
        return mix(base,vec3<f32>(.07,.103,.20),.49);
    }
    // The little wandering sun and its two stones keep their own light.
    let enamel = pow(max(s.base.rgb,vec3<f32>(0.)),vec3<f32>(1./2.2));
    return mix(base,enamel,.64)+enamel*(.19-.08*daylight);
}

fn shade(s: Surface) -> vec4<f32> {
    let lit = standard_shade(s);
    let dye = pow(max(s.base.rgb,vec3<f32>(0.)),vec3<f32>(1./2.2));
    let n = normalize(s.normal);
    let settings = material.parameters[0];
    let p = s.world_position - material.parameters[1].xyz;
    let view = normalize(frame.camera.xyz - s.world_position);
    let edge = 1.-max(0.,dot(n,view));
    let day = smoothstep(.25,3.,frame.sun_color.w);
    let ceramic = settings.x > 3.5 && settings.x < 4.5;
    let face = settings.x < .5 || ceramic;
    var key = .65 + .16*n.y;
    var light = vec3<f32>(key) + vec3<f32>(-.026,-.006,.068);
    if settings.y > .5 {
        // The local offset survives whole-cell origin changes.
        let offset = p - vec3<f32>(round(p.x/settings.z),0.,round(p.z/settings.z))*settings.z;
        let amber = pool(material.parameters[2].xyz-offset,n,1.65);
        let sky = pool(material.parameters[3].xyz-offset,n,2.4);
        let pulse = 1.+.036*sin(frame.time.x*5.)+.021*sin(frame.time.x*13.4);
        light *= .79 + .19*day;
        light += vec3<f32>(.72,.35,.115)*amber*pulse;
        light += vec3<f32>(.38,.49,.59)*sky*day;
    } else {
        light += vec3<f32>(.47,.398,.29)*max(0.,dot(n,frame.sun.xyz));
        light *= .45+.55*day;
    }
    var paint = dye*light + vec3<f32>(.033,.021,.032);
    paint += edge*edge*vec3<f32>(.057,.049,.038);
    if face {
        paint += dye*vec3<f32>(.134,.099,.081);
    }
    // The clay at the cuffs keeps the matte finish of the throat.
    if settings.x > 4.5 && settings.x < 5.5 { paint *= .87; }
    // Nacre shifts from lilac to green as a cheek turns. The narrow
    // ribs of the fans hold a little light even below the survey brim.
    if settings.x > 5.5 {
        let slant = clamp(1. - abs(dot(n,view)), 0., 1.);
        let band = floor(5.*smoothstep(.08,.88,slant))/5.;
        let pearl = mix(vec3<f32>(.106,.061,.119),vec3<f32>(.11,.235,.205),band);
        paint += (.32+.68*day)*(pearl*(.23+.75*band)+dye*.096);
        if settings.x > 6.5 { paint += dye*.075; }
    }
    // Two stepped reflections in the glaze. Let the bright sky slide
    // across the brow and a warmer, smaller light catch the turned cheek.
    if ceramic {
        let reflection = reflect(-view, n);
        let pane = dot(reflection, normalize(vec3<f32>(-.46,.68,.57)));
        let sun = dot(reflection,frame.sun.xyz);
        let glint = floor(4.*smoothstep(.956,1.,pane)+.35)*.25;
        let spark = floor(4.*smoothstep(.969,1.,sun)+.35)*.25;
        paint += max(vec3<f32>(.41,.46,.50)*glint,vec3<f32>(.52,.455,.385)*spark)*(.22+.78*day);
        paint += vec3<f32>(.10,.12,.17)*floor(5.*edge*edge)/5.;
    }
    // A cool painted half-tone under the brim. Keep the eyes open in
    // the shade and let the real directional shadows move over it.
    if settings.w > 0. {
        let height = material.parameters[1].w;
        let shade = smoothstep(.895*height, .961*height, p.y);
        paint *= vec3<f32>(1.) - vec3<f32>(1.,.92,.73)*settings.w*shade;
    }
    paint *= .90+.10*s.occlusion;
    let luma = dot(paint,vec3<f32>(.28,.55,.17));
    paint += (floor(luma*28.+.5)/28.-luma)*.48;
    let trace = material.parameters[2].w;
    if trace > .5 { paint = working(s,paint,trace,day); }
    let colour = light_nearest(pow(clamp(paint,vec3<f32>(.02),vec3<f32>(.97)),vec3<f32>(2.2)));
    return vec4<f32>(mix(colour,min(lit.rgb,colour*1.8+.004),select(.30,.12,settings.x>1.5)),lit.a);
}
