// Minimal admin page served at /admin. It holds no secrets: the admin token is typed in and kept in
// sessionStorage, and every call goes to the bearer-protected /v1/admin API.
// Long lists (mods, unknown mods, runs) get a search box, sortable columns and their own scroll area.

export const ADMIN_PAGE = `<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>Daily Seeds admin</title>
<style>
  body { font: 14px system-ui, sans-serif; margin: 0; padding: 16px; background: #14141a; color: #ddd; }
  h1 { color: #ffc300; font-size: 20px; } h2 { color: #ffc300; font-size: 16px; margin-top: 28px; }
  table { border-collapse: collapse; width: 100%; } td, th { padding: 4px 8px; border-bottom: 1px solid #333; text-align: left; vertical-align: top; }
  th { background: #1b1b23; position: sticky; top: 0; z-index: 1; white-space: nowrap; }
  th.sort { cursor: pointer; user-select: none; } th.sort:hover { color: #ffc300; }
  input, select, button { font: inherit; background: #222; color: #ddd; border: 1px solid #444; padding: 3px 6px; }
  button { cursor: pointer; } .dim { color: #888; } .err { color: #f66; } .ok { color: #7c7; } .wrap { overflow-x: auto; }
  .scroll { max-height: 460px; overflow: auto; border: 1px solid #333; }
  .tools { display: flex; flex-wrap: wrap; gap: 8px; align-items: center; margin: 8px 0; }
  .guid { font-family: ui-monospace, monospace; font-size: 12px; color: #aaa; word-break: break-all; }
  .cat-vanilla { color: #7c7; } .cat-prepared { color: #80c0ff; } .cat-modded { color: #ffb040; } .cat-banned { color: #f66; }
  tr.run { cursor: pointer; } tr.run:hover td, tr.run.open td { background: #1c1c26; }
  tr.detail td { background: #101016; padding: 10px 14px; }
  .reasons { margin: 4px 0 8px; padding-left: 18px; } .reasons li { margin: 2px 0; }
  .cols { display: flex; flex-wrap: wrap; gap: 8px 40px; }
  nav { display: flex; gap: 6px; margin: 12px 0 4px; border-bottom: 1px solid #333; }
  nav button { border: 1px solid #333; border-bottom: none; padding: 6px 18px; background: #1b1b23; }
  nav button.on { color: #ffc300; border-color: #ffc300; background: #14141a; }
  .tab[hidden] { display: none; }
  textarea { font: 12px ui-monospace, monospace; background: #111; color: #ddd; border: 1px solid #444; width: 100%; min-height: 220px; }
  .form { display: grid; grid-template-columns: max-content 1fr; gap: 6px 10px; align-items: center; max-width: 900px; }
  .tag { font-size: 12px; border: 1px solid #444; border-radius: 4px; padding: 0 5px; color: #aaa; }
  .tag.live { color: #7c7; border-color: #3a6a3a; }
  table.keys { max-width: 1100px; margin-top: 6px; } table.keys code { color: #ffc300; white-space: nowrap; }
</style></head><body>
<h1>Daily Seeds admin</h1>
<p>Token <input id="token" type="password" size="40"> <button onclick="save()">Use</button> <span id="status" class="dim"></span></p>
<nav id="tabs"><button data-tab="runs">Runs</button><button data-tab="mods">Mods</button><button data-tab="settings">Settings</button></nav>

<section class="tab" id="tab-mods" hidden>
<h2>Mod registry</h2>
<p class="dim">vanilla = no effect on the category, prepared = Prepared category (loadout mods), modded = Modded category (default for unknown mods; wins over prepared), banned = unranked. Changes re-categorise the runs of the last 8 days. <b>Notes are public</b>: players see them in the in-game mod list.</p>
<div class="tools"><input id="modq" placeholder="search GUID, name, note" size="32" oninput="renderMods()">
<select id="modcat" onchange="renderMods()"><option value="">all categories</option><option>vanilla</option><option>prepared</option><option>modded</option><option>banned</option></select>
<span id="modcount" class="dim"></span></div>
<div class="scroll"><table id="mods"></table></div>
<p>Add / edit: <input id="g" placeholder="GUID" size="40"> <input id="n" placeholder="name"> <select id="c"><option>vanilla</option><option>prepared</option><option>modded</option><option>banned</option></select>
<input id="note" placeholder="note for players" size="40"> <button onclick="putMod(g.value, n.value, c.value, note.value)">Save</button></p>

<h2>Unknown mods seen in runs</h2>
<div class="tools"><input id="seenq" placeholder="search GUID or name" size="32" oninput="renderSeen()">
<span id="seencount" class="dim"></span>
<span>Set all shown to <select id="bulkcat"><option>vanilla</option><option>prepared</option><option selected>modded</option><option>banned</option></select>
<button id="bulkbtn" onclick="bulk(this)">apply</button></span></div>
<div class="scroll"><table id="seen"></table></div>
</section>

<section class="tab" id="tab-settings" hidden>
<h2>Loadout rules (Prepared)</h2>
<p class="dim">Rules CasPrepared gets for a seeded run (LOADOUT_CONTRACT.md). A period takes an <b>event</b> whose dates cover its start date, else the default of its mode, else the common default (mode: both); without any, CasPrepared's own defaults apply (budget 100). Name and description are public. Runs keep the rules they started with. Purchases that break them move the run to Modded.</p>
<div class="scroll"><table id="rulesets"></table></div>
<h3 id="rsformtitle">New rule set</h3>
<div class="form">
  <label>Name</label><input id="rsname" placeholder="e.g. Standard loadout, No guns week">
  <label>Mode</label><select id="rsmode"><option value="">both</option><option>Daily</option><option>Weekly</option></select>
  <label>Dates (UTC)</label><span><input id="rsfrom" type="date"> to <input id="rsto" type="date"> <span class="dim">empty start = default, empty end = open</span></span>
  <label>Description</label><input id="rsdesc" placeholder="shown to players">
  <label>Enabled</label><span><input id="rsenabled" type="checkbox" checked></span>
  <label>Rules JSON</label><textarea id="rsrules"></textarea>
</div>
<p><button onclick="saveRuleSet()">Save rule set</button> <button onclick="newRuleSet()">New</button> <span id="rsmsg"></span></p>
<details><summary class="dim">Rule keys</summary>
<p class="dim">A missing key takes the CasPrepared default, not the player setting. Unknown keys are refused.</p>
<table class="keys"><thead><tr><th>Key</th><th>Value</th><th>Default</th><th>What it does</th></tr></thead><tbody>
<tr><td><code>version</code></td><td class="dim">number</td><td class="dim">required</td><td>Rules format. Always 1.</td></tr>
<tr><td><code>provider</code></td><td class="dim">text</td><td class="dim">casprepared</td><td>Who gives items: casprepared, starterkits (needs Starter Kits) or none (a Prepared run without items).</td></tr>
<tr><td><code>budget</code></td><td class="dim">number</td><td class="dim">100</td><td>Money for the first purchase.</td></tr>
<tr><td><code>priceMultiplier</code></td><td class="dim">number</td><td class="dim">1</td><td>Multiplies every price. Must be 1 with allowOnly.</td></tr>
<tr><td><code>allowOnly</code></td><td class="dim">true / false</td><td class="dim">false</td><td>true: only the items in prices can be bought, at exactly those prices (the server can check every order). false: the trader catalog plus prices and banned.</td></tr>
<tr><td><code>prices</code></td><td class="dim">{ id: price }</td><td class="dim">{}</td><td>Item prices. A priced item is available even when traders do not sell it.</td></tr>
<tr><td><code>banned</code></td><td class="dim">[ ids ]</td><td class="dim">[]</td><td>Items that cannot be bought.</td></tr>
<tr><td><code>maxPerItem</code></td><td class="dim">1-50</td><td class="dim">50</td><td>Most of one item in a purchase.</td></tr>
<tr><td><code>maxTotalItems</code></td><td class="dim">1-200</td><td class="dim">200</td><td>Most items in a purchase.</td></tr>
<tr><td><code>maxDistance</code></td><td class="dim">number</td><td class="dim">100</td><td>Tiles from the spawn before the purchase closes.</td></tr>
<tr><td><code>windowSeconds</code></td><td class="dim">seconds</td><td class="dim">300</td><td>Time to buy, 0 = no limit. Multiplayer only.</td></tr>
<tr><td><code>crateLifetimeSeconds</code></td><td class="dim">seconds</td><td class="dim">300</td><td>How long the supply crate stays.</td></tr>
<tr><td><code>repeatEnabled</code></td><td class="dim">true / false</td><td class="dim">false</td><td>Another purchase every few layers.</td></tr>
<tr><td><code>repeatEveryLayers</code></td><td class="dim">number</td><td class="dim">3</td><td>Layers between repeat purchases.</td></tr>
<tr><td><code>repeatBudget</code></td><td class="dim">number</td><td class="dim">0</td><td>Budget of a repeat purchase, 0 = same as budget.</td></tr>
<tr><td><code>randomCondition</code></td><td class="dim">true / false</td><td class="dim">false</td><td>Items arrive in random condition (not seeded: differs between players).</td></tr>
<tr><td><code>conditionMinPercent / conditionMaxPercent</code></td><td class="dim">0-100</td><td class="dim">50 / 100</td><td>Range of item condition with randomCondition.</td></tr>
<tr><td><code>wetChancePercent</code></td><td class="dim">0-100</td><td class="dim">10</td><td>Chance that an item arrives wet, with randomCondition.</td></tr>
<tr><td><code>fillMinPercent / fillMaxPercent</code></td><td class="dim">0-100</td><td class="dim">30 / 100</td><td>Fill of magazines, guns and liquid containers, with randomCondition.</td></tr>
<tr><td><code>quickstartCrate</code></td><td class="dim">true / false</td><td class="dim">true</td><td>Runs that start below the first layer get a random crate (not seeded).</td></tr>
<tr><td><code>quickstartRandomCondition</code></td><td class="dim">true / false</td><td class="dim">true</td><td>That crate's items in random condition.</td></tr>
<tr><td><code>starterKitsPhysical</code></td><td class="dim">true / false</td><td class="dim">true</td><td>Starter Kits gives physical items.</td></tr>
</tbody></table></details>

<h2>Game builds</h2>
<p class="dim">A new game build is decided by comparing its first layer with the current build (same seed, same tiles = minor patch). If there is nothing to compare yet it stays pending (its runs are hidden from boards); decide it here. "New generation" closes the running boards and starts new ones with fresh Daily attempts.</p>
<div class="wrap"><table id="builds"></table></div>
<p>Minimum mod version for ranked runs <input id="minmod" placeholder="e.g. 0.1.0" size="10"> <button onclick="saveMinMod()">Save</button> <span class="dim">empty = any</span> <span id="minmodmsg"></span></p>
</section>

<section class="tab" id="tab-runs">
<h2>Runs</h2>
<div class="tools">Period <select id="period" onchange="runs()"></select> <button onclick="runs()">Reload</button>
 <button onclick="call('POST','/finalise').then(r=>msg('finalised '+r.finalised))">Finalise expired</button>
 <input id="runq" placeholder="search player, category, reason" size="30" oninput="renderRuns()">
 <label><input type="checkbox" id="unrankedonly" onchange="renderRuns()"> unranked only</label>
 <span id="runcount" class="dim"></span></div>
<p class="dim">Click a run for its details.</p>
<div class="scroll"><table id="runs"></table></div>
</section>

<script>
const $ = (id) => document.getElementById(id);
const esc = (s) => String(s ?? '').replace(/[&<>"']/g, (c) => ({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const js = (v) => esc(JSON.stringify(v));
function showTab(name) {
  document.querySelectorAll('.tab').forEach((t) => { t.hidden = t.id !== 'tab-' + name; });
  document.querySelectorAll('#tabs button').forEach((b) => b.classList.toggle('on', b.dataset.tab === name));
  sessionStorage.setItem('ds-admin-tab', name);
}
document.querySelectorAll('#tabs button').forEach((b) => { b.onclick = () => showTab(b.dataset.tab); });
showTab(sessionStorage.getItem('ds-admin-tab') || 'runs');
let token = sessionStorage.getItem('ds-admin') || '';
$('token').value = token;
function msg(t, err) { $('status').textContent = t; $('status').className = err ? 'err' : 'dim'; }
function save() { token = $('token').value; sessionStorage.setItem('ds-admin', token); load(); }
async function call(method, path, body) {
  const r = await fetch('/v1/admin' + path, { method, headers: { authorization: 'Bearer ' + token, 'content-type': 'application/json' }, body: body ? JSON.stringify(body) : undefined });
  const j = await r.json().catch(() => ({}));
  if (!r.ok) { msg((j.error || r.status) + ' ' + (j.message || ''), true); throw new Error(j.error); }
  return j;
}

// ---- sortable, searchable lists
const data = { mods: [], seen: [], runs: [] };
const sortBy = { mods: ['name', 1], seen: ['players', -1], runs: ['started_at', -1] };
function sorted(name, rows) {
  const [key, dir] = sortBy[name];
  return rows.slice().sort((a, b) => {
    const x = a[key] ?? '', y = b[key] ?? '';
    return (typeof x === 'number' && typeof y === 'number' ? x - y : String(x).localeCompare(String(y), undefined, { numeric: true, sensitivity: 'base' })) * dir;
  });
}
function head(name, cols, render) {
  const [key, dir] = sortBy[name];
  return '<thead><tr>' + cols.map(([k, label]) => k
    ? '<th class="sort" onclick="resort(' + js(name) + ',' + js(k) + ',' + render + ')">' + esc(label) + (k === key ? (dir > 0 ? ' ▲' : ' ▼') : '') + '</th>'
    : '<th>' + esc(label) + '</th>').join('') + '</tr></thead>';
}
function resort(name, key, render) {
  const cur = sortBy[name];
  sortBy[name] = [key, cur[0] === key ? -cur[1] : 1];
  render();
}
const matches = (q, ...fields) => !q || fields.some((f) => String(f ?? '').toLowerCase().includes(q));

const cats = ['vanilla', 'prepared', 'modded', 'banned'];
// cur = null: an unknown mod, the list starts on a placeholder so any category (also modded) can be picked.
function select(guid, name, cur, note) {
  return '<select class="cat-' + esc(cur || '') + '" onchange="putMod(' + js(guid) + ',' + js(name) + ',this.value,' + js(note || '') + ')">' +
    (cur === null ? '<option value="" selected disabled>classify...</option>' : '') +
    cats.map((c) => '<option' + (c === cur ? ' selected' : '') + '>' + c + '</option>').join('') + '</select>';
}
async function putMod(guid, name, category, note) {
  if (!guid) return;
  const r = await call('PUT', '/mods/' + encodeURIComponent(guid), { name: name || guid, category, note });
  msg('saved ' + guid + ', re-categorised ' + r.recategorised + ' runs'); loadMods();
}
function editMod(guid) {
  const m = data.mods.find((x) => x.guid === guid); if (!m) return;
  $('g').value = m.guid; $('n').value = m.name; $('c').value = m.category; $('note').value = m.note || ''; $('note').focus();
}
async function delMod(btn, guid) {
  if (btn.dataset.armed !== '1') { btn.dataset.armed = '1'; btn.textContent = 'confirm'; return; }
  await call('DELETE', '/mods/' + encodeURIComponent(guid)); loadMods();
}

function renderMods() {
  const q = $('modq').value.trim().toLowerCase(), cat = $('modcat').value;
  const rows = sorted('mods', data.mods.filter((m) => (!cat || m.category === cat) && matches(q, m.guid, m.name, m.note)));
  $('modcount').textContent = rows.length + ' of ' + data.mods.length;
  $('mods').innerHTML = head('mods', [['name', 'Name'], ['guid', 'GUID'], ['category', 'Category'], ['note', 'Note'], [null, '']], 'renderMods') + '<tbody>' +
    (rows.length ? rows.map((m) => '<tr><td>' + esc(m.name) + '</td><td class="guid">' + esc(m.guid) + '</td><td>' + select(m.guid, m.name, m.category, m.note) +
      '</td><td class="dim">' + esc(m.note) + '</td><td style="white-space:nowrap"><button onclick="editMod(' + js(m.guid) + ')">edit</button> <button onclick="delMod(this,' + js(m.guid) + ')">remove</button></td></tr>').join('')
      : '<tr><td class="dim" colspan="5">nothing found</td></tr>') + '</tbody>';
}
function seenShown() {
  const q = $('seenq').value.trim().toLowerCase();
  return sorted('seen', data.seen.filter((m) => matches(q, m.guid, m.name)));
}
function renderSeen() {
  const rows = seenShown();
  $('seencount').textContent = rows.length + ' of ' + data.seen.length;
  $('bulkbtn').dataset.armed = ''; $('bulkbtn').textContent = 'apply';
  $('seen').innerHTML = head('seen', [['name', 'Name'], ['guid', 'GUID'], ['players', 'Players'], ['last_seen', 'Last seen'], [null, 'Classify']], 'renderSeen') + '<tbody>' +
    (rows.length ? rows.map((m) => '<tr><td>' + esc(m.name) + '</td><td class="guid">' + esc(m.guid) + '</td><td>' + m.players + '</td><td class="dim">' +
      esc(new Date(m.last_seen).toISOString().slice(0, 10)) + '</td><td>' + select(m.guid, m.name || m.guid, null, '') + '</td></tr>').join('')
      : '<tr><td class="dim" colspan="5">none</td></tr>') + '</tbody>';
}
// Two clicks: every unknown mod matching the search gets the chosen category.
async function bulk(btn) {
  const rows = seenShown();
  if (!rows.length) return;
  const category = $('bulkcat').value;
  if (btn.dataset.armed !== '1') { btn.dataset.armed = '1'; btn.textContent = 'confirm: ' + rows.length + ' as ' + category; return; }
  const r = await call('PUT', '/mods', { category, mods: rows.map((m) => ({ guid: m.guid, name: m.name || m.guid })) });
  msg('saved ' + r.saved + ' mods as ' + category + ', re-categorised ' + r.recategorised + ' runs'); loadMods();
}
async function loadMods() {
  data.mods = await call('GET', '/mods');
  data.seen = await call('GET', '/mods/seen');
  renderMods(); renderSeen();
}

async function load() {
  await loadMods();
  await ruleSets();
  await builds();
  await periods();
  await runs();
  msg('ok');
}
async function periods() {
  const list = await call('GET', '/periods');
  const sel = $('period'), keep = sel.value;
  sel.innerHTML = list.map((p) => '<option value="' + esc(p.id) + '">' + esc(p.id) + ' - ' + p.runs + ' run(s)' + (p.open ? ', ' + p.open + ' open' : '') + '</option>').join('');
  if (keep && list.some((p) => p.id === keep)) sel.value = keep;
}
async function builds() {
  const d = await call('GET', '/builds');
  const current = d.generations.length ? d.generations[0].id : 1;
  $('builds').innerHTML = '<tr><th>Game version</th><th>Build</th><th>Status</th><th>Generation</th><th>Runs</th><th>Decided</th><th></th></tr>' + (d.builds.length ? d.builds.map((b) =>
    '<tr><td>' + esc(b.game_version) + '</td><td class="dim">' + esc(b.game_hash.slice(0, 12)) + ' / det ' + b.determinism + '</td><td>' + esc(b.status) + '</td><td>' + esc(b.generation ?? '-') +
    '</td><td>' + b.runs + '</td><td class="dim">' + esc(b.decided_by || '') + ' ' + esc(b.evidence || '') + '</td><td>' +
    (b.status === 'pending' ? '<button onclick="decideBuild(this,' + js(b.build_key) + ',' + js('same') + ')">same generation</button> <button onclick="decideBuild(this,' + js(b.build_key) + ',' + js('new') + ')">new generation</button>' : '') +
    '</td></tr>').join('') : '<tr><td class="dim" colspan="7">no builds yet</td></tr>') +
    '<tr><td class="dim" colspan="7">Current generation: ' + current + '</td></tr>';
  const settings = await call('GET', '/settings');
  const mm = settings.find((x) => x.key === 'min_mod_version');
  $('minmod').value = mm ? mm.value : '';
}
// Two clicks, like ban: deciding a build can close the running boards.
async function decideBuild(btn, key, verdict) {
  if (btn.dataset.armed !== '1') { btn.dataset.armed = '1'; btn.textContent = 'confirm ' + verdict; return; }
  const r = await call('POST', '/builds/' + key + '/decide', { verdict });
  msg('build decided, generation ' + r.generation); builds();
}
async function saveMinMod() {
  const v = $('minmod').value.trim();
  $('minmodmsg').textContent = 'saving...';
  try { await call('PUT', '/settings/min_mod_version', { value: v }); } catch (e) { $('minmodmsg').textContent = 'not saved'; return; }
  $('minmodmsg').textContent = 'saved: ' + (v || 'any version'); msg('minimum mod version: ' + (v || 'any'));
}

// ---- rule sets (loadout rules)
let ruleSetRows = [], ruleSetCurrent = {}, editingRuleSet = null;
const DEFAULT_RULES = JSON.stringify({ version: 1, provider: 'casprepared', budget: 150 }, null, 2);
async function ruleSets() {
  const d = await call('GET', '/rule-sets');
  ruleSetRows = d.ruleSets; ruleSetCurrent = d.current;
  const live = new Set(Object.values(ruleSetCurrent).filter((x) => x != null));
  const usedBy = (id) => Object.keys(ruleSetCurrent).filter((p) => ruleSetCurrent[p] === id).join(', ');
  $('rulesets').innerHTML = '<thead><tr><th>Name</th><th>Kind</th><th>Mode</th><th>Dates</th><th>Rules</th><th>Status</th><th></th></tr></thead><tbody>' +
    (ruleSetRows.length ? ruleSetRows.map((r) => {
      let rules = {}; try { rules = JSON.parse(r.rules); } catch (e) {}
      const summary = 'budget ' + (rules.budget ?? 100) + (rules.allowOnly ? ', only ' + Object.keys(rules.prices || {}).length + ' items' : '') + (rules.provider && rules.provider !== 'casprepared' ? ', ' + rules.provider : '');
      return '<tr><td>' + esc(r.name) + '<div class="dim">' + esc(r.description || '') + '</div></td><td>' + (r.starts_on ? 'event' : 'default') + '</td><td>' + esc(r.mode || 'both') +
        '</td><td class="dim">' + esc(r.starts_on ? r.starts_on + ' - ' + (r.ends_on || 'open') : '') + '</td><td class="dim">' + esc(summary) + '</td><td>' +
        (!r.enabled ? '<span class="tag">off</span>' : live.has(r.id) ? '<span class="tag live">now: ' + esc(usedBy(r.id)) + '</span>' : '') +
        '</td><td style="white-space:nowrap"><button onclick="editRuleSet(' + r.id + ')">edit</button> <button onclick="delRuleSet(this,' + r.id + ')">remove</button></td></tr>';
    }).join('') : '<tr><td class="dim" colspan="7">no rule sets: the CasPrepared defaults apply</td></tr>') + '</tbody>';
  if (editingRuleSet === null && !$('rsrules').value) $('rsrules').value = DEFAULT_RULES;
}
function newRuleSet() {
  editingRuleSet = null; $('rsformtitle').textContent = 'New rule set';
  $('rsname').value = ''; $('rsmode').value = ''; $('rsfrom').value = ''; $('rsto').value = ''; $('rsdesc').value = ''; $('rsenabled').checked = true;
  $('rsrules').value = DEFAULT_RULES; $('rsmsg').textContent = '';
}
function editRuleSet(id) {
  const r = ruleSetRows.find((x) => x.id === id); if (!r) return;
  editingRuleSet = id; $('rsformtitle').textContent = 'Edit: ' + r.name;
  $('rsname').value = r.name; $('rsmode').value = r.mode || ''; $('rsfrom').value = r.starts_on || ''; $('rsto').value = r.ends_on || '';
  $('rsdesc').value = r.description || ''; $('rsenabled').checked = !!r.enabled;
  try { $('rsrules').value = JSON.stringify(JSON.parse(r.rules), null, 2); } catch (e) { $('rsrules').value = r.rules; }
  $('rsmsg').textContent = ''; $('rsname').scrollIntoView({ behavior: 'smooth', block: 'center' });
}
async function saveRuleSet() {
  const body = { id: editingRuleSet ?? undefined, name: $('rsname').value.trim(), mode: $('rsmode').value || null, startsOn: $('rsfrom').value || null,
    endsOn: $('rsto').value || null, description: $('rsdesc').value.trim(), enabled: $('rsenabled').checked, rules: $('rsrules').value };
  try { const r = await call('PUT', '/rule-sets', body); editingRuleSet = r.id; $('rsmsg').className = 'ok'; $('rsmsg').textContent = 'saved'; }
  catch (e) { $('rsmsg').className = 'err'; $('rsmsg').textContent = $('status').textContent; return; }
  ruleSets();
}
async function delRuleSet(btn, id) {
  if (btn.dataset.armed !== '1') { btn.dataset.armed = '1'; btn.textContent = 'confirm'; return; }
  await call('DELETE', '/rule-sets/' + id); if (editingRuleSet === id) newRuleSet(); ruleSets();
}

// ---- runs
const REASONS = {
  cheats: 'Cheats or console commands that disable achievements',
  settings_modified: 'Run settings differ from the preset',
  mods_changed_on_resume: 'Mods or game files changed when the save was loaded',
  save_restore: 'Save file restored from a copy',
  resumed_after_period_end: 'Continued after the period ended',
  seed_overridden_by_mod: 'Another mod replaced the seed',
  mods_differ_from_start: 'Mods at the end differ from the start',
  unverified: 'No Steam verification',
  no_checkpoints: 'No layer checkpoints',
  layer_seed_mismatch: 'Layer seed does not follow from the run seed',
  time_went_back: 'In-game time went back between layers',
  implausible_time: 'In-game time ran faster than possible',
  missing_checkpoints: 'Layers missing between checkpoints',
  implausible_depth: 'Depth not plausible for the distance travelled',
  world_mismatch: 'World differs from other players on the same seed',
  layer_replayed: 'A layer was played twice (older save loaded)',
};
function reasonText(r) {
  if (r.startsWith('banned_mod:')) return 'Banned mod: ' + r.slice(11);
  if (r.startsWith('option:')) return 'Unranked option: ' + r.slice(7);
  return REASONS[r] || r;
}
// Local time of this browser, e.g. 2026-12-04 18:05.
const when = (ms) => { if (!ms) return '-'; const d = new Date(ms), p = (n) => String(n).padStart(2, '0');
  return d.getFullYear() + '-' + p(d.getMonth() + 1) + '-' + p(d.getDate()) + ' ' + p(d.getHours()) + ':' + p(d.getMinutes()); };
const reasonsOf = (r) => { try { return JSON.parse(r.unranked_reasons || '[]'); } catch (e) { return []; } };
async function runs() {
  const p = $('period').value;
  data.runs = (await call('GET', '/runs' + (p ? '?period=' + encodeURIComponent(p) : ''))).map((r) => ({ ...r, player: r.persona || r.steam_id, board: r.mode + ' ' + r.difficulty }));
  renderRuns();
}
function renderRuns() {
  const q = $('runq').value.trim().toLowerCase(), only = $('unrankedonly').checked;
  const rows = sorted('runs', data.runs.filter((r) => (!only || !r.ranked) && matches(q, r.player, r.steam_id, r.category, r.status, r.difficulty, reasonsOf(r).map(reasonText).join(' '))));
  $('runcount').textContent = rows.length + ' of ' + data.runs.length;
  $('runs').innerHTML = head('runs', [['player', 'Player'], ['board', 'Board'], ['status', 'Status'], ['category', 'Category'], ['score', 'Score'], ['max_depth', 'Depth'], ['ranked', 'Ranked'], ['started_at', 'Started'], ['finished_at', 'Finished']], 'renderRuns') + '<tbody>' +
    (rows.length ? rows.map((r) => {
      const reasons = reasonsOf(r);
      return '<tr class="run" data-id="' + esc(r.id) + '" onclick="toggleRun(this)"><td>' + esc(r.player) + (r.hidden ? ' <span class="dim">(hidden)</span>' : '') + '</td><td>' + esc(r.board) +
        '</td><td>' + esc(r.status) + '</td><td class="cat-' + esc(r.category) + '">' + esc(r.category) + (r.multiplayer ? ' · MP' : '') + '</td><td>' + esc(r.score) + '</td><td>' +
        esc(Math.floor(r.max_depth || 0)) + ' m</td><td>' + (r.ranked ? '<span class="ok">yes</span>' : '<span class="err">no</span>' + (reasons.length ? ' <span class="dim">(' + reasons.length + ')</span>' : '')) +
        '</td><td class="dim" style="white-space:nowrap">' + esc(when(r.started_at)) + '</td><td class="dim" style="white-space:nowrap">' + esc(when(r.finished_at)) + '</td></tr>';
    }).join('') : '<tr><td class="dim" colspan="9">no runs</td></tr>') + '</tbody>';
}
async function toggleRun(tr) {
  const next = tr.nextElementSibling;
  if (next && next.classList.contains('detail')) { next.remove(); tr.classList.remove('open'); return; }
  tr.classList.add('open');
  const row = document.createElement('tr');
  row.className = 'detail';
  row.innerHTML = '<td colspan="9" class="dim">Loading...</td>';
  tr.after(row);
  const r = data.runs.find((x) => x.id === tr.dataset.id);
  let d;
  try { d = await call('GET', '/runs/' + r.id); } catch (e) { row.firstElementChild.textContent = 'Could not load the run.'; return; }
  const reasons = reasonsOf(r);
  let plugins = [];
  try { plugins = JSON.parse(d.run.plugins || '[]'); } catch (e) {}
  const opts = (() => { try { return JSON.parse(d.run.modded_options || '[]'); } catch (e) { return []; } })();
  const regCat = (g) => (data.mods.find((m) => m.guid === g) || {}).category || 'unknown';
  row.firstElementChild.className = '';
  row.firstElementChild.innerHTML =
    '<div class="cols"><div><b>' + (reasons.length ? 'Why it is not ranked' : 'Ranked') + '</b>' +
    (reasons.length ? '<ul class="reasons">' + reasons.map((x) => '<li>' + esc(reasonText(x)) + ' <span class="dim">' + esc(x) + '</span></li>').join('') + '</ul>' : '<p class="dim">no reasons</p>') +
    '<div class="dim">Started ' + esc(when(r.started_at)) + ', finished ' + esc(when(r.finished_at)) + (r.finished_at ? ' (' + Math.round((r.finished_at - r.started_at) / 60000) + ' min real time)' : '') +
    '<br>Run ' + esc(r.id) + '<br>SteamID ' + esc(r.steam_id) + '<br>Outcome ' + esc(r.outcome || '-') + ', game time ' + Math.floor((r.game_time || 0) / 60) + ' min, played ' + (r.real_time == null ? '?' : Math.floor(r.real_time / 60) + ' min') + ', layers ' + d.layers.length +
    '<br>Mod ' + esc(d.run.mod_version || '?') + ', game ' + esc(d.run.game_version || '?') + '</div>' +
    '<p><button onclick="event.stopPropagation(); hide(' + js(r.id) + ',' + (!r.hidden) + ')">' + (r.hidden ? 'unhide' : 'hide') + ' run</button> ' +
    '<button onclick="event.stopPropagation(); ban(this,' + js(r.steam_id) + ')">ban player</button></p></div>' +
    '<div><b>Mods (' + plugins.length + ')</b><ul class="reasons">' + plugins.map((p) => '<li class="cat-' + esc(regCat(p.guid)) + '">' + esc(p.name || p.guid) + ' <span class="dim">' + esc(p.version || '') + ' · ' + esc(regCat(p.guid)) + '</span></li>').join('') + '</ul>' +
    (opts.length ? '<b>QoL options</b><div class="dim">' + esc(opts.join(', ')) + '</div>' : '') + '</div>' + loadoutHtml(d) + '</div>';
}
function loadoutHtml(d) {
  let issues = [], rules = null;
  try { issues = JSON.parse(d.run.loadout_issues || '[]'); } catch (e) {}
  try { rules = d.run.loadout_rules ? JSON.parse(d.run.loadout_rules) : null; } catch (e) {}
  const buys = d.loadouts || [];
  if (!rules && !buys.length && !issues.length) return '';
  return '<div><b>Loadout</b><div class="dim">Rules: ' + esc(rules ? rules.name : "CasPrepared's defaults") + '</div>' +
    (issues.length ? '<div class="err">Moved to Modded:</div><ul class="reasons">' + issues.map((i) => '<li class="err">' + esc(i) + '</li>').join('') + '</ul>' : '') +
    buys.map((b) => { let x = {}; try { x = JSON.parse(b.delivery); } catch (e) {}
      return '<div class="dim">' + esc(x.kind || '?') + (x.local === false ? ' (other player)' : '') + ', layer ' + ((x.layer ?? 0) + 1) + ': ' + esc(x.cost) + ' of ' + esc(x.budget) + ' - ' +
        esc((x.items || []).map((i) => i.count + 'x ' + i.id).join(', ')) + '</div>'; }).join('') + '</div>';
}
async function hide(id, hidden) { await call('POST', '/runs/' + id + '/hide', { hidden }); runs(); }
// Two clicks: the first arms the button, the second bans.
async function ban(btn, steamId) {
  if (btn.dataset.armed !== '1') { btn.dataset.armed = '1'; btn.textContent = 'confirm ban'; return; }
  await call('POST', '/players/' + steamId + '/ban', { banned: true }); msg('banned ' + steamId); btn.textContent = 'banned';
}
if (token) load();
</script></body></html>`;
