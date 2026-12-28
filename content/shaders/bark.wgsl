// Oak and pine bark. UVs are in wood cells and parameter 0.x is the species slot.
// The long strokes carry at play distance. Fissures fade out first.
#import rusty::types::Surface
#import rusty::material::material
#import rusty::shade::standard_shade

fn noise(at: vec2<f32>) -> f32 {
    let q = floor(at);
    var h = bitcast<u32>(i32(q.x)) * 0x9E3779B1u ^ bitcast<u32>(i32(q.y)) * 0x85EBCA77u ^ u32(material.parameters[0].x);
    h = (h ^ (h >> 15u)) * 0x2C1B3C6Du;
    return f32((h ^ (h >> 16u)) >> 16u) / 65535.;
}
fn shade(surface: Surface) -> vec4<f32> {
    var wood = surface;
    let span = length(fwidth(surface.uv));
    let near = 1. - smoothstep(.15,.72,span);
    let uv = floor(surface.uv * 4.) * .25;
    let shift = .22 * sin(uv.y*.74 + floor(uv.x*.23)) + .13 * sin(uv.y*.28);
    let x = uv.x + shift;
    let course = noise(vec2<f32>(x*.96, uv.y/8. + .46 * floor(x)));
    let seam = noise(vec2<f32>(x*3., uv.y/3.7 + course*5.));
    let grain = noise(vec2<f32>(x*.44,uv.y*.07));
    let light = .75 + .39 * course + .14 * (grain-.5);
    let crack = smoothstep(.74,1.,seam) * .39 * near;
    let tint = mix(vec3<f32>(.65,.72,.94),vec3<f32>(1.14,1.02,.84),course);
    let paint = mix(vec3<f32>(.93,.90,.94), tint * (light-crack), 1. - smoothstep(.4,1.5,span));
    wood.base = vec4<f32>(surface.base.rgb * paint, surface.base.a);
    wood.roughness = max(.88,wood.roughness);
    let lit = standard_shade(wood);
    let limit = wood.base.rgb * vec3<f32>(1.51,1.38,1.26) + vec3<f32>(.017,.015,.019);
    let over = max(vec3<f32>(0.),lit.rgb - limit);
    return vec4<f32>(min(lit.rgb,limit) + over / (1. + 31.*over),lit.a);
}
