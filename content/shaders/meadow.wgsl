// A meadow is visible all the way out on the terrain. The cutouts put a
// broken profile on that same colour, with long grass only in drifts.
#import rusty::types::{Surface, Vertex}
#import rusty::view::frame
#import rusty::material::material
#import rusty::shade::standard_shade

// Whole cycles in each 64 m origin step. Adjacent clumps grow together,
// without a jump in colour or height when the country rebases.
fn drift(p: vec2<f32>) -> f32 {
    let a = p * (6.2831853 / 64.);
    let bend = sin(dot(a, vec2<f32>(5., -4.)));
    return .50 + .21 * sin(dot(a, vec2<f32>(7., 12.)) + 1.4 * bend)
               + .16 * sin(dot(a, vec2<f32>(-10., 17.)) + bend)
               + .13 * sin(dot(a, vec2<f32>(13., 35.)) - 1.8 * bend);
}

#ifdef TUFT
fn displace(vertex: Vertex) -> vec3<f32> {
    let growth = drift(vertex.origin.xz);
    let stand = smoothstep(.30, .64, .55 * growth + .45 * drift(vertex.origin.xz * 2. + 3.));
    let tall = material.parameters[0].x;
    let scale = mix(.72 + .28 * stand, stand, tall);
    // The engine has already bent these vertices in the wind. Shorten
    // around the root, including the bend, keeping a broad foot on short grass.
    let offset = vertex.world_position - vertex.origin;
    let width = mix(.65, 1., scale) * mix(1., scale, tall);
    return vertex.origin + offset * vec3<f32>(width, scale, width);
}
#else
fn brush(cell: vec2<f32>) -> f32 {
    var h = bitcast<u32>(i32(cell.x)) * 0x9E3779B1u ^ bitcast<u32>(i32(cell.y)) * 0x85EBCA77u;
    h = (h ^ (h >> 16u)) * 0x7FEB352Du;
    return f32(h >> 24u) / 255. - .5;
}
#endif

fn shade(surface: Surface) -> vec4<f32> {
    var grass = surface;
    // A wet field darkens, but has no continuous mirror like a paving stone.
    grass.roughness = max(grass.roughness, .85);
#ifdef TUFT
    // Both faces take skylight, and face a little into the breeze. Avoid
    // a field of identical horizontal normals catching the same specular.
    let tilt = .24 * (1. - surface.uv.y);
    grass.normal = normalize(vec3<f32>(-frame.wind.x * tilt, 1., -frame.wind.y * tilt));
    // Break up edge-on slivers gradually, keeping the pattern on the tuft.
    let face = cross(dpdx(surface.world_position), dpdy(surface.world_position));
    let eye = normalize(frame.camera.xyz - surface.world_position);
    let lean = abs(dot(face, eye)) / max(length(face), 1e-9);
    let texel = floor(surface.uv * vec2<f32>(192., 32.));
    if lean < .07 + .15 * fract(dot(texel, vec2<f32>(.375, .625))) { discard; }
#else
    let p = surface.world_position.xz;
    let footprint = length(fwidth(p));
    let close = 1. - smoothstep(.025, .17, footprint);
    let middle = 1. - smoothstep(.13, .65, footprint);
    let tile = fract((p + surface.world_position.y * abs(surface.normal.xz)) / 64.) * 64.;
    let fine = brush(floor(tile * vec2<f32>(16., 32.))) * close;
    let group = brush(floor(tile * vec2<f32>(4., 8.))) * middle;
    let tint = mix(.5, drift(p), 1. - smoothstep(.5, 2., footprint)) + .22 * group + .16 * fine;
    let band = mix(tint, round(tint * 6.) / 6., .7 * middle);
    let shade = vec3<f32>(.46, .65, 1.16);
    let sun = vec3<f32>(1.41, 1.22, .84);
    let paint = mix(shade, sun, smoothstep(.10, .88, band));
    let edge = mix(.51, 1., max(0., surface.normal.y));
    grass.base = vec4<f32>(surface.base.rgb * paint * edge * (1. + .21 * fine + .18 * group), surface.base.a);
#endif
    // Limit the flash of specular off a whole stand of nearly parallel
    // blades. Warm tips can catch much more light than the shaded root.
    let lit = standard_shade(grass);
    let shoulder = grass.base.rgb * vec3<f32>(1.42, 1.17, .94) + vec3<f32>(.018, .016, .006);
    let excess = max(lit.rgb - shoulder, vec3<f32>(0.));
    let glint = excess / (1. + vec3<f32>(32., 33., 68.) * excess);
    return vec4<f32>(min(lit.rgb, shoulder) + glint, lit.a);
}
