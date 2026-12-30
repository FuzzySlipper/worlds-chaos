// The grain and brush pitch already live in the paint. Carry the room's
// cool window light and warm hearth bounce across the figure in that paint.
#import rusty::types::Surface
#import rusty::view::frame
#import rusty::material::material
#import rusty::shade::standard_shade
#import rusty::finish::light_nearest

fn pool(delta: vec3<f32>, normal: vec3<f32>, reach: f32) -> f32 {
    let range2 = dot(delta,delta);
    return (.14 + .86*max(0.,dot(normal,delta)*inverseSqrt(.01+range2))) /
        (1. + range2/(reach*reach));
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
    let face = settings.x < .5;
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
    let colour = light_nearest(pow(clamp(paint,vec3<f32>(.02),vec3<f32>(.97)),vec3<f32>(2.2)));
    return vec4<f32>(mix(colour,min(lit.rgb,colour*1.8+.004),select(.30,.12,settings.x>1.5)),lit.a);
}
