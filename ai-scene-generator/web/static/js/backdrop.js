// The backdrop: thousands of short brush strokes laid along a swirling flow field, in the manner of
// post-impressionist skies. Re-painted with the photo's own palette once the director has read it.

const BASE = ['#14282b', '#1d3b3f', '#2f6f73', '#5a3d6b', '#3b2a3f', '#c8502a', '#e2a53c', '#0e1316'];

function hexToRgb(h) {
  const n = parseInt(h.slice(1), 16);
  return [(n >> 16) & 255, (n >> 8) & 255, n & 255];
}

function mixRgb(a, b, t) { return a.map((v, i) => Math.round(v + (b[i] - v) * t)); }

// a few slow vortices over a rolling base current, like wind in a painted night sky
const VORTICES = [
  { x: 0.78, y: 0.2, r: 0.2, s: 1 },
  { x: 0.18, y: 0.72, r: 0.16, s: -1 },
  { x: 0.5, y: 0.45, r: 0.26, s: 1 },
  { x: 0.95, y: 0.85, r: 0.14, s: -1 },
];

function flow(x, y, seed, w, h) {
  const s = 0.0022;
  const base = Math.sin(y * s * 1.7 + seed) * 0.9 + Math.cos(x * s * 1.1 - seed * 0.6) * 0.7;
  let vx = Math.cos(base), vy = Math.sin(base) * 0.6;
  const scale = Math.min(w, h);
  for (const v of VORTICES) {
    const dx = (x - v.x * w) / scale, dy = (y - v.y * h) / scale;
    const d = Math.hypot(dx, dy) + 1e-4;
    const k = Math.exp(-((d / v.r) ** 2)) * 3.2;
    vx += (-dy / d) * k * v.s;
    vy += (dx / d) * k * v.s;
  }
  return Math.atan2(vy, vx);
}

export class Backdrop {
  constructor(canvas) {
    this.canvas = canvas;
    this.palette = BASE.slice();
    this.seed = Math.random() * 10;
    this.paint();
    let pending = 0;
    window.addEventListener('resize', () => {
      clearTimeout(pending);
      pending = setTimeout(() => this.paint(), 250);
    });
    window.addEventListener('pointermove', (e) => {
      const dx = (e.clientX / innerWidth - 0.5) * -14, dy = (e.clientY / innerHeight - 0.5) * -10;
      this.canvas.style.transform = `translate(${dx}px, ${dy}px) scale(1.04)`;
    });
  }

  setPalette(hexes) {
    if (!hexes || hexes.length < 3) return;
    const dark = '#0e1316';
    // keep the atelier dark: photo colours become accents over deepened versions of themselves
    const rgb = hexes.map(hexToRgb);
    this.palette = [
      ...rgb.map((c) => mixRgb(c, hexToRgb(dark), 0.72)),
      ...rgb.map((c) => mixRgb(c, hexToRgb(dark), 0.45)),
      ...rgb.slice(0, 2),
      hexToRgb('#c8502a'),
    ].map((c) => `rgb(${c.join(',')})`);
    this.paint(true);
  }

  paint(animated = false) {
    const c = this.canvas;
    const dpr = Math.min(window.devicePixelRatio || 1, 1.5);
    const w = Math.floor(innerWidth * 1.08), h = Math.floor(innerHeight * 1.08);
    const old = animated ? c.cloneNode() : null;
    c.width = w * dpr;
    c.height = h * dpr;
    c.style.width = w + 'px';
    c.style.height = h + 'px';
    const ctx = c.getContext('2d');
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    const g = ctx.createLinearGradient(0, 0, w, h);
    g.addColorStop(0, '#132326');
    g.addColorStop(0.55, '#0f1719');
    g.addColorStop(1, '#1c1418');
    ctx.fillStyle = g;
    ctx.fillRect(0, 0, w, h);

    const pal = this.palette.map((p) => (p.startsWith('#') ? `rgb(${hexToRgb(p).join(',')})` : p));
    const strokes = Math.floor((w * h) / 260);
    ctx.lineCap = 'round';
    let i = 0;
    const batch = () => {
      const end = Math.min(strokes, i + 1800);
      for (; i < end; i++) {
        let x = Math.random() * w, y = Math.random() * h;
        const len = 10 + Math.random() * 18;
        // darker strokes on the edges, warmer accents near the upper right "light source"
        const lx = x / w, ly = y / h;
        const warm = Math.max(0, 1 - Math.hypot(lx - 0.78, ly - 0.18) * 2.2);
        let col = pal[Math.floor(Math.random() * Math.min(pal.length, 5))];
        if (Math.random() < warm * 0.55) col = pal[5 + Math.floor(Math.random() * (pal.length - 5))] || col;
        ctx.strokeStyle = col;
        ctx.globalAlpha = 0.14 + Math.random() * 0.32;
        ctx.lineWidth = 2 + Math.random() * 4.2;
        ctx.beginPath();
        ctx.moveTo(x, y);
        for (let s = 0; s < 5; s++) {
          const a = flow(x, y, this.seed, w, h);
          x += Math.cos(a) * len / 5;
          y += Math.sin(a) * len / 5;
          ctx.lineTo(x, y);
        }
        ctx.stroke();
      }
      ctx.globalAlpha = 1;
      if (i < strokes) requestAnimationFrame(batch);
    };
    batch();
    if (old) {
      c.animate([{ opacity: 0.25, filter: 'blur(6px)' }, { opacity: 1, filter: 'blur(0px)' }], { duration: 1800, easing: 'ease-out' });
    }
  }
}
