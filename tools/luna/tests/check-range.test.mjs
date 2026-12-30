import test from 'node:test'
import assert from 'node:assert/strict'
import { compareRanges, verifyFlightRange } from '../check-range.mjs'

function trajectory(pilot, error = 0) {
  const samples = [pilot ? '0 PILOT lower ut=12 n=12 own=B' : '0 UPPER 10 h=25000']
  const offset = pilot ? .06 : 0
  for (let i = 0; i <= 300; ++i) {
    const ut = 10 + i/5 + offset
    const after = pilot && ut >= 12
    const distance = 4 + (ut - 10)*2 + (after ? error : 0)
    const [active, peer] = after ? ['lower','upper'] : ['upper','lower']
    samples.push('1 M '+ut+' '+active+' FLYING r='+distance+' peer='+peer+
      '/FLYING/12500/-34000/'+(ut < 52 ? 'True':'False')+'/pilot/pilot/12')
  }
  return samples.join('\n')
}

test('compare at equal UT despite sampling offset', () => {
  const { step, ...windows } = compareRanges(trajectory(false), trajectory(true))
  assert(Math.abs(step.host - .4) < 1e-7 && Math.abs(step.guest - .4) < 1e-7)
  verifyFlightRange({step, ...windows})
  for (const group of Object.values(windows)) assert(group.max < 1e-8)
})
test('detect range error after switching without counting it twice', () => {
  const stats = compareRanges(trajectory(false), trajectory(true,180))
  assert.throws(() => verifyFlightRange(stats), /Disagreement/)
  assert(stats.shared.max < 1e-8)
  assert(Math.abs(stats.early.median-180)<1e-8 && stats.nearby.p95>179)
})
test('a jump on both screens is visible even with nominal agreement', () => {
  const jump = s => s.replace(/ M ([0-9.]+) (\w+) FLYING r=([0-9.]+)/g,
    (row,t,id,r) => Number(t) < 12 ? row : row.replace('r='+r, 'r='+(Number(r)+100)))
  const stats = compareRanges(jump(trajectory(false)),jump(trajectory(true)))
  assert.throws(() => verifyFlightRange(stats), /Position jump/)
  assert(stats.step.host > 100 && stats.step.guest > 100 && stats.early.max < 1e-7)
})
test('fail on missing telemetry, wrong stage or repeated UT', () => {
  const a = trajectory(false), b = trajectory(true)
  assert.throws(() => compareRanges(a,b.replace('PILOT','MISSING')))
  assert.throws(() => compareRanges(a,b.replace('PILOT lower','PILOT other')))
  assert.throws(() => compareRanges(a+'\n'+a,b))
  assert.throws(() => compareRanges(a,b.slice(0,600)))
})
