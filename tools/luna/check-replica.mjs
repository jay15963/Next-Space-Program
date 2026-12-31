// Descriptive check for T11/T12. Same PC only. The clock can rewind
// slightly on entry to the emergency pause, so UT alone cannot delimit it.
import assert from 'node:assert/strict'
import {readFileSync} from 'node:fs'
import {pathToFileURL} from 'node:url'

function rows(text) {
  assert(!/ ERROR |resume blocked/.test(text), 'Probe failure')
  const out = []
  for (const line of text.split(/\r?\n/)) {
    const match = line.match(/^([\d.]+) (cmd resume|NEAR|HOLD|M)(?: |$)(.*)$/)
    if (!match) continue
    const [,time,kind,rest] = match
    const [ut,upper,lower,frame] = rest.split(' ',4)
    const fields = Object.fromEntries([...rest.matchAll(/(?:^| )(\w+)=([^ ]+)/g)].map(m => [m[1],m[2]]))
    assert(Number.isFinite(+time) && (!out.length || +time >= out.at(-1).t), 'Wall time reversed')
    out.push({...fields, kind, t:+time, ut:+ut, upper, lower, frame:+frame})
  }
  return out
}
const round = x => +x.toFixed(6)
const holdsBefore = (rows,t) => rows.filter(x => x.kind === 'HOLD' && x.t <= t)
function charge(holds,ref) {
  const last = holds.at(-1)
  assert(last?.n === '12' && last.loaded === 'True' && last.back === 'True' &&
    last.own === 'NSP_KSPB/NSP_KSPB', 'Incomplete handoff')
  const values = []
  for (const x of holds) {
    assert(x.id === ref.id && x.ut === ref.ut && x.incident === ref.incident && +x.scale === 0,
      'Inconsistent pause')
    if (x.loaded !== 'True' || x.n !== '12') continue // unloaded n=0 reports a placeholder
    assert(Number.isFinite(+x.ec) && +x.ec >= 0, 'Invalid frozen charge')
    values.push(+x.ec)
  }
  assert(values.length >= 2, 'No drift coverage')
  const end = values.at(-1)
  return {samples:values.length, first:values[0], last:end, drift:round(end-values[0]),
    range:round(Math.max(...values)-Math.min(...values))}
}

// up is the signed projection of the upper-minus-booster position on
// the upper vehicle's local vertical. Count even repeated-UT frames.
function movement(rows, resume, ut, upper, lower) {
  const near = rows.filter(x => x.kind === 'NEAR' && x.t >= resume)
  const main = [], tail = []
  let prev
  for (const x of near) {
    const s = round(x.ut-ut)
    if (s > 1.25) break
    assert(x.upper === upper && x.lower === lower, 'Unexpected vehicle order or ID')
    assert(Number.isFinite(+x.up) && +x.up > 0 && +x.r >= +x.up-.001, 'Invalid vertical separation')
    assert(Number.isInteger(x.frame) && s >= 0, 'Invalid frame or UT')
    if (prev) {
      const dt = round(x.ut-prev.ut)
      assert(x.frame === prev.frame+1 && dt >= 0 && dt <= .1, 'Missing or reversed frames')
      const step = {frame:x.frame, seconds:s, dt, from:+prev.up, to:+x.up, delta:round(x.up-prev.up)}
      if (s > 0) (s <= 1 ? main : tail).push(step)
    } else assert(s <= .1, 'Missing start of resume')
    prev = x
  }
  assert(main.length >= 10 && main.at(-1).seconds >= .9, 'Incomplete first second')
  const worst = steps => steps.reduce((a,b) => !a || Math.abs(b.delta)>Math.abs(a.delta) ? b : a, null)
  return {steps:main.length, first:round(near[0].ut-ut), last:main.at(-1).seconds,
    end:tail.at(-1)?.seconds, largest:worst(main), followUpTo1250ms:worst(tail)}
}

export function checkReplica(host, returningGuest) {
  const a = rows(host), b = rows(returningGuest)
  const commands = b.filter(x => x.kind === 'cmd resume')
  assert.equal(commands.length,1,'Expected one return command')
  const resume = commands[0].t, ha = holdsBefore(a,resume), hb = holdsBefore(b,resume)
  const ref = hb.at(-1)
  assert(ref?.incident && /^[a-f0-9]{32}$/.test(ref.id) && ref.ut > 0, 'Missing booster ID')
  const ca = charge(ha,ref), cb = charge(hb,ref)
  const pair = x => x.ships.split(',').sort()
  assert.deepEqual(pair(ha.at(-1)), pair(ref), 'Vehicle IDs differ')
  const ids = pair(ref), top = ids.find(id => id !== ref.id)
  assert(ids.length === 2 && ids.includes(ref.id) && /^[a-f0-9]{32}$/.test(top))
  const upper = top.slice(0,8), lower = ref.id.slice(0,8)
  assert.notEqual(upper,lower)
  function firstM(rows, id, n) {
    const x = rows.find(x => x.kind === 'M' && x.t > resume && x.ut > ref.ut+.0005)
    assert(x && x.upper === id && +x.n === n && x.spec === 'False' && x.ut-ref.ut <= .5,
      'Missing first pilot measurement or wrong role')
    return x
  }
  firstM(a,upper,5)
  const first = firstM(b,lower,12)
  assert(Number.isFinite(+first.ec) && +first.ec >= 0, 'Invalid booster charge')
  // M rounds EC to tenths and simulation may already have consumed charge.
  return {ut:ref.ut, host:movement(a,resume,ref.ut,upper,lower),
    guest:movement(b,resume,ref.ut,upper,lower),
    charge:{host:ca, guest:cb, guestMinusHost:round(cb.last-ca.last),
      firstM:+first.ec, firstMSeconds:round(first.ut-ref.ut), firstMMinusGuest:round(first.ec-cb.last),
      withinRounding:Math.abs(first.ec-cb.last) <= .050005}}
}

// Lab probe only. Correlate the guest's outgoing sample with the
// host's actual zero-speed target, not merely the launch of the probe.
export function checkZeroSpeed(host, guest) {
  const cmd = guest.match(/^([\d.]+) cmd resume\b/m)
  assert(cmd, 'Missing resume')
  const frozen = holdsBefore(rows(guest),+cmd[1]).at(-1)
  assert(frozen?.id && frozen.ut > 0)
  const sent = [...guest.matchAll(/^([\d.]+) ZERO SAMPLE ut=([\d.]+) age=([\d.]+) sent=0 actual=([\d.]+) id=(\w+)\s*$/gm)]
  assert(sent.length && sent.every(([,t,u,age,,id]) => +t > +cmd[1] && id === frozen.id &&
    +age > 0 && +age <= .080001 && Math.abs(u - frozen.ut - age) <= .000002), 'Invalid zero injection')
  const observed = []
  for (const line of host.split(/\r?\n/)) {
    const [t,kind,now,id] = line.split(' ',4)
    if (kind !== 'RX' || +t <= +cmd[1] || id !== frozen.id.slice(0,8)) continue
    const f = Object.fromEntries([...line.matchAll(/(?:^| )(\w+)=([^ ]+)/g)].map(m => [m[1],m[2]]))
    if (+f.vel !== 0 || !sent.some(([,ts,u]) => +ts <= +t && Math.abs(u-f.target)<.000006)) continue
    assert(+now > frozen.ut && now-frozen.ut <= 1.5 && +f.heldVel > 20 && +f.lead > 0,
      'Host did not project the observed zero-speed target')
    observed.push(+f.lead)
  }
  assert(observed.length, 'No injected sample observed on host')
  return {sent:sent.length, projected:observed.length, maxLead:Math.max(...observed)}
}

// Bounds for this high-altitude, 1x two-stage fixture only. Keep a
// descriptive mode for comparing previous builds that exceed the limits.
export function requireContinuity({host, guest, charge}) {
  for (const view of [host,guest]) {
    assert(view.last >= .96 && view.end >= 1.20 && view.followUpTo1250ms, 'Missing early or follow-up frames')
    for (const s of [view.largest, view.followUpTo1250ms])
      assert(Math.abs(s.delta) <= 15, 'Vertical separation changed by over 15 m in one frame')
  }
  assert(charge.host.range === 0 && charge.guest.range === 0 &&
    charge.host.last === charge.guest.last && charge.withinRounding, 'Battery handoff mismatch')
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const paths = process.argv.slice(2)
  const injected = paths[0] === '--zero-speed'
  const strict = injected || paths[0] === '--strict'
  if (strict) paths.shift()
  assert(paths.length === 2 && paths[0] !== paths[1], 'Usage: node check-replica.mjs [--strict|--zero-speed] A.log B-return.log')
  const data = paths.map(p => readFileSync(p,'utf8'))
  const result = checkReplica(...data)
  if (injected) result.injection = checkZeroSpeed(...data)
  console.log(JSON.stringify(result,null,2))
  if (strict) requireContinuity(result)
}
