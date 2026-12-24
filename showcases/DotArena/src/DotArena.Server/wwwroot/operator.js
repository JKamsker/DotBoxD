// DotArena operator panel. Polls /api/operator/state once per second (independent of game ticks) and sends
// admin actions with the X-Admin-Token header. All server text goes into the DOM via textContent.
(function () {
  'use strict';

  const API = '/api/operator';
  const POLL_MS = 1000;
  const STORE_KEY = 'dotarena.adminToken';
  const BASE_BOTS = ['drifters', 'hunter', 'coward', 'opportunist'];
  const MODES = [[1, 'simple API'], [4, 'simple API, tuned client'], [3, 'pushdown (server extension)'], [2, 'purpose-built batch endpoint']];

  const $ = (sel) => document.querySelector(sel);
  const body = (name) => document.querySelector('[data-body="' + name + '"]');
  const list = (name) => document.querySelector('[data-list="' + name + '"]');

  function el(tag, cls, text) {
    const e = document.createElement(tag);
    if (cls) e.className = cls;
    if (text !== undefined && text !== null) e.textContent = String(text);
    return e;
  }

  // ---- formatting ----
  const num = (v) => (typeof v === 'number' && isFinite(v) ? v : null);
  const int = (v) => (num(v) === null ? '–' : Math.round(v).toLocaleString('en-US'));
  const fix = (v, d) => (num(v) === null ? '–' : v.toFixed(d === undefined ? 1 : d));
  function bytes(v) {
    if (num(v) === null) return '–';
    const u = ['B', 'KB', 'MB', 'GB'];
    let i = 0;
    while (v >= 1024 && i < u.length - 1) { v /= 1024; i++; }
    return (i ? v.toFixed(1) : String(Math.round(v))) + ' ' + u[i];
  }
  function ago(iso) {
    const t = Date.parse(iso);
    if (isNaN(t)) return '–';
    const s = Math.max(0, (Date.now() - t) / 1000);
    return s < 90 ? s.toFixed(0) + ' s' : s < 5400 ? (s / 60).toFixed(0) + ' min' : (s / 3600).toFixed(1) + ' h';
  }

  function kv(pairs) {
    const dl = el('dl', 'kv');
    pairs.forEach(([k, v]) => dl.append(el('dt', null, k), el('dd', null, v)));
    return dl;
  }

  function table(head, rows, numeric) {
    const t = el('table');
    const tr = el('tr');
    head.forEach((h, i) => tr.append(el('th', numeric && numeric[i] ? 'num' : null, h)));
    const thead = el('thead');
    thead.append(tr);
    const tb = el('tbody');
    rows.forEach((r) => {
      const row = el('tr');
      r.forEach((c, i) => row.append(c instanceof Node ? wrapTd(c) : el('td', numeric && numeric[i] ? 'num' : null, c)));
      tb.append(row);
    });
    t.append(thead, tb);
    return t;
  }
  function wrapTd(node, cls) { const td = el('td', cls); td.append(node); return td; }

  function hbar(value, max, mode) {
    const b = el('div', 'hbar m' + mode);
    const i = el('i');
    i.style.width = (max > 0 && num(value) !== null ? Math.max(0.5, Math.min(100, (value / max) * 100)) : 0) + '%';
    b.append(i);
    return b;
  }

  function toast(text, kind) {
    const box = $('#toasts');
    const t = el('div', 'toast ' + (kind || ''), text);
    box.append(t);
    while (box.childElementCount > 4) box.firstElementChild.remove();
    setTimeout(() => t.classList.add('fade'), 2500);
    setTimeout(() => t.remove(), 3000);
  }

  // Replace a container's children only when the content signature changed (keeps scroll position stable).
  const sigs = new Map();
  function setChildren(container, sig, build) {
    if (!container || sigs.get(container) === sig) return;
    sigs.set(container, sig);
    container.replaceChildren(...build());
  }

  // ---- token handling ----
  let token = '';
  function readToken() {
    const m = /(?:^#|&)token=([^&]+)/.exec(location.hash);
    if (m) {
      token = decodeURIComponent(m[1]);
      try { sessionStorage.setItem(STORE_KEY, token); } catch (e) { /* storage blocked */ }
      // Drop the token from the address bar so it is not shared by accident.
      try { history.replaceState(null, '', location.pathname + location.search); } catch (e) { /* ignore */ }
    } else {
      try { token = sessionStorage.getItem(STORE_KEY) || ''; } catch (e) { token = ''; }
    }
    $('#token').value = token;
  }

  $('#token-form').addEventListener('submit', (e) => {
    e.preventDefault();
    token = $('#token').value.trim();
    try { sessionStorage.setItem(STORE_KEY, token); } catch (err) { /* storage blocked */ }
    poll();
  });

  function setStatus(text, kind) { const s = $('#status'); s.textContent = text; s.className = 'chip ' + (kind || ''); }

  function authError(missing) {
    const box = $('#auth-error');
    box.textContent = missing
      ? 'No operator token. Open the URL printed by the server (…/operator.html#token=…) or paste the token above.'
      : '401 Unauthorized — the operator token is missing or wrong. Paste the token printed by the server above.';
    box.hidden = false;
    setStatus(missing ? 'no token' : 'unauthorized', 'bad');
  }

  // ---- requests ----
  async function request(method, path) {
    const ctl = new AbortController();
    const timer = setTimeout(() => ctl.abort(), 8000);
    try {
      return await fetch(API + path, { method, headers: { 'X-Admin-Token': token }, cache: 'no-store', signal: ctl.signal });
    } finally {
      clearTimeout(timer);
    }
  }

  // POST an admin action; disables the button while in flight and reports the outcome.
  async function action(path, label, button) {
    if (!token) { authError(true); return null; }
    if (button) button.disabled = true;
    try {
      const res = await request('POST', path);
      if (res.status === 401) { authError(false); return null; }
      if (!res.ok) { toast(label + ' failed: HTTP ' + res.status, 'bad'); return null; }
      toast(label, 'good');
      setTimeout(poll, 150);
      return res;
    } catch (e) {
      toast(label + ' failed: ' + (e && e.name === 'AbortError' ? 'timeout' : 'network error'), 'bad');
      return null;
    } finally {
      if (button) button.disabled = false;
    }
  }

  // ---- polling ----
  let timer = 0, inFlight = false;
  async function poll() {
    clearTimeout(timer);
    if (!token) { authError(true); return; }
    if (inFlight) return;
    inFlight = true;
    const started = performance.now();
    let again = true;
    try {
      const res = await request('GET', '/state');
      if (res.status === 401) { authError(false); again = false; return; } // wait for a new token
      if (!res.ok) throw new Error('HTTP ' + res.status);
      const s = await res.json();
      $('#auth-error').hidden = true;
      render(s);
      setStatus(s.paused ? 'live · paused' : 'live', s.paused ? 'warn' : 'good');
    } catch (e) {
      setStatus('server unreachable', 'bad');
    } finally {
      inFlight = false;
      if (again) timer = setTimeout(poll, Math.max(100, POLL_MS - (performance.now() - started)));
    }
  }

  // ---- rendering ----
  function render(s) {
    const e = s.entities || {}, t = s.ticks || {}, r = s.rates || {}, tot = s.totals || {}, ph = s.perkHooks || {}, sec = s.security || {};

    setChildren(body('world'), JSON.stringify([s.tick, s.paused, s.pauseReason, s.isolation, s.simulatedPingMs, s.players, e]), () => [kv([
      ['Tick', int(s.tick)],
      ['Simulation', s.paused ? 'paused' + (s.pauseReason ? ' (' + s.pauseReason + ')' : '') : 'running'],
      ['Worker isolation', s.isolation || '–'],
      ['Worker ping', s.simulatedPingMs ? s.simulatedPingMs + ' ms (simulated)' : 'local pipe'],
      ['Players connected', int(s.players)],
      ['Entities', int(e.total) + ' (' + int(e.alive) + ' alive)'],
      ['Humans', int(e.humans)],
      ['Drifters', int(e.drifters)],
      ['Plugin bots', int(e.pluginBots)]
    ])]);

    setChildren(body('tick'), JSON.stringify([t, s.targetTickRate]), () => [kv([
      ['Rate', fix(t.rate, 1) + ' / ' + int(s.targetTickRate) + ' Hz (actual / target)'],
      ['Samples', int(t.samples)],
      ['Mean', fix(t.meanMs, 2) + ' ms'],
      ['p95', fix(t.p95Ms, 2) + ' ms'],
      ['p99', fix(t.p99Ms, 2) + ' ms'],
      ['Max', fix(t.maxMs, 2) + ' ms']
    ])]);

    const rej = s.rejections || {};
    setChildren(body('rates'), JSON.stringify([r, tot, rej]), () => [
      kv([
        ['Attacks', fix(r.attacksPerSec, 1) + ' /s'],
        ['Kills', fix(r.killsPerSec, 1) + ' /s'],
        ['Allocation', fix(r.hostAllocMBPerSec, 2) + ' MB/s (whole host process)']
      ]),
      el('h3', null, 'Totals since start'),
      kv([
        ['Attacks', int(tot.attacks)], ['Kills', int(tot.kills)], ['Rejected attacks', int(tot.rejections)],
        ['Client frames sent', int(tot.clientFrames)], ['Client bytes sent', bytes(tot.clientBytes)]
      ]),
      el('h3', null, 'Rejected attacks by actor and reason'),
      rejectionTable(rej)
    ]);

    setChildren(body('hooks'), JSON.stringify(ph), () => [kv([
      ['Stat hook calls', int(ph.statCalls)],
      ['Combat hook calls', int(ph.combatCalls)],
      ['Total hook time', fix(ph.totalMs, 1) + ' ms'],
      ['Faults', int(ph.faults)],
      ['Deferred (tick budget spent)', int(ph.budgetDeferrals)]
    ])]);

    setChildren(body('security'), JSON.stringify([sec.denials, sec.budgetFaults]), () => [kv([
      ['Capability denials', int(sec.denials)],
      ['Budget / fuel faults', int(sec.budgetFaults)]
    ])]);
    renderLog(list('denials'), sec.recentDenials, 'none');
    renderLog(list('faults'), sec.recentFaults, 'none');

    renderPlugins(s.plugins || []);
    renderPerks(s.perks || []);
    renderBots(s);
    renderModes(s.bots || {});
    renderSensing(s.sensing || []);
    renderComparison(s.comparison);
    renderLog(list('lifecycle'), s.lifecycle, 'no events yet');
    renderLog(list('pluginLog'), s.pluginLog, 'no plugin output yet');
  }

  // Rows: actor kind (bots split by behavior). Columns: only the reasons that occurred.
  function rejectionTable(rej) {
    const reasons = Array.isArray(rej.reasons) ? rej.reasons : [], rows = Array.isArray(rej.byActor) ? rej.byActor : [];
    if (!rows.length) return el('p', 'empty', 'No rejected attacks yet.');
    const reasonLabel = (s) => String(s).replace(/([a-z])([A-Z])/g, '$1 $2').toLowerCase();
    const head = ['Actor', 'Total'].concat(reasons.map(reasonLabel));
    const numeric = head.map((_, i) => i > 0);
    const wrap = el('div', 'table-wrap');
    wrap.append(table(head, rows.map((a) => [a.actor, int(a.total)].concat((a.counts || []).map(int))), numeric));
    return wrap;
  }

  function renderLog(ul, lines, emptyText) {
    lines = Array.isArray(lines) ? lines : [];
    setChildren(ul, JSON.stringify(lines), () => (lines.length ? lines.map((l) => el('li', null, l)) : [el('li', 'empty', emptyText)]));
  }

  // Plugin cards are keyed so their buttons survive re-renders; only the body is rebuilt.
  const pluginCards = new Map();
  function renderPlugins(plugins) {
    const box = body('plugins');
    const seen = new Set();
    plugins.forEach((p, i) => {
      seen.add(p.name);
      let card = pluginCards.get(p.name);
      if (!card) card = createPluginCard(p.name);
      if (box.children[i] !== card.root) box.insertBefore(card.root, box.children[i] || null);
      const st = String(p.state || '');
      card.state.textContent = st || 'unknown';
      card.state.className = 'chip ' + (st === 'Running' ? 'good' : st === 'Crashed' || st === 'Quarantined' ? 'bad' : st === 'Starting' ? 'warn' : '');
      setChildren(card.body, JSON.stringify(p), () => pluginBody(p));
    });
    pluginCards.forEach((card, name) => { if (!seen.has(name)) { card.root.remove(); pluginCards.delete(name); } });
    if (!plugins.length && !box.querySelector('.empty')) box.replaceChildren(el('p', 'empty', 'No plugins configured.'));
    else if (plugins.length) { const e = box.querySelector(':scope > .empty'); if (e) e.remove(); }
  }

  function createPluginCard(name) {
    const root = el('div', 'plugin');
    const head = el('div', 'plugin-head');
    const state = el('span', 'chip');
    head.append(el('b', null, name), state);
    const buttons = el('div', 'row');
    [['start', 'Start'], ['stop', 'Stop'], ['kill', 'Kill (crash)'], ['restart', 'Restart']].forEach(([verb, label]) => {
      const b = el('button', null, label);
      b.addEventListener('click', () => action('/plugins/' + encodeURIComponent(name) + '/' + verb, label + ' ' + name, b));
      buttons.append(b);
    });
    const cardBody = el('div');
    root.append(head, buttons, cardBody);
    const card = { root, state, body: cardBody };
    pluginCards.set(name, card);
    return card;
  }

  function pluginBody(p) {
    const ipc = p.ipc || {}, ext = p.extension || {};
    const since = p.since ? new Date(p.since) : null;
    const nodes = [
      el('h3', null, 'Process'),
      kv([
        ['PID', p.pid == null ? '–' : String(p.pid)],
        ['OS sandbox', p.isolated == null ? '–' : p.isolated ? 'yes' : 'no (plain process)'],
        ['Worker memory', p.workerMb == null ? '–' : int(p.workerMb) + ' MB'],
        ['Starts', int(p.starts)],
        ['Since', since && !isNaN(since) ? since.toLocaleTimeString() + ' (' + ago(p.since) + ')' : '–'],
        ['Kernels installed', int(p.kernels)]
      ]),
      el('h3', null, 'Grants')
    ];
    const grants = el('div', 'grants');
    (p.grants || []).forEach((g) => grants.append(el('span', 'chip', g)));
    if (!grants.childElementCount) grants.append(el('span', 'empty', 'none'));
    nodes.push(grants, el('h3', null, 'IPC (transport)'), kv([
      ['Frames in / out', int(ipc.framesIn) + ' / ' + int(ipc.framesOut)],
      ['Bytes in / out', bytes(ipc.bytesIn) + ' / ' + bytes(ipc.bytesOut)],
      ['Rate', fix(ipc.framesPerSec, 1) + ' frames/s · ' + fix(ipc.kbPerSec, 1) + ' KB/s'],
      ['Slowed down', ipc.throttledMs > 0 ? fix(ipc.throttledMs / 1000, 1) + ' s (sent over budget)' : 'never']
    ]), el('h3', null, 'Server extension (pushdown)'), kv([
      ['Calls', int(ext.calls)],
      ['Arg / result bytes', bytes(ext.argBytes) + ' / ' + bytes(ext.resultBytes)],
      ['Host time', fix(ext.hostMs, 1) + ' ms' + (ext.calls ? ' (' + fix(ext.hostMs / ext.calls, 3) + ' ms/call)' : '')]
    ]));
    const rpc = Object.entries(p.rpc || {});
    nodes.push(el('h3', null, 'Top RPC methods'));
    nodes.push(rpc.length
      ? table(['Method', 'Calls'], rpc.map(([m, c]) => [m, int(c)]), [false, true])
      : el('p', 'empty', 'no RPC calls yet'));
    return nodes;
  }

  // Perks: keyed rows with a stable approve/revoke button.
  const perkRows = new Map();
  function renderPerks(perks) {
    const tb = body('perks');
    const seen = new Set();
    perks.forEach((p, i) => {
      seen.add(p.id);
      let row = perkRows.get(p.id);
      if (!row) {
        row = { tr: el('tr'), name: el('td'), owner: el('td'), status: el('td'), btn: el('button') };
        const id = p.id;
        row.btn.addEventListener('click', () => {
          const approve = row.btn.dataset.next === 'true';
          action('/perks/' + encodeURIComponent(id) + '/' + approve, (approve ? 'Approved ' : 'Revoked ') + id, row.btn);
        });
        row.tr.append(row.name, row.owner, row.status, wrapTd(row.btn));
        perkRows.set(p.id, row);
      }
      if (tb.children[i] !== row.tr) tb.insertBefore(row.tr, tb.children[i] || null);
      setChildren(row.name, p.name + '|' + p.id, () => { const b = el('b', null, p.name); return [b, el('div', 'muted mono', p.id)]; });
      row.owner.textContent = p.owner || '–';
      row.status.textContent = p.approved ? 'approved' : 'revoked';
      row.status.style.color = p.approved ? 'var(--good)' : 'var(--muted)';
      row.btn.textContent = p.approved ? 'Revoke' : 'Approve';
      row.btn.dataset.next = String(!p.approved);
    });
    perkRows.forEach((row, id) => { if (!seen.has(id)) { row.tr.remove(); perkRows.delete(id); } });
    const empty = tb.querySelector('.empty-row');
    if (!perks.length && !empty) { const tr = el('tr', 'empty-row'); const td = el('td', 'empty', 'No perks offered (perk plugins offline?)'); td.colSpan = 4; tr.append(td); tb.append(tr); }
    else if (perks.length && empty) empty.remove();
  }

  // Bots: one row per behavior; the input is only overwritten while the operator is not editing it.
  const botRows = new Map();
  function renderBots(s) {
    const desired = (s.bots && s.bots.desired) || {};
    const behaviors = BASE_BOTS.concat(Object.keys(desired).filter((b) => !BASE_BOTS.includes(b)).sort());
    const tb = body('bots');
    behaviors.forEach((b, i) => {
      let row = botRows.get(b);
      if (!row) row = createBotRow(b);
      if (tb.children[i] !== row.tr) tb.insertBefore(row.tr, tb.children[i] || null);
      const current = b === 'drifters' ? (s.entities || {}).drifters : desired[b];
      const known = b === 'drifters' || Object.prototype.hasOwnProperty.call(desired, b);
      row.current.textContent = known && num(current) !== null ? int(current) : 'not registered';
      if (!row.dirty && document.activeElement !== row.input && known && num(current) !== null) row.input.value = String(current);
    });
  }

  function createBotRow(behavior) {
    const tr = el('tr');
    const current = el('td', 'num');
    const input = el('input');
    input.type = 'number'; input.min = '0'; input.step = '1'; input.inputMode = 'numeric';
    input.setAttribute('aria-label', behavior + ' count');
    const btn = el('button', null, 'Set');
    const row = { tr, current, input, dirty: false };
    const submit = async () => {
      const n = Number(input.value);
      if (!Number.isInteger(n) || n < 0) { toast('Enter a whole number ≥ 0', 'warn'); return; }
      const ok = await action('/bots/' + encodeURIComponent(behavior) + '/' + n, behavior + ' → ' + n, btn);
      if (ok) row.dirty = false;
    };
    input.addEventListener('input', () => { row.dirty = true; });
    input.addEventListener('keydown', (e) => { if (e.key === 'Enter') submit(); });
    btn.addEventListener('click', submit);
    tr.append(el('td', null, behavior), current, wrapTd(input), wrapTd(btn));
    botRows.set(behavior, row);
    return row;
  }

  // Sensing mode radios (built once); server state wins unless the operator just clicked.
  let modeInputs = null, modeClickedAt = 0;
  function renderModes(bots) {
    const box = body('modes');
    if (!modeInputs) {
      modeInputs = new Map();
      MODES.forEach(([mode, label]) => {
        const lab = el('label');
        const input = el('input');
        input.type = 'radio'; input.name = 'sensing'; input.value = String(mode);
        input.addEventListener('change', () => {
          modeClickedAt = Date.now();
          action('/sensing/' + mode, 'Sensing mode: ' + label);
        });
        lab.append(input, document.createTextNode(mode + ' · ' + label));
        box.append(lab);
        modeInputs.set(mode, input);
      });
      box.append(el('span', 'muted', ''));
    }
    if (Date.now() - modeClickedAt > 2500 && modeInputs.has(bots.mode)) modeInputs.get(bots.mode).checked = true;
    box.lastChild.textContent = 'sense radius ' + int(bots.radius);
  }

  function renderSensing(rows) {
    const max = Math.max(0, ...rows.map((r) => num(r.msPerPass) || 0));
    setChildren(body('sensing'), JSON.stringify(rows.map((r) => [r.mode, r.bots, r.msPerPass, r.roundTripsPerPass, r.iterations, r.selections, r.checksum, ago(r.at)])), () => {
      if (!rows.length) { const tr = el('tr'); const td = el('td', 'empty', 'No sensing reports yet (bot plugin offline or no plugin bots).'); td.colSpan = 9; tr.append(td); return [tr]; }
      return rows.map((r) => {
        const tr = el('tr');
        tr.append(el('td', null, r.mode + ' · ' + r.name), el('td', 'num', int(r.bots)), el('td', 'num', fix(r.msPerPass, 3)),
          wrapTd(hbar(r.msPerPass, max, r.mode), 'barcell'), el('td', 'num', fix(r.roundTripsPerPass, 1)), el('td', 'num', int(r.iterations)),
          el('td', 'num', int(r.selections)), el('td', 'mono', r.checksum), el('td', 'num', ago(r.at)));
        return tr;
      });
    });
  }

  function renderComparison(c) {
    setChildren(body('comparison'), JSON.stringify(c), () => {
      if (!c) return [el('p', 'empty', 'No comparison run yet.')];
      const reports = c.reports || [];
      const sums = new Set(reports.map((r) => r.checksum));
      const same = reports.length > 1 && sums.size === 1;
      const head = kv([
        ['Run', '#' + c.id + ' · ' + (c.status || '') + (c.at ? ' · ' + new Date(c.at).toLocaleTimeString() : '')],
        ['Entities', int(c.entities)],
        ['Checksums', reports.length < 2 ? 'waiting for results' : same ? 'identical — all modes selected the same targets' : 'DIFFER — modes did not produce equal output']
      ]);
      if (reports.length > 1) head.lastChild.style.color = same ? 'var(--good)' : 'var(--bad)';
      const max = Math.max(0, ...reports.map((r) => num(r.msPerPass) || 0));
      const t = el('table');
      const hr = el('tr');
      [['Mode'], ['ms / pass (worker)', 1], [''], ['Round trips / pass (host transport)', 1], ['Iterations', 1], ['Selections', 1], ['Checksum']]
        .forEach(([h, n]) => hr.append(el('th', n ? 'num' : null, h)));
      const thead = el('thead'); thead.append(hr);
      const tb = el('tbody');
      reports.forEach((r) => {
        const tr = el('tr');
        tr.append(el('td', null, r.mode + ' · ' + r.name), el('td', 'num', fix(r.msPerPass, 3)), wrapTd(hbar(r.msPerPass, max, r.mode), 'barcell'),
          el('td', 'num', fix(r.roundTripsPerPass, 1)), el('td', 'num', int(r.iterations)), el('td', 'num', int(r.selections)), el('td', 'mono', r.checksum));
        tb.append(tr);
      });
      t.append(thead, tb);
      const wrap = el('div', 'table-wrap');
      wrap.append(t);
      return [head, wrap];
    });
  }

  // ---- static controls ----
  document.querySelectorAll('[data-pause]').forEach((b) => {
    const secs = Number(b.dataset.pause);
    b.addEventListener('click', () => action('/pause/' + secs, secs > 0 ? 'Paused for ' + secs + ' s' : 'Resumed', b));
  });

  $('#compare').addEventListener('click', async (e) => {
    const res = await action('/compare', 'Comparison requested', e.currentTarget);
    if (!res) return;
    try {
      const data = await res.json();
      $('#compare-status').textContent = 'requested run #' + data.id + ' — results appear below when the worker reports';
    } catch (err) {
      $('#compare-status').textContent = 'requested';
    }
  });

  window.addEventListener('hashchange', () => { readToken(); poll(); });
  readToken();
  poll();
})();
