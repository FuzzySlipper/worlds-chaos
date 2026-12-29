// The same palette and pools of light run across the small cubes and the
// painted details. Work in 6.25 cm cottage cells so a world rebase is invisible.
#import rusty::types::Surface
#import rusty::material::material
#import rusty::view::frame
#import rusty::shade::standard_shade
#import rusty::finish::light_nearest

fn fleck(p: vec2<f32>) -> f32 {
    var a = fract(p.xyx * vec3<f32>(.1031, .1030, .0973));
    a += dot(a, a.yzx + 33.33);
    return fract((a.x + a.y) * a.z) - .5;
}

// Local east and south are the two axes of the placed house.
fn room_direction(v: vec3<f32>) -> vec3<f32> {
    let east = material.parameters[2].xz;
    return vec3<f32>(dot(v.xz, east), v.y, dot(v.xz, vec2<f32>(-east.y, east.x)));
}

fn room_position(world: vec3<f32>) -> vec3<f32> {
    let anchor = material.parameters[0];
    let p = world - anchor.xyz;
    let shift = round(p.xz / anchor.w) * anchor.w;
    return room_direction(p - vec3<f32>(shift.x, 0., shift.y)) * 16.;
}

fn wear(p: vec3<f32>, normal: vec3<f32>, kind: u32) -> f32 {
    let n = abs(normal);
    let flat = n.y > .5;
    let face = select(select(p.zy, p.xy, n.z > .5), p.xz, flat);
    let ink = floor(face * 6.) / 6.;
    let grain = fleck(floor(face * 6.));
    if kind == 1u {
        // Broader bands in the boards, narrower scratches in the varnish.
        let stiles = !flat && (p.y > 30. || abs(p.x) > 42.);
        let st = select(ink, ink.yx, stiles);
        let bend = .23 * sin(st.x * .47 + floor(st.y * .5));
        return 1. + .24 * fleck(floor(vec2<f32>(st.x * .15, (st.y + bend) * 4.)))
                  + .19 * fleck(floor(st * vec2<f32>(.075,.65))) + .095 * grain;
    }
    if kind == 2u {
        let row = floor(p.x * .25);
        let along = p.z + 30. * fleck(vec2<f32>(row, 1.));
        let edge = fract(vec2<f32>(p.x / 4., along / 38.));
        let plank = fleck(vec2<f32>(row, floor(along / 38.)));
        let joint = min(min(edge.x, 1.-edge.x) * 4., min(edge.y, 1.-edge.y) * 38.);
        let wave = ink.x + .16 * sin(ink.y * .23 + row);
        let streak = fleck(floor(vec2<f32>(wave * 4., ink.y * .16)));
        return (.50 + .50 * smoothstep(.01,.10,joint)) * (1. + .4 * plank + .22 * streak + .1 * grain);
    }
    if kind == 3u {
        return .91 + .1 * fleck(floor(face * .23)) + .086 * grain + .052 * fleck(floor(face * .76));
    }
    if kind == 4u {
        let row = floor(face.y / 2.);
        let brick = vec2<f32>(face.x + 2.5 * row, face.y) / vec2<f32>(5.,2.);
        let mortar = min(fract(brick.x)*5., fract(brick.y)*2.);
        return (1. + .38 * fleck(floor(brick)) + .14 * grain) * (.71 + .29 * smoothstep(.0,.15,mortar));
    }
    if kind == 6u { return 1. + .12 * grain; }
    if kind == 7u {
        // Broad limestone flags. Offset each course by half a slab.
        let course = floor(ink.y / 8.);
        let tile = vec2<f32>((ink.x + 6. * course) / 12., ink.y / 8.);
        let edge = min(fract(tile.x) * 12., fract(tile.y) * 8.);
        return (.7 + .3 * smoothstep(.0,.26,edge)) *
            (1. + .25 * fleck(floor(tile)) + .095 * grain + .09 * fleck(floor(face * .6)));
    }
    return 1.;
}

fn bounce(p: vec3<f32>, n: vec3<f32>, source: vec3<f32>, radius: f32) -> f32 {
    let d = (source - p) / radius;
    let dist = dot(d,d);
    let side = dot(n, d) * inverseSqrt(dist + .01);
    return (.28 + .72 * max(0., side)) / (1. + dist * 3.);
}

// Project the bars of the back windows onto the work near them. Break
// the edges in the same small steps as the marks in the grain.
fn window_light(p: vec3<f32>, sun: vec3<f32>) -> f32 {
    let q = floor(p * 6.) / 6.;
    let pane = q.xy + (40. + material.parameters[1].z - q.z) * sun.xy / max(sun.z,.01);
    let x = min(abs(pane.x + 23.5), abs(pane.x - 18.5 - material.parameters[1].y));
    let y = pane.y;
    let outer = min(8.4 - x, min(y - 15., 29. - y));
    let cross = min(min(x, abs(x - 4.)), min(abs(y - 20.5),abs(y - 25.5))) - .38;
    // The writing table interrupts the beam before it reaches the rug.
    let top = p.xz + (14. - p.y) * sun.xz / max(sun.y,.01);
    let edge = abs(top - material.parameters[1].yz * .5 - vec2<f32>(7.,14.)) - vec2<f32>(15.,9.);
    let open = select(smoothstep(-.5,.5,max(edge.x,edge.y)),1.,p.y >= 14. || material.parameters[3].w > .5);
    return smoothstep(-.5,.71,min(outer,cross)) * open * smoothstep(1.5,4.2,frame.sun_color.w);
}

fn shade_under_table(p: vec2<f32>) -> f32 {
    let desk = abs(p - vec2<f32>(7., 14.));
    let chair = abs(p - vec2<f32>(15.5,-.5));
    let foot = min(length(desk - vec2<f32>(12.,6.)),length(chair - vec2<f32>(4.,4.)));
    let under = max(desk.x - 15.,desk.y - 9.);
    return (.63 + .37 * smoothstep(.4,3.,foot)) * (.73 + .27 * smoothstep(-5.,5.,under));
}

fn shade(surface: Surface) -> vec4<f32> {
    var s = surface;
    let source = u32(material.parameters[1].w);
    var p = room_position(s.world_position);
    let upstairs = source == 6u && p.y >= 46.;
    if upstairs { p.y -= 47.; }
    let n = room_direction(s.normal);
    let sun = room_direction(frame.sun.xyz);
    let kind = u32(material.parameters[1].x);
    s.base = vec4<f32>(s.base.rgb * wear(p, n, kind), s.base.a);

    // Cool light at the two north windows. A smaller, warmer reflection
    // from below the mantel keeps colour on the underside of the table.
    let added = material.parameters[1].yz;
    let day = bounce(p, n, vec3<f32>(-24., 25., 35. + added.y), 33.)
            + bounce(p, n, vec3<f32>(18. + added.x, 25., 35. + added.y), 33.);
    let flicker = 1. + .058 * sin(frame.time.x * 5.) + .035 * sin(frame.time.x * 13.4);
    let warmth = select(0., bounce(p, n, vec3<f32>(-40., 10., 8.), 23.) * flicker, source == 0u);
    let lamplight = bounce(p, n, vec3<f32>(-33., 22., -35.), 28.);
    let lit = standard_shade(s);
    let dye = pow(max(s.base.rgb, vec3<f32>(0.)),vec3<f32>(1./2.2));
    let wall = min(50. + added.x * .5 - abs(p.x - added.x * .5), 37. + added.y * .5 - abs(p.z - added.y * .5));
    let edges = (.8 + .2 * smoothstep(0.,12.,wall)) * (1. - .28 * smoothstep(30.,42.,p.y));
    let light = vec3<f32>(.39, .42, .55) + .13 * n.y + day * vec3<f32>(.43, .55, .63)
              + warmth * vec3<f32>(1.03,.49,.12) + lamplight * vec3<f32>(.53,.29,.13);
    // In the Court the instrument supplies the local pool of colour.
    // Confine the warmer light to the inner side of the tiled screen.
    var reflected_light = vec3<f32>(0.);
    if source == 2u && p.z > -4. {
        reflected_light = bounce(p,n,vec3<f32>(3.,32.,29.),29.) * vec3<f32>(.43,.37,.25);
    } else if source == 3u {
        reflected_light = bounce(p,n,vec3<f32>(-21.,39.,7.),33.) * vec3<f32>(.66,.39,.19)
                        + bounce(p,n,vec3<f32>(43.,23.,0.),21.) * vec3<f32>(.53,.39,.21);
    } else if source == 4u && p.z > 4. {
        reflected_light = bounce(p,n,vec3<f32>(-13.,27.,30.),36.) * flicker * vec3<f32>(1.02,.45,.14)
                        + bounce(p,n,vec3<f32>(56.,26.,31.),28.) * vec3<f32>(.72,.36,.12);
    }
    if source >= 5u {
        let side = select(-49.,48.+added.x,p.x > 0.);
        let air = bounce(p,n,vec3<f32>(side,25.,-23.),33.)
                + bounce(p,n,vec3<f32>(side,25.,23.+added.y),33.);
        reflected_light = air * vec3<f32>(.37,.45,.46);
        if upstairs {
            reflected_light += bounce(p,n,vec3<f32>(-2.,19.,-36.),39.) * vec3<f32>(.59,.54,.42);
        }
    }
    if source == 8u {
        // High industrial lights wash the rafters and the top of the press.
        reflected_light += vec3<f32>(.25,.32,.39) * smoothstep(23.,59.,p.y);
    } else if source == 9u {
        reflected_light += bounce(p,n,vec3<f32>(-27.,11.,-18.),25.) * flicker * vec3<f32>(1.,.42,.15);
    }
    var colour = dye * (light + reflected_light) + vec3<f32>(.038,.027,.052);
    let key = window_light(p, sun) * max(0.,dot(n, sun));
    colour += key * (dye + vec3<f32>(.19,.16,.08)) * vec3<f32>(.93,.79,.45);
    let candle = bounce(p, n, material.parameters[3].xyz + vec3<f32>(0.,7.,0.), 10.);
    if !upstairs { colour += (dye + .06) * candle * flicker * vec3<f32>(.87,.42,.10); }
    if p.y < 2.2 && material.parameters[3].w < .5 { colour *= shade_under_table(p.xz - .5 * added); }
    colour *= edges * mix(.37,1.,s.occlusion);
    let lum = dot(colour,vec3<f32>(.28,.55,.17));
    colour += (floor(lum*28.+.5)/28.-lum)*.57;
    let paint = light_nearest(pow(clamp(colour,vec3<f32>(.015),vec3<f32>(.97)),vec3<f32>(2.2)));
    let reflected = min(lit.rgb, paint * 2.5 + .003);
    return vec4<f32>(mix(paint, reflected, .22) + s.emission * flicker, lit.a);
}
