// PaintPass: renders the scene into a texture and repaints it as an oil sketch.
// A 4-sector Kuwahara filter flattens areas into brush-like patches, a Sobel pass adds ink contours,
// and a light split-tone grade plus canvas weave give it the post-impressionist look.
import * as THREE from 'three';

const FRAG = /* glsl */`
uniform sampler2D tScene;
uniform vec2 uRes;
uniform float uStrength;
uniform float uTime;
uniform float uInk;
varying vec2 vUv;

float h12(vec2 p){ return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453); }

void sector(vec2 uv, vec2 start, vec2 px, inout vec3 bestMean, inout float bestVar) {
  vec3 m = vec3(0.0); vec3 s = vec3(0.0);
  for (int j = 0; j <= 3; j++) {
    for (int i = 0; i <= 3; i++) {
      vec3 c = texture2D(tScene, uv + (start + vec2(float(i), float(j))) * px).rgb;
      m += c; s += c * c;
    }
  }
  m /= 16.0;
  s = abs(s / 16.0 - m * m);
  float v = s.r + s.g + s.b;
  if (v < bestVar) { bestVar = v; bestMean = m; }
}

float luma(vec3 c){ return dot(c, vec3(0.299, 0.587, 0.114)); }
vec3 tmap(vec3 c){
#ifdef TONE_MAPPING
  return toneMapping(c);
#else
  return c;
#endif
}
vec3 S(vec2 uv){ return tmap(texture2D(tScene, uv).rgb); }

void main() {
  vec2 px = 1.0 / uRes;
  // a slow wobble in the sampling grid keeps strokes from looking like pixels
  vec2 wob = vec2(h12(floor(vUv * uRes / 3.0)), h12(floor(vUv * uRes / 3.0) + 7.0)) - 0.5;
  vec2 uv = vUv + wob * px * 1.2 * uStrength;
  vec3 base = S(vUv);

  vec3 best = texture2D(tScene, vUv).rgb; float bestVar = 1e9;
  vec2 spx = px * mix(1.0, 1.6, uStrength);
  sector(uv, vec2(-3.0, -3.0), spx, best, bestVar);
  sector(uv, vec2( 0.0, -3.0), spx, best, bestVar);
  sector(uv, vec2(-3.0,  0.0), spx, best, bestVar);
  sector(uv, vec2( 0.0,  0.0), spx, best, bestVar);
  vec3 col = mix(base, tmap(best), uStrength);

  // ink contours (Sobel on luminance)
  float tl = luma(S(vUv + px * vec2(-1.0, 1.0)));
  float t  = luma(S(vUv + px * vec2( 0.0, 1.0)));
  float tr = luma(S(vUv + px * vec2( 1.0, 1.0)));
  float l  = luma(S(vUv + px * vec2(-1.0, 0.0)));
  float r  = luma(S(vUv + px * vec2( 1.0, 0.0)));
  float bl = luma(S(vUv + px * vec2(-1.0,-1.0)));
  float b  = luma(S(vUv + px * vec2( 0.0,-1.0)));
  float br = luma(S(vUv + px * vec2( 1.0,-1.0)));
  float gx = -tl - 2.0 * l - bl + tr + 2.0 * r + br;
  float gy = -tl - 2.0 * t - tr + bl + 2.0 * b + br;
  float edge = smoothstep(0.12, 0.5, sqrt(gx * gx + gy * gy));
  col = mix(col, col * vec3(0.18, 0.14, 0.13), edge * uInk * uStrength);

  // split-tone grade: teal shadows, ochre highlights
  float L = luma(col);
  vec3 shadowTint = vec3(0.10, 0.22, 0.24);
  vec3 lightTint = vec3(1.0, 0.86, 0.62);
  col = mix(col, col * 0.6 + shadowTint * 0.4, (1.0 - smoothstep(0.0, 0.45, L)) * 0.35 * uStrength);
  col = mix(col, col * lightTint * 1.08, smoothstep(0.55, 1.0, L) * 0.3 * uStrength);
  col = mix(vec3(L), col, 1.0 + 0.18 * uStrength);

  // canvas weave and grain
  vec2 fc = vUv * uRes;
  float weave = (sin(fc.x * 1.9) * sin(fc.y * 1.9)) * 0.5 + 0.5;
  float grain = h12(fc + fract(uTime) * 61.0) - 0.5;
  col *= 1.0 + ((weave - 0.5) * 0.05 + grain * 0.045) * uStrength;

  // vignette
  vec2 q = vUv - 0.5;
  col *= 1.0 - dot(q, q) * 0.9;
  gl_FragColor = vec4(clamp(col, 0.0, 1.0), 1.0);
  #include <colorspace_fragment>
}`;

export class PaintPass {
  constructor(renderer) {
    this.renderer = renderer;
    this.strength = 1;
    this.target = new THREE.WebGLRenderTarget(2, 2, { samples: 4, type: THREE.HalfFloatType });
    this.material = new THREE.ShaderMaterial({
      uniforms: { tScene: { value: this.target.texture }, uRes: { value: new THREE.Vector2(2, 2) },
        uStrength: { value: 1 }, uTime: { value: 0 }, uInk: { value: 0.75 } },
      vertexShader: 'varying vec2 vUv; void main(){ vUv = uv; gl_Position = vec4(position.xy, 0.0, 1.0); }',
      fragmentShader: FRAG,
      depthTest: false, depthWrite: false,
    });
    this.quad = new THREE.Mesh(new THREE.PlaneGeometry(2, 2), this.material);
    this.quad.frustumCulled = false;
    this.quadScene = new THREE.Scene();
    this.quadScene.add(this.quad);
    this.quadCam = new THREE.OrthographicCamera(-1, 1, 1, -1, 0, 1);
  }

  setSize(w, h, ratio) {
    this.target.setSize(Math.floor(w * ratio), Math.floor(h * ratio));
    this.material.uniforms.uRes.value.set(Math.floor(w * ratio), Math.floor(h * ratio));
  }

  render(scene, camera, time) {
    const r = this.renderer;
    this.material.uniforms.uTime.value = time;
    const k = this.material.uniforms.uStrength;
    k.value += (this.strength - k.value) * 0.08;
    // three.js tone-maps only on screen: the scene goes to a linear HDR target, and the quad tone-maps
    // each sample itself and converts to the output colour space at the end
    r.setRenderTarget(this.target);
    r.render(scene, camera);
    r.setRenderTarget(null);
    r.render(this.quadScene, this.quadCam);
  }
}
