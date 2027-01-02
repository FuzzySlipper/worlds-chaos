// Earthenware. Restrict the passing glint to the incised lines. The
// surrounding clay still picks up the colour of the bank and the sky.
#import rusty::types::Surface
#import rusty::view::frame
#import rusty::material::{material, product_map_a, product_sampler_a}
#import rusty::shade::standard_shade
#import rusty::finish::light_nearest

fn shade(s: Surface) -> vec4<f32> {
    let base = standard_shade(s);
    let slip = pow(max(s.base.rgb,vec3<f32>(0.)),vec3<f32>(1./2.2));
    let n = normalize(s.normal);
    let v = normalize(frame.camera.xyz - s.world_position);
    let day = smoothstep(.25,3.,frame.sun_color.w);
    let edge = 1. - abs(dot(n,v));
    let exposure = .66 + .145*n.y + .385*max(0.,dot(n,frame.sun.xyz));
    var paint = slip*exposure*(.43+.57*day) + vec3<f32>(.024,.019,.041);
    paint += floor(edge*edge*6.)*vec3<f32>(.009,.011,.019);
    let glint = dot(reflect(-v,n),frame.sun.xyz);
    paint += floor(smoothstep(.956,1.,glint)*3.)*vec3<f32>(.049,.037,.028)*day;
    let line = textureSampleLevel(product_map_a,product_sampler_a,s.uv,0.).r;
    let phase = material.parameters[0].x;
    let across = abs(s.uv.x-.31);
    let arrival = .60*line + .32*across + .11*sin(16.*s.uv.y);
    let wave = floor(6.*max(0.,1.-abs(phase-arrival)*2.32)+.4)/6.;
    let mouth = mix(vec3<f32>(1.,.566,.143), vec3<f32>(1.,.895,.493),wave);
    paint = mix(paint,mouth,min(1.,line*1.42)*wave);
    let result = light_nearest(pow(clamp(paint,vec3<f32>(.016),vec3<f32>(.995)),vec3<f32>(2.2)));
    return vec4<f32>(mix(result,min(base.rgb,result*1.62+.008),.20-.18*wave),base.a);
}
