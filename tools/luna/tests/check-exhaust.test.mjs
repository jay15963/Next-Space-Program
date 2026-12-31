import assert from 'node:assert/strict'
import test from 'node:test'
import { checkExhaust } from '../check-exhaust.mjs'

function trace(local) {
  const rows = ['1 cmd go']
  const host = 'NSP_KSP113', guest = 'NSP_KSPB'
  function add(i, engine, owner, burning) {
    const power = owner === local && burning ? 30 : 0
    const flame = burning ? 'True' : 'False'
    const ship = owner === host ? 'top' : 'base'
    rows.push([i/5,'EXHAUST',i/5,ship,'part='+engine,'name=liquidEngine'+engine+'.v2',
      'type=ModuleEngines','owner='+owner,'power='+power,'flame='+flame,'level=1.75'].join(' '))
  }
  for (let i=2;i<80;i++) {
    const j = local === host ? i : i-1
    if (i < 22) add(i,2,host,j>=6 && j<18)
    if (i >= 22 && local === guest) add(i,2,guest,i>=52 && i<70)
    if (i < 47 || local === host) add(i,3,host,(j>=25 && j<36) || (j>=40 && j<55))
  }
  rows.push('14 CONTACT 14')
  return rows.join('\n')
}
const a = trace('NSP_KSP113'), b = trace('NSP_KSPB')

test('remote starts, stops, restart and handoff on a loaded pair', () => {
  const report = checkExhaust(a,b)
  assert.deepEqual(report.results.map(r=>r.sampleDeltaMs), [200,200,200,200,200])
  assert.equal(report.brakingSeconds, 3.6)
})
test('missing flame, remote force and missing coverage fail', () => {
  assert.throws(()=>checkExhaust(a,b.replaceAll('flame=True','flame=False')), /starts/)
  assert.throws(()=>checkExhaust(a,b.replace('power=0 flame=True','power=30 flame=True')), /Thrust/)
  assert.throws(()=>checkExhaust(a,b.replace(/^2.* EXHAUST .*$/gm,'')), /Incomplete/)
})
