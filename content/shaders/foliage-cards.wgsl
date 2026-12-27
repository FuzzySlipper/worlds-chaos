// Hybrid tree pixel-art leaf-card shader for Chaos and Opportunity.
// Uses screen-space geometric derivatives to measure each card's true plane angle to the camera
// while preserving smooth spherical canopy normals for volumetric sunlight shading.
// Cards viewed nearly edge-on cleanly dissolve via a crisp texel-locked 4x4 Bayer dither so
// paper-thin slivers vanish without billboard spinning.
//
// material.parameters[0]: x = fade start |N·V| (e.g. 0.24), y = fade full |N·V| (e.g. 0.48),
//                         z = texture height, w = atlas width / height (zero for the original).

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
    if material.parameters[0].w < .5 && surface.base.a < .5 {
        discard;
    }

    let dp1 = dpdx(surface.world_position);
    let dp2 = dpdy(surface.world_position);
    let g_cross = cross(dp1, dp2);
    let g_len = length(g_cross);
    let settings = material.parameters[0];
    let view = frame.camera.xyz - surface.world_position;
    var keep = 1.;
    if g_len > 1e-6 {
        let facing = abs(dot(g_cross / g_len, normalize(view)));
        keep = smoothstep(settings.x, settings.y, facing);
    }
    if settings.w > .5 {
        // When walking through the tip of a bough, let the eye pass
        // through it before a single texel fills the whole view.
        keep *= smoothstep(.16, .68, length(view));
    }
    if keep < .999 {
        let texels = vec2<f32>(max(1., settings.w), 1.) * settings.z;
        if keep < bayer4(vec2<u32>(floor(surface.uv * texels))) { discard; }
    }

    if settings.w < .5 { return standard_shade(surface); }

    // A whole spray shares one lighting normal. Keep a reflected glint on
    // its lighter marks without bleaching the entire plane at once.
    var leaves = surface;
#ifdef GARDEN
    // Plants take light from above on both faces. Ivy catches less glare
    // against the pale stone than a flower out in the open.
    leaves.normal = select(-leaves.normal, leaves.normal, leaves.normal.y > 0.);
#endif
    leaves.roughness = max(.78, leaves.roughness);
    let lit = standard_shade(leaves);
    var shoulder = leaves.base.rgb * vec3<f32>(1.85, 1.63, 1.45) + .023;
#ifdef GARDEN
    shoulder *= 1. - material.parameters[1].x;
#endif
    let excess = max(lit.rgb - shoulder, vec3<f32>(0.));
    return vec4<f32>(min(lit.rgb, shoulder) + excess / (1. + 27. * excess), lit.a);
}

fn cast_shadow(caster: Caster) {
    if caster.alpha < 0.5 {
        discard;
    }
}
