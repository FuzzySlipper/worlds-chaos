// Small-cube procedural surface shader for Chaos and Opportunity.
// Gives every cube its own tone, brick-like patches, broad stretches, close-up micro-grain,
// corner grime (via vertex occlusion), and occasional odd cubes (ore, pebbles, wildflowers, turned leaves)
// while respecting surface.cube_width so Engine cube levels blend cleanly without sparkling.
//
// material.parameters[0]: tone variation by cube (x), by patch (y), by stretch (z); w = seed.
// [1]: rgb dark tone tint.
// [2]: rgb light tone tint.
// [3]: rgb corner grime colour, w = grime strength.
// [4]: rgb odd-cube colour, w = share of odd cubes.
// [5]: x, y = patch width/height in cubes; z = stretch size in cubes; w = odd-cube clumping (0 scattered, 1 clumped).
// [6]: x = roughness response to tone, y = glow flicker amplitude, z = flicker rate, w = close-up micro-grain.

#import rusty::types::Surface
#import rusty::material::material
#import rusty::view::frame
#import rusty::shade::standard_shade

fn chance(cell: vec2<f32>, seed: f32) -> f32 {
    var h = bitcast<u32>(i32(cell.x)) * 0x9E3779B1u ^ bitcast<u32>(i32(cell.y)) * 0x85EBCA77u ^ u32(seed) * 0xC2B2AE3Du;
    h = (h ^ (h >> 15u)) * 0x2C1B3C6Du;
    h = (h ^ (h >> 12u)) * 0x297A2D39u;
    return f32((h ^ (h >> 15u)) >> 8u) / 16777216.0;
}

fn smooth_chance(at: vec2<f32>, seed: f32) -> f32 {
    let cell = floor(at);
    let f = fract(at);
    let u = f * f * (3.0 - 2.0 * f);
    let low = mix(chance(cell, seed), chance(cell + vec2<f32>(1.0, 0.0), seed), u.x);
    let high = mix(chance(cell + vec2<f32>(0.0, 1.0), seed), chance(cell + vec2<f32>(1.0, 1.0), seed), u.x);
    return mix(low, high, u.y);
}

fn patch_chance(cell: vec2<f32>, size: vec2<f32>, seed: f32) -> f32 {
    let row = floor(cell.y / size.y);
    let slide = floor(chance(vec2<f32>(row, 7.0), seed) * size.x * 2.0);
    let along = (cell.x + slide) / size.x;
    let run = floor(along);
    let borrow = chance(vec2<f32>(run, row), seed + 3.0) * 0.6;
    return chance(vec2<f32>(run - select(0.0, 1.0, fract(along) < borrow), row), seed + 5.0);
}

fn shade(surface: Surface) -> vec4<f32> {
    let tones = material.parameters[0];
    let cell = floor(surface.uv / surface.cube_width) * surface.cube_width;
    let across = max(max(fwidth(surface.uv.x), fwidth(surface.uv.y)), 1e-4);
    let cubes_show = 1.0 - smoothstep(0.35, 1.1, across / surface.cube_width);
    let patch_size = material.parameters[5].xy;
    let patches_show = 1.0 - smoothstep(0.35, 1.1, across / min(patch_size.x, patch_size.y));

    let by_cube = (chance(cell, tones.w) - 0.5) * cubes_show;
    let by_patch = (patch_chance(cell, patch_size, tones.w + 11.0) - 0.5) * patches_show;
    let by_stretch = smooth_chance(surface.uv / material.parameters[5].z, tones.w + 23.0) - 0.5
        + 0.5 * (smooth_chance(surface.uv / (material.parameters[5].z * 0.31), tones.w + 29.0) - 0.5);
    let tone = by_cube * tones.x + by_patch * tones.y + by_stretch * tones.z;

    let grain_shows = 1.0 - smoothstep(0.08, 0.3, across);
    let grain = (chance(floor(surface.uv * 4.0), tones.w + 61.0) - 0.5) * grain_shows * material.parameters[6].w;

    var cube = surface;
    var color = surface.base.rgb * (1.0 + grain);
    let tint = select(material.parameters[1].rgb, material.parameters[2].rgb, tone > 0.0);
    color *= mix(vec3<f32>(1.0), tint, min(abs(tone) * 2.0, 1.0)) * max(1.0 + tone, 0.05);

    let odd = material.parameters[4];
    let clump = mix(1.0, 2.2 * smooth_chance(surface.uv / 9.0, tones.w + 41.0) - 0.35, material.parameters[5].w);
    let is_odd = select(0.0, 1.0, chance(cell, tones.w + 37.0) < odd.w * clump) * cubes_show;
    color = mix(color, odd.rgb * (1.0 + by_cube), is_odd);

    let grime = material.parameters[3];
    let hollow = clamp((1.0 - surface.occlusion) * grime.w, 0.0, 1.0);
    color = mix(color, grime.rgb, hollow);

    cube.base = vec4<f32>(color, surface.base.a);
    cube.roughness = clamp(surface.roughness * (1.0 + (tone + is_odd) * material.parameters[6].x), 0.04, 1.0);

    let flicker = material.parameters[6].y;
    if flicker > 0.0 {
        let phase = chance(cell, tones.w + 53.0) * 6.2831853;
        cube.emission *= 1.0 - flicker * (0.5 + 0.5 * sin(frame.time.x * material.parameters[6].z + phase));
    }
    return standard_shade(cube);
}
