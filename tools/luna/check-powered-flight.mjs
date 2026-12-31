// Offline review of the two NSP Tandem lab traces and the isolated host snapshots.
// Flight IDs are compared at every reported composition change, including packing.
import assert from 'node:assert/strict'
import { readFileSync, readdirSync } from 'node:fs'
import { join } from 'node:path'
import { pathToFileURL } from 'node:url'

const same = (a, b) => assert.deepEqual([...a].sort(), [...b].sort())
const near = (a, b) => assert.ok(Math.abs(a - b) <= 0.00002, 'Resource mismatch: ' + a + ' vs ' + b)
const sum = list => list.reduce((a, b) => a + b, 0)
function frames(text) {
  const samples = [], layouts = []
  for (const line of text.split(/\r?\n/)) {
    assert(!line.includes(' ERROR '), 'Instrumentation error')
    if (line.includes(' LAYOUT ')) {
      const ships = [...line.matchAll(/([0-9a-f]{8})\/(?:True|False)\/(?:True|False)\[([\d,]+)\]/g)]
      assert.equal(ships.map(m => m[0]).join(' ; '), line.replace(/^.* LAYOUT UT=[\d.]+ /, '').trim(), 'Malformed layout')
      layouts.push(ships.map(m => ({ id: m[1], ids: m[2].split(',') })))
    }
    if (!line.includes(' M ')) continue
    const [, , ut, id, state, stage, count, locks, ...rest] = line.trim().split(/\s+/)
    const sample = { ut: Number(ut), id, state, locks }
    for (const pair of [stage, count, ...rest]) {
      const at = pair.indexOf('=')
      const value = pair.slice(at + 1)
      sample[pair.slice(0, at)] = value && Number.isFinite(Number(value)) ? Number(value) : value
    }
    assert(Number.isFinite(sample.ut) && sample.chute === '', 'Missing UT or parachute present')
    samples.push(sample)
  }
  assert(layouts.length && samples.length, 'Missing telemetry')
  return { layouts, samples }
}

function validateLayouts({layouts}, stack, split) {
  let separated = false
  for (const ships of layouts) {
    if (ships.length === 2) separated = true
    const expected = separated ? split : [stack]
    same(ships.map(v => v.id), expected.map(v => v.id))
    for (const ship of ships) same(ship.ids, expected.find(v => v.id === ship.id).ids)
  }
  assert(separated, 'No two independent vehicles')
}

function checkSaved(text, vehicle, last) {
  assert(text.match(/^sit = (\w+)/m)?.[1] === last.state, 'Unexpected saved situation')
  same([...text.matchAll(/^\s*uid = (\d+)/gm)].map(m => m[1]), vehicle.ids)
  assert(!text.includes('ModuleParachute'), 'Parachute on vehicle')
  for (const [key, name] of [['LF', 'LiquidFuel'], ['Ox', 'Oxidizer']]) {
    const entries = [...text.matchAll(new RegExp('name = ' + name + '\\s+amount = ([^\\s]+)', 'g'))]
    assert.equal(entries.length, vehicle.ids.length === 5 ? 1 : 2)
    near(sum(entries.map(m => Number(m[1]))), last[key])
  }
  if (last.state === 'ORBITING') {
    const axis = Number(text.match(/^\s*SMA = (.+)/m)?.[1])
    const ecc = Number(text.match(/^\s*ECC = (.+)/m)?.[1])
    assert(ecc >= 0 && ecc < 1 && axis * (1 - ecc) > 670000, 'Unsafe saved orbit')
  }
}

export function checkFlight(a, b, saved) {
  const A = frames(a), B = frames(b)
  const stack = A.layouts[0][0]
  const split = A.layouts.find(s => s.length === 2)
  assert(split, 'Missing split')
  const upper = split.find(v => v.id === stack.id)
  const booster = split.find(v => v.id !== stack.id)
  assert(upper?.ids.length === 5 && booster?.ids.length === 12)
  assert(new Set(stack.ids).size === 17 && stack.ids.length === 17)
  same([...upper.ids, ...booster.ids], stack.ids)
  for (const trace of [A, B]) validateLayouts(trace, stack, split)

  const pad = A.samples.find(x => x.state === 'PRELAUNCH' && x.crew === 2 && x.n === 17)
  const lift = A.samples.find(x => x.n === 17 && x.thrust > 0 && x.v > 2 && x.crew === 2)
  const pre = A.samples.findLast(x => x.n === 17)
  const sep = A.samples.find(x => x.n === 5)
  const take = B.samples.find(x => x.n === 12 && x.spec === 'False' && x.locks === 'NSP_KSPB/NSP_KSPB')
  assert(pad && lift && pre && sep && take && pad.ut < lift.ut && lift.ut < pre.ut && pre.ut < sep.ut)
  assert([pad,lift,pre,sep].every(x => x.id === stack.id && x.locks === 'NSP_KSP113/NSP_KSP113' && x.spec === 'False'))
  assert(pad.LF === 900 && pad.Ox === 1100 && pad.thrust === 0 && pad.h < 100)
  assert(B.samples.some(x => x.id === stack.id && x.n === 17 && x.crew === 2 && x.ut <= lift.ut))
  assert(pre.thrust === 0 && sep.h > 0 && sep.h < 70000 && sep.q > 0 && sep.v > 0)
  assert(take.id === booster.id && take.ut > sep.ut && take.ut < sep.ut + 45)
  for (const key of ['LF', 'Ox']) {
    assert(pad[key] > pre[key])
    near(pre[key], sep[key] + take[key])
  }

  const fuelByTank = x => x.lfParts.split(',').map(s => s.split('='))
  const before = fuelByTank(pre), after = [...fuelByTank(sep), ...fuelByTank(take)]
  for (const [sample, ship] of [[pre,stack], [sep,upper], [take,booster]]) {
    const tanks = fuelByTank(sample)
    assert(tanks.every(([id]) => ship.ids.includes(id)))
    near(sum(tanks.map(([, amount]) => Number(amount))), sample.LF)
  }
  assert.equal(new Set(before.map(([id]) => id)).size, 3)
  same(before.map(([id]) => id), after.map(([id]) => id))
  for (const [id, quantity] of before) {
    assert(stack.ids.includes(id))
    near(Number(quantity), Number(after.find(([key]) => key === id)[1]))
  }
  const burn = B.samples.find(x => x.id === booster.id && x.thrust > 0 && x.v < -2 && x.agl > 0)
  const ground = B.samples.find(x => x.id === booster.id && x.state === 'LANDED')
  const F = A.samples.at(-1), G = B.samples.at(-1)
  assert(burn && ground && take.ut < burn.ut && burn.ut < ground.ut, 'Missing landing burn')
  const lastAir = B.samples.findLast(x => x.id === booster.id && x.ut < ground.ut)
  assert(lastAir && lastAir.state === 'FLYING' && lastAir.vel < 3 && ground.ut - lastAir.ut < 0.5)
  assert(lastAir.pitch > 85 && lastAir.leg === '1.0,1.0,1.0,1.0' && lastAir.thrust > 0)
  const controls = (s, pilot, v) => s.id === v.id && s.n === v.ids.length &&
    s.fi === 'True' && Number.isFinite(s.tol) && s.spec === 'False' && s.locks === pilot + '/' + pilot
  for (const s of [take, burn, lastAir, ground]) assert(controls(s, 'NSP_KSPB', booster))
  const rest = B.samples.filter(s => s.ut >= ground.ut + 2 && s.ut <= ground.ut + 10)
  assert(rest.length > 10 && rest[0].ut < ground.ut + 2.6 && rest.at(-1).ut > ground.ut + 9.4)
  for (const [i,s] of rest.entries()) {
    assert(i === 0 || (s.ut - rest[i - 1].ut > 0 && s.ut - rest[i - 1].ut <= 0.6))
    assert(controls(s, 'NSP_KSPB', booster) && s.state === 'LANDED' && s.pitch > 85 && s.vel < 0.1 && s.thrust === 0)
  }
  assert(G.state === 'LANDED' && Math.abs(G.v) < 0.1 && G.vel < 0.1 && G.pitch > 85 && G.thrust === 0)
  assert(G.ut - ground.ut >= 10, 'Insufficient time at rest')
  assert(F.state === 'ORBITING' && F.pe > 70000 && F.ap >= F.pe && F.thrust === 0)
  assert(A.samples.some(x => x.id === upper.id && x.n === 5 && x.thrust > 0 && x.ut > take.ut && x.ut < ground.ut))
  assert(A.samples.some(x => controls(x, 'NSP_KSP113', upper) && x.state === 'ORBITING' && x.pe > 70000 && x.ap >= x.pe && Math.abs(x.ut - ground.ut) < 0.5))
  for (const [v, start, end, pilot] of [[upper, sep, F, 'NSP_KSP113'], [booster, take, G, 'NSP_KSPB']]) {
    assert(controls(end, pilot, v))
    for (const key of ['LF','Ox']) assert(end[key] > 0 && end[key] < start[key])
    const files = Object.keys(saved).filter(f => f.startsWith(v.id))
    assert.equal(files.length, 1)
    checkSaved(saved[files[0]], v, end)
  }
  assert.equal(Object.keys(saved).length, 2)
  return { separation: sep.h, handoff: +(take.ut - sep.ut).toFixed(3), periapsis: F.pe,
    apoapsis: F.ap, brakeAGL: burn.agl, lastAirSpeed: lastAir.vel, pitch: G.pitch,
    landedSeconds: +(G.ut - ground.ut).toFixed(1), upperLF: F.LF, boosterLF: G.LF }
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const [a, b, dir, reconnected] = process.argv.slice(2)
  assert(a && b && dir, 'Usage: node check-powered-flight.mjs A.log B.log Universe/Vessels [B-return.log]')
  const saved = {}
  const first = readFileSync(a,'utf8')
  const ids = new Set(frames(first).layouts[0][0].ids)
  for (const file of readdirSync(dir).filter(f => f.endsWith('.txt'))) {
    const text = readFileSync(join(dir, file), 'utf8')
    const overlaps = [...text.matchAll(/^\s*uid = (\d+)/gm)].some(m => ids.has(m[1]))
    if (overlaps || /^name = NSP Tandem Lab/m.test(text)) saved[file] = text
  }
  // Check both full sessions, including any layout changes on the isolated
  // client. check-emergency-return separately verifies the pause and handoff.
  const guest = [b, reconnected].filter(Boolean).map(file => readFileSync(file, 'utf8')).join('\n')
  console.log(checkFlight(first, guest, saved))
}
