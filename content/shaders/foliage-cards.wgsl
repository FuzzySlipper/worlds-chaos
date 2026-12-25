// Hybrid tree pixel-art leaf-card shader for Chaos and Opportunity.
// Uses screen-space geometric derivatives to measure each card's true plane angle to the camera
// while preserving smooth spherical canopy normals for volumetric sunlight shading.
// Cards viewed nearly edge-on cleanly dissolve via a crisp texel-locked 4x4 Bayer dither so
// paper-thin slivers vanish without billboard spinning.
//
// material.parameters[0]: x = fade start |N·V| (e.g. 0.24), y = fade full |N·V| (e.g. 0.48),
//                         z = texture pixels per card (e.g. 64.0), w = unused.

#import rusty::types::{Surface, Caster}
#import rusty::view::frame
#import rusty::material::material
#import rusty::shade::standard_shade

fn bayer4(p: vec2<u32>) -> f32 {
    let idx = (p.y & 3u) * 4u + (p.x & 3u);
    switch idx {
        case 0u:  { return 0.5 / 16.0; }
        case 1u:  { return 8.5 / 16.0; }
        case 2u:  { return 2.5 / 16.0; }
        case 3u:  { return 10.5 / 16.0; }
        case 4u:  { return 12.5 / 16.0; }
        case 5u:  { return 4.5 / 16.0; }
        case 6u:  { return 14.5 / 16.0; }
        case 7u:  { return 6.5 / 16.0; }
        case 8u:  { return 3.5 / 16.0; }
        case 9u:  { return 11.5 / 16.0; }
        case 10u: { return 1.5 / 16.0; }
        case 11u: { return 9.5 / 16.0; }
        case 12u: { return 15.5 / 16.0; }
        case 13u: { return 7.5 / 16.0; }
        case 14u: { return 13.5 / 16.0; }
        default:  { return 5.5 / 16.0; }
    }
}

fn shade(surface: Surface) -> vec4<f32> {
    if surface.base.a < 0.5 {
        discard;
    }

    let dp1 = dpdx(surface.world_position);
    let dp2 = dpdy(surface.world_position);
    let g_cross = cross(dp1, dp2);
    let g_len = length(g_cross);
    if g_len > 1e-6 {
        let geom_n = g_cross / g_len;
        let view_dir = normalize(frame.camera.xyz - surface.world_position);
        let facing = abs(dot(geom_n, view_dir));
        let lo = material.parameters[0].x;
        let hi = material.parameters[0].y;
        let keep = smoothstep(lo, hi, facing);
        if keep < 0.999 {
            let texels = max(material.parameters[0].z, 16.0);
            let tp = vec2<u32>(u32(abs(floor(surface.uv.x * texels))), u32(abs(floor(surface.uv.y * texels))));
            if keep < bayer4(tp) {
                discard;
            }
        }
    }

    return standard_shade(surface);
}

fn cast_shadow(caster: Caster) {
    if caster.alpha < 0.5 {
        discard;
    }
}
