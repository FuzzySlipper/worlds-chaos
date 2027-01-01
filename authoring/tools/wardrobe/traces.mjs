// Studio uses neutral light. As in mapmaker.wgsl, add the trace only
// after the ordinary skin, eye or metal has been shaded.
export function prepareTrace(material) {
  const uniforms = {
    hourMarks: { value: null },
    hourKind: { value: 0 },
    hourTime: { value: 0 },
  };
  material.onBeforeCompile = (shader) => {
    Object.assign(shader.uniforms, uniforms);
    shader.fragmentShader =
      `
      uniform sampler2D hourMarks;
      uniform float hourKind;
      uniform float hourTime;
    ` +
      shader.fragmentShader.replace(
        '#include <colorspace_fragment>',
        `
      #include <colorspace_fragment>
      #ifdef USE_MAP
        vec3 hourGold = vec3(1., .791, .344);
        vec3 hourPearl = vec3(1., .983, .808);
        float tick = floor(hourTime * 12.) / 12.;
        if (hourKind > .5 && hourKind < 2.5) {
          vec3 chart = texture2D(hourMarks, vMapUv).rgb;
          float age = fract(tick/8. - chart.g + 1.);
          float peak = floor(5.*max(0., 1.-min(age,1.-age)*6.5)+.4)/5.;
          vec3 tone = hourKind < 1.5 && chart.b > .57 && chart.b < .80
              ? vec3(.400,.941,.93) : hourGold;
          vec3 glint = mix(tone,hourPearl,peak);
          if (chart.b < .19) gl_FragColor.rgb += chart.r*glint*(.18+.53*peak);
          else if (chart.b < .5) gl_FragColor.rgb = mix(gl_FragColor.rgb,hourGold,.22+.56*peak);
          else gl_FragColor.rgb = mix(gl_FragColor.rgb,glint,min(1.,chart.r*(.72+.55*peak)));
        } else if (hourKind > 2.5) {
          vec2 q = floor(vMapUv * 24.) - vec2(11.5);
          float r = length(q);
          if (r >= 1.85 && r <= 5.15) {
            vec3 rim = q.x < 0. && q.y < 0. ? hourPearl : hourGold;
            float eclipse = length(q-vec2(floor(2.6*cos(.785398*tick)+.5),.6));
            if (r>4.4) gl_FragColor.rgb=mix(gl_FragColor.rgb,hourGold,.33);
            else if (eclipse>3.65) gl_FragColor.rgb=mix(gl_FragColor.rgb,rim,.77);
            else gl_FragColor.rgb=mix(gl_FragColor.rgb,vec3(.07,.103,.20),.49);
          }
        }
      #endif
    `,
      );
  };
  return (kind, mask, seconds) => {
    uniforms.hourKind.value = kind;
    uniforms.hourMarks.value = mask;
    uniforms.hourTime.value = seconds;
  };
}
