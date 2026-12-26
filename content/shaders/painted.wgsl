// Shading for the Redgate sitters. Preserve the animated facial mesh. Surface
// strokes belong to the garment's rest UVs and take the current scene light.
#import rusty::types::Surface
#import rusty::material::{material, product_map_a, product_sampler_a}
#import rusty::shade::standard_shade
#import rusty::view::frame
#import rusty::finish::light_nearest

fn speck(p: vec2<f32>) -> f32 {
    var a = fract(p.xyx * vec3<f32>(.1031, .1030, .0973));
    a += dot(a, a.yzx + 33.33);
    return fract((a.x + a.y) * a.z) - .5;
}

fn shade(surface: Surface) -> vec4<f32> {
    let kind = i32(material.parameters[0].x);
    var s = surface;
    let uv = s.uv;
    let n = s.normal;
    let v = normalize(frame.camera.xyz - s.world_position);
    let dp1 = dpdx(s.world_position);
    let dp2 = dpdy(s.world_position);
    let ridges = textureSample(product_map_a, product_sampler_a, uv).r;
    let grain = speck(floor(uv * select(120., 512., kind < 3)));

    // Reconstruct the paint ridges from Brushwork's thickness output.
    // Fade below the scale of a stroke instead of sparkling in the distance.
    let u = cross(dp2,n);
    let w = cross(n,dp1);
    let det = dot(dp1,u);
    let gradient = (u * dpdx(ridges) + w * dpdy(ridges)) * sign(det) / max(.000000001,abs(det));
    if kind == 2 {
        let detail = 1. - smoothstep(.002,.011,max(length(dp1),length(dp2)));
        s.normal = normalize(n - gradient * (.0022 * detail));
        s.base = vec4<f32>(s.base.rgb * (1. + (ridges - .5) * .18 * detail),1.);
    }
    if kind == 4 { s.metalness = .35; }
    let lit = standard_shade(s);

    // A broken warm key over the cool underpainting, in display colour.
    // Light from the clearing still models the figure under the brim and eaves.
    let dye = pow(max(vec3<f32>(0.),s.base.rgb),vec3<f32>(1./2.2));
    let skin = kind == 0;
    let lightDir = normalize(vec3<f32>(.83,.51,-.49));
    let key = smoothstep(-.10,1.,dot(s.normal,lightDir));
    let rim = max(0.,dot(s.normal,normalize(vec3<f32>(-.62,.56,.45))));
    let h = pow(max(0.,dot(s.normal,normalize(lightDir+v))),select(17.,29.,skin));
    let angle = max(0.,1.-abs(dot(n,v)));
    let amount = .24 + .15*n.y + .72*key + .17*rim*rim + .07*angle*angle + .045*grain;
    var c = mix(dye * vec3<f32>(.19,.21,.34) + vec3<f32>(.036,.027,.054),
        dye * vec3<f32>(1.39,1.16,1.07) + vec3<f32>(.05,.04,.023),clamp(amount,0.,1.));
    if kind == 5 {
        // Let the upper lid shade the whites. One small, moving catchlight
        // follows the cornea without drawing over the model's iris.
        let catchlight = pow(max(0.,dot(n,normalize(v+lightDir*.28))),185.);
        c = dye * vec3<f32>(.68,.61,.56) * (.73+.33*key) + vec3<f32>(.72,.68,.56)*catchlight;
    } else if skin {
        let tint = 1. - smoothstep(.0,.59,dot(dye,vec3<f32>(.28,.53,.19)));
        let low = dye * vec3<f32>(.50,.38,.46) + vec3<f32>(.013,.009,.031);
        let high = dye * vec3<f32>(1.24,1.22,1.08) + vec3<f32>(.072,.048,.019);
        c = mix(low,high,smoothstep(.03,1.12,amount));
        c += vec3<f32>(.21,.133,.07)*tint*sqrt(key);
        c += vec3<f32>(.28,.24,.19)*h*(.44+tint*.58);
        c += vec3<f32>(.042,.005,-.013)*max(0.,1.-abs(amount-.53)*4.);
    } else if kind == 4 {
        c += vec3<f32>(.50,.35,.19)*h;
    }
    c += vec3<f32>(.27,.16,.09)*rim*rim;
    let luma = dot(c,vec3<f32>(.27,.57,.16));
    let bands = select(17.,21.,skin);
    let value = floor(luma*bands+.5+grain*.46)/bands;
    c = clamp(c+(value-luma)*.81,vec3<f32>(.036),vec3<f32>(.97));
    let pigment = light_nearest(pow(c,vec3<f32>(2.2)));
    return vec4<f32>(mix(lit.rgb,pigment,select(.49,.71,skin || kind == 5)),lit.a);
}
