// T11/T12. Inputs remain independent. QPC seconds order events between
// processes on the lab PC. Only game UT must freeze during the incident.
import assert from 'node:assert/strict'
import {readFileSync} from 'node:fs'
import {pathToFileURL} from 'node:url'

function one(list, label) {
  assert.equal(list.length, 1, 'Expected one ' + label)
  return list[0]
}
function trace(text) {
  const records = []
  assert(!/ ERROR |resume blocked|arm blocked/.test(text), 'Probe failure')
  for (const line of text.split(/\r?\n/)) {
    const hit = line.match(/^([\d.]+) (CUT MARK|UPPER|PILOT|ARMED|HOLD|CHECK|NEAR|cmd resume|M|UT=)(.*)$/)
    if (!hit) continue
    const [,time,kind,detail] = hit
    const [value, next] = detail.trim().split(' ',2)
    const fields = Object.fromEntries([...detail.matchAll(/(?:^| )(\w+)=([^ ]+)/g)].map(m => [m[1],m[2]]))
    assert(!records.length || +time >= records.at(-1).t, 'Non-monotonic trace')
    records.push({...fields, t:+time, kind, value, next, detail})
  }
  return (kind, filter = () => true) => records.filter(r => r.kind === kind && filter(r))
}
const near = (a,b) => Math.abs(a-b) <= .00002
const span = rows => rows.at(-1).t - rows[0].t
function frozen(rows, seconds, label, frames = [], pair) {
  assert(rows.length >= 2 && span(rows) >= seconds, 'Insufficient frozen flight for ' + label)
  const first = rows[0], stalls = []
  for (const [i,r] of rows.entries()) {
    assert(+r.scale === 0 && +r.value === +first.value, 'Clock motion during ' + label)
    if (!i || r.t - rows[i-1].t <= 1) continue
    // A blocked main thread may stop producing wall-clock samples while
    // tearing down the socket. Require consecutive Unity frame numbers
    // across the entire gap, with frozen UT and unchanged vehicle geometry.
    const left = frames.findLastIndex(x => x.t <= rows[i-1].t)
    const right = frames.findIndex(x => x.t >= r.t)
    assert(left >= 0 && right > left && rows[i-1].t - frames[left].t < .05 &&
      frames[right].t - r.t < .05, 'Unobserved interval during ' + label)
    const numbers = [], base = frames[left]
    for (const x of frames.slice(left,right+1)) {
      const [ut,upper,lower,number] = x.detail.trim().split(' ')
      assert(lower === (pair ? pair.lower : first.id) && upper === base.next &&
        (!pair || upper === pair.upper) && Number.isInteger(+number) &&
        (!numbers.length || +number === numbers.at(-1)+1) && ut === base.value &&
        Math.abs(+ut-first.value) < .0001 && +x.r > 0 && x.r === base.r &&
        +x.roots > 0 && x.roots === base.roots, 'Discontinuity during ' + label)
      numbers.push(+number)
    }
    stalls.push({seconds:r.t-rows[i-1].t, firstFrame:numbers[0], lastFrame:numbers.at(-1)})
  }
  return stalls
}
// UT is periodic. Only the host may substitute NEAR as extra clock and
// geometry evidence, and only for the entire pause of this exact pair.
// NEAR's two short IDs mean upper (5 parts), booster (12), in that order.
// No per-frame force, battery or fuel readings are inferred from these rows.
function hostEvidence(paused, frames, hold, resume, ut, id) {
  const upper = paused[0]?.id, lower = id.slice(0,8)
  const stalls = frozen(paused,20,'host',frames,{upper,lower})
  if (!stalls.length) return {kind:'ut-only',stalls}
  const ships = hold[0].ships?.split(',') ?? []
  const other = ships.find(guid => guid !== id)
  assert(ships.length === 2 && ships.includes(id) && /^[0-9a-f]{32}$/.test(other) &&
    other.slice(0,8) === upper && upper !== lower && hold.every(row => {
      const ids = row.ships?.split(',')
      return ids?.length === 2 && ids.includes(other) && ids.includes(id)
    }), 'Unproven host vessel pair')
  const first = frames[0], last = frames.at(-1)
  assert(frames.length >= 2 && first.t >= hold[0].t && first.t - hold[0].t < .05 &&
    last.t <= resume && resume - last.t < .05, 'Incomplete host NEAR coverage')
  let firstFrame, lastFrame
  for (const x of frames) {
    const [time, a, b, number] = x.detail.trim().split(' ')
    assert(a === upper && b === lower && time === first.value && +time === ut &&
      /^[1-9]\d*$/.test(number) && Number.isSafeInteger(+number) &&
      (lastFrame === undefined || +number === lastFrame+1) &&
      ['r','roots','geom','up'].every(k => Number.isFinite(+x[k]) &&
        (k === 'up' || +x[k] > 0) && x[k] === first[k]), 'Broken host NEAR sequence')
    firstFrame ??= +number
    lastFrame = +number
  }
  return {kind:'ut+near',stalls,frames:frames.length,firstFrame,lastFrame,
    startLag:first.t-hold[0].t,endLead:resume-last.t}
}
function tanks(row) {
  const list = row.lfParts.split(',').map(pair => pair.split('='))
  assert(list.length === 2 && new Set(list.map(([id]) => id)).size === 2 &&
    near(+list[0][1] + +list[1][1], row.LF), 'Invalid booster tanks')
  return new Map(list)
}
function serverEvents(host, id) {
  const lines = host.replace(/([0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12})/gi,
    guid => guid.replaceAll('-','')).split(/\r?\n/)
  let pos = -1
  function expect(re) {
    pos = lines.findIndex((s,i) => i > pos && re.test(s))
    assert(pos >= 0, 'Missing or unordered ' + re.source)
    return lines[pos].match(re)
  }
  const lock = action => new RegExp('NSP_KSPB ' + action + ' lock Control - ' + id + ' - NSP_KSPB')
  expect(lock('acquired'))
  const [,incident,ut] = expect(/emergency (\d+) vessel=True ut=([\d.]+)/)
  const begin = pos
  expect(/n=2 ut=[\d.]+ rate=0 /)
  expect(/NSP_KSPB .*Connection timed out/)
  expect(lock('released'))
  expect(/n=2 ut=[\d.]+ rate=0 /)
  expect(lock('acquired'))
  const resume = expect(/resumed incident=(\d+) ut=([\d.]+)/)
  assert(resume[1] === incident && resume[2] === ut, 'Resumed another incident or UT')
  const frames = lines.slice(begin,pos).map(s => s.match(/ n=(\d+) ut=([\d.]+) rate=(\d+)/)).filter(Boolean)
  assert(frames.some(f => f[1] === '1') && frames.every(f => f[2] === ut && f[3] === '0'), 'Host clock advanced')
  assert.equal(expect(/n=2 ut=([\d.]+) rate=1 /)[1],ut)
  return {incident, ut:+ut}
}

// Descriptive only. Peer heights are logged in whole metres. Compare at
// common game times, never by raw wall time or across a launch/loading gap.
export function compareAltitude(view, pilot, ut) {
  const errors = []
  let flat = 0, since, height, lastOver20 = null
  for (const r of view) {
    const s = +r.value
    if (!(s > ut && s < ut+15)) continue
    const remote = r.peer?.split('/')
    if (remote?.[1] !== 'FLYING' || remote[4] !== 'True') continue
    if (height !== remote[2]) { height = remote[2]; since = s }
    flat = Math.max(flat, s-since)
    const lo = pilot.findLast(x => x.next === remote[0] && +x.value > ut && +x.value <= s)
    const hi = pilot.find(x => x.next === remote[0] && +x.value > s && +x.value < ut+15)
    if (!lo || !hi || !(+hi.value > +lo.value) || hi.value-lo.value >= .45) continue
    const error = Math.abs(+lo.h + (hi.h-lo.h)*(s-lo.value)/(hi.value-lo.value) - height)
    assert(Number.isFinite(error))
    errors.push(error)
    if (error > 20) lastOver20 = s-ut
  }
  if (!errors.length) return null
  errors.sort((a,b) => a-b)
  return {pairs:errors.length, flat, max:errors.at(-1), median:
    (errors[Math.floor((errors.length-1)/2)] + errors[Math.floor(errors.length/2)])/2, lastOver20}
}

export function checkReturn(host, json, pilotA, firstB, returnB, player) {
  const a = trace(pilotA), old = trace(firstB), back = trace(returnB)
  const link = json.trim().split(/\r?\n/).map(line => JSON.parse(line))
  const event = name => one(link.filter(x => x.event === name),name)
  const start = event('outage-start').start, cut = event('outage-end'), rebound = event('guest-rebound').at
  assert(event('ready').disconnect && cut.start === start && cut.end-start > 20 &&
    cut.droppedUp > 0 && cut.droppedDown > 0 && rebound >= cut.end, 'Incomplete bidirectional cut')
  const upper = one(a('UPPER'),'separation'), mark = one(old('CUT MARK'),'cut marker')
  const id = mark.id
  assert(/^[0-9a-f]{32}$/.test(id) && +mark.n === 12 && +mark.LF > 0 && +mark.Ox > 0)
  const short = id.slice(0,8)
  function pilot(rows) {
    const p = one(rows('PILOT', r => r.n === '12'),'booster pilot')
    assert(p.value === short && p.own === 'NSP_KSPB' && p.upd === 'NSP_KSPB', 'Wrong booster or pilot')
    return p.t
  }
  const before = pilot(old), after = pilot(back)
  // The pilot creates the file just before it writes CUT MARK.
  assert(upper.t < before && before < mark.t && before < start &&
    start >= mark.t-.02 && start <= mark.t+1, 'Cut before handoff or missing trigger')
  const {incident,ut} = serverEvents(host,id)
  const resume = one(back('cmd resume'),'resume').t, armed = one(back('ARMED'),'arming')
  assert(rebound < armed.t && armed.t < resume && resume < after && armed.id === id &&
    +armed.n === 12 && +armed.value === ut && armed.own === 'NSP_KSPB' && armed.upd === 'NSP_KSPB',
    'Control not confirmed before resume')
  // KSP can show the correct saved altitude while the orbit places its
  // centre of mass underground. Compare the last independent calculations.
  const reading = rows => rows('CHECK', r => r.t >= rebound && r.t <= resume && r.id === id).at(-1)
  const home = reading(a), guest = reading(back)
  assert(home && guest && [home,guest].every(r => +r.value === ut && +r.orbit > 0 &&
    Math.abs(r.root - r.alt) < 2 && Math.abs(r.CoM - r.orbit) < 2) &&
    Math.abs(home.orbit - guest.orbit) < 2 && Math.abs(home.vel - guest.vel) < .1,
    'Inconsistent orbit before resume')
  const prop = r => near(r.LF,mark.LF) && near(r.Ox,mark.Ox)
  const hold = a('HOLD')
  assert(hold.length && start < hold[0].t && hold[0].t < cut.end && hold[0].back === 'False')
  assert([...hold,...back('HOLD')].every(r => r.id === id && r.incident === incident &&
    +r.scale === 0 && +r.value === ut && (+r.n !== 12 || prop(r))), 'Wrong frozen booster or propellant')
  assert(hold.some(r => r.t >= rebound && r.t < resume && r.back === 'True') &&
    back('HOLD',r => r.t >= rebound && r.t < resume && r.back === 'True' &&
      r.own === 'NSP_KSPB/NSP_KSPB' && r.n === '12' && prop(r)).length, 'No returned owner')
  const paused = a('UT=',r => r.t >= hold[0].t && r.t < resume && r.next === 'FLIGHT')
  const hostEvidenceRows = a('NEAR',r => r.t >= hold[0].t && r.t < resume)
  const hostCoverage = hostEvidence(paused,hostEvidenceRows,hold,resume,ut,id)
  const first = paused[0]
  assert(first.t-hold[0].t < 1 && resume-paused.at(-1).t < 1 && Math.abs(first.value-ut) < .0001 &&
    +first.force > 0 && +first.fuel > 0 && Number.isFinite(+first.power) && paused.every(r => r.paused === 'True' && r.id === first.id &&
    r.fuel === first.fuel && r.force === first.force && r.power === first.power), 'Host fuel, power, force or pause changed')
  const owner = r => r.next === short && r.n === '12' && r.detail.includes(' NSP_KSPB/NSP_KSPB spec=False ')
  const initial = old('M', r => r.t >= before && r.t <= mark.t && owner(r)).at(-1)
  const returned = back('M',r => r.t >= after && owner(r))[0]
  assert(initial && returned && returned.t-after < 1 && prop(initial) && prop(returned) &&
    initial.lfParts && returned.lfParts && +initial.thrust === 0 && +returned.thrust === 0,
    'Changed booster tanks or missing takeover')
  const restored = tanks(returned)
  for (const [tank, amount] of tanks(initial)) assert(near(amount,restored.get(tank)), 'Changed tank quantity')

  // Require the actual former client's Player.log, not only server success.
  const stackView = player.indexOf('Switching To Vessel NSP Tandem Lab --')
  assert(stackView >= 0 && player.indexOf('Switching To Vessel NSP Tandem Lab Probe', stackView) > stackView &&
    player.replaceAll('-','').includes(id),
    'Wrong detached guest player log')
  assert(!/Exploded!!|blast awesomeness|vessel [^\r\n]* crashed/i.test(player), 'Explosion on isolated guest')
  const isolated = old('UT=',r => r.t >= start && r.t < cut.end && r.next === 'FLIGHT')
  const stopped = isolated.findIndex(r => +r.scale === 0)
  assert(stopped >= 0 && isolated[stopped].t-start <= 2, 'No prompt local flight freeze')
  const local = isolated.slice(stopped)
  assert(local.every(r => r.id === short && near(r.fuel,mark.LF)), 'Changed flight or fuel during local freeze')
  const stalls = frozen(local,4,'isolated guest',old('NEAR'))
  // Before the pause the local clock can overshoot the frozen UT.
  const afterResume = r => r.t > resume && +r.value > ut + .0005
  const A = a('M',afterResume), B = back('M',afterResume)
  return {incident,ut,stalls,hostCoverage,cutSeconds:cut.end-start,hostSeconds:span(paused),
    seenByGuest:compareAltitude(B,A,ut), seenByHost:compareAltitude(A,B,ut),
    orbitA:+home.orbit, orbitB:+guest.orbit, speedB:+guest.vel,
    cutAfterControl:start-before, hostDelay:hold[0].t-start, hostReads:paused.length,
    freezeDelay:local[0].t-start,isolatedSeconds:span(local), isolatedReads:local.length,
    hostFuel:+first.fuel,hostForce:+first.force,boosterLF:+mark.LF,boosterOx:+mark.Ox}
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const paths = process.argv.slice(2)
  assert(paths.length === 6 && new Set(paths).size === 6,
    'Usage: node check-emergency-return.mjs host.log link.jsonl A.log oldB.log newB.log oldB-player.log')
  console.dir(checkReturn(...paths.map(p => readFileSync(p,'utf8'))),{depth:null})
}
