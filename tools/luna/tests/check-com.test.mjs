import test from 'node:test'
import assert from 'node:assert/strict'

import {checkCom, strict} from '../check-com.mjs'

const upper = 'a'.repeat(32), booster = 'b'.repeat(32)
function fixture(guest = true, period = 40, change = x => x, repeat = false) {
  const lines = ['0 NEAR 11.000000 aaaaaaaa bbbbbbbb 1 a=NaN',
    '1 HOLD 10.000000 incident=1 scale=0.000 id='+booster+' back=True ships='+upper+','+booster]
  if (guest) lines.push('2 cmd resume')
  let frame = 10
  for (let ms = 0; ms < 1450; ms += period) {
    const distance = 300 + .372*ms
    for (let n=0; n <= (repeat ? 1 : 0); n++) {
      const sample = change({ms,n,r:distance,geom:distance,roots:distance-4,a:0,b:0})
      lines.push((3+ms/1000)+' NEAR '+(10+ms/1000).toFixed(6)+' aaaaaaaa bbbbbbbb '+frame++
        +' r='+sample.r+' up='+(sample.r-2)+' geom='+sample.geom+' roots='+sample.roots+
        ' a='+sample.a+' b='+sample.b+' before='+sample.r)
    }
  }
  return lines.join('\n')
}

test('Compara o mesmo intervalo de UT com cadências diferentes e movimento rápido', () => {
  const report = checkCom(fixture(false,30), fixture(true,40))
  assert(report.comparison.interpolated > 0)
  assert(report.B.largestVertical.up > 11)
  assert.equal(report.comparison.worstPhysical.BminusA.geom,0)
  assert.equal(report.B.worstMismatch.reportedMinusPhysical,0)
  assert.equal(report.B.worstRootDifference.physicalMinusRoots,0)
  strict(report)
})
test('Atraso de um centro e recuperação em dois passos sem diferença nas raízes', () => {
  const b = fixture(true,40,x=>x.ms <= 1000 ? {...x,r:x.r-7.45,a:7.45} : x)
  const report = checkCom(b)
  const step = report.B.worstMismatch
  assert.equal(step.from,1)
  assert.equal(step.to,1.04)
  assert.equal(step.reportedMinusPhysical,7.45)
  assert.equal(step.physicalMinusRoots,0)
  assert.deepEqual(step.a,[7.45,0])
  assert.throws(()=>strict(report),/tolerância/)
})
test('Atrasos iguais nos dois centros não desaparecem na distância relativa', () => {
  const report = checkCom(fixture(true,40,x=>({...x,a:1,b:1})))
  assert.equal(report.B.worstMismatch.reportedMinusPhysical,0)
  assert.throws(()=>strict(report),/tolerância/)
})
test('Conserva variações sem avanço na UT e o movimento das raízes', () => {
  const report = checkCom(fixture(true,40,x=>x.ms === 1000 && x.n ? {...x,b:3,r:x.r+3,roots:x.roots+2} : x,true))
  assert.equal(report.B.worstMismatch.dt,0)
  assert.equal(report.B.booster.m,3)
  assert.equal(report.B.worstMismatch.reportedMinusPhysical,3)
  assert.equal(report.B.worstRootDifference.physicalMinusRoots,-2)
  assert.throws(()=>strict(report),/tolerância/)
})
test('Rejeita falhas de coleta, par diferente, campo não finito e janelas incompletas', () => {
  const b = fixture()
  for (const corrupted of [b.replace(/.*NEAR 11\.000000 .+ geom=.*\n/, ''),
    b.replace('cmd resume','missing'),b.replace('11.000000 aaaaaaaa bbbbbbbb 35','11.000000 cccccccc bbbbbbbb 35'),
    b.replace('geom=672 ','geom=NaN '),b.split(' NEAR 11.200000')[0], b.replace('11.000000 aaaaaaaa bbbbbbbb 35','10.810000 aaaaaaaa bbbbbbbb 35'),
    b+'\n12 ERROR failure']) {
    assert.notEqual(corrupted,b)
    assert.throws(()=>checkCom(corrupted))
  }
  assert.throws(()=>checkCom(fixture(false).replace('incident=1','incident=2'),b),/incompatíveis/)
})
