// NSP Tandem at 1x. NEAR is emitted on every Update starting in the LAYOUT frame.
// Distances are in metres. Keep repeated UTs because the pose may change between frames.
import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { pathToFileURL } from 'node:url'

const fields = ['r', 'up', 'geom', 'roots', 'a', 'b', 'before']
const us = x => Math.round(1e6 * Number(x))

function read(text) {
  const rows = []
  let split, ids
  for (const line of text.split(/\r?\n/)) {
    assert(!line.includes(' ERROR '), 'Instrumentation error')
    if (line.includes(' LAYOUT ') && line.includes(' ; ') && !ids) {
      const layout = line.match(/ LAYOUT UT=([\d.]+) (.+)$/)
      assert(layout, 'Malformed split layout')
      const ships = layout[2].split(' ; ').map(token => {
        const m = token.match(/^(\w+)\/True\/False\[(\d+(?:,\d+)*)\]$/)
        assert(m, 'Incomplete split layout')
        return {id:m[1], parts:m[2].split(',').sort()}
      }).sort((x,y) => x.parts.length - y.parts.length)
      assert.deepEqual(ships.map(x=>x.parts.length), [5,12])
      assert(new Set(ships.flatMap(x=>x.parts)).size === 17 && ships[0].id !== ships[1].id)
      ids = ships
      split = us(layout[1])
    }
    if (!line.includes(' NEAR ')) continue
    const [, ,ut, upper, lower, frame, ...values] = line.trim().split(/\s+/)
    assert(ids && ids[0].id === upper && ids[1].id === lower, 'NEAR pair differs from LAYOUT')
    const row = {t:us(ut), frame:Number(frame)}
    assert(Number.isSafeInteger(row.t) && Number.isSafeInteger(row.frame), 'Invalid time or frame')
    const last = rows.at(-1)
    if (!last) assert(Math.abs(row.t - split) <= 501, 'First NEAR missing at LAYOUT')
    else assert(row.t >= last.t && row.frame > last.frame, 'Reordered telemetry')
    assert.equal(values.length, fields.length)
    for (const key of fields) {
      const token = values.find(v=>v.startsWith(key+'='))?.split('=')[1]
      assert(token && Number.isFinite(Number(token)), 'Missing or invalid ' + key)
      row[key] = Number(token)
      assert(key === 'up' || row[key] >= 0, 'Negative distance')
    }
    rows.push(row)
  }
  assert(rows.length, 'Missing NEAR telemetry')
  return {rows, ids}
}

function screen(rows, end = rows[0].t + 1e6) {
  const window = rows.filter(x=>x.t <= end)
  let step = 0, gap = 0
  for (let i=1; i<window.length; ++i) {
    step = Math.max(step, Math.abs(rows[i].r - rows[i-1].r))
    gap = Math.max(gap, rows[i].t - rows[i-1].t)
  }
  const tail = rows[window.length]
  if (tail && window.at(-1).t < end) gap = Math.max(gap, tail.t - window.at(-1).t)
  return {frames:window.length, unique:new Set(window.map(x=>x.t)).size, step, gapMs:gap/1000,
    initialCenterError:Math.max(rows[0].a,rows[0].b), covered:rows.at(-1).t >= end}
}

export function compareOrigin(host, guest) {
  const {rows:a, ids} = read(host), {rows:b, ids:other} = read(guest)
  assert.deepEqual(ids, other, 'Different 5+12 vessels')
  assert(a[0].t <= b[0].t, 'Guest origin precedes host coverage')
  const end = b[0].t + 1e6
  const samples = []
  let j = 0
  for (const y of b) {
    if (y.t > a.at(-1).t) break
    // At an exact tie use the last host pose for that UT. Between ticks
    // interpolate from the last pose on the left to the first on the right.
    while (j+1<a.length && a[j+1].t <= y.t) j++
    const lo = a[j], hi = y.t === lo.t ? lo : a[j+1]
    const f = lo === hi ? 0 : (y.t-lo.t)/(hi.t-lo.t)
    const x = Object.fromEntries(fields.map(k=>[k, lo[k]+(hi[k]-lo[k])*f]))
    samples.push({t:y.t, x, y, span:hi.t-lo.t})
  }
  const first = samples.filter(s=>s.t<=end)
  assert(first.length, 'No overlap')
  const metrics = {}
  for (const k of fields) {
    const err = s => Math.abs(s.x[k]-s.y[k])
    const peak = first.reduce((p,c)=>err(c)>err(p) ? c : p)
    metrics[k] = {host:first[0].x[k], guest:first[0].y[k], initial:err(first[0]),
      max:err(peak), peakUT:peak.t/1e6}
  }
  // A short outage can end after the first second, before the pilot takes
  // the booster. Low-rate flight telemetry may miss a brief overlap entirely.
  const pilot = guest.match(/^\S+ PILOT (\w+) ut=([\d.]+) n=12 /m)
  let transfer
  if (pilot) {
    const t = us(pilot[2]), stop = t + 3e6
    assert(pilot[1] === ids[1].id && t > b[0].t, 'Bad handoff marker')
    const coast = samples.filter(s => s.t < t)
    const powered = samples.filter(s => s.t >= t && s.t <= stop)
    const peak = rows => Math.max(...rows.map(s => Math.abs(s.x.r - s.y.r)))
    // The magnitude alone can hide a stage crossing the other and
    // reappearing at the same distance on the opposite side.
    transfer = {coastMax:peak(coast), ignitionMax:peak(powered),
      reversed:coast.some(s => s.x.up * s.y.up < 0 && Math.abs(s.x.up - s.y.up) > 2),
      hostStep:screen(a,t).step, guestStep:screen(b,t).step,
      covered:[a,b].every(rows => {
        const stats = screen(rows,stop)
        return stats.covered && stats.gapMs <= 100
      }) && powered.length > 0 && samples.at(-1).t >= stop}
  }
  return {metrics, transfer, host:screen(a), guest:screen(b), initialUT:b[0].t/1e6,
    lagMs:(b[0].t-a[0].t)/1000, pairs:first.length, overlap:samples.length,
    hostCovered:a.at(-1).t>=end, spanMs:Math.max(...first.map(s=>s.span))/1000}
}

export function verifyOrigin(report) {
  const {host,guest,metrics:{r}} = report
  assert(report.hostCovered && report.pairs === guest.frames && report.spanMs <= 100, 'Host coverage')
  for (const s of [host,guest]) {
    assert(s.covered && s.unique >= 10 && s.gapMs <= 100, 'Incomplete first second')
    assert(s.step < 3, 'Position jump at split')
    assert(s.initialCenterError <= .1, 'Stale center of mass at split')
  }
  assert(r.initial <= 1, 'Initial position discrepancy')
  assert(r.max <= 2, 'First-second position discrepancy')
  if (report.transfer) {
    const t = report.transfer
    assert(t.covered, 'Missing frames around handoff')
    assert(!t.reversed, 'Inverted stage order before handoff')
    assert(Math.max(t.hostStep, t.guestStep) < 3, 'Position jump before handoff')
    assert(t.coastMax <= 2 && t.ignitionMax < 5, 'Position discrepancy around handoff')
  }
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const [a,b,mode] = process.argv.slice(2)
  assert(a && b && (!mode || mode === '--verify'), 'Usage: node check-split-origin.mjs A.log B.log [--verify]')
  const report = compareOrigin(readFileSync(a,'utf8'),readFileSync(b,'utf8'))
  const {metrics,...coverage} = report
  console.table(metrics)
  console.log(coverage)
  if (mode) verifyOrigin(report)
}
