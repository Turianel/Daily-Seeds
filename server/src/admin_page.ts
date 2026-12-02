// Minimal admin page served at /admin. It holds no secrets: the admin token is typed in and kept in
// sessionStorage, and every call goes to the bearer-protected /v1/admin API.

export const ADMIN_PAGE = `<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>Daily Seeds admin</title>
<style>
  body { font: 14px system-ui, sans-serif; margin: 0; padding: 16px; background: #14141a; color: #ddd; }
  h1 { color: #ffc300; font-size: 20px; } h2 { color: #ffc300; font-size: 16px; margin-top: 28px; }
  table { border-collapse: collapse; width: 100%; } td, th { padding: 4px 8px; border-bottom: 1px solid #333; text-align: left; vertical-align: top; }
  input, select, button { font: inherit; background: #222; color: #ddd; border: 1px solid #444; padding: 3px 6px; }
  button { cursor: pointer; } .dim { color: #888; } .err { color: #f66; } .wrap { overflow-x: auto; }
</style></head><body>
<h1>Daily Seeds admin</h1>
<p>Token <input id="token" type="password" size="40"> <button onclick="save()">Use</button> <span id="status" class="dim"></span></p>

<h2>Mod registry</h2>
<p class="dim">vanilla = no effect on the category, prepared = Prepared category (loadout mods), modded = Modded category (default for unknown mods; wins over prepared), banned = unranked. Multiplayer is a separate level of the boards, decided by the session. Changes re-categorise the runs of the last 8 days.</p>
<div class="wrap"><table id="mods"></table></div>
<p>Add / edit: <input id="g" placeholder="GUID" size="40"> <input id="n" placeholder="name"> <select id="c"><option>vanilla</option><option>prepared</option><option>modded</option><option>banned</option></select>
<input id="note" placeholder="note" size="30"> <button onclick="putMod(g.value, n.value, c.value, note.value)">Save</button></p>

<h2>Unknown mods seen in runs</h2>
<div class="wrap"><table id="seen"></table></div>

<h2>Game builds</h2>
<p class="dim">A new game build is decided by comparing its first layer with the current build (same seed, same tiles = minor patch). If there is nothing to compare yet it stays pending (its runs are hidden from boards); decide it here. "New generation" closes the running boards and starts new ones with fresh Daily attempts.</p>
<div class="wrap"><table id="builds"></table></div>
<p>Minimum mod version for ranked runs <input id="minmod" placeholder="e.g. 0.1.0" size="10"> <button onclick="saveMinMod()">Save</button> <span class="dim">empty = any</span> <span id="minmodmsg"></span></p>

<h2>Runs</h2>
<p>Period <select id="period" onchange="runs()"></select> <button onclick="runs()">Reload</button>
 <button onclick="call('POST','/finalise').then(r=>msg('finalised '+r.finalised))">Finalise expired</button></p>
<div class="wrap"><table id="runs"></table></div>

<script>
const $ = (id) => document.getElementById(id);
const esc = (s) => String(s ?? '').replace(/[&<>"']/g, (c) => ({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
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
const cats = ['vanilla', 'prepared', 'modded', 'banned'];
// cur = null: an unknown mod, the list starts on a placeholder so any category (also modded) can be picked.
function select(guid, name, cur, note) {
  return '<select onchange="putMod(' + esc(JSON.stringify(guid)) + ',' + esc(JSON.stringify(name)) + ',this.value,' + esc(JSON.stringify(note || '')) + ')">' +
    (cur === null ? '<option value="" selected disabled>classify...</option>' : '') +
    cats.map((c) => '<option' + (c === cur ? ' selected' : '') + '>' + c + '</option>').join('') + '</select>';
}
async function putMod(guid, name, category, note) {
  if (!guid) return;
  const r = await call('PUT', '/mods/' + encodeURIComponent(guid), { name: name || guid, category, note });
  msg('saved ' + guid + ', re-categorised ' + r.recategorised + ' runs'); load();
}
async function delMod(guid) { await call('DELETE', '/mods/' + encodeURIComponent(guid)); load(); }
async function load() {
  const mods = await call('GET', '/mods');
  $('mods').innerHTML = '<tr><th>GUID</th><th>Name</th><th>Category</th><th>Note</th><th></th></tr>' + mods.map((m) =>
    '<tr><td>' + esc(m.guid) + '</td><td>' + esc(m.name) + '</td><td>' + select(m.guid, m.name, m.category, m.note) + '</td><td class="dim">' + esc(m.note) +
    '</td><td><button onclick="delMod(' + esc(JSON.stringify(m.guid)) + ')">remove</button></td></tr>').join('');
  const seen = await call('GET', '/mods/seen');
  $('seen').innerHTML = '<tr><th>GUID</th><th>Name</th><th>Players</th><th>Classify</th></tr>' + (seen.length ? seen.map((m) =>
    '<tr><td>' + esc(m.guid) + '</td><td>' + esc(m.name) + '</td><td>' + m.players + '</td><td>' + select(m.guid, m.name || m.guid, null, '') + '</td></tr>').join('')
    : '<tr><td class="dim" colspan="4">none</td></tr>');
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
    (b.status === 'pending' ? '<button onclick="decideBuild(this,' + esc(JSON.stringify(b.build_key)) + ',' + esc(JSON.stringify('same')) + ')">same generation</button> <button onclick="decideBuild(this,' + esc(JSON.stringify(b.build_key)) + ',' + esc(JSON.stringify('new')) + ')">new generation</button>' : '') +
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
async function runs() {
  const p = $('period').value;
  const rows = await call('GET', '/runs' + (p ? '?period=' + encodeURIComponent(p) : ''));
  $('runs').innerHTML = '<tr><th>Player</th><th>Mode</th><th>Difficulty</th><th>Status</th><th>Category</th><th>Score</th><th>Depth</th><th>Outcome</th><th>Unranked</th><th></th></tr>' +
    rows.map((r) => '<tr><td>' + esc(r.persona || r.steam_id) + '<br><span class="dim">' + esc(r.steam_id) + '</span></td><td>' + esc(r.mode) + '</td><td>' + esc(r.difficulty) +
      '</td><td>' + esc(r.status) + '</td><td>' + esc(r.category) + (r.multiplayer ? ' · MP' : '') + '</td><td>' + esc(r.score) + '</td><td>' + esc(Math.floor(r.max_depth || 0)) +
      '</td><td>' + esc(r.outcome) + '</td><td class="dim">' + esc(r.ranked ? '' : r.unranked_reasons) + '</td><td>' +
      '<button onclick="hide(' + esc(JSON.stringify(r.id)) + ',' + (!r.hidden) + ')">' + (r.hidden ? 'unhide' : 'hide') + '</button> ' +
      '<button onclick="ban(this,' + esc(JSON.stringify(r.steam_id)) + ')">ban</button></td></tr>').join('');
}
async function hide(id, hidden) { await call('POST', '/runs/' + id + '/hide', { hidden }); runs(); }
// Two clicks: the first arms the button, the second bans.
async function ban(btn, steamId) {
  if (btn.dataset.armed !== '1') { btn.dataset.armed = '1'; btn.textContent = 'confirm ban'; return; }
  await call('POST', '/players/' + steamId + '/ban', { banned: true }); msg('banned ' + steamId); btn.textContent = 'banned';
}
if (token) load();
</script></body></html>`;
