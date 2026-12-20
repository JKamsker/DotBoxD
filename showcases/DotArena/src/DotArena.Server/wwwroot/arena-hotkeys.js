// DotArena client plugin: number hotkeys for dots in your attack range.
// A dot that enters your attack range takes the lowest free number 1-9 and keeps it while it stays in range. When
// it leaves the range or dies, or when you die, its number is free again. Pressing the number attacks that dot.
// Numbers are assigned here in the browser from positions the frame already carries. The attack request is the
// same one a click sends, and the server still checks range, cooldown and liveness.
// Remove this file's <script> tag and the feature is gone; arena.js does not depend on it.
(function () {
  'use strict';

  const SLOTS = 9;

  function install(api) {
    const slots = new Array(SLOTS).fill(null); // slots[n - 1] = id of the dot on key n, or null

    // Dots inside the attack range in the latest frame, nearest first (ties by id, like the server).
    function inRange() {
      const cur = api.state.cur, me = cur && cur.me;
      if (!me || !me.a) return [];
      const r2 = me.r * me.r;
      return cur.dots
        .map((d) => ({ id: d.id, dd: (d.x - me.x) * (d.x - me.x) + (d.y - me.y) * (d.y - me.y) }))
        .filter((d) => d.dd <= r2)
        .sort((a, b) => a.dd - b.dd || (a.id < b.id ? -1 : a.id > b.id ? 1 : 0))
        .map((d) => d.id);
    }

    api.onFrame(() => {
      const ids = inRange();
      const present = new Set(ids);
      for (let i = 0; i < SLOTS; i++) if (slots[i] !== null && !present.has(slots[i])) slots[i] = null;
      const taken = new Set(slots);
      for (const id of ids) {
        if (taken.has(id)) continue;
        const free = slots.indexOf(null);
        if (free < 0) break; // more than nine in range: the rest wait for a free number
        slots[free] = id;
      }
    });

    window.addEventListener('keydown', (e) => {
      const m = /^(?:Digit|Numpad)([1-9])$/.exec(e.code);
      if (!m || api.ignoresKey(e)) return;
      e.preventDefault();
      if (e.repeat) return; // holding a key must not queue a burst of attacks
      const id = slots[m[1] - 1];
      if (id) api.attack(id);
      else api.toast('No dot on key ' + m[1], 'warn');
    });

    api.onDraw((ctx, view) => {
      const size = 14;
      ctx.font = 'bold 11px system-ui, sans-serif';
      ctx.textAlign = 'center';
      ctx.textBaseline = 'middle';
      for (let i = 0; i < SLOTS; i++) {
        const p = slots[i] && view.pos.get(slots[i]);
        if (!p) continue;
        const s = view.toScreen(p.x, p.y);
        const x = s.x + view.dotRadius + 11, y = s.y - size / 2; // right of the dot, clear of its rings and name
        ctx.fillStyle = view.theme.self;
        ctx.beginPath();
        if (ctx.roundRect) ctx.roundRect(x, y, size, size, 3); else ctx.rect(x, y, size, size);
        ctx.fill();
        ctx.fillStyle = view.theme.bg;
        ctx.fillText(String(i + 1), x + size / 2, y + size / 2 + 0.5);
      }
    });

    const help = document.querySelector('.help');
    if (help) {
      const li = document.createElement('li');
      const b = document.createElement('b');
      b.textContent = '1–9';
      li.append(b, document.createTextNode(' attack the dot with that number. A dot in your range keeps its number until it leaves.'));
      help.append(li);
    }
  }

  (window.DotArenaPlugins = window.DotArenaPlugins || []).push(install);
})();
