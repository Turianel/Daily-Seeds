// Public leaderboard page served at / and /leaderboard. Reads the same JSON API as the game.

export const LEADERBOARD_PAGE = `<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>Daily Seeds leaderboard</title>
<style>
  :root { --bg: #0b0b12; --panel: #15151f; --line: #2a2a38; --text: #e6e6ea; --dim: #8a8a99; --gold: #ffc300; --red: #ff6060; }
  * { box-sizing: border-box; }
  body { margin: 0; background: var(--bg); color: var(--text); font: 15px/1.4 system-ui, -apple-system, "Segoe UI", sans-serif; }
  .wrap { max-width: 980px; margin: 0 auto; padding: 24px 16px 48px; }
  h1 { color: var(--gold); letter-spacing: .04em; margin: 0 0 4px; font-size: 30px; }
  .sub { color: var(--dim); margin-bottom: 20px; }
  .bar { display: flex; flex-wrap: wrap; gap: 8px; margin: 10px 0; align-items: center; }
  .bar label { color: var(--dim); margin-right: 4px; }
  button, select { font: inherit; color: var(--text); background: var(--panel); border: 1px solid var(--line); border-radius: 6px; padding: 6px 12px; cursor: pointer; }
  button.on { color: var(--gold); border-color: var(--gold); }
  button .n { display: inline-block; min-width: 1.6em; margin-left: 8px; padding: 0 6px; border-radius: 9px; background: var(--line); color: var(--dim); font-size: 12px; text-align: center; }
  button.on .n { background: var(--gold); color: var(--bg); }
  select { min-width: 220px; }
  .note { color: var(--dim); margin: 12px 0; min-height: 1.4em; }
  .tablewrap { overflow-x: auto; }
  table { width: 100%; border-collapse: collapse; background: var(--panel); border-radius: 8px; overflow: hidden; }
  th, td { padding: 10px 12px; text-align: left; border-bottom: 1px solid var(--line); white-space: nowrap; }
  th { color: var(--dim); font-weight: 600; font-size: 13px; text-transform: uppercase; letter-spacing: .05em; }
  td.rank { color: var(--gold); font-weight: 700; width: 48px; }
  td.score { color: var(--gold); font-weight: 700; font-variant-numeric: tabular-nums; }
  td.num { font-variant-numeric: tabular-nums; }
  .player { display: flex; align-items: center; gap: 10px; }
  .player img { width: 32px; height: 32px; border-radius: 4px; background: var(--line); }
  .ending { color: var(--gold); }
  .empty { color: var(--dim); text-align: center; padding: 32px; }
  tr.entry { cursor: pointer; }
  tr.entry:hover td, tr.entry.open td { background: #1c1c29; }
  tr.details td { white-space: normal; background: #101018; padding: 14px 18px; }
  .dgrid { display: flex; flex-wrap: wrap; gap: 12px 40px; }
  .dgrid > div { min-width: 220px; }
  .dgrid ul { list-style: none; margin: 6px 0 0; padding: 0; }
  .dgrid li { padding: 2px 0; }
  .k { color: var(--gold); font-size: 12px; text-transform: uppercase; letter-spacing: .06em; }
  .dim { color: var(--dim); }
  .tag { font-size: 12px; border: 1px solid var(--line); border-radius: 4px; padding: 0 5px; margin-left: 6px; color: var(--dim); }
  .tag.modded { color: #ffa040; border-color: #6a4520; }
  .tag.prepared { color: #80c0ff; border-color: #2a4a6a; }
  .tag.review { color: #ffb040; border-color: #6a4520; } .tag.verified { color: #7c7; border-color: #3a6a3a; } a.tag { text-decoration: none; }
  .foot { margin-top: 10px; font-size: 13px; }
  .views { display: flex; gap: 8px; margin: 0 0 18px; }
  .views button { padding: 8px 20px; font-size: 16px; }
  [hidden] { display: none !important; }
  .rules { background: var(--panel); border: 1px solid #2a4a6a; border-radius: 8px; padding: 12px 16px; margin: 10px 0; }
  .rules h3 { margin: 0 0 6px; color: #80c0ff; font-size: 15px; }
  .rules .items { color: var(--dim); font-size: 13px; margin-top: 6px; }
  .c-vanilla { color: #7c7; } .c-prepared { color: #80c0ff; } .c-modded { color: #ffb040; } .c-banned { color: var(--red); }
  #modcats button.on.c-vanilla { border-color: #7c7; } #modcats button.on.c-prepared { border-color: #80c0ff; }
  #modcats button.on.c-modded { border-color: #ffb040; } #modcats button.on.c-banned { border-color: var(--red); }
  .what { color: var(--dim); margin: 4px 0 10px; }
  td.guid { color: var(--dim); font: 12px ui-monospace, monospace; white-space: normal; word-break: break-all; }
  td.reason { white-space: normal; color: var(--dim); }
  footer { color: var(--dim); font-size: 13px; margin-top: 28px; }
  .timers { display: flex; flex-wrap: wrap; gap: 10px; margin: 0 0 14px; }
  .timer { background: var(--panel); border: 1px solid var(--line); border-radius: 8px; padding: 8px 14px; }
  .timer .k { margin-right: 8px; }
  .timer b { color: var(--text); font-variant-numeric: tabular-nums; font-weight: 600; }
  .timer.soon { border-color: #7a2a2a; animation: soon-border 1.6s ease-in-out infinite; }
  .timer.soon b { animation: soon-text 1.6s ease-in-out infinite; }
  @keyframes soon-text { 0%, 100% { color: #ff6060; } 50% { color: var(--text); } }
  @keyframes soon-border { 0%, 100% { border-color: #a03030; } 50% { border-color: var(--line); } }
  @media (prefers-reduced-motion: reduce) { .timer.soon, .timer.soon b { animation: none; } .timer.soon b { color: #ff6060; } }
</style></head><body><div class="wrap">
<h1>DAILY SEEDS</h1>
<div class="sub">Casualties: Unknown. Everyone plays the same world.</div>
<div class="views"><button id="v-boards" class="on">Leaderboards</button><button id="v-mods">Mods</button></div>

<div id="view-mods" hidden>
<p class="dim">Every mod the server knows, by the leaderboard category it puts a run in. Mods not listed count as Modded until they are reviewed. Wrong category? Click the mod in the game's MODS window, or tell us on Discord.</p>
<div class="bar"><input id="modq" placeholder="search mods" oninput="renderMods()" style="font:inherit;color:var(--text);background:var(--panel);border:1px solid var(--line);border-radius:6px;padding:6px 10px;min-width:260px"></div>
<div id="rulesbox"></div>
<div class="bar" id="modcats"></div>
<div class="what" id="modwhat"></div>
<div class="tablewrap"><table><thead><tr><th>Mod</th><th>Reason</th><th>GUID</th></tr></thead><tbody id="modrows"></tbody></table></div>
</div>

<div id="view-boards">
<div class="timers" id="timers"></div>
<div class="bar" id="play"></div>
<div class="bar" id="modes"></div>
<div class="bar"><label>Period</label><select id="period"></select></div>
<div class="bar" id="cats"></div>
<div class="bar" id="diffs"></div>
<div class="bar" id="parts"></div>
<div class="note" id="note"></div>
<div id="boardrules"></div>
<div class="tablewrap"><table><thead><tr><th>#</th><th>Player</th><th>Score</th><th>Depth</th><th title="Time the character lived (scored). Loading screens and pauses do not count.">Game time</th><th title="Time the player spent. Loading screens and pauses do not count.">Real time</th><th>Result</th><th>Character</th></tr></thead>
<tbody id="rows"></tbody></table></div>
</div>
<footer>Click a row to see the mods and layers of that run. Game time is what the character lived (it is scored; the game's time skip counts in full), real time is what the player spent; loading screens and pauses count in neither.<br>Score: 10 per metre of descent, +20000 for finishing layer 10, +2000 for the ending credits, -1 per second of in-game time.</footer>
</div>
<script>
const $ = (id) => document.getElementById(id);
const esc = (s) => String(s ?? '').replace(/[&<>"']/g, (c) => ({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const DIFFS = [['normal','Tough'],['relaxed','Relaxed'],['paradise','Paradise'],['desolate','Desolate'],['unchipped','Unchipped'],['endless','Endless']];
const PLAY = [['0', 'Solo'], ['1', 'Multiplayer']];
const MODES = [['D-', 'Daily'], ['W-', 'Weekly']];
const CATS = [['vanilla', 'Vanilla'], ['prepared', 'Prepared'], ['modded', 'Modded']];
const CHARS = ['Experiment', 'Milky', 'Dune'];
const RESULTS = { Death: 'Died', EndingResolved: 'Resolved', EndingEscape: 'Escaped', EndingMerc: 'Merc ending', Abandoned: 'Left the run' };
const q = new URLSearchParams(location.search);
const state = { mp: q.get('mp') === '1' ? '1' : '0', period: q.get('period') || '', difficulty: q.get('difficulty') || 'normal',
  cat: CATS.some((c) => c[0] === q.get('cat')) ? q.get('cat') : 'vanilla', generation: q.get('part') || '' };
let periodIds = [], currentIds = [];
// Ranked runs per board, for the numbers on the buttons: { periods: "D-..,W-..", rows: [...] }.
let counts = { key: '', rows: [] };

function buttons(el, items, isOn, onClick) {
  el.innerHTML = '';
  items.forEach((it, i) => {
    const b = document.createElement('button');
    b.textContent = it.label;
    if (it.n !== undefined) { const n = document.createElement('span'); n.className = 'n'; n.textContent = it.n; b.appendChild(n); }
    if (isOn(it, i)) b.className = 'on';
    b.onclick = () => onClick(it, i); el.appendChild(b);
  });
}
const fmtTime = (s) => { s = Math.max(0, s | 0); const h = (s / 3600) | 0, m = ((s % 3600) / 60) | 0, x = s % 60; return (h ? h + ':' : '') + String(m).padStart(h ? 2 : 1, '0') + ':' + String(x).padStart(2, '0'); };
const periodLabel = (id) => id.startsWith('D-') ? 'Daily ' + id.slice(2) : id.startsWith('W-') ? 'Weekly ' + id.slice(2) : id;

// ---- time left in the current Daily and Weekly (server clock; the page reloads the periods when one ends)
let periodEnds = null, clockSkew = 0;
const fmtLeft = (ms) => { const s = Math.max(0, Math.floor(ms / 1000)), d = Math.floor(s / 86400), h = Math.floor(s % 86400 / 3600), m = Math.floor(s % 3600 / 60), x = s % 60;
  return (d ? d + 'd ' : '') + String(h).padStart(2, '0') + ':' + String(m).padStart(2, '0') + ':' + String(x).padStart(2, '0'); };
async function loadTimers() {
  try {
    const p = await (await fetch('/v1/periods')).json();
    clockSkew = p.now - Date.now();
    periodEnds = [['Daily', p.daily], ['Weekly', p.weekly]];
  } catch { periodEnds = null; }
  tick();
}
// Red pulse when little is left: 4 hours of a Daily, a day of a Weekly.
const ENDING_SOON = { Daily: 4 * 3600000, Weekly: 86400000 };
let timerKey = '';
function tick() {
  if (!periodEnds) { $('timers').innerHTML = ''; timerKey = ''; return; }
  const now = Date.now() + clockSkew;
  if (periodEnds.some(([, p]) => now >= p.end)) { periodEnds = null; setTimeout(() => { loadTimers(); init(); }, 3000); return; }
  // Built once per pair of periods, then only the numbers change: rebuilding every second would restart the pulse.
  const key = periodEnds.map(([, p]) => p.id).join('|');
  if (key !== timerKey) {
    timerKey = key;
    $('timers').innerHTML = periodEnds.map(([label, p]) => '<div class="timer" data-mode="' + label + '"><span class="k">' + label + '</span>' + esc(periodLabel(p.id)) +
      ' ends in <b></b></div>').join('');
  }
  for (const [label, p] of periodEnds) {
    const box = document.querySelector('.timer[data-mode="' + label + '"]');
    if (!box) continue;
    const left = p.end - now;
    box.querySelector('b').textContent = fmtLeft(left);
    box.classList.toggle('soon', left < ENDING_SOON[label]);
    box.title = left < ENDING_SOON[label] ? 'Ends soon: a run started now may not finish in time.' : '';
  }
}
setInterval(tick, 1000);

async function init() {
  const h = await (await fetch('/v1/periods/history')).json();
  currentIds = h.current;
  periodIds = [...new Set([...h.current, ...h.periods.map((p) => p.id)])];
  if (!periodIds.includes(state.period)) state.period = h.current[0];
  $('period').onchange = () => { state.period = $('period').value; state.generation = ''; load(); };
  load();
}

// Levels: solo / multiplayer -> Daily / Weekly (period) -> category -> difficulty.
function fillPeriods() {
  const prefix = state.period.slice(0, 2);
  const ids = periodIds.filter((id) => id.startsWith(prefix));
  $('period').innerHTML = ids.map((id) => '<option value="' + esc(id) + '">' + esc(periodLabel(id)) + (currentIds.includes(id) ? ' (current)' : '') + '</option>').join('');
  $('period').value = state.period;
}

// The period a mode button leads to: the shown one, or the current period of the other mode.
const modePeriod = (prefix) => state.period.startsWith(prefix) ? state.period : (currentIds.find((id) => id.startsWith(prefix)) || '');
function count(filter) {
  return counts.rows.reduce((sum, r) => sum + (filter(r) ? r.runs : 0), 0);
}
async function loadCounts() {
  const ids = [...new Set([state.period, ...MODES.map(([p]) => modePeriod(p))].filter(Boolean))].join(',');
  if (counts.key === ids) return;
  try {
    const d = await (await fetch('/v1/leaderboard/counts?periods=' + encodeURIComponent(ids))).json();
    counts = { key: ids, rows: d.counts || [] };
  } catch { counts = { key: '', rows: [] }; }
}

async function load() {
  await loadCounts();
  const mp = Number(state.mp);
  buttons($('play'), PLAY.map(([k, l]) => ({ k, label: l, n: count((r) => r.period === state.period && r.mp === Number(k)) })),
    (it) => it.k === state.mp, (it) => { state.mp = it.k; load(); });
  buttons($('modes'), MODES.map(([k, l]) => ({ k, label: l, n: count((r) => r.period === modePeriod(k) && r.mp === mp) })), (it) => state.period.startsWith(it.k), (it) => {
    if (state.period.startsWith(it.k)) return;
    state.period = currentIds.find((id) => id.startsWith(it.k)) || state.period; state.generation = ''; load();
  });
  fillPeriods();
  buttons($('cats'), CATS.map(([k, l]) => ({ k, label: l, n: count((r) => r.period === state.period && r.mp === mp && r.category === k) })),
    (it) => it.k === state.cat, (it) => { state.cat = it.k; load(); });
  buttons($('diffs'), DIFFS.map(([k, l]) => ({ k, label: l, n: count((r) => r.period === state.period && r.mp === mp && r.category === state.cat && r.difficulty === k) })),
    (it) => it.k === state.difficulty, (it) => { state.difficulty = it.k; load(); });
  history.replaceState(null, '', '?' + new URLSearchParams({ mp: state.mp, period: state.period, cat: state.cat, difficulty: state.difficulty, ...(state.generation ? { part: state.generation } : {}) }));
  showBoardRules();
  const all = await loadBoards();
  if (!all) return;
  if (all.error) { $('note').textContent = all.message || all.error; $('rows').innerHTML = ''; return; }
  const d = { ...all, entries: (all.boards && all.boards[state.mp + '/' + state.cat]) || [] };
  const parts = d.parts || [];
  buttons($('parts'), parts.map((g, i) => ({ g, label: 'Part ' + (i + 1) })), (it) => it.g === d.generation, (it) => { state.generation = String(it.g); load(); });
  $('note').textContent = (parts.length ? 'The game was updated during this period and world generation changed, so the period has several parts. ' : '') + (d.final ? 'Final results.' : 'In progress.');
  $('rows').innerHTML = d.entries.length ? d.entries.map((e) =>
    '<tr class="entry" data-id="' + esc(e.id) + '"><td class="rank">' + e.rank + '</td><td><div class="player">' + (e.avatar ? '<img src="' + esc(e.avatar) + '" alt="">' : '<img alt="">') + esc(e.persona) + reviewTag(e) + '</div></td>' +
    '<td class="score">' + e.score + '</td><td class="num">' + e.maxDepth + ' m</td><td class="num">' + fmtTime(e.gameTime) + '</td><td class="num dim">' + (e.realTime == null ? '-' : fmtTime(e.realTime)) + '</td>' +
    '<td class="' + (e.outcome && e.outcome.startsWith('Ending') ? 'ending' : '') + '">' + esc(RESULTS[e.outcome] || e.outcome) + '</td><td>' + esc(CHARS[e.character] ?? '') + '</td></tr>').join('')
    : '<tr><td class="empty" colspan="8">No ranked runs yet.</td></tr>';
  document.querySelectorAll('tr.entry').forEach((tr) => { tr.onclick = () => toggleDetails(tr); });
}

// Every board of one period, difficulty and part in one request (solo / multiplayer x category), kept for a minute:
// switching Solo / Multiplayer or the category sends nothing.
const boardCache = {};
async function loadBoards() {
  const params = new URLSearchParams({ period: state.period, difficulty: state.difficulty, limit: '100' });
  if (state.generation) params.set('generation', state.generation);
  const key = params.toString();
  const hit = boardCache[key];
  if (hit && Date.now() - hit.at < 60000) return hit.data;
  $('rows').innerHTML = '<tr><td class="empty" colspan="8">Loading...</td></tr>';
  try {
    const data = await (await fetch('/v1/leaderboard/all?' + key)).json();
    if (!data.error) boardCache[key] = { at: Date.now(), data };
    return data;
  } catch { $('note').textContent = 'Could not load the leaderboard.'; return null; }
}

// "Need verifying": flagged for a check (automatically or by an admin); "Verified": an admin checked a video of the run.
const REVIEW_TIP = 'This run looks unusual next to the other players on the same world and waits for a check. It keeps its place meanwhile.';
function reviewTag(e) {
  if (e.review === 'needs') return '<span class="tag review" title="' + esc(REVIEW_TIP) + '">Need verifying</span>';
  if (e.review === 'verified') return e.video
    ? '<a class="tag verified" href="' + esc(e.video) + '" target="_blank" rel="noopener" title="Checked from a video of the run" onclick="event.stopPropagation()">Verified</a>'
    : '<span class="tag verified" title="Checked by an admin">Verified</span>';
  return '';
}

// Run details: opened under the clicked row, fetched once per run.
const detailCache = {};
const MOD_TAGS = { prepared: 'Prepared', modded: 'Modded', banned: 'Banned', unknown: 'Not reviewed' };
async function toggleDetails(tr) {
  const next = tr.nextElementSibling;
  if (next && next.classList.contains('details')) { next.remove(); tr.classList.remove('open'); return; }
  tr.classList.add('open');
  const row = document.createElement('tr');
  row.className = 'details';
  row.innerHTML = '<td colspan="8" class="dim">Loading...</td>';
  tr.after(row);
  const id = tr.dataset.id;
  try {
    if (!detailCache[id]) {
      const d = await (await fetch('/v1/runs/' + encodeURIComponent(id))).json();
      if (d.error) throw new Error(d.message || d.error);
      detailCache[id] = d;
    }
    row.firstElementChild.className = '';
    row.firstElementChild.innerHTML = detailsHtml(detailCache[id]);
  } catch (e) { row.firstElementChild.textContent = 'Could not load the run details.'; }
}
function detailsHtml(d) {
  const mods = d.mods.map((m) => '<li>' + esc(m.name) + (m.version ? ' <span class="dim">' + esc(m.version) + '</span>' : '') +
    (MOD_TAGS[m.category] ? '<span class="tag ' + esc(m.category) + '">' + MOD_TAGS[m.category] + '</span>' : '') + '</li>').join('');
  const opts = (d.moddedOptions || []).map((o) => o.startsWith('qol.game.') ? o.slice(9) : o);
  const layers = d.layers.map((l) => '<li>Layer ' + (l.biome + 1) + ' <span class="dim">reached at ' + fmtTime(l.gameTime) + (l.realTime == null ? '' : ' game, ' + fmtTime(l.realTime) + ' real') + '</span></li>').join('');
  return '<div class="dgrid"><div><div class="k">Mods</div><ul>' + (mods || '<li class="dim">none</li>') + '</ul>' +
    (opts.length ? '<div class="foot"><span class="k">QoL gameplay options</span><br>' + esc(opts.join(', ')) + '</div>' : '') + '</div>' +
    '<div><div class="k">Layers</div><ul>' + (layers || '<li class="dim">none</li>') + '</ul></div></div>' +
    (d.review === 'needs' ? '<div class="foot">' + reviewTag(d) + ' <span class="dim">' + esc(REVIEW_TIP) + '</span></div>' : '') +
    (d.review === 'verified' ? '<div class="foot">' + reviewTag(d) + '</div>' : '') +
    '<div class="foot dim">Daily Seeds ' + esc(d.modVersion || '?') + ', game ' + esc(d.gameVersion || '?') + '</div>';
}
// ---- views
function view(name) {
  $('view-boards').hidden = name !== 'boards'; $('view-mods').hidden = name !== 'mods';
  $('v-boards').className = name === 'boards' ? 'on' : ''; $('v-mods').className = name === 'mods' ? 'on' : '';
  if (name === 'mods') loadModsView();
}
$('v-boards').onclick = () => view('boards');
$('v-mods').onclick = () => view('mods');

// ---- loadout rules (Prepared)
let loadout = null;
async function loadLoadout() {
  if (loadout) return loadout;
  try { loadout = (await (await fetch('/v1/loadout')).json()).periods || {}; } catch { loadout = {}; }
  return loadout;
}
function rulesHtml(id, r) {
  const label = periodLabel(id);
  if (!r) return '<div class="rules"><h3>Prepared rules: ' + esc(label) + '</h3>The default CasPrepared rules apply: budget 100, every trader item at its usual price.</div>';
  const items = Object.entries(r.prices || {});
  return '<div class="rules"><h3>Prepared rules: ' + esc(label) + ' - ' + esc(r.name) + (r.event ? ' (event)' : '') + '</h3>' +
    (r.description ? '<div>' + esc(r.description) + '</div>' : '') +
    '<div>' + (r.provider === 'none' ? 'No items this period.' : 'Budget ' + esc(r.budget) + (r.priceMultiplier !== 1 ? ', prices x' + esc(r.priceMultiplier) : '') +
      ', up to ' + esc(r.maxPerItem) + ' of one item and ' + esc(r.maxTotalItems) + ' in total' + (r.repeat ? '; another purchase every ' + esc(r.repeat.everyLayers) + ' layers (budget ' + esc(r.repeat.budget) + ')' : '') + '.') + '</div>' +
    (items.length ? '<div class="items">' + (r.allowOnly ? 'Only these items: ' : 'Prices: ') + items.map(([k, v]) => esc(k) + ' ' + esc(v)).join(', ') + '</div>' : '') +
    (r.banned && r.banned.length ? '<div class="items">Banned: ' + r.banned.map(esc).join(', ') + '</div>' : '') + '</div>';
}
async function showBoardRules() {
  if (state.cat !== 'prepared') { $('boardrules').innerHTML = ''; return; }
  const l = await loadLoadout();
  $('boardrules').innerHTML = currentIds.includes(state.period) ? rulesHtml(state.period, l[state.period]) : '';
}

// ---- mods view
let modData = null;
const GROUPS = [
  ['vanilla', 'Vanilla', 'Fine on the Vanilla boards: libraries, fixes and mods that do not change the game.'],
  ['prepared', 'Prepared', 'Loadout mods: the run goes to the Prepared boards, under the period\u2019s loadout rules.'],
  ['modded', 'Modded', 'Mods that change the game: the run goes to the Modded boards.'],
  ['banned', 'Banned', 'A run with one of these is not ranked.'],
];
async function loadModsView() {
  const l = await loadLoadout();
  $('rulesbox').innerHTML = Object.keys(l).map((id) => rulesHtml(id, l[id])).join('');
  if (!modData) {
    try { modData = (await (await fetch('/v1/mods')).json()).mods || []; } catch { $('modrows').innerHTML = '<tr><td class="empty" colspan="3">Could not load the mod list.</td></tr>'; return; }
  }
  renderMods();
}
let modCat = 'vanilla';
function renderMods() {
  if (!modData) return;
  const q = ($('modq').value || '').trim().toLowerCase();
  const shown = modData.filter((m) => !q || [m.name, m.guid, m.note].some((f) => String(f || '').toLowerCase().includes(q)));
  const el = $('modcats');
  el.innerHTML = '';
  GROUPS.forEach(([cat, title]) => {
    const b = document.createElement('button');
    b.className = 'c-' + cat + (cat === modCat ? ' on' : '');
    b.textContent = title;
    const n = document.createElement('span'); n.className = 'n'; n.textContent = shown.filter((m) => m.category === cat).length; b.appendChild(n);
    b.onclick = () => { modCat = cat; renderMods(); };
    el.appendChild(b);
  });
  $('modwhat').textContent = (GROUPS.find((g) => g[0] === modCat) || [])[2] || '';
  const list = shown.filter((m) => m.category === modCat);
  $('modrows').innerHTML = list.length ? list.map((m) => '<tr><td class="c-' + modCat + '">' + esc(m.name) + '</td><td class="reason">' + esc(m.note || '') +
    '</td><td class="guid">' + esc(m.guid) + '</td></tr>').join('') : '<tr><td class="empty" colspan="3">' + (q ? 'No mods match.' : 'No mods in this category.') + '</td></tr>';
}

loadTimers();
init();
</script></body></html>`;
