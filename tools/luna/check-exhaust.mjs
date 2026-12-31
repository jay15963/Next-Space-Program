// Only for a tandem flight on the same computer. The first column is the
// monotonic sample time, shared by the two processes. It is not network RTT.
import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { pathToFileURL } from 'node:url'

const pilot = 'NSP_KSP113', guest = 'NSP_KSPB'
function read(text) {
  const rows = []
  for (const line of text.split(/\r?\n/)) {
    assert(!line.includes(' ERROR '), 'Instrumentation error')
    if (!line.includes(' EXHAUST ')) continue
    const [t, , , vessel, ...fields] = line.trim().split(/\s+/)
    const f = Object.fromEntries(fields.map(kv => kv.split('=')))
    assert(['True','False'].includes(f.flame) && Number.isFinite(+t) && +f.part > 0)
    assert(f.type === 'ModuleEngines' && +f.power >= 0 && +f.level >= 0)
    rows.push({t:+t, vessel, part:f.part, owner:f.owner, name:f.name,
      power:+f.power, on:f.flame === 'True', level:+f.level})
  }
  return rows
}

// Compare the same engines on loaded vehicles. The guest loses the distant
// upper stage before orbit insertion. No comparison after unloading.
export function checkExhaust(host, client) {
  const start = Number(host.match(/^([\d.]+) cmd go\s*$/m)?.[1])
  const end = Number(client.match(/^([\d.]+) CONTACT /m)?.[1])
  assert(end > start, 'Incomplete flight')
  const during = r => r.t >= start - .75 && r.t <= end + 1
  const a = read(host).filter(during), b = read(client).filter(during)
  for (const [trace, self] of [[a,pilot],[b,guest]]) {
    for (const r of trace) {
      if (r.owner !== self) assert.equal(r.power, 0, 'Thrust on replica')
      if (r.on) assert(r.level > 0, 'Empty FX group')
      if (r.owner !== self && r.owner !== pilot) assert(!r.on, 'Unexpected remote burn')
    }
  }
  function changes(samples, local, expected) {
    const edges = []
    let prev = false, last
    for (const s of samples) {
      if (last) assert(s.t >= last.t && s.t - last.t < .65, 'Incomplete trace')
      const state = local ? s.power > 0 : s.on
      if (prev !== state) edges.push(s)
      prev = state
      last = s
    }
    assert.equal(edges.length, expected, 'Wrong number of starts and stops')
    return edges
  }
  const results = []
  for (const [name, count] of [['liquidEngine2.v2',2],['liquidEngine3.v2',3]]) {
    const filter = r => r.owner === pilot && r.name === name
    const owned = a.filter(filter), remote = b.filter(filter)
    const ids = new Set([...owned,...remote].map(r=>r.vessel+'/'+r.part))
    assert.equal(ids.size, 1, 'Different vehicle or engine')
    const sent = changes(owned, true, name === 'liquidEngine2.v2' ? 2 : 4)
    const seen = changes(remote, false, count)
    assert(remote[0].t < sent[0].t && remote.at(-1).t >= sent[count-1].t + .5, 'Short trace')
    for (const [i,s] of seen.entries()) {
      const delta = s.t - sent[i].t
      assert(delta > -.25 && delta < .65, 'Delayed effect')
      results.push({name, on:s.on, sampleDeltaMs:+(delta*1000).toFixed(1)})
    }
  }
  const landing = b.filter(r=>r.owner === guest && r.name === 'liquidEngine2.v2')
  const [ignition, stop] = changes(landing, true, 2)
  assert(stop.t < end + .65 && landing.at(-1).t - end > .5, 'Missing shutdown')
  assert(landing.some(r=>r.on && r.power > 0) && !landing.at(-1).on, 'Landing burn')
  return {results, brakingSeconds:+(stop.t - ignition.t).toFixed(2)}
}
if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const [a,b] = process.argv.slice(2)
  assert(a && b, 'Usage: node check-exhaust.mjs A.log B.log')
  console.log(checkExhaust(readFileSync(a,'utf8'), readFileSync(b,'utf8')))
}
