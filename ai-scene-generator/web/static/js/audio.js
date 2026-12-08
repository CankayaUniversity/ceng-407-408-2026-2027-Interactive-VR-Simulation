// Every sound is synthesised live with the Web Audio API: no sample files, nothing borrowed.
// Typewriter keys for the interface, a bristle sweep for brush actions, a felt-piano chord per stage,
// pentatonic plucks for details, and a low string drone while the scene is forming.

const STAGE_ROOTS = [220.0, 246.94, 261.63, 293.66, 329.63, 349.23, 392.0, 440.0]; // A3 .. A4, natural minor-ish
const PENTA = [0, 3, 5, 7, 10, 12, 15, 17];

class Sound {
  constructor() {
    this.ctx = null;
    this.enabled = localStorage.getItem('atolye.sound') !== 'off';
    this.drone = null;
  }

  ensure() {
    if (this.ctx) {
      if (this.ctx.state === 'suspended') this.ctx.resume();
      return this.ctx;
    }
    const AC = window.AudioContext || window.webkitAudioContext;
    if (!AC) return null;
    const ctx = (this.ctx = new AC());
    this.master = ctx.createGain();
    this.master.gain.value = this.enabled ? 0.8 : 0;
    const comp = ctx.createDynamicsCompressor();
    comp.threshold.value = -18;
    comp.ratio.value = 3;
    this.master.connect(comp).connect(ctx.destination);
    this.verb = ctx.createConvolver();
    this.verb.buffer = this.impulse(2.6, 2.2);
    this.verbGain = ctx.createGain();
    this.verbGain.gain.value = 0.32;
    this.verb.connect(this.verbGain).connect(this.master);
    this.noiseBuf = this.noise(1.5);
    return ctx;
  }

  impulse(seconds, decay) {
    const ctx = this.ctx, len = Math.floor(ctx.sampleRate * seconds);
    const buf = ctx.createBuffer(2, len, ctx.sampleRate);
    for (let c = 0; c < 2; c++) {
      const d = buf.getChannelData(c);
      for (let i = 0; i < len; i++) d[i] = (Math.random() * 2 - 1) * Math.pow(1 - i / len, decay);
    }
    return buf;
  }

  noise(seconds) {
    const ctx = this.ctx, len = Math.floor(ctx.sampleRate * seconds);
    const buf = ctx.createBuffer(1, len, ctx.sampleRate);
    const d = buf.getChannelData(0);
    for (let i = 0; i < len; i++) d[i] = Math.random() * 2 - 1;
    return buf;
  }

  setEnabled(on) {
    this.enabled = on;
    localStorage.setItem('atolye.sound', on ? 'on' : 'off');
    const ctx = this.ensure();
    if (ctx) this.master.gain.setTargetAtTime(on ? 0.8 : 0, ctx.currentTime, 0.05);
  }

  out(wet = 0.25) {
    const g = this.ctx.createGain();
    g.connect(this.master);
    if (wet > 0) {
      const s = this.ctx.createGain();
      s.gain.value = wet;
      g.connect(s).connect(this.verb);
    }
    return g;
  }

  burst({ freq = 2500, q = 1.2, type = 'bandpass', dur = 0.05, gain = 0.2, sweepTo = null, wet = 0.1, when = 0 }) {
    const ctx = this.ensure();
    if (!ctx) return;
    const t = ctx.currentTime + when;
    const src = ctx.createBufferSource();
    src.buffer = this.noiseBuf;
    const f = ctx.createBiquadFilter();
    f.type = type;
    f.frequency.setValueAtTime(freq, t);
    if (sweepTo) f.frequency.exponentialRampToValueAtTime(sweepTo, t + dur);
    f.Q.value = q;
    const g = ctx.createGain();
    g.gain.setValueAtTime(0.0001, t);
    g.gain.exponentialRampToValueAtTime(gain, t + Math.min(0.012, dur / 3));
    g.gain.exponentialRampToValueAtTime(0.0001, t + dur);
    src.connect(f).connect(g).connect(this.out(wet));
    src.start(t, Math.random() * 1.0, dur + 0.05);
  }

  tone({ freq, type = 'sine', dur = 0.5, gain = 0.15, attack = 0.005, wet = 0.3, when = 0, detune = 0 }) {
    const ctx = this.ensure();
    if (!ctx) return;
    const t = ctx.currentTime + when;
    const o = ctx.createOscillator();
    o.type = type;
    o.frequency.value = freq;
    o.detune.value = detune;
    const g = ctx.createGain();
    g.gain.setValueAtTime(0.0001, t);
    g.gain.exponentialRampToValueAtTime(gain, t + attack);
    g.gain.exponentialRampToValueAtTime(0.0001, t + dur);
    o.connect(g).connect(this.out(wet));
    o.start(t);
    o.stop(t + dur + 0.05);
  }

  // ---------------------------------------------------------------- interface
  hover() { this.burst({ freq: 3800, q: 6, dur: 0.025, gain: 0.035, wet: 0 }); }

  key() { // one typewriter key: bright click and a soft thud
    this.burst({ freq: 2600 + Math.random() * 900, q: 2.5, dur: 0.03, gain: 0.07, wet: 0.02 });
    this.tone({ freq: 110 + Math.random() * 20, type: 'sine', dur: 0.05, gain: 0.04, wet: 0 });
  }

  click() {
    this.burst({ freq: 1800, q: 1.5, dur: 0.06, gain: 0.16, wet: 0.05 });
    this.tone({ freq: 150, type: 'triangle', dur: 0.12, gain: 0.12, wet: 0.05 });
  }

  toggle(on) {
    this.click();
    this.tone({ freq: on ? 660 : 440, type: 'sine', dur: 0.18, gain: 0.05, wet: 0.2, when: 0.03 });
  }

  brush() { // bristles dragged over canvas
    this.burst({ freq: 500, sweepTo: 2600, q: 0.9, dur: 0.55, gain: 0.12, wet: 0.15 });
    this.burst({ freq: 7000, type: 'highpass', q: 0.3, dur: 0.4, gain: 0.03, wet: 0.1, when: 0.05 });
  }

  carriage() { // the big action: a carriage return and a bell
    this.burst({ freq: 900, sweepTo: 300, q: 1.1, dur: 0.35, gain: 0.14, wet: 0.08 });
    this.tone({ freq: 1567.98, type: 'sine', dur: 1.4, gain: 0.07, wet: 0.5, when: 0.28 });
    this.tone({ freq: 2349.3, type: 'sine', dur: 0.9, gain: 0.025, wet: 0.5, when: 0.28 });
  }

  // ---------------------------------------------------------------- music
  stage(i) { // a soft "felt piano" chord, a step higher for every stage
    const root = STAGE_ROOTS[Math.min(i, STAGE_ROOTS.length - 1)];
    [1, 1.189, 1.498, 2].forEach((ratio, k) => {
      this.tone({ freq: root * ratio, type: 'triangle', dur: 2.6, gain: 0.07 / (k + 1) + 0.02, attack: 0.012, wet: 0.55, when: k * 0.045 });
      this.tone({ freq: root * ratio, type: 'sine', dur: 3.2, gain: 0.04, attack: 0.02, wet: 0.6, when: k * 0.045, detune: 6 });
    });
    this.burst({ freq: 300, q: 0.6, dur: 0.12, gain: 0.05, wet: 0.2 });
  }

  pluck(i) {
    const semis = PENTA[i % PENTA.length] + 12 * Math.floor(i / PENTA.length) % 24;
    const f = 440 * Math.pow(2, semis / 12);
    this.tone({ freq: f, type: 'triangle', dur: 0.9, gain: 0.06, attack: 0.004, wet: 0.45 });
    this.tone({ freq: f * 2, type: 'sine', dur: 0.4, gain: 0.02, attack: 0.002, wet: 0.45 });
  }

  pin(i) { this.tone({ freq: 880 * Math.pow(2, PENTA[i % PENTA.length] / 12), type: 'sine', dur: 0.6, gain: 0.04, wet: 0.5 }); }

  success() {
    [0, 4, 7, 12, 16].forEach((s, k) => this.tone({ freq: 261.63 * Math.pow(2, s / 12), type: 'triangle', dur: 2.2, gain: 0.06, wet: 0.6, when: k * 0.11 }));
  }

  error() {
    this.tone({ freq: 98, type: 'sawtooth', dur: 0.9, gain: 0.05, wet: 0.4 });
    this.tone({ freq: 103.8, type: 'sawtooth', dur: 0.9, gain: 0.05, wet: 0.4 });
  }

  startDrone() {
    const ctx = this.ensure();
    if (!ctx || this.drone) return;
    const g = ctx.createGain();
    g.gain.value = 0.0001;
    const lp = ctx.createBiquadFilter();
    lp.type = 'lowpass';
    lp.frequency.value = 380;
    lp.Q.value = 3;
    const lfo = ctx.createOscillator();
    lfo.frequency.value = 0.07;
    const lfoGain = ctx.createGain();
    lfoGain.gain.value = 160;
    lfo.connect(lfoGain).connect(lp.frequency);
    const oscs = [55, 55.4, 82.4, 110.3].map((f, i) => {
      const o = ctx.createOscillator();
      o.type = i < 2 ? 'sawtooth' : 'triangle';
      o.frequency.value = f;
      o.connect(lp);
      o.start();
      return o;
    });
    lfo.start();
    const wet = ctx.createGain();
    wet.gain.value = 0.5;
    lp.connect(g);
    g.connect(this.master);
    g.connect(wet).connect(this.verb);
    g.gain.exponentialRampToValueAtTime(0.05, ctx.currentTime + 3);
    this.drone = { g, oscs, lfo };
  }

  stopDrone() {
    if (!this.drone || !this.ctx) return;
    const { g, oscs, lfo } = this.drone;
    const t = this.ctx.currentTime;
    g.gain.cancelScheduledValues(t);
    g.gain.setValueAtTime(Math.max(0.0001, g.gain.value), t);
    g.gain.exponentialRampToValueAtTime(0.0001, t + 2.5);
    oscs.forEach((o) => o.stop(t + 2.6));
    lfo.stop(t + 2.6);
    this.drone = null;
  }
}

export const sound = new Sound();
