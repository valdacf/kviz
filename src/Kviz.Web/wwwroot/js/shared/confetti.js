// Fullscreen canvas confetti in the answer colours + pink (02-design.md §2.4). No library.
const COLORS = ['--a1', '--a2', '--a3', '--a4', '--pink'];

export function confetti({ durationMs = 2500 } = {}) {
  if (window.matchMedia('(prefers-reduced-motion: reduce)').matches) return;

  const css = getComputedStyle(document.documentElement);
  const colors = COLORS.map((v) => css.getPropertyValue(v).trim() || '#FF5FA2');
  const dpr = Math.min(window.devicePixelRatio || 1, 2);
  const w = window.innerWidth;
  const h = window.innerHeight;

  const canvas = document.createElement('canvas');
  canvas.width = w * dpr;
  canvas.height = h * dpr;
  Object.assign(canvas.style, {
    position: 'fixed', inset: '0', width: '100vw', height: '100vh',
    pointerEvents: 'none', zIndex: '9999',
  });
  document.body.append(canvas);
  const ctx = canvas.getContext('2d');
  ctx.scale(dpr, dpr);

  const unit = Math.max(6, Math.min(w, h) / 70);
  const pieces = Array.from({ length: Math.round(Math.min(220, w / 5)) }, () => ({
    x: Math.random() * w,
    y: -Math.random() * h * 0.6,
    vx: (Math.random() - 0.5) * 3,
    vy: 2 + Math.random() * 4,
    rot: Math.random() * Math.PI,
    vr: (Math.random() - 0.5) * 0.3,
    w: unit * (0.8 + Math.random() * 0.6),
    h: unit * (0.4 + Math.random() * 0.3),
    color: colors[Math.floor(Math.random() * colors.length)],
  }));

  const start = performance.now();
  let last = start;

  function frame(now) {
    const elapsed = now - start;
    // Normalise to 60 fps so speed does not depend on the display refresh rate.
    const step = Math.min(3, (now - last) / 16.67);
    last = now;
    ctx.clearRect(0, 0, w, h);
    // Fade out over the last 20 % of the duration.
    ctx.globalAlpha = Math.min(1, (durationMs - elapsed) / (durationMs * 0.2));
    for (const p of pieces) {
      p.vy += 0.08 * step;
      p.x += p.vx * step;
      p.y += p.vy * step;
      p.rot += p.vr * step;
      ctx.save();
      ctx.translate(p.x, p.y);
      ctx.rotate(p.rot);
      ctx.fillStyle = p.color;
      ctx.fillRect(-p.w / 2, -p.h / 2, p.w, p.h);
      ctx.restore();
    }
    if (elapsed < durationMs) requestAnimationFrame(frame);
    else canvas.remove();
  }
  requestAnimationFrame(frame);
}
