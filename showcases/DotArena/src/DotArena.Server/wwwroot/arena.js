// DotArena client: WebSocket protocol, input, HUD and perk loadout. Rendering lives in arena-render.js.
(function () {
  'use strict';

  // arena-render.js is normally loaded by its own <script> tag; load it on demand if that tag is missing.
  if (!window.DotArenaRender) {
    const s = document.createElement('script');
    s.src = 'arena-render.js';
    s.onload = boot;
    document.head.appendChild(s);
  } else {
    boot();
  }

  function boot() {
    const $ = (id) => document.getElementById(id);
    const canvas = $('arena'), banner = $('banner'), hud = $('hud'), perksBox = $('perks'), perkLimit = $('perk-limit');
    if (!canvas) return;
    const stage = canvas.parentElement;
    const reload = $('reconnect-reload');
    if (reload) reload.addEventListener('click', () => location.reload());

    // Shared state read by the renderer.
    const S = {
      world: null, meId: null, cur: null, interval: 100,
      prevPos: new Map(), drawPos: new Map(), hints: new Map(), effects: [], hoverId: null
    };
    const ui = { connected: false, closed: false, perks: null, wanted: null, wantedAt: 0, perkSig: '', lastFrameAt: 0 };
    const render = window.DotArenaRender.create(canvas, S);
    const frameHandlers = []; // client plugins' onFrame callbacks, see the end of boot()

    const el = (tag, cls, text) => {
      const e = document.createElement(tag);
      if (cls) e.className = cls;
      if (text !== undefined) e.textContent = text;
      return e;
    };

    // ---- overlays: toasts and scanner legend ----
    const toasts = el('div', 'toasts');
    toasts.setAttribute('aria-live', 'polite');
    const legend = el('div', 'legend');
    legend.hidden = true;
    [['good', 'weaker'], ['warn', 'similar'], ['bad', 'stronger']].forEach(([c, t]) => {
      const item = el('span', 'legend-item');
      item.append(el('i', 'swatch ring-' + c), document.createTextNode(t));
      legend.append(item);
    });
    legend.prepend(el('b', null, 'Scanner'));
    stage.append(toasts, legend);

    function toast(text, kind) {
      const t = el('div', 'toast ' + (kind || ''), text);
      toasts.append(t);
      while (toasts.childElementCount > 4) toasts.firstElementChild.remove();
      setTimeout(() => t.classList.add('fade'), 2200);
      setTimeout(() => t.remove(), 2700);
    }

    // ---- banner: disconnected > paused > connecting ----
    function updateBanner() {
      banner.replaceChildren();
      banner.className = 'banner';
      if (ui.closed) {
        banner.classList.add('bad');
        const btn = el('button', null, 'Reload');
        btn.addEventListener('click', () => location.reload());
        banner.append(document.createTextNode('Disconnected — reload to rejoin '), btn);
      } else if (S.cur && S.cur.paused) {
        banner.classList.add('warn');
        banner.textContent = 'Paused by operator';
      } else if (!ui.connected) {
        banner.textContent = 'Connecting…';
      } else {
        banner.hidden = true;
        return;
      }
      banner.hidden = false;
    }

    // ---- HUD (built once, updated in place) ----
    const H = {};
    (function buildHud() {
      const head = el('div', 'hud-head');
      head.append(el('i', 'swatch self'), H.name = el('span', 'hud-name', '…'), H.status = el('span', 'chip', 'connecting'));
      const power = el('div', 'power');
      power.append(el('span', 'label', 'Your power'), H.power = el('span', 'value', '–'));
      const stats = el('dl', 'stats');
      const stat = (label) => { const v = el('dd', null, '–'); stats.append(el('dt', null, label), v); return v; };
      H.growth = stat('Growth'); H.speed = stat('Speed'); H.range = stat('Range'); H.tick = stat('Tick');
      const cd = el('div', 'cooldown');
      const cdHead = el('div', 'cd-head');
      cdHead.append(el('span', null, 'Attack cooldown'), H.cdText = el('span', null, 'ready'));
      const bar = el('div', 'bar');
      bar.append(H.cdBar = el('i'));
      cd.append(cdHead, bar);
      hud.replaceChildren(head, power, stats, cd);
    })();

    const setText = (node, text) => { if (node.textContent !== text) node.textContent = text; };

    function updateHud(now) {
      const cur = S.cur, me = cur && cur.me;
      if (ui.closed) { setText(H.status, 'offline'); H.status.className = 'chip'; return; }
      if (!me) return;
      const elapsed = cur.paused ? 0 : now - cur.at;
      const cdLeft = Math.max(0, me.cd - elapsed);
      setText(H.power, String(me.p));
      setText(H.growth, '+' + (+me.g).toFixed(1) + ' /s');
      setText(H.speed, me.sp + ' u/s');
      setText(H.range, me.r + ' u');
      setText(H.tick, String(cur.k) + (cur.paused ? ' (paused)' : ''));
      setText(H.cdText, cdLeft > 0 ? (cdLeft / 1000).toFixed(1) + ' s' : 'ready');
      H.cdBar.style.width = (me.cdt > 0 ? Math.min(100, (cdLeft / me.cdt) * 100) : 0).toFixed(1) + '%';
      hud.classList.toggle('cooling', cdLeft > 0);
      setText(H.status, me.a ? 'alive' : 'respawn ' + (Math.max(0, me.rs - elapsed) / 1000).toFixed(1) + ' s');
      H.status.className = me.a ? 'chip good' : 'chip bad';
    }

    // ---- perks: checkboxes limited to `max`, with active / pending / offline status ----
    const sameList = (a, b) => a.length === b.length && a.every((v, i) => v === b[i]);

    function selection(now) {
      const me = S.cur && S.cur.me;
      if (ui.wanted && now - ui.wantedAt < 1500) return ui.wanted; // just changed locally, server not caught up
      return me ? (me.pl || me.lo || []) : [];
    }

    function renderPerks(force) {
      const P = ui.perks;
      if (!P) return;
      const now = performance.now();
      const me = S.cur && S.cur.me;
      const lo = (me && me.lo) || [], pl = (me && me.pl) || null, chosen = selection(now);
      const sig = JSON.stringify([P, lo, pl, chosen]);
      if (!force && sig === ui.perkSig) return;
      ui.perkSig = sig;
      perkLimit.textContent = '(choose up to ' + P.max + ')';
      const rows = [];
      const known = new Set(P.list.map((p) => p.id));
      P.list.forEach((p) => {
        const row = el('label', 'perk');
        const box = el('input');
        box.type = 'checkbox';
        box.value = p.id;
        box.checked = chosen.includes(p.id);
        box.disabled = !box.checked && chosen.length >= P.max;
        box.addEventListener('change', onPerkChange);
        const text = el('span', 'perk-text');
        const title = el('span', 'perk-title');
        title.append(el('b', null, p.name));
        const inLo = lo.includes(p.id), inPl = pl && pl.includes(p.id);
        if (inLo && (!pl || inPl)) title.append(el('em', 'badge good', 'active'));
        else if (inLo) title.append(el('em', 'badge warn', 'active · removed at respawn'));
        else if (inPl) title.append(el('em', 'badge warn', 'pending · at respawn'));
        text.append(title, el('small', null, p.desc));
        row.append(box, text);
        rows.push(row);
      });
      lo.filter((id) => !known.has(id)).forEach((id) => {
        const row = el('div', 'perk offline');
        const text = el('span', 'perk-text');
        const title = el('span', 'perk-title');
        title.append(el('b', null, id), el('em', 'badge muted', 'inactive (plugin offline)'));
        text.append(title);
        row.append(text);
        rows.push(row);
      });
      if (!P.list.length) rows.push(el('p', 'muted', 'No perks available — perk plugins are offline or not approved.'));
      if (pl) {
        const note = el('div', 'perk-note');
        const retry = el('button', null, 'Apply now');
        retry.title = 'Ask again; the server applies it only if you have not fought recently';
        retry.addEventListener('click', () => send({ t: 'loadout', perks: pl }));
        note.append(el('span', null, 'Recent combat locks your loadout; the pending change applies at respawn. '), retry);
        rows.push(note);
      }
      perksBox.replaceChildren(...rows);
    }

    function onPerkChange() {
      const P = ui.perks;
      const ids = Array.from(perksBox.querySelectorAll('input[type=checkbox]')).filter((b) => b.checked).map((b) => b.value);
      if (ids.length > P.max) { this.checked = false; toast('You can equip at most ' + P.max + ' perks', 'warn'); return; }
      ui.wanted = ids;
      ui.wantedAt = performance.now();
      send({ t: 'loadout', perks: ids });
      renderPerks(true);
    }

    // ---- network ----
    let ws = null;
    function send(msg) { if (ws && ws.readyState === 1) ws.send(JSON.stringify(msg)); }

    function playerName() {
      let name = null;
      try { name = localStorage.getItem('dotarena.name'); } catch (e) { /* storage blocked */ }
      if (!name || !/^[\w -]{1,16}$/.test(name)) {
        name = 'player' + String(Math.floor(Math.random() * 1000)).padStart(3, '0');
        try { localStorage.setItem('dotarena.name', name); } catch (e) { /* storage blocked */ }
      }
      return name;
    }

    function connect() {
      const tokenMeta = document.querySelector('meta[name="dotarena-token"]');
      const token = tokenMeta && tokenMeta.content;
      if (!token) { ui.closed = true; updateBanner(); return; }
      const proto = location.protocol === 'https:' ? 'wss:' : 'ws:';
      ws = new WebSocket(proto + '//' + location.host + '/ws?token=' + encodeURIComponent(token) +
        '&name=' + encodeURIComponent(playerName()));
      ws.onopen = () => { ui.connected = true; updateBanner(); };
      ws.onclose = () => { ui.connected = false; ui.closed = true; held.clear(); touchDir = null; updateBanner(); };
      ws.onmessage = (ev) => {
        let m;
        try { m = JSON.parse(ev.data); } catch (e) { return; }
        if (!m || typeof m !== 'object') return;
        if (m.t === 's') onFrame(m);
        else if (m.t === 'welcome') onWelcome(m);
        else if (m.t === 'perks') { ui.perks = { max: m.max | 0, list: Array.isArray(m.list) ? m.list : [] }; renderPerks(true); }
      };
    }

    function onWelcome(m) {
      S.meId = m.id;
      S.world = { w: m.w, h: m.h };
      H.name.textContent = m.name + ' (' + m.id + ')';
      updateBanner();
    }

    const REJECT = {
      OutOfRange: 'Out of range', CoolingDown: 'Still cooling down', TargetDead: 'Target is already dead',
      Duplicate: 'Duplicate attack request', SelfTarget: 'You cannot attack yourself', UnknownTarget: 'Target no longer exists',
      ActorDead: 'You are dead', UnknownActor: 'You are not in the arena yet'
    };

    function onFrame(m) {
      const now = performance.now();
      if (ui.lastFrameAt) S.interval = Math.min(300, Math.max(30, S.interval * 0.8 + (now - ui.lastFrameAt) * 0.2));
      ui.lastFrameAt = now;
      const prev = S.cur;
      const dots = (m.d || []).map((a) => ({ id: a[0], x: a[1], y: a[2], f: a[3] | 0, kind: a[4] | 0, name: a[5] || '' }));
      // What is on screen right now becomes the interpolation start, so late/early frames never jump.
      S.prevPos = S.drawPos;
      S.cur = { at: now, k: m.k, paused: !!m.paused, me: m.me || null, dots };
      S.hints = new Map((m.h || []).map((h) => [h[0], h[1]]));
      legend.hidden = S.hints.size === 0;
      const me = S.cur.me, prevMe = prev && prev.me;
      if (me && prevMe) {
        if (me.a && !prevMe.a) lastMove = null; // respawned: resend held direction
        const expected = prevMe.g * (prev.paused ? 0 : (now - prev.at) / 1000);
        const delta = me.p - prevMe.p;
        if (me.a && prevMe.a && Math.abs(delta - expected) >= 3) {
          S.effects.push({ kind: 'pd', delta, x: me.x, y: me.y, t0: now, dur: 1200 });
        }
      }
      (m.fx || []).forEach((fx) => onEffect(fx, now, dots));
      if (prev && prev.paused !== S.cur.paused) updateBanner();
      updateHud(now);
      renderPerks(false);
      updateMove();
      frameHandlers.forEach((fn) => guard(fn));
    }

    function onEffect(fx, now, dots) {
      const [kind, a, b, x, y] = fx;
      const mine = a === S.meId || b === S.meId;
      if (kind === 'k' || kind === 's') {
        const from = S.drawPos.get(a) || dots.find((d) => d.id === a) || (S.cur.me && S.cur.me.id === a ? S.cur.me : null);
        const e = { kind, x, y, t0: now, dur: kind === 'k' ? 900 : 700, mine };
        if (from) { e.ax = from.x; e.ay = from.y; }
        S.effects.push(e);
        if (a === S.meId) toast(kind === 'k' ? 'Target eliminated' : 'Target survived — your attack failed', kind === 'k' ? 'good' : 'warn');
        else if (b === S.meId) toast(kind === 'k' ? 'You were eliminated' : 'You survived an attack', kind === 'k' ? 'bad' : 'warn');
      } else if (kind === 'r') {
        S.effects.push({ kind, x, y, t0: now, dur: 700 });
        if (a === S.meId) toast('Respawned', 'good');
      } else if (kind === 'x') {
        toast('Attack rejected: ' + (REJECT[b] || String(b)), 'bad');
      } else if (kind === 'la') {
        toast(a ? 'Perks active: ' + a : 'Perks cleared', 'good');
      } else if (kind === 'ld') {
        toast('Loadout pending until respawn (recent combat)', 'warn');
      }
      if (S.effects.length > 200) S.effects.splice(0, S.effects.length - 200);
    }

    // ---- input: keyboard / touch steering, click / tap to attack ----
    const KEYS = { KeyW: [0, -1], ArrowUp: [0, -1], KeyS: [0, 1], ArrowDown: [0, 1], KeyA: [-1, 0], ArrowLeft: [-1, 0], KeyD: [1, 0], ArrowRight: [1, 0] };
    const held = new Set();
    let lastMove = null, touchDir = null, seq = Date.now();

    function updateMove() {
      let x = 0, y = 0;
      if (touchDir) { x = touchDir[0]; y = touchDir[1]; } else held.forEach((k) => { x += KEYS[k][0]; y += KEYS[k][1]; });
      x = Math.max(-1, Math.min(1, x)); y = Math.max(-1, Math.min(1, y));
      if (!ui.connected || (lastMove && lastMove[0] === x && lastMove[1] === y)) return;
      lastMove = [x, y];
      send({ t: 'move', x, y });
    }

    // Only text-like fields swallow movement keys; a focused checkbox or button must not block WASD.
    const typing = (t) => t && (t.isContentEditable || /^(TEXTAREA|SELECT)$/.test(t.tagName) ||
      (t.tagName === 'INPUT' && !/^(checkbox|radio|button|submit|range)$/.test(t.type)));
    window.addEventListener('keydown', (e) => {
      if (!KEYS[e.code] || typing(e.target) || e.ctrlKey || e.metaKey || e.altKey) return;
      e.preventDefault();
      held.add(e.code);
      updateMove();
    });
    window.addEventListener('keyup', (e) => { if (held.delete(e.code)) updateMove(); });
    window.addEventListener('blur', () => { held.clear(); touchDir = null; updateMove(); });

    // Sends an attack on dot `id`. The server still checks range, cooldown and liveness.
    function attack(id) {
      if (!id || !S.cur || !S.cur.me) return false;
      if (!S.cur.me.a) { toast('You are dead — wait for respawn', 'bad'); return false; }
      send({ t: 'attack', id, seq: ++seq });
      return true;
    }

    function attackAt(x, y, tolerance) { attack(render.pick(x, y, tolerance)); }

    const local = (e) => { const r = canvas.getBoundingClientRect(); return [e.clientX - r.left, e.clientY - r.top]; };
    let touch = null, mouse = null;

    function steerToward(x, y) {
      const self = render.selfScreen() || { sx: canvas.clientWidth / 2, sy: canvas.clientHeight / 2 };
      const dx = x - self.sx, dy = y - self.sy;
      if (dx * dx + dy * dy < 144) { touchDir = [0, 0]; return updateMove(); }
      const a = Math.round(Math.atan2(dy, dx) / (Math.PI / 4)) * (Math.PI / 4); // 8 directions, like the keyboard
      touchDir = [Math.round(Math.cos(a)), Math.round(Math.sin(a))];
      updateMove();
    }

    canvas.addEventListener('pointerdown', (e) => {
      const [x, y] = local(e);
      if (e.pointerType === 'mouse') { if (e.button === 0) attackAt(x, y, 18); return; }
      e.preventDefault();
      try { canvas.setPointerCapture(e.pointerId); } catch (err) { /* ignore */ }
      touch = { id: e.pointerId, x0: x, y0: y, x, y, steering: false };
      touch.timer = setTimeout(() => { if (touch) { touch.steering = true; steerToward(touch.x, touch.y); } }, 220);
    });
    canvas.addEventListener('pointermove', (e) => {
      const [x, y] = local(e);
      if (e.pointerType === 'mouse') { mouse = [x, y]; return; }
      if (!touch || touch.id !== e.pointerId) return;
      touch.x = x; touch.y = y;
      if (!touch.steering && Math.hypot(x - touch.x0, y - touch.y0) > 12) touch.steering = true;
      if (touch.steering) steerToward(x, y);
    });
    const endTouch = (e, cancelled) => {
      if (!touch || touch.id !== e.pointerId) return;
      clearTimeout(touch.timer);
      if (!touch.steering && !cancelled) attackAt(touch.x, touch.y, 26);
      touch = null;
      touchDir = null;
      updateMove();
    };
    canvas.addEventListener('pointerup', (e) => endTouch(e, false));
    canvas.addEventListener('pointercancel', (e) => endTouch(e, true));
    canvas.addEventListener('pointerleave', (e) => { if (e.pointerType === 'mouse') { mouse = null; S.hoverId = null; } });
    canvas.addEventListener('contextmenu', (e) => e.preventDefault());

    // ---- frame loop ----
    function loop(now) {
      render.draw(now);
      if (mouse) { // re-pick every frame: dots move under a resting cursor
        const id = render.pick(mouse[0], mouse[1], 18);
        if (id !== S.hoverId) { S.hoverId = id; canvas.style.cursor = id ? 'crosshair' : ''; }
      }
      if (touch && touch.steering) steerToward(touch.x, touch.y);
      updateHud(now);
      requestAnimationFrame(loop);
    }

    // ---- client plugins ----
    // A client plugin is a script that calls window.DotArenaPlugins.push(fn); fn(api) runs once the client is up,
    // whichever script loads first. Plugins see only what this page already has: the frames the server sends.
    // A plugin that throws is logged and skipped; it never stops the game client.
    function guard(fn, ...args) {
      try { fn(...args); } catch (err) { console.error('[dotarena] client plugin failed', err); }
    }
    const api = {
      state: S,                                   // read-only: latest frame (S.cur), world size, own id
      attack,                                     // (id) => whether a request was sent
      toast,                                      // (text, 'good' | 'warn' | 'bad')
      onFrame: (fn) => { frameHandlers.push(fn); },  // after every server frame
      onDraw: (fn) => render.addOverlay(fn),      // (ctx, view) after the dots are drawn, every display frame
      ignoresKey: (e) => typing(e.target) || e.ctrlKey || e.metaKey || e.altKey
    };
    const pending = window.DotArenaPlugins;
    window.DotArenaPlugins = { push: (...fns) => fns.forEach((fn) => guard(fn, api)) };
    if (Array.isArray(pending)) pending.forEach((fn) => guard(fn, api));

    updateBanner();
    connect();
    requestAnimationFrame(loop);
  }
})();
