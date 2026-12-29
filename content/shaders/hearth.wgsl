// Painted flame cycle in the lower left of the room atlas. A smaller
// steady flame above the table uses the same sheet and glows with the wick.
#import rusty::types::{Surface, Caster}
#import rusty::view::frame
#import rusty::material::{product_map_a, product_sampler_a}

fn shade(s: Surface) -> vec4<f32> {
    let wick = s.uv.y < .4;
    let step = floor(frame.time.x * 9.) % 8.;
    let uv = s.uv + vec2<f32>(select(step / 16., 0., wick), 0.);
    let colour = textureSample(product_map_a, product_sampler_a, uv);
    if colour.a < .46 { discard; }
    let shimmer = 1. + .13 * sin(frame.time.x * 12.) + .08 * sin(frame.time.x * 5.1);
    let heat = select(vec3<f32>(.83, .44, .15), vec3<f32>(2., 1.15, .52), wick);
    return vec4<f32>(colour.rgb * heat * shimmer, 1.);
}

fn cast_shadow(caster: Caster) {
    discard;
}
