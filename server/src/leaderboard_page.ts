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
  .foot { margin-top: 10px; font-size: 13px; }
  footer { color: var(--dim); font-size: 13px; margin-top: 28px; }
</style></head><body><div class="wrap">
<h1>DAILY SEEDS</h1>
<div class="sub">Casualties: Unknown. Everyone plays the same world.</div>

<div class="bar" id="play"></div>
<div class="bar" id="modes"></div>
<div class="bar"><label>Period</label><select id="period"></select></div>
<div class="bar" id="cats"></div>
<div class="bar" id="diffs"></div>
<div class="bar" id="parts"></div>
<div class="note" id="note"></div>
<div class="tablewrap"><table><thead><tr><th>#</th><th>Player</th><th>Score</th><th>Depth</th><th>Time</th><th>Result</th><th>Character</th></tr></thead>
<tbody id="rows"></tbody></table></div>
<footer>Click a row to see the mods and layers of that run.<br>Score: 10 per metre of descent, +20000 for finishing layer 10, +2000 for the ending credits, -1 per second of in-game time.</footer>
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

function buttons(el, items, isOn, onClick) {
  el.innerHTML = '';
  items.forEach((it, i) => {
    const b = document.createElement('button');
    b.textContent = it.label; if (isOn(it, i)) b.className = 'on';
    b.onclick = () => onClick(it, i); el.appendChild(b);
  });
}
const fmtTime = (s) => { s = Math.max(0, s | 0); const h = (s / 3600) | 0, m = ((s % 3600) / 60) | 0, x = s % 60; return (h ? h + ':' : '') + String(m).padStart(h ? 2 : 1, '0') + ':' + String(x).padStart(2, '0'); };
const periodLabel = (id) => id.startsWith('D-') ? 'Daily ' + id.slice(2) : id.startsWith('W-') ? 'Weekly ' + id.slice(2) : id;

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

async function load() {
  buttons($('play'), PLAY.map(([k, l]) => ({ k, label: l })), (it) => it.k === state.mp, (it) => { state.mp = it.k; load(); });
  buttons($('modes'), MODES.map(([k, l]) => ({ k, label: l })), (it) => state.period.startsWith(it.k), (it) => {
    if (state.period.startsWith(it.k)) return;
    state.period = currentIds.find((id) => id.startsWith(it.k)) || state.period; state.generation = ''; load();
  });
  fillPeriods();
  buttons($('cats'), CATS.map(([k, l]) => ({ k, label: l })), (it) => it.k === state.cat, (it) => { state.cat = it.k; load(); });
  buttons($('diffs'), DIFFS.map(([k, l]) => ({ k, label: l })), (it) => it.k === state.difficulty, (it) => { state.difficulty = it.k; load(); });
  const params = new URLSearchParams({ period: state.period, multiplayer: state.mp, category: state.cat, difficulty: state.difficulty, limit: '100' });
  if (state.generation) params.set('generation', state.generation);
  history.replaceState(null, '', '?' + new URLSearchParams({ mp: state.mp, period: state.period, cat: state.cat, difficulty: state.difficulty, ...(state.generation ? { part: state.generation } : {}) }));
  $('rows').innerHTML = '<tr><td class="empty" colspan="7">Loading...</td></tr>';
  let d;
  try { d = await (await fetch('/v1/leaderboard?' + params)).json(); } catch { $('note').textContent = 'Could not load the leaderboard.'; return; }
  if (d.error) { $('note').textContent = d.message || d.error; $('rows').innerHTML = ''; return; }
  const parts = d.parts || [];
  buttons($('parts'), parts.map((g, i) => ({ g, label: 'Part ' + (i + 1) })), (it) => it.g === d.generation, (it) => { state.generation = String(it.g); load(); });
  $('note').textContent = (parts.length ? 'The game was updated during this period and world generation changed, so the period has several parts. ' : '') + (d.final ? 'Final results.' : 'In progress.');
  $('rows').innerHTML = d.entries.length ? d.entries.map((e) =>
    '<tr class="entry" data-id="' + esc(e.id) + '"><td class="rank">' + e.rank + '</td><td><div class="player">' + (e.avatar ? '<img src="' + esc(e.avatar) + '" alt="">' : '<img alt="">') + esc(e.persona) + '</div></td>' +
    '<td class="score">' + e.score + '</td><td class="num">' + e.maxDepth + ' m</td><td class="num">' + fmtTime(e.gameTime) + '</td>' +
    '<td class="' + (e.outcome && e.outcome.startsWith('Ending') ? 'ending' : '') + '">' + esc(RESULTS[e.outcome] || e.outcome) + '</td><td>' + esc(CHARS[e.character] ?? '') + '</td></tr>').join('')
    : '<tr><td class="empty" colspan="7">No ranked runs yet.</td></tr>';
  document.querySelectorAll('tr.entry').forEach((tr) => { tr.onclick = () => toggleDetails(tr); });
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
  row.innerHTML = '<td colspan="7" class="dim">Loading...</td>';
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
  const layers = d.layers.map((l) => '<li>Layer ' + (l.biome + 1) + ' <span class="dim">reached at ' + fmtTime(l.gameTime) + '</span></li>').join('');
  return '<div class="dgrid"><div><div class="k">Mods</div><ul>' + (mods || '<li class="dim">none</li>') + '</ul>' +
    (opts.length ? '<div class="foot"><span class="k">QoL gameplay options</span><br>' + esc(opts.join(', ')) + '</div>' : '') + '</div>' +
    '<div><div class="k">Layers</div><ul>' + (layers || '<li class="dim">none</li>') + '</ul></div></div>' +
    '<div class="foot dim">Daily Seeds ' + esc(d.modVersion || '?') + ', game ' + esc(d.gameVersion || '?') + '</div>';
}
init();
</script></body></html>`;
