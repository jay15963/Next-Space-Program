// Compare distance between the same two centres of mass at a common UT.
// Each stream is sampled on its own clock. Do not pair rows by ordinal.
import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { pathToFileURL } from 'node:url'

function read(text) {
  const samples = []
  let split, take
  for (const line of text.split(/\r?\n/)) {
    if (line.includes(' ERROR ')) throw new Error('Probe reported an error')
    const event = line.match(/ UPPER ([\d.]+) /)
    if (event) split = Number(event[1])
    const pilot = line.match(/ PILOT (\w+) ut=([\d.]+) n=12 /)
    if (pilot) take = { id: pilot[1], ut: Number(pilot[2]) }
    if (!line.includes(' M ') || !line.includes(' peer=')) continue
    const [, , time, id] = line.split(' ')
    const peer = line.match(/ r=([\d.]+) peer=(\w+)\/\w+\/(-?\d+)\/-?\d+\/(True|False)\//)
    assert(peer && line.split(' peer=').length === 2, 'Expected one remote vessel')
    const r = Number(peer[1]), ut = Number(time)
    assert(Number.isFinite(ut) && Number.isFinite(r))
    if (samples.length) assert(ut > samples.at(-1).ut, 'Non-increasing UT')
    samples.push({ut, id, remote: peer[2], loaded: peer[4] === 'True', r})
  }
  return {samples, split, take}
}

function stats(errors) {
  assert(errors.length >= 4, 'Too few pairs')
  const ordered = errors.map(Math.abs).sort((a,b) => a-b)
  const n = ordered.length
  return {
    n,
    median: (ordered[Math.floor((n-1)/2)] + ordered[Math.floor(n/2)]) / 2,
    p95: ordered[Math.ceil(.95*n)-1],
    max: ordered[n-1]
  }
}

// Two clients can agree on a wrong distance after switching focus. Check
// continuity independently on each screen around the grant, before ignition.
// This short window is specific to the powered flight fixture at 1x.
function handoffStep(samples, grant) {
  const rows = samples.filter(x => x.loaded && x.ut >= grant - 1 && x.ut <= grant + .45)
  assert(rows.length >= 4 && rows[0].ut < grant - .4 && rows.at(-1).ut > grant + .15,
    'Missing handoff coverage')
  let max = 0
  for (let i = 1; i < rows.length; ++i) {
    assert(rows[i].ut - rows[i-1].ut <= .45, 'Gap at handoff')
    max = Math.max(max, Math.abs(rows[i].r - rows[i-1].r))
  }
  return max
}

export function compareRanges(reference, other) {
  const {samples:a, split} = read(reference)
  const {samples:b, take} = read(other)
  assert(take && split < take.ut && take.ut - split <= 45, 'No handoff')
  const dt = take.ut
  const groups = { shared: [], first: [], early: [], nearby: [], unloaded: [] }
  let j = 1
  for (const x of a) {
    const t = x.ut - dt
    if (t > 60 || x.ut < split) continue
    while (j < b.length && b[j].ut < x.ut) j++
    if (j === b.length) break
    const lo = b[j-1], hi = b[j]
    if (lo.ut > x.ut || hi.ut - lo.ut > .45 || lo.loaded !== hi.loaded || lo.loaded !== x.loaded) continue
    if (lo.id !== hi.id || lo.remote !== hi.remote) continue
    assert(x.remote === take.id)
    if (t < 0) {
      if (lo.id !== x.id || lo.remote !== x.remote) continue
    } else if (lo.id !== x.remote || lo.remote !== x.id) continue
    const interpolated = lo.r + (hi.r-lo.r)*(x.ut-lo.ut)/(hi.ut-lo.ut)
    const error = x.r - interpolated
    if (t < 0) groups.shared.push(error)
    else if (!x.loaded) groups.unloaded.push(error)
    else {
      if (t < 3) groups.first.push(error)
      if (t >= 0.5 && t < 3) groups.early.push(error)
      if (t < 35) groups.nearby.push(error)
    }
  }
  const errors = Object.fromEntries(Object.entries(groups).map(([name, values]) => [name, stats(values)]))
  return { ...errors, step: { host: handoffStep(a, dt), guest: handoffStep(b, dt) } }
}

// Regression thresholds for this craft and its 1x coast only. Check the
// first seconds and screen continuity separately from the longer window.
export function verifyFlightRange(report) {
  assert(report.first.n >= 10 && report.nearby.n >= 120, 'Sparse in-flight coverage')
  assert(report.first.max < 5, 'Disagreement immediately after the handoff')
  assert(report.nearby.p95 < 5, 'Persistent disagreement during the burn')
  assert(report.step.host < 3 && report.step.guest < 3, 'Position jump during the coast')
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const [a,b,mode] = process.argv.slice(2)
  assert(a && b && (!mode || mode === '--verify'), 'Usage: node check-range.mjs A.log B.log [--verify]')
  const {step,...windows} = compareRanges(readFileSync(a,'utf8'),readFileSync(b,'utf8'))
  console.table(windows)
  console.log("Max distance step (m)", step)
  if (mode === '--verify') verifyFlightRange({ ...windows, step })
}
