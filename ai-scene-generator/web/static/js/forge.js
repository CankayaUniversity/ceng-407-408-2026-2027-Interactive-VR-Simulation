// The Forge: loads a Workplace Studio project (GLB + project.json) and builds it in front of the viewer in
// seven layers (form, colour, material, light, detail, atmosphere, camera), the same layers the scene
// pipeline works in. Every effect is a shader patch on the scene's own materials, so it works for any GLB.
import * as THREE from 'three';
import { GLTFLoader } from 'three/addons/loaders/GLTFLoader.js';
import { OrbitControls } from 'three/addons/controls/OrbitControls.js';
import { RoomEnvironment } from 'three/addons/environments/RoomEnvironment.js';
import { PaintPass } from './paint.js';

export const STAGES = [
  { key: 'form', num: 'I', name: 'BİÇİM', dur: 4.2 },
  { key: 'colour', num: 'II', name: 'RENK', dur: 3.2 },
  { key: 'material', num: 'III', name: 'MALZEME', dur: 3.6 },
  { key: 'light', num: 'IV', name: 'IŞIK', dur: 3.6 },
  { key: 'detail', num: 'V', name: 'AYRINTI', dur: 3.8 },
  { key: 'atmosphere', num: 'VI', name: 'ATMOSFER', dur: 3.6 },
  { key: 'camera', num: 'VII', name: 'KAMERA', dur: 4.2 },
];

const CLAY = new THREE.Color('#c9bfae');
const EDGE = new THREE.Color('#ff7a2e');
const STRUCTURE = /(room|floor|wall|ceil|zemin|duvar|tavan|baseboard|skirting|plinth)/i;

const NOISE = /* glsl */`
float fh(vec3 p){ p = fract(p * 0.3183099 + 0.1); p *= 17.0; return fract(p.x * p.y * p.z * (p.x + p.y + p.z)); }
float fvn(vec3 x){ vec3 i = floor(x); vec3 f = fract(x); f = f * f * (3.0 - 2.0 * f);
  return mix(mix(mix(fh(i), fh(i + vec3(1,0,0)), f.x), mix(fh(i + vec3(0,1,0)), fh(i + vec3(1,1,0)), f.x), f.y),
             mix(mix(fh(i + vec3(0,0,1)), fh(i + vec3(1,0,1)), f.x), mix(fh(i + vec3(0,1,1)), fh(i + vec3(1,1,1)), f.x), f.y), f.z); }
float ffbm(vec3 p){ return 0.58 * fvn(p) + 0.3 * fvn(p * 2.03) + 0.12 * fvn(p * 4.1); }
`;

const ease = (t) => (t < 0.5 ? 4 * t * t * t : 1 - Math.pow(-2 * t + 2, 3) / 2);
const clamp01 = (t) => Math.min(1, Math.max(0, t));
const lerp = (a, b, t) => a + (b - a) * t;

function patchMaterial(mat, u) {
  mat.onBeforeCompile = (sh) => {
    Object.assign(sh.uniforms, u);
    sh.vertexShader = sh.vertexShader
      .replace('#include <common>', '#include <common>\nvarying vec3 vWPos;')
      .replace('#include <project_vertex>', '#include <project_vertex>\nvWPos = (modelMatrix * vec4(transformed, 1.0)).xyz;');
    sh.fragmentShader = sh.fragmentShader
      .replace('#include <common>', `#include <common>
varying vec3 vWPos;
uniform float uCut; uniform float uAppear; uniform float uMat; uniform float uEmit; uniform float uClay;
uniform vec3 uFlat; uniform vec3 uClayCol; uniform vec3 uEdge;
${NOISE}`)
      .replace('#include <clipping_planes_fragment>', `#include <clipping_planes_fragment>
float fN = ffbm(vWPos * 4.0);
float fCutY = uCut + (fN - 0.5) * 0.16;
if (vWPos.y > fCutY) discard;
float fA = ffbm(vWPos * 11.0 + 3.1);
if (uAppear < 0.999 && fA > uAppear * 1.1 - 0.05) discard;
float fAppearEdge = (uAppear < 0.999) ? clamp(1.0 - (uAppear * 1.1 - 0.05 - fA) * 18.0, 0.0, 1.0) : 0.0;
float fCutEdge = 1.0 - smoothstep(0.0, 0.05, fCutY - vWPos.y);`)
      .replace('#include <color_fragment>', `#include <color_fragment>
float fM = ffbm(vWPos * 2.6 + 7.0);
float fThr = uMat * 1.12 - 0.06;
float fMask = smoothstep(fM - 0.03, fM + 0.03, fThr);
vec3 fFlatCol = mix(uFlat, uClayCol, uClay);
diffuseColor.rgb = mix(fFlatCol, diffuseColor.rgb, fMask);
float fMatEdge = (uMat > 0.001 && uMat < 0.999) ? clamp(1.0 - abs(fM - fThr) * 22.0, 0.0, 1.0) : 0.0;`)
      .replace('#include <emissivemap_fragment>', `#include <emissivemap_fragment>
totalEmissiveRadiance *= uEmit;
totalEmissiveRadiance += uEdge * (fCutEdge * 2.6 + fMatEdge * 1.4 + fAppearEdge * 2.2);`);
  };
  mat.customProgramCacheKey = () => 'forge-v1';
  mat.needsUpdate = true;
}

function averageColour(mesh, mat) {
  const c = mat.color ? mat.color.clone() : new THREE.Color(1, 1, 1);
  const img = mat.map && mat.map.image;
  if (img && (img.width || img.naturalWidth)) {
    try {
      const cv = document.createElement('canvas');
      cv.width = cv.height = 8;
      const ctx = cv.getContext('2d');
      ctx.drawImage(img, 0, 0, 8, 8);
      const d = ctx.getImageData(0, 0, 8, 8).data;
      let r = 0, g = 0, b = 0;
      for (let i = 0; i < d.length; i += 4) { r += d[i]; g += d[i + 1]; b += d[i + 2]; }
      const n = d.length / 4;
      const t = new THREE.Color().setRGB(r / n / 255, g / n / 255, b / n / 255, THREE.SRGBColorSpace);
      c.multiply(t);
    } catch { /* tainted or unreadable: keep the factor colour */ }
  }
  const col = mesh.geometry.getAttribute('color');
  if (col) {
    let r = 0, g = 0, b = 0;
    const step = Math.max(1, Math.floor(col.count / 400));
    let n = 0;
    for (let i = 0; i < col.count; i += step) { r += col.getX(i); g += col.getY(i); b += col.getZ(i); n++; }
    c.multiply(new THREE.Color(r / n, g / n, b / n));
  }
  return c;
}

function makeDustTexture() {
  const cv = document.createElement('canvas');
  cv.width = cv.height = 64;
  const ctx = cv.getContext('2d');
  const g = ctx.createRadialGradient(32, 32, 0, 32, 32, 32);
  g.addColorStop(0, 'rgba(255,240,210,1)');
  g.addColorStop(0.4, 'rgba(255,220,170,0.35)');
  g.addColorStop(1, 'rgba(255,220,170,0)');
  ctx.fillStyle = g;
  ctx.fillRect(0, 0, 64, 64);
  return new THREE.CanvasTexture(cv);
}

export class Forge {
  constructor(canvas, pinsEl, hooks = {}) {
    this.canvas = canvas;
    this.pinsEl = pinsEl;
    this.hooks = hooks;
    this.speed = 1;
    this.renderer = new THREE.WebGLRenderer({ canvas, antialias: true, powerPreference: 'high-performance' });
    this.renderer.setPixelRatio(Math.min(window.devicePixelRatio, 1.5));
    this.renderer.outputColorSpace = THREE.SRGBColorSpace;
    this.renderer.toneMapping = THREE.ACESFilmicToneMapping;
    this.renderer.toneMappingExposure = 0.9;
    this.renderer.shadowMap.enabled = true;
    this.renderer.shadowMap.type = THREE.PCFSoftShadowMap;

    this.scene = new THREE.Scene();
    this.ink = new THREE.Color('#0e1316');
    this.scene.background = this.ink.clone();
    this.scene.fog = new THREE.FogExp2(new THREE.Color('#2a3a3c'), 0);
    this.camera = new THREE.PerspectiveCamera(60, 1, 0.03, 400);
    this.controls = new OrbitControls(this.camera, canvas);
    this.controls.enableDamping = true;
    this.controls.enabled = false;

    const pmrem = new THREE.PMREMGenerator(this.renderer);
    this.envTex = pmrem.fromScene(new RoomEnvironment(), 0.04).texture;
    this.scene.environment = this.envTex;
    this.scene.environmentIntensity = 0;

    this.hemi = new THREE.HemisphereLight('#dfe6e2', '#3b2f27', 1.15);
    this.key = new THREE.DirectionalLight('#ffe0b5', 0);
    this.key.castShadow = true;
    this.key.shadow.mapSize.set(2048, 2048);
    this.key.shadow.bias = -0.0004;
    this.key.shadow.normalBias = 0.02;
    this.fill = new THREE.DirectionalLight('#9cc3d0', 0);
    this.scene.add(this.hemi, this.key, this.key.target, this.fill);

    this.G = { uCut: { value: -100 }, uEmit: { value: 0 }, uEdge: { value: EDGE.clone() }, uClayCol: { value: CLAY.clone() } };
    this.paint = new PaintPass(this.renderer);
    this.clock = new THREE.Clock();
    this.timeline = null;
    this.flight = null;
    this.pins = [];
    this.root = null;
    this.raycaster = new THREE.Raycaster();
    this.onResize();
    window.addEventListener('resize', () => this.onResize());
    this.renderer.setAnimationLoop(() => this.frame());
  }

  onResize() {
    const r = this.canvas.parentElement.getBoundingClientRect();
    const w = Math.max(2, Math.floor(r.width)), h = Math.max(2, Math.floor(r.height));
    this.renderer.setSize(w, h, false);
    this.camera.aspect = w / h;
    this.camera.updateProjectionMatrix();
    this.paint.setSize(w, h, this.renderer.getPixelRatio());
  }

  setPalette(hexes) {
    if (!hexes || hexes.length < 2) return;
    this.palette = hexes.map((h) => new THREE.Color(h));
  }

  clear() {
    this.timeline = null;
    this.flight = null;
    this.controls.enabled = false;
    this.pinsEl.innerHTML = '';
    this.pins = [];
    for (const obj of [this.root, this.sky, this.dust]) {
      if (!obj) continue;
      this.scene.remove(obj);
      obj.traverse((o) => {
        if (o.geometry) o.geometry.dispose();
        const mats = o.material ? (Array.isArray(o.material) ? o.material : [o.material]) : [];
        mats.forEach((m) => { for (const k in m) if (m[k] && m[k].isTexture) m[k].dispose(); m.dispose(); });
      });
    }
    this.root = this.sky = this.dust = null;
  }

  async load(modelUrl, project, onProgress) {
    this.clear();
    this.project = project;
    const gltf = await new GLTFLoader().loadAsync(modelUrl, (e) => onProgress && e.total && onProgress(e.loaded / e.total));
    this.root = gltf.scene;
    const t = project.editor && project.editor.modelTransform;
    if (t) {
      this.root.position.fromArray(t.position);
      this.root.rotation.set(...t.rotation.map((d) => THREE.MathUtils.degToRad(d)));
      this.root.scale.fromArray(t.scale);
    }
    this.scene.add(this.root);
    this.root.updateMatrixWorld(true);

    this.bbox = new THREE.Box3().setFromObject(this.root);
    this.size = this.bbox.getSize(new THREE.Vector3());
    this.centre = this.bbox.getCenter(new THREE.Vector3());
    const diag = this.size.length();

    let unitRoot = this.root;
    while (unitRoot.children.length === 1 && !unitRoot.children[0].isMesh) unitRoot = unitRoot.children[0];
    this.units = unitRoot.children.map((node) => {
      const box = new THREE.Box3().setFromObject(node);
      const d = box.isEmpty() ? 0 : box.getSize(new THREE.Vector3()).length();
      const meshes = [];
      node.traverse((o) => { if (o.isMesh) meshes.push(o); });
      return { node, box, d, meshes, name: node.name || '', delay: Math.random() };
    }).filter((u) => u.meshes.length);

    for (const u of this.units) {
      u.structure = STRUCTURE.test(u.name) || u.d > 0.62 * diag;
    }
    const movable = this.units.filter((u) => !u.structure).sort((a, b) => a.d - b.d);
    const smallLimit = 0.13 * diag;
    movable.forEach((u, i) => { u.detail = u.d < smallLimit || (movable.length >= 6 && i < Math.floor(movable.length * 0.25)); });
    if (movable.length && movable.every((u) => u.detail)) movable[movable.length - 1].detail = false;
    // structure first, then large objects, then the rest, ordered by height so form rises from the floor
    this.units.forEach((u) => { u.order = u.structure ? 0 : u.detail ? 2 : 1; });
    // the room shell (walls, floor, ceiling) bounds the camera and the dust; backdrops outside windows do not
    this.roomBox = new THREE.Box3();
    this.units.filter((u) => u.structure).forEach((u) => this.roomBox.union(u.box));
    if (this.roomBox.isEmpty()) this.roomBox.copy(this.bbox);
    const details = this.units.filter((u) => u.detail).sort((a, b) => a.box.min.y - b.box.min.y || b.d - a.d);
    details.forEach((u, i) => { u.delay = details.length > 1 ? i / (details.length - 1) : 0; });

    for (const u of this.units) {
      u.uniforms = [];
      for (const mesh of u.meshes) {
        mesh.castShadow = !u.structure || u.d < diag * 0.9;
        mesh.receiveShadow = true;
        const mats = Array.isArray(mesh.material) ? mesh.material : [mesh.material];
        const cloned = mats.map((m) => {
          const mat = m.clone();
          const uni = {
            uCut: this.G.uCut, uEmit: this.G.uEmit, uEdge: this.G.uEdge, uClayCol: this.G.uClayCol,
            uAppear: { value: u.detail ? 0 : 1 }, uMat: { value: 0 }, uClay: { value: 1 },
            uFlat: { value: averageColour(mesh, m) },
          };
          patchMaterial(mat, uni);
          u.uniforms.push(uni);
          return mat;
        });
        mesh.material = Array.isArray(mesh.material) ? cloned : cloned[0];
      }
    }

    this.floorY = this.bbox.min.y;
    this.topY = this.bbox.max.y;
    this.G.uCut.value = this.floorY - 0.3;
    this.G.uEmit.value = 0;
    this.scene.environmentIntensity = 0;
    this.scene.fog.density = 0;
    this.scene.background = this.ink.clone();
    this.hemi.intensity = 1.15;
    this.key.intensity = 0;
    this.fill.intensity = 0;
    this.renderer.toneMappingExposure = 0.88;

    const rs = this.roomBox.getSize(new THREE.Vector3());
    const r = Math.max(rs.x, rs.z) * 0.75 + 0.5;
    this.key.shadow.camera.left = this.key.shadow.camera.bottom = -r;
    this.key.shadow.camera.right = this.key.shadow.camera.top = r;
    this.key.shadow.camera.near = 0.1;
    this.key.shadow.camera.far = r * 6;
    this.key.shadow.camera.updateProjectionMatrix();
    this.key.target.position.copy(this.centre);
    this.fill.position.copy(this.centre).add(new THREE.Vector3(-r, r * 0.8, -r));

    this.buildSky();
    this.buildDust();
    this.setupCameraPath();
    this.buildPins();
  }

  setupCameraPath() {
    const ov = this.project.overview || {};
    const pos = new THREE.Vector3().fromArray(ov.position || [this.centre.x + 3, this.centre.y + 1.5, this.centre.z + 3]);
    const target = new THREE.Vector3().fromArray(ov.target || this.centre.toArray());
    this.finalPose = { pos, target, fov: ov.fovDegrees || 60 };
    const inner = this.roomBox.clone().expandByScalar(-0.35);
    this.innerBox = inner.isEmpty() ? null : inner;
    const back = pos.clone().sub(target).multiplyScalar(0.15);
    const roomH = this.roomBox.max.y - this.roomBox.min.y;
    const start = pos.clone().add(back).add(new THREE.Vector3(0, roomH * 0.18, 0));
    if (this.innerBox && this.roomBox.containsPoint(pos)) this.innerBox.clampPoint(start, start);
    else this.innerBox = null; // the overview is outside the shell (an open scene): do not fence the camera
    this.orbit = { start, target: target.clone().lerp(this.centre, 0.25), fov: Math.min(80, (ov.fovDegrees || 60) + 10) };
    this.camera.position.copy(start);
    this.camera.fov = this.orbit.fov;
    this.camera.updateProjectionMatrix();
    this.camera.lookAt(this.orbit.target);
    this.controls.target.copy(this.orbit.target);
  }

  buildSky() {
    const pal = this.palette || [new THREE.Color('#2f6f73'), new THREE.Color('#e2a53c'), new THREE.Color('#5a3d6b')];
    const mat = new THREE.ShaderMaterial({
      side: THREE.BackSide, depthWrite: false, transparent: true, fog: false,
      uniforms: { uTop: { value: pal[0].clone() }, uMid: { value: (pal[1] || pal[0]).clone() }, uLow: { value: (pal[2] || pal[0]).clone() },
        uOpacity: { value: 0 }, uTime: { value: 0 } },
      vertexShader: 'varying vec3 vDir; void main(){ vDir = normalize(position); gl_Position = projectionMatrix * modelViewMatrix * vec4(position,1.0); }',
      fragmentShader: `varying vec3 vDir; uniform vec3 uTop; uniform vec3 uMid; uniform vec3 uLow; uniform float uOpacity; uniform float uTime;
        ${NOISE}
        void main(){
          float h = vDir.y * 0.5 + 0.5;
          float swirl = ffbm(vec3(vDir.xz * 3.0 + vec2(uTime * 0.02, 0.0), h * 4.0));
          float stroke = ffbm(vec3(atan(vDir.z, vDir.x) * 6.0, h * 22.0 + swirl * 3.0, 1.0));
          vec3 c = mix(uLow, uMid, smoothstep(0.25, 0.55, h + (swirl - 0.5) * 0.25));
          c = mix(c, uTop, smoothstep(0.55, 0.95, h + (stroke - 0.5) * 0.2));
          c *= 0.85 + stroke * 0.3;
          gl_FragColor = vec4(c * 0.8, uOpacity);
        }`,
    });
    this.sky = new THREE.Mesh(new THREE.SphereGeometry(120, 48, 24), mat);
    this.sky.renderOrder = -10;
    this.scene.add(this.sky);
  }

  buildDust() {
    const n = 700, pos = new Float32Array(n * 3);
    const b = this.roomBox;
    for (let i = 0; i < n; i++) {
      pos[i * 3] = lerp(b.min.x, b.max.x, Math.random());
      pos[i * 3 + 1] = lerp(b.min.y + 0.1, b.max.y, Math.random());
      pos[i * 3 + 2] = lerp(b.min.z, b.max.z, Math.random());
    }
    const geo = new THREE.BufferGeometry();
    geo.setAttribute('position', new THREE.BufferAttribute(pos, 3));
    const mat = new THREE.PointsMaterial({ size: 0.011, map: makeDustTexture(), transparent: true, opacity: 0,
      depthWrite: false, blending: THREE.AdditiveBlending, sizeAttenuation: true, fog: false });
    this.dust = new THREE.Points(geo, mat);
    this.scene.add(this.dust);
  }

  buildPins() {
    const hs = (this.project.editor && this.project.editor.hotspots) || [];
    this.pins = hs.map((h, i) => {
      const el = document.createElement('button');
      el.className = 'pin';
      el.innerHTML = `<span class="pin-dot">${i + 1}</span><span class="pin-label">${escapeHtml(h.title)}</span>`;
      el.addEventListener('click', () => this.hooks.onPin && this.hooks.onPin(h, i));
      el.addEventListener('mouseenter', () => this.hooks.onHover && this.hooks.onHover());
      this.pinsEl.appendChild(el);
      return { h, el, p: new THREE.Vector3().fromArray(h.position), shown: false, occluded: false };
    });
  }

  // ---------------------------------------------------------------- timeline
  play(onStage, onDone) {
    this.controls.enabled = false;
    this.setupCameraPath();
    this.timeline = { i: -1, t: 0, onStage, onDone, orbitT: 0 };
    this.next();
  }

  next() {
    const tl = this.timeline;
    if (!tl) return;
    if (tl.i >= 0) this.applyStage(STAGES[tl.i].key, 1);
    tl.i += 1;
    tl.t = 0;
    if (tl.i >= STAGES.length) {
      this.timeline = null;
      this.finish();
      tl.onDone && tl.onDone();
      return;
    }
    if (STAGES[tl.i].key === 'camera') {
      this.flyTo(this.finalPose, STAGES[tl.i].dur * 0.8 / this.speed);
    }
    tl.onStage && tl.onStage(tl.i, STAGES[tl.i]);
  }

  skip() {
    if (!this.timeline) return;
    const tl = this.timeline;
    for (let i = Math.max(0, tl.i); i < STAGES.length; i++) this.applyStage(STAGES[i].key, 1);
    tl.i = STAGES.length - 1;
    this.flight = null;
    this.next();
  }

  finish() {
    this.camera.position.copy(this.finalPose.pos);
    this.camera.fov = this.finalPose.fov;
    this.camera.updateProjectionMatrix();
    this.controls.target.copy(this.finalPose.target);
    this.camera.lookAt(this.finalPose.target);
    this.controls.enabled = true;
    this.pins.forEach((p, i) => setTimeout(() => {
      p.shown = true;
      p.el.classList.add('in');
      this.hooks.onPinShown && this.hooks.onPinShown(i);
    }, 180 * i / Math.max(0.5, this.speed)));
  }

  applyStage(key, t) {
    const e = ease(clamp01(t));
    switch (key) {
      case 'form':
        this.G.uCut.value = lerp(this.floorY - 0.3, this.topY + 0.4, e);
        break;
      case 'colour':
        this.eachUniform((u, unit) => { u.uClay.value = 1 - ease(clamp01((t * 1.6) - unit.delay * 0.6)); });
        break;
      case 'material':
        this.eachUniform((u, unit) => { u.uMat.value = ease(clamp01((t * 1.5) - unit.delay * 0.5)); });
        break;
      case 'light': {
        this.key.intensity = 2.5 * e;
        this.fill.intensity = 0.5 * e;
        this.scene.environmentIntensity = 0.55 * e;
        this.hemi.intensity = lerp(1.15, 0.4, e);
        this.renderer.toneMappingExposure = lerp(0.88, 1.0, e);
        const rs = this.roomBox.getSize(new THREE.Vector3());
        const r = Math.max(rs.x, rs.z) * 1.6;
        const ang = lerp(-0.4, 0.75, e);
        this.key.position.set(this.centre.x + Math.cos(ang) * r, this.centre.y + lerp(0.3, 1.6, e) * r, this.centre.z + Math.sin(ang) * r);
        break;
      }
      case 'detail':
        for (const unit of this.units) {
          if (!unit.detail) continue;
          const local = clamp01((t * 1.35) - unit.delay * 0.35);
          for (const u of unit.uniforms) u.uAppear.value = local;
          if (local > 0.05 && !unit.chimed) { unit.chimed = true; this.hooks.onDetail && this.hooks.onDetail(unit); }
        }
        break;
      case 'atmosphere':
        this.G.uEmit.value = e;
        this.sky.material.uniforms.uOpacity.value = e;
        this.scene.fog.density = 0.018 * e;
        this.dust.material.opacity = 0.45 * e;
        this.scene.background.copy(this.ink).lerp(new THREE.Color('#1c2a2c'), e);
        break;
      case 'camera':
        break;
    }
  }

  eachUniform(fn) {
    for (const unit of this.units) for (const u of unit.uniforms) fn(u, unit);
  }

  // ---------------------------------------------------------------- camera
  flyTo(pose, seconds = 1.6) {
    const from = { pos: this.camera.position.clone(), target: this.controls.target.clone(), fov: this.camera.fov };
    const dir = new THREE.Vector3();
    this.camera.getWorldDirection(dir);
    from.target = this.camera.position.clone().add(dir.multiplyScalar(from.pos.distanceTo(pose.target)));
    this.flight = { from, to: pose, t: 0, dur: Math.max(0.2, seconds) };
    this.controls.enabled = false;
  }

  flyToZone(zone) {
    if (!zone || !zone.camera) return;
    const c = zone.camera;
    this.flyTo({ pos: new THREE.Vector3().fromArray(c.position), target: new THREE.Vector3().fromArray(c.target), fov: c.fovDegrees || 60 }, 1.7);
  }

  flyHome() { if (this.finalPose) this.flyTo(this.finalPose, 1.5); }

  // ---------------------------------------------------------------- frame
  frame() {
    const dt = Math.min(0.05, this.clock.getDelta());
    const time = this.clock.elapsedTime;
    if (this.sky) this.sky.material.uniforms.uTime.value = time;

    const tl = this.timeline;
    if (tl && tl.i >= 0 && tl.i < STAGES.length) {
      const st = STAGES[tl.i];
      tl.t += (dt * this.speed) / st.dur;
      this.applyStage(st.key, Math.min(1, tl.t));
      if (st.key !== 'camera') {
        tl.orbitT += dt * this.speed;
        const o = this.orbit;
        const rel = o.start.clone().sub(o.target);
        const ang = Math.sin(tl.orbitT * 0.16) * 0.22;
        rel.applyAxisAngle(new THREE.Vector3(0, 1, 0), ang);
        this.camera.position.copy(o.target).add(rel.multiplyScalar(1 - 0.04 * Math.sin(tl.orbitT * 0.3)));
        if (this.innerBox) this.innerBox.clampPoint(this.camera.position, this.camera.position);
        this.camera.lookAt(o.target);
      }
      if (tl.t >= 1) this.next();
    }

    if (this.flight) {
      const f = this.flight;
      f.t += dt / f.dur;
      const e = ease(clamp01(f.t));
      this.camera.position.lerpVectors(f.from.pos, f.to.pos, e);
      const tg = new THREE.Vector3().lerpVectors(f.from.target, f.to.target, e);
      this.camera.fov = lerp(f.from.fov, f.to.fov, e);
      this.camera.updateProjectionMatrix();
      this.camera.lookAt(tg);
      this.controls.target.copy(tg);
      if (f.t >= 1) {
        this.flight = null;
        if (!this.timeline) this.controls.enabled = true;
      }
    } else if (this.controls.enabled) {
      this.controls.update();
    }

    if (this.dust && this.dust.material.opacity > 0) {
      const p = this.dust.geometry.attributes.position;
      for (let i = 0; i < p.count; i++) {
        let y = p.getY(i) + dt * 0.025 * (0.4 + (i % 7) / 7);
        if (y > this.roomBox.max.y) y = this.roomBox.min.y + 0.1;
        p.setY(i, y);
        p.setX(i, p.getX(i) + Math.sin(time * 0.3 + i) * dt * 0.01);
      }
      p.needsUpdate = true;
    }

    this.updatePins();
    this.paint.render(this.scene, this.camera, time);
  }

  updatePins() {
    if (!this.pins.length) return;
    const w = this.canvas.clientWidth, h = this.canvas.clientHeight;
    const v = new THREE.Vector3();
    this._occlusionTick = ((this._occlusionTick || 0) + 1) % 12;
    for (const pin of this.pins) {
      v.copy(pin.p).project(this.camera);
      const behind = v.z > 1;
      pin.el.style.transform = `translate(${((v.x + 1) / 2) * w}px, ${((1 - v.y) / 2) * h}px)`;
      pin.el.classList.toggle('hidden', behind || !pin.shown);
      if (this._occlusionTick === 0 && pin.shown && !behind && this.root) {
        const dir = pin.p.clone().sub(this.camera.position);
        const dist = dir.length();
        this.raycaster.set(this.camera.position, dir.normalize());
        this.raycaster.far = dist - 0.08;
        pin.occluded = this.raycaster.intersectObject(this.root, true).length > 0;
        pin.el.classList.toggle('occluded', pin.occluded);
      }
    }
  }
}

export function escapeHtml(s) {
  return String(s ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
}
