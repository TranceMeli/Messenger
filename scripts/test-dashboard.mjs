// Erzeugt docs/test-dashboard.html aus den Ergebnisdateien eines Testlaufs.
// Aufruf: node scripts/test-dashboard.mjs <Ordner mit backend.trx, web.json, pkg-*.json, e2e.json> [Ausgabedatei, Standard docs/test-dashboard.html]
// Ergebnisse erzeugen:
//   Backend:  dotnet test backend/.build-tmp/Messenger.Tests.dll --logger "trx;LogFileName=backend.trx" --results-directory <Ordner>
//   Web/Pakete: npx vitest run --reporter=json --outputFile=<Ordner>/web.json  (in apps/web, bzw. pkg-<name>.json je Paket)
//   E2E:      PLAYWRIGHT_JSON_OUTPUT_NAME=<Ordner>/e2e.json npx playwright test --reporter=json,list
import { readFileSync, readdirSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { execSync } from 'node:child_process'
import { stripVTControlCharacters } from 'node:util'
import { fileURLToPath } from 'node:url'

const dir = process.argv[2]
const outFile = process.argv[3]
if (!dir) throw new Error('Ordner mit den Ergebnisdateien angeben.')
const root = fileURLToPath(new URL('..', import.meta.url))
const esc = (s) =>
  String(s).replace(
    /[&<>"]/g,
    (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' })[c],
  )
const read = (f) => readFileSync(join(dir, f), 'utf8')
const secs = (ms) =>
  ms >= 60000
    ? `${Math.floor(ms / 60000)} min ${Math.round((ms % 60000) / 1000)} s`
    : `${(ms / 1000).toFixed(1).replace('.', ',')} s`

// ---- Backend (trx)
const trx = read('backend.trx')
const defs = new Map()
for (const block of trx.split('<UnitTest ').slice(1)) {
  const id = block.match(/ id="([^"]+)"/)?.[1]
  const cls = block.match(/className="([^"]+)"/)?.[1]
  if (id && cls) defs.set(id, cls)
}
const results = [...trx.matchAll(/<UnitTestResult [^>]*?>/g)].map((m) => {
  const a = (n) => m[0].match(new RegExp(`${n}="([^"]*)"`))?.[1]
  const [h, mi, s] = (a('duration') ?? '0:0:0').split(':')
  return {
    id: a('testId'),
    name: a('testName'),
    outcome: a('outcome'),
    ms: (Number(h) * 3600 + Number(mi) * 60 + parseFloat(s)) * 1000,
  }
})
const byClass = new Map()
for (const r of results) {
  const cls = (defs.get(r.id) ?? 'Sonstige')
    .split('.')
    .slice(-1)[0]
    .replace(/Tests?$/, '')
  const e = byClass.get(cls) ?? { pass: 0, fail: 0, skip: 0, ms: 0 }
  if (r.outcome === 'Passed') e.pass++
  else if (r.outcome === 'Failed') e.fail++
  else e.skip++
  e.ms += r.ms
  byClass.set(cls, e)
}
const be = {
  pass: results.filter((r) => r.outcome === 'Passed').length,
  fail: results.filter((r) => r.outcome === 'Failed').length,
}
be.skip = results.length - be.pass - be.fail
be.total = results.length
const beTimes = trx.match(/<Times [^>]*start="([^"]+)"[^>]*finish="([^"]+)"/)
be.ms = beTimes ? new Date(beTimes[2]) - new Date(beTimes[1]) : 0
const slowest = [...results].sort((a, b) => b.ms - a.ms).slice(0, 8)

// ---- Einzelne Tests für die Detailansicht: [Ebene, Gruppe, Titel, Status, ms]
const details = []
const short = (n) => String(n).replace(/^.*[\\/](apps|packages)[\\/]/, '$1/')
for (const r of results) {
  const full = defs.get(r.id) ?? 'Sonstige'
  details.push([
    'Backend',
    full.split('.').slice(-1)[0],
    r.name.replace(full + '.', ''),
    r.outcome === 'Passed' ? 'pass' : r.outcome === 'Failed' ? 'fail' : 'skip',
    Math.round(r.ms),
  ])
}

// ---- Vitest
const vitest = (f, layer) => {
  const j = JSON.parse(read(f))
  for (const t of j.testResults)
    for (const a of t.assertionResults ?? [])
      details.push([
        layer,
        short(t.name),
        a.fullName ?? a.title,
        a.status === 'passed' ? 'pass' : a.status === 'failed' ? 'fail' : 'skip',
        Math.round(a.duration ?? 0),
      ])
  return {
    pass: j.numPassedTests,
    fail: j.numFailedTests,
    skip: j.numPendingTests + j.numTodoTests,
    total: j.numTotalTests,
    files: j.testResults.length,
    ms: Math.max(...j.testResults.map((t) => t.endTime)) - j.startTime,
  }
}
const web = vitest('web.json', 'Web-App')
const pkgs = readdirSync(dir)
  .filter((f) => /^pkg-.*\.json$/.test(f))
  .map((f) => ({ name: f.slice(4, -5), ...vitest(f, 'Pakete') }))
const pk = pkgs.reduce(
  (a, p) => ({
    pass: a.pass + p.pass,
    fail: a.fail + p.fail,
    skip: a.skip + p.skip,
    total: a.total + p.total,
  }),
  { pass: 0, fail: 0, skip: 0, total: 0 },
)

// ---- Playwright
const pw = JSON.parse(read('e2e.json'))
const specs = []
const walk = (s, file) => {
  for (const sp of s.specs ?? []) {
    const t = sp.tests?.[0]
    const rs = t?.results ?? []
    specs.push({
      file,
      title: sp.title,
      status: t?.status ?? 'unknown',
      ms: rs.reduce((a, r) => a + r.duration, 0),
      retries: Math.max(0, rs.length - 1),
      error: stripVTControlCharacters(
        (rs.at(-1)?.errors ?? []).map((e) => e.message).join('\n') ||
          (rs.at(-1)?.error?.message ?? ''),
      )
        .split('\n')
        .slice(0, 14)
        .join('\n'),
    })
  }
  for (const c of s.suites ?? []) walk(c, file)
}
for (const s of pw.suites) walk(s, s.file ?? s.title)
const e2eFiles = new Map()
for (const s of specs) {
  const e = e2eFiles.get(s.file) ?? { pass: 0, fail: 0, skip: 0, flaky: 0, ms: 0 }
  if (s.status === 'expected') e.pass++
  else if (s.status === 'skipped') e.skip++
  else if (s.status === 'flaky') e.flaky++
  else e.fail++
  e.ms += s.ms
  e2eFiles.set(s.file, e)
}
const e2e = {
  total: specs.length,
  pass: specs.filter((s) => s.status === 'expected').length,
  skip: specs.filter((s) => s.status === 'skipped').length,
  flaky: specs.filter((s) => s.status === 'flaky').length,
  ms: pw.stats?.duration ?? 0,
}
e2e.fail = e2e.total - e2e.pass - e2e.skip - e2e.flaky
for (const sp of specs)
  details.push([
    'E2E',
    String(sp.file),
    sp.title,
    sp.status === 'expected' ? 'pass' : sp.status === 'skipped' ? 'skip' : 'fail',
    Math.round(sp.ms),
  ])
const failures = specs.filter((s) => !['expected', 'skipped'].includes(s.status))

// ---- Summe
const layers = [
  { name: 'Backend', tool: 'xUnit · PostgreSQL', ...be },
  { name: 'Web-App', tool: 'Vitest · jsdom', ...web },
  { name: 'Pakete', tool: 'Vitest · 5 Pakete', ...pk, ms: pkgs.reduce((a, p) => a + p.ms, 0) },
  { name: 'Ende zu Ende', tool: 'Playwright · Chromium', ...e2e },
]
const sum = (k) => layers.reduce((a, l) => a + (l[k] ?? 0), 0)
const total = sum('total'),
  pass = sum('pass'),
  fail = sum('fail'),
  skip = sum('skip'),
  flaky = e2e.flaky
const duration = sum('ms')
const ok = fail === 0
const git = (c) => {
  try {
    return execSync(c, { cwd: root }).toString().trim()
  } catch {
    return '?'
  }
}
const commit = git('git rev-parse --short HEAD')
const dirty = git('git status --porcelain')
  .split('\n')
  .filter((l) => l && !/^\?\? (\.claude|project)\//.test(l)).length
const now = new Date()
const stamp = new Intl.DateTimeFormat('sv-SE', {
  dateStyle: 'short',
  timeStyle: 'short',
  timeZone: 'Europe/Berlin',
}).format(now)
const ci = process.env.GITHUB_ACTIONS === 'true'
const runUrl = ci
  ? `${process.env.GITHUB_SERVER_URL}/${process.env.GITHUB_REPOSITORY}/actions/runs/${process.env.GITHUB_RUN_ID}`
  : ''
const branch = process.env.GITHUB_REF_NAME ?? git('git rev-parse --abbrev-ref HEAD')
const pct = (a, b) => (b ? (Math.floor((a / b) * 1000) / 10).toFixed(1).replace('.', ',') : '0')

const bar = (l) => {
  const w = (n) => (l.total ? (n / l.total) * 100 : 0)
  return `<div class="bar" role="img" aria-label="${l.pass} bestanden, ${l.fail} fehlgeschlagen, ${l.skip} übersprungen"><i class="p" style="width:${w(l.pass)}%"></i><i class="f" style="width:${w(l.fail)}%"></i><i class="s" style="width:${w(l.skip)}%"></i></div>`
}
const classes = [...byClass.entries()]
  .sort((a, b) => b[1].pass + b[1].fail - (a[1].pass + a[1].fail))
  .slice(0, 14)
const maxC = Math.max(...classes.map(([, v]) => v.pass + v.fail + v.skip))
const e2eRows = [...e2eFiles.entries()].sort((a, b) => b[1].ms - a[1].ms)
const maxE = Math.max(...e2eRows.map(([, v]) => v.ms), 1)

const e2eReportLink = ci
  ? '<p class="meta">Playwright-Bericht mit Schritten und Bildern: <a href="e2e-report/">E2E-Bericht öffnen</a></p>'
  : ''
const html = `<!doctype html>
<html lang="de">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>WeeOo · Test-Dashboard</title>
<style>
:root{--app:#f5f7fa;--surface:#fff;--surface2:#eef1f5;--line:#d6dde7;--fg:#17243a;--fg2:#526176;--primary:#f4b72f;--soft:#fff1c7;--soft-fg:#684a0a;--ok:#23845b;--ok-bg:#e4f5ec;--ok-fg:#17613f;--bad:#c73535;--bad-bg:#fce8e8;--warn:#a96708;--skip:#a5afbd}
@media (prefers-color-scheme:dark){:root{--app:#101827;--surface:#17243a;--surface2:#21334d;--line:#2f4466;--fg:#f2f5f9;--fg2:#b4c0d0;--soft:#45391f;--soft-fg:#f8c94f;--ok:#3cc08b;--ok-bg:#16382c;--ok-fg:#8fe0bd;--bad:#ef6b6b;--bad-bg:#40202a;--skip:#6c7b91}}
*{box-sizing:border-box}body{margin:0;background:var(--app);color:var(--fg);font:15px/1.5 system-ui,Segoe UI,sans-serif}
main{max-width:1100px;margin:0 auto;padding:32px 20px 64px}
header{display:flex;flex-wrap:wrap;gap:16px;align-items:center;justify-content:space-between;margin-bottom:24px}
h1{margin:0;font-size:26px;display:flex;align-items:center;gap:12px}h1 .logo{width:40px;height:40px;border-radius:12px;background:var(--primary);display:grid;place-items:center;font-weight:800;font-size:17px;color:#17243a}
.meta{color:var(--fg2);font-size:13px}.meta a{color:var(--fg)}.meta code{background:var(--surface2);padding:1px 6px;border-radius:4px}
h2{font-size:16px;margin:32px 0 12px;letter-spacing:.02em}
.status{display:inline-flex;align-items:center;gap:8px;padding:8px 16px;border-radius:999px;font-weight:700;font-size:14px;background:${ok ? 'var(--ok-bg)' : 'var(--bad-bg)'};color:${ok ? 'var(--ok-fg)' : 'var(--bad)'}}
.kpis{display:grid;grid-template-columns:repeat(auto-fit,minmax(150px,1fr));gap:12px}
.card{background:var(--surface);border:1px solid var(--line);border-radius:10px;padding:16px}
.kpi b{display:block;font-size:30px;line-height:1.1}.kpi span{color:var(--fg2);font-size:13px}
.kpi.ok b{color:var(--ok)}.kpi.bad b{color:var(--bad)}
.layer{display:grid;grid-template-columns:150px 1fr 150px;gap:16px;align-items:center;padding:12px 0;border-top:1px solid var(--line)}.layer:first-child{border-top:0}
.layer small{display:block;color:var(--fg2);font-size:12px}.layer .n{text-align:right;font-variant-numeric:tabular-nums}
.bar{display:flex;height:14px;border-radius:7px;overflow:hidden;background:var(--surface2)}.bar i{display:block;height:100%}.bar .p{background:var(--ok)}.bar .f{background:var(--bad)}.bar .s{background:var(--skip)}
.row{display:grid;grid-template-columns:200px 1fr 90px;gap:12px;align-items:center;padding:5px 0;font-size:14px}.row .v{text-align:right;color:var(--fg2);font-variant-numeric:tabular-nums}
.row .t{height:10px;border-radius:5px;background:var(--surface2);overflow:hidden}.row .t i{display:block;height:100%;background:var(--primary)}
.cols{display:grid;grid-template-columns:1fr 1fr;gap:16px}@media(max-width:800px){.cols{grid-template-columns:1fr}.layer,.row{grid-template-columns:1fr}.layer .n,.row .v{text-align:left}}
table{width:100%;border-collapse:collapse;font-size:14px}td,th{padding:6px 8px;text-align:left;border-top:1px solid var(--line)}th{color:var(--fg2);font-weight:600;font-size:12px}td.r{text-align:right;font-variant-numeric:tabular-nums}
.pill{display:inline-block;padding:1px 8px;border-radius:999px;font-size:12px;font-weight:600;background:var(--ok-bg);color:var(--ok-fg)}.pill.bad{background:var(--bad-bg);color:var(--bad)}
.legend{display:flex;gap:16px;font-size:12px;color:var(--fg2);margin-top:8px}.legend i{display:inline-block;width:10px;height:10px;border-radius:3px;margin-right:6px}
.filters{display:flex;flex-wrap:wrap;gap:8px;align-items:center;margin-bottom:12px}.filters input,.filters select{background:var(--surface2);color:var(--fg);border:1px solid var(--line);border-radius:6px;padding:6px 10px;font:inherit}.filters input{flex:1;min-width:200px}.pill.skip{background:var(--surface2);color:var(--fg2)}#more{margin-top:12px;background:var(--surface2);color:var(--fg);border:1px solid var(--line);border-radius:6px;padding:8px 16px;font:inherit;cursor:pointer}td{word-break:break-word}.note{background:var(--soft);color:var(--soft-fg);border-radius:10px;padding:12px 16px;font-size:14px;margin-top:24px}
</style>
</head>
<body><main>
<header>
  <div>
    <h1><span class="logo">WO</span>Test-Dashboard</h1>
    <div class="meta">Stand ${stamp} · Branch <code>${esc(branch)}</code> · Commit <code>${esc(commit)}</code>${dirty && !ci ? ` + ${dirty} geänderte Dateien` : ''} · ${ci ? `GitHub Actions, <a href="${esc(runUrl)}">Lauf ansehen</a>` : 'lokal'}, echtes PostgreSQL</div>
  </div>
  <div class="status">${ok ? '✅ Freigabe empfohlen' : '❌ Fehler offen'}</div>
</header>

<section class="kpis" aria-label="Kennzahlen">
  <div class="card kpi"><b>${total}</b><span>Tests gesamt</span></div>
  <div class="card kpi ${ok ? 'ok' : ''}"><b>${pass}</b><span>bestanden (${pct(pass, total - skip)} %)</span></div>
  <div class="card kpi ${fail ? 'bad' : ''}"><b>${fail}</b><span>fehlgeschlagen</span></div>
  <div class="card kpi"><b>${skip}</b><span>übersprungen</span></div>
  <div class="card kpi"><b>${flaky}</b><span>flaky</span></div>
  <div class="card kpi"><b>${secs(duration)}</b><span>Laufzeit (Summe)</span></div>
</section>

<h2>Ergebnisse nach Ebene</h2>
<section class="card">
${layers.map((l) => `<div class="layer"><div><b>${l.name}</b><small>${l.tool}</small></div><div>${bar(l)}</div><div class="n"><b>${l.pass}</b> / ${l.total}<small>${secs(l.ms)}</small></div></div>`).join('\n')}
<div class="legend"><span><i style="background:var(--ok)"></i>bestanden</span><span><i style="background:var(--bad)"></i>fehlgeschlagen</span><span><i style="background:var(--skip)"></i>übersprungen</span></div>
</section>

<div class="cols">
<section><h2>Backend nach Testklasse</h2><div class="card">
${classes
  .map(([n, v]) => {
    const t = v.pass + v.fail + v.skip
    return `<div class="row"><span>${esc(n)}</span><div class="t"><i style="width:${(t / maxC) * 100}%"></i></div><span class="v">${v.pass}/${t}</span></div>`
  })
  .join('\n')}
</div></section>
<section><h2>E2E nach Datei (Dauer)</h2><div class="card">
${e2eRows.map(([n, v]) => `<div class="row"><span>${esc(String(n).replace(/\.spec\.ts$/, ''))}</span><div class="t"><i style="width:${(v.ms / maxE) * 100}%"></i></div><span class="v">${secs(v.ms)}</span></div>`).join('\n')}
</div></section>
</div>

<div class="cols">
<section><h2>Pakete</h2><div class="card"><table><tr><th>Paket</th><th>Tests</th><th>Status</th></tr>
${pkgs.map((p) => `<tr><td>${esc(p.name)}</td><td class="r">${p.pass}/${p.total}</td><td><span class="pill ${p.fail ? 'bad' : ''}">${p.fail ? p.fail + ' Fehler' : 'grün'}</span></td></tr>`).join('\n')}
</table></div></section>
<section><h2>Langsamste Backend-Tests</h2><div class="card"><table><tr><th>Test</th><th>Dauer</th></tr>
${slowest.map((r) => `<tr><td>${esc(r.name.length > 60 ? r.name.slice(0, 58) + '…' : r.name)}</td><td class="r">${secs(r.ms)}</td></tr>`).join('\n')}
</table></div></section>
</div>

<h2>Offene Fehler</h2>
<section class="card">${failures.length ? `<table><tr><th>Datei</th><th>Test</th><th>Status</th></tr>${failures.map((f) => `<tr><td>${esc(f.file)}</td><td>${esc(f.title)}${f.error ? `<pre style="margin:6px 0 0;white-space:pre-wrap;font-size:12px;color:var(--fg2)">${esc(f.error)}</pre>` : ''}</td><td><span class="pill bad">${esc(f.status)}</span></td></tr>`).join('')}</table>` : '<p style="margin:0">Keine offenen Fehler. 🎉</p>'}</section>

<h2>Alle Tests</h2>
<section class="card" id="all">
  <div class="filters">
    <input id="q" type="search" placeholder="Suchen (Name, Datei, Klasse)" aria-label="Tests durchsuchen">
    <select id="layer" aria-label="Ebene"><option value="">Alle Ebenen</option><option>Backend</option><option>Web-App</option><option>Pakete</option><option>E2E</option></select>
    <select id="state" aria-label="Status"><option value="">Alle Status</option><option value="fail">fehlgeschlagen</option><option value="skip">übersprungen</option><option value="pass">bestanden</option></select>
    <select id="order" aria-label="Sortierung"><option value="">Reihenfolge</option><option value="slow">Langsamste zuerst</option></select>
    <span id="count" class="meta"></span>
  </div>
  <table id="rows"><thead><tr><th>Ebene</th><th>Gruppe</th><th>Test</th><th>Status</th><th>Dauer</th></tr></thead><tbody></tbody></table>
  <button id="more" type="button" hidden>Mehr anzeigen</button>
</section>
${e2eReportLink}
<script>
const D = ${JSON.stringify(details).replace(/</g, '\\u003c')}
const S = { pass: ['bestanden', ''], fail: ['fehlgeschlagen', ' bad'], skip: ['übersprungen', ' skip'] }
const $ = (id) => document.getElementById(id)
let shown = 100, list = D
const fmt = (ms) => (ms >= 1000 ? (ms / 1000).toFixed(1).replace('.', ',') + ' s' : ms + ' ms')
function render() {
  const q = $('q').value.toLowerCase(), l = $('layer').value, st = $('state').value
  list = D.filter((r) => (!l || r[0] === l) && (!st || r[3] === st) && (!q || (r[1] + ' ' + r[2]).toLowerCase().includes(q)))
  if ($('order').value === 'slow') list = [...list].sort((a, b) => b[4] - a[4])
  $('count').textContent = list.length + ' von ' + D.length + ' Tests'
  const tb = $('rows').tBodies[0]
  tb.replaceChildren(...list.slice(0, shown).map((r) => {
    const tr = document.createElement('tr')
    for (const [i, v] of [[0, r[0]], [1, r[1]], [2, r[2]]]) { const td = document.createElement('td'); td.textContent = v; tr.append(td) }
    const ts = document.createElement('td'), sp = document.createElement('span')
    sp.className = 'pill' + S[r[3]][1]; sp.textContent = S[r[3]][0]; ts.append(sp); tr.append(ts)
    const td = document.createElement('td'); td.className = 'r'; td.textContent = fmt(r[4]); tr.append(td)
    return tr
  }))
  $('more').hidden = list.length <= shown
}
for (const id of ['q', 'layer', 'state', 'order']) $(id).addEventListener('input', () => { shown = 100; render() })
$('more').addEventListener('click', () => { shown += 200; render() })
render()
</script>

<div class="note">Übersprungen: ${e2e.skip} E2E-Tests laufen nur auf Anfrage, weil sie Dateien schreiben (Screenshots und Abnahmelauf). ${ci ? 'Wird bei jedem Push auf main neu erzeugt.' : 'Lokaler Lauf.'} Es gibt noch keine Trendkurve.</div>
</main></body></html>
`
writeFileSync(outFile ?? join(root, 'docs', 'test-dashboard.html'), html)
console.log(
  JSON.stringify({
    total,
    pass,
    fail,
    skip,
    flaky,
    duration,
    layers: layers.map((l) => [l.name, l.pass, l.total, l.ms]),
  }),
)
