// Subtle filmic atmosphere grade & micro-contrast post-process (`CameraView.SetImageEffect`).
// effect_parameter(0): x = grade strength (0..1), y = warm/cool split (0..1), z = vignette strength (0..1), w = crispness (0..1).

#import rusty::image::{ImagePixel, effect_parameter, picture_at}

fn image_effect(pixel: ImagePixel) -> vec4<f32> {
    let params = effect_parameter(0u);
    let strength = params.x;
    if strength <= 0.001 {
        return pixel.color;
    }

    var rgb = pixel.color.rgb;

    // Gentle local crispness (unsharp mask on non-sky terrain & foliage for painterly clarity).
    let crisp = params.w;
    if crisp > 0.001 && !pixel.sky {
        let step = vec2<f32>(1.0 / 1280.0, 1.0 / 720.0);
        let avg = 0.25 * (
            picture_at(pixel.uv + vec2<f32>(step.x, 0.0)).rgb +
            picture_at(pixel.uv - vec2<f32>(step.x, 0.0)).rgb +
            picture_at(pixel.uv + vec2<f32>(0.0, step.y)).rgb +
            picture_at(pixel.uv - vec2<f32>(0.0, step.y)).rgb
        );
        rgb = max(rgb + (rgb - avg) * (0.28 * crisp), vec3<f32>(0.0));
    }

    // Subtle painterly split-tone: warm sunlit highlights, rich cool-emerald shadows.
    let split = params.y;
    let luma = dot(rgb, vec3<f32>(0.2126, 0.7152, 0.0722));
    let shadow_tint = vec3<f32>(0.94, 0.99, 1.06);
    let high_tint = vec3<f32>(1.05, 1.01, 0.94);
    let graded = rgb * mix(shadow_tint, high_tint, smoothstep(0.12, 0.78, luma));
    // Gentle S-curve saturation lift.
    let sat = mix(vec3<f32>(luma), graded, 1.0 + 0.12 * split);
    rgb = mix(rgb, max(sat, vec3<f32>(0.0)), split);

    // Soft atmospheric vignette framing the view.
    let vig_amt = params.z;
    if vig_amt > 0.001 {
        let centered = (pixel.uv - vec2<f32>(0.5)) * vec2<f32>(1.35, 1.0);
        let r2 = dot(centered, centered);
        let vig = 1.0 - smoothstep(0.28, 0.95, r2) * (0.34 * vig_amt);
        rgb *= vig;
    }

    return vec4<f32>(mix(pixel.color.rgb, rgb, strength), pixel.color.a);
}
