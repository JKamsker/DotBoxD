// DotArena renderer. Draws the shared state kept by arena.js onto the canvas at display rate.
// Dots are always the same size: size never encodes power (the protocol does not carry it anyway).
(function () {
  'use strict';

  const DOT_R = 7;          // on-screen dot radius in CSS px, identical for every dot
  const GRID = 100;         // world units between grid lines
  const SNAP_DIST = 300;    // jumps larger than this (respawn) snap instead of interpolating
  const ATTACK_MS = 300;    // attack line travel time
  const TAU = Math.PI * 2;

  const clamp = (v, lo, hi) => (v < lo ? lo : v > hi ? hi : v);

  // Colors live in CSS variables so the theme (dark/light) stays in arena.css.
  function readTheme() {
    const cs = getComputedStyle(document.documentElement);
    const v = (name, fallback) => cs.getPropertyValue(name).trim() || fallback;
    return {
      bg: v('--arena-bg', '#12161c'), outside: v('--arena-outside', '#0b0d10'),
      grid: v('--arena-grid', '#1b2129'), edge: v('--arena-edge', '#3a4452'),
      text: v('--text', '#d7dce3'), muted: v('--muted', '#8b95a3'),
      self: v('--dot-self', '#4cc9f0'), selfOutline: v('--dot-self-outline', '#ffffff'),
      human: v('--dot-human', '#e2c48d'), drifter: v('--dot-drifter', '#7b8494'), bot: v('--dot-bot', '#9a88c9'),
      ring: v('--ring', '#cfd6df'), good: v('--good', '#5fd38d'), warn: v('--warn', '#f2b84b'), bad: v('--bad', '#ef6b6b'),
      overlay: v('--overlay', 'rgba(8,10,13,0.55)')
    };
  }

  function lerpPos(prev, x, y, t) {
    if (!prev) return { x, y };
    const dx = x - prev.x, dy = y - prev.y;
    if (dx * dx + dy * dy > SNAP_DIST * SNAP_DIST) return { x, y };
    return { x: prev.x + dx * t, y: prev.y + dy * t };
  }

  function create(canvas, S) {
    const ctx = canvas.getContext('2d');
    let C = readTheme();
    let cssW = 0, cssH = 0, dpr = 1, scale = 1, camX = 0, camY = 0;
    let screen = [];            // [{id, sx, sy}] of drawn dots, used for picking
    let self = null;            // {sx, sy} of own dot on screen
    const overlays = [];        // client plugins' draw callbacks, see arena.js

    function resize() {
      const rect = canvas.getBoundingClientRect();
      dpr = Math.min(window.devicePixelRatio || 1, 3);
      cssW = Math.max(1, rect.width);
      cssH = Math.max(1, rect.height);
      const w = Math.round(cssW * dpr), h = Math.round(cssH * dpr);
      if (canvas.width !== w || canvas.height !== h) { canvas.width = w; canvas.height = h; }
      // Show roughly 900 world units across the short side; phones zoom out a little.
      scale = clamp(Math.min(cssW, cssH) / 900, 0.5, 1.2);
    }

    const sx = (x) => (x - camX) * scale + cssW / 2;
    const sy = (y) => (y - camY) * scale + cssH / 2;

    function circle(x, y, r) { ctx.beginPath(); ctx.arc(x, y, r, 0, TAU); }

    function drawBackground() {
      ctx.fillStyle = C.outside;
      ctx.fillRect(0, 0, cssW, cssH);
      const w = S.world ? S.world.w : 0, h = S.world ? S.world.h : 0;
      if (!w || !h) return;
      const x0 = sx(0), y0 = sy(0), x1 = sx(w), y1 = sy(h);
      ctx.fillStyle = C.bg;
      ctx.fillRect(x0, y0, x1 - x0, y1 - y0);
      // Grid lines only where visible and inside the arena.
      ctx.beginPath();
      const gx0 = Math.max(0, Math.floor((camX - cssW / 2 / scale) / GRID) * GRID);
      const gx1 = Math.min(w, camX + cssW / 2 / scale);
      for (let gx = gx0; gx <= gx1; gx += GRID) { const p = Math.round(sx(gx)) + 0.5; ctx.moveTo(p, Math.max(0, y0)); ctx.lineTo(p, Math.min(cssH, y1)); }
      const gy0 = Math.max(0, Math.floor((camY - cssH / 2 / scale) / GRID) * GRID);
      const gy1 = Math.min(h, camY + cssH / 2 / scale);
      for (let gy = gy0; gy <= gy1; gy += GRID) { const p = Math.round(sy(gy)) + 0.5; ctx.moveTo(Math.max(0, x0), p); ctx.lineTo(Math.min(cssW, x1), p); }
      ctx.strokeStyle = C.grid;
      ctx.lineWidth = 1;
      ctx.stroke();
      ctx.strokeStyle = C.edge;
      ctx.lineWidth = 2;
      ctx.strokeRect(x0, y0, x1 - x0, y1 - y0);
    }

    function kindColor(kind) { return kind === 0 ? C.human : kind === 2 ? C.bot : C.drifter; }

    function drawDot(d, x, y, now, hoverInRange) {
      const f = d.f;
      if (f & 4) { // just spawned: soft pulsing halo
        ctx.globalAlpha = 0.12 + 0.08 * Math.sin(now / 180);
        ctx.fillStyle = C.ring; circle(x, y, DOT_R + 7); ctx.fill();
      }
      if (f & 2) { // recently fought: red pulse
        ctx.globalAlpha = 0.18 + 0.14 * Math.sin(now / 140);
        ctx.fillStyle = C.bad; circle(x, y, DOT_R + 6); ctx.fill();
      }
      ctx.globalAlpha = 1;
      ctx.fillStyle = kindColor(d.kind);
      circle(x, y, DOT_R); ctx.fill();
      if (d.kind === 2) { // plugin bot: small dark core
        ctx.fillStyle = C.bg; circle(x, y, 2.2); ctx.fill();
      }
      if (f & 1) { // cooling down: only the flag is known for others, so a plain ring
        ctx.globalAlpha = 0.7; ctx.strokeStyle = C.ring; ctx.lineWidth = 1.5;
        circle(x, y, DOT_R + 3.5); ctx.stroke(); ctx.globalAlpha = 1;
      }
      const band = S.hints.get(d.id);
      if (band !== undefined) { // Scanner hint: coarse band computed by the host
        ctx.strokeStyle = band < 0 ? C.good : band > 0 ? C.bad : C.warn; ctx.lineWidth = 2;
        circle(x, y, DOT_R + 7); ctx.stroke();
      }
      if (d.id === S.hoverId) {
        ctx.strokeStyle = hoverInRange ? C.good : C.muted; ctx.lineWidth = 2.5;
        circle(x, y, DOT_R + 10); ctx.stroke();
      }
      if (d.kind === 0 && d.name) {
        ctx.fillStyle = C.muted; ctx.font = '11px system-ui, sans-serif'; ctx.textAlign = 'center';
        ctx.fillText(d.name, x, y - DOT_R - 9);
      }
    }

    function drawSelf(me, x, y, now, cdLeft) {
      if (!me.a) return;
      ctx.fillStyle = C.self; circle(x, y, DOT_R); ctx.fill();
      ctx.strokeStyle = C.selfOutline; ctx.lineWidth = 2; circle(x, y, DOT_R + 1); ctx.stroke();
      if (cdLeft > 0 && me.cdt > 0) { // own cooldown: real progress
        const frac = clamp(cdLeft / me.cdt, 0, 1);
        ctx.globalAlpha = 0.25; ctx.strokeStyle = C.ring; ctx.lineWidth = 3;
        circle(x, y, DOT_R + 5); ctx.stroke(); ctx.globalAlpha = 1;
        ctx.strokeStyle = C.warn; ctx.beginPath();
        ctx.arc(x, y, DOT_R + 5, -Math.PI / 2, -Math.PI / 2 + TAU * frac); ctx.stroke();
      }
    }

    function drawEffects(now) {
      const list = S.effects;
      for (let i = list.length - 1; i >= 0; i--) {
        const e = list[i], age = now - e.t0;
        if (age > e.dur) { list.splice(i, 1); continue; }
        const bx = sx(e.x), by = sy(e.y);
        if (e.kind === 'k' || e.kind === 's') {
          if (e.ax !== undefined && age < ATTACK_MS) { // attack line attacker -> defender
            const p = age / ATTACK_MS, ax = sx(e.ax), ay = sy(e.ay);
            const hx = ax + (bx - ax) * p, hy = ay + (by - ay) * p;
            ctx.strokeStyle = e.mine ? C.self : C.ring; ctx.lineWidth = 2; ctx.globalAlpha = 0.85;
            ctx.beginPath(); ctx.moveTo(ax + (bx - ax) * Math.max(0, p - 0.45), ay + (by - ay) * Math.max(0, p - 0.45));
            ctx.lineTo(hx, hy); ctx.stroke();
            ctx.globalAlpha = 1; ctx.fillStyle = ctx.strokeStyle; circle(hx, hy, 2.5); ctx.fill();
            continue;
          }
          const t = clamp((age - ATTACK_MS) / (e.dur - ATTACK_MS), 0, 1);
          if (e.kind === 'k') burst(bx, by, t); else spark(bx, by, t, now);
        } else if (e.kind === 'r') {
          ctx.globalAlpha = 1 - age / e.dur; ctx.strokeStyle = C.good; ctx.lineWidth = 2;
          circle(bx, by, 4 + 26 * (age / e.dur)); ctx.stroke();
        } else if (e.kind === 'pd') { // own power change, floats up
          ctx.globalAlpha = 1 - age / e.dur; ctx.fillStyle = e.delta > 0 ? C.good : C.bad;
          ctx.font = 'bold 13px system-ui, sans-serif'; ctx.textAlign = 'center';
          ctx.fillText((e.delta > 0 ? '+' : '') + e.delta, bx, by - DOT_R - 14 - 28 * (age / e.dur));
        }
        ctx.globalAlpha = 1;
      }
    }

    function burst(x, y, t) { // kill: expanding ring plus rays
      ctx.globalAlpha = 1 - t; ctx.strokeStyle = C.bad; ctx.lineWidth = 2;
      circle(x, y, 6 + 30 * t); ctx.stroke();
      ctx.beginPath();
      for (let i = 0; i < 8; i++) {
        const a = (i / 8) * TAU, r0 = 8 + 18 * t, r1 = r0 + 7;
        ctx.moveTo(x + Math.cos(a) * r0, y + Math.sin(a) * r0); ctx.lineTo(x + Math.cos(a) * r1, y + Math.sin(a) * r1);
      }
      ctx.stroke();
    }

    function spark(x, y, t, now) { // defender survived: short rotating amber rays
      ctx.globalAlpha = 1 - t; ctx.strokeStyle = C.warn; ctx.lineWidth = 2;
      ctx.beginPath();
      const rot = now / 300;
      for (let i = 0; i < 6; i++) {
        const a = rot + (i / 6) * TAU, r0 = DOT_R + 3, r1 = r0 + 6 + 6 * (1 - t);
        ctx.moveTo(x + Math.cos(a) * r0, y + Math.sin(a) * r0); ctx.lineTo(x + Math.cos(a) * r1, y + Math.sin(a) * r1);
      }
      ctx.stroke();
    }

    function drawDeadOverlay(rsLeft) {
      ctx.fillStyle = C.overlay; ctx.fillRect(0, 0, cssW, cssH);
      ctx.textAlign = 'center'; ctx.fillStyle = C.text;
      ctx.font = '600 22px system-ui, sans-serif';
      ctx.fillText('Eliminated', cssW / 2, cssH / 2 - 10);
      ctx.font = '15px system-ui, sans-serif'; ctx.fillStyle = C.muted;
      ctx.fillText('Respawning in ' + (rsLeft / 1000).toFixed(1) + ' s', cssW / 2, cssH / 2 + 16);
    }

    // Main draw. Interpolates between the previous displayed positions and the latest frame.
    function draw(now) {
      if (!cssW) resize();
      ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
      const cur = S.cur;
      const t = cur ? clamp((now - cur.at) / S.interval, 0, 1) : 1;
      const elapsed = cur && !cur.paused ? now - cur.at : 0;
      const pos = new Map();
      const me = cur && cur.me;
      let mePos = null;
      if (me) {
        mePos = lerpPos(S.prevPos.get(me.id), me.x, me.y, t);
        pos.set(me.id, mePos);
        camX = mePos.x; camY = mePos.y;
      } else if (S.world) {
        camX = S.world.w / 2; camY = S.world.h / 2;
      }
      drawBackground();
      if (!cur) { S.drawPos = pos; screen = []; self = null; return; }

      // Attack range around own dot; stronger while aiming at a target.
      let hoverInRange = false;
      const dots = cur.dots;
      if (me && me.a) {
        const hovered = S.hoverId && dots.find((d) => d.id === S.hoverId);
        if (hovered) {
          const hp = lerpPos(S.prevPos.get(hovered.id), hovered.x, hovered.y, t);
          hoverInRange = Math.hypot(hp.x - mePos.x, hp.y - mePos.y) <= me.r;
        }
        const r = me.r * scale;
        ctx.globalAlpha = hovered ? 0.1 : 0.05; ctx.fillStyle = C.self; circle(sx(mePos.x), sy(mePos.y), r); ctx.fill();
        ctx.globalAlpha = hovered ? 0.75 : 0.35; ctx.strokeStyle = hovered && !hoverInRange ? C.muted : C.self;
        ctx.lineWidth = hovered ? 1.5 : 1; ctx.setLineDash([6, 6]); ctx.stroke(); ctx.setLineDash([]);
        ctx.globalAlpha = 1;
      }

      const next = [];
      const margin = 40;
      for (let i = 0; i < dots.length; i++) {
        const d = dots[i];
        const p = lerpPos(S.prevPos.get(d.id), d.x, d.y, t);
        pos.set(d.id, p);
        const x = sx(p.x), y = sy(p.y);
        if (x < -margin || y < -margin || x > cssW + margin || y > cssH + margin) continue;
        drawDot(d, x, y, now, hoverInRange);
        next.push({ id: d.id, sx: x, sy: y });
      }
      screen = next;
      self = null;
      if (me) {
        const x = sx(mePos.x), y = sy(mePos.y);
        self = { sx: x, sy: y };
        drawSelf(me, x, y, now, Math.max(0, me.cd - elapsed));
      }
      drawEffects(now);
      drawOverlays(pos, now);
      if (me && !me.a) drawDeadOverlay(Math.max(0, me.rs - elapsed));
      S.drawPos = pos;
    }

    // Plugin overlays get the interpolated world positions of this display frame and a world-to-screen mapping.
    function drawOverlays(pos, now) {
      if (!overlays.length) return;
      const view = { pos, now, theme: C, dotRadius: DOT_R, toScreen: (x, y) => ({ x: sx(x), y: sy(y) }) };
      for (const fn of overlays) {
        ctx.save();
        try { fn(ctx, view); } catch (err) { console.error('[dotarena] client plugin overlay failed', err); }
        ctx.restore();
      }
    }

    // Nearest drawn dot within maxDist CSS px of (x, y), or null.
    function pick(x, y, maxDist) {
      let best = null, bestD = maxDist * maxDist;
      for (const s of screen) {
        const dx = s.sx - x, dy = s.sy - y, dd = dx * dx + dy * dy;
        if (dd <= bestD) { bestD = dd; best = s.id; }
      }
      return best;
    }

    if (window.ResizeObserver) new ResizeObserver(resize).observe(canvas);
    window.addEventListener('resize', resize);
    if (window.matchMedia) {
      const mq = window.matchMedia('(prefers-color-scheme: light)');
      const onTheme = () => { C = readTheme(); };
      if (mq.addEventListener) mq.addEventListener('change', onTheme); else if (mq.addListener) mq.addListener(onTheme);
    }
    resize();
    return { draw, pick, resize, selfScreen: () => self, addOverlay: (fn) => { overlays.push(fn); } };
  }

  window.DotArenaRender = { create };
})();
