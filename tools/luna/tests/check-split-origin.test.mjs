import test from 'node:test'
import assert from 'node:assert/strict'
import { compareOrigin, verifyOrigin } from '../check-split-origin.mjs'

function trial({offset=0, modify=()=>{}, count=32, repeat=-1, skip=[]}={}) {
  const rows = ['0 LAYOUT UT='+(125+offset).toFixed(3)+
    ' base/True/False[6,7,8,9,10,11,12,13,14,15,16,17] ; top/True/False[1,2,3,4,5]']
  for (let i=0; i<count; ++i) {
    if (skip.includes(i)) continue
    const ut = 125 + offset + .05*(i - (i>=repeat && repeat>=0 ? 1 : 0))
    const pose = {r:8+(ut-125)/4, up:7.85, geom:7.99, roots:12, a:.03, b:.06, before:8}
    modify(pose,i)
    rows.push('0 NEAR '+ut.toFixed(6)+' top base '+(100+i)+' '+
      Object.entries(pose).map(([k,v])=>k+'='+v).join(' '))
  }
  return rows.join('\n')
}
const guest = options=>trial({offset:.07249,...options})

test('a transient after the first second still counts until booster control', ()=>{
  const pilot = '\n1 PILOT base ut=128.900 n=12 own=B upd=B ign=False'
  const host = trial({count:150})
  const run = (frame,delta) => compareOrigin(host,guest({count:150,
    modify(p,i){if (i === frame) p.r += delta}})+pilot)
  verifyOrigin(run(28,.2))
  const reversed = guest({count:150, modify(p,i){if (i===28) p.up = -7.85}})
  assert.throws(()=>verifyOrigin(compareOrigin(host,reversed+pilot)), /Inverted stage/)
  assert.throws(()=>verifyOrigin(run(28,-4.83)), /jump before handoff/)
  assert.throws(()=>verifyOrigin(run(115,5.8)), /around handoff/)
  assert.throws(()=>verifyOrigin(compareOrigin(host,guest()+pilot)), /Missing frames/)
})

test('guest starts between ticks and includes zero-duration frames', ()=>{
  const report = compareOrigin(trial(),guest({repeat:3,modify(p,i){if(i===0) p.up=-7.85}}))
  assert.equal(report.pairs,22)
  assert.equal(report.guest.unique,21)
  assert.equal(report.lagMs,72.49)
  assert(report.metrics.r.max < 1e-10)
  assert.equal(report.metrics.up.guest,-7.85)
  assert.equal(report.metrics.up.initial,15.7)
  verifyOrigin(report)
})

test('the original 3 m reading counts even before the next host tick', ()=>{
  const obs = guest({modify(p,i){if(!i) p.r=3}})
  const stats = compareOrigin(trial(),obs)
  assert(stats.metrics.r.initial > 5)
  assert(stats.guest.step > 5)
  assert.throws(()=>verifyOrigin(stats), /jump/)
  const off = guest({modify(p,i){if(!i) p.r-=1.5}})
  assert.throws(()=>verifyOrigin(compareOrigin(trial(),off)), /Initial/)
})

test('a stale host pose before the guest sees the new vessel still fails', ()=>{
  const a = trial({modify(p,i){if(!i) { p.r=3.0496; p.geom=7.9419; p.a=4.8924 }}})
  const report = compareOrigin(a,guest())
  assert(report.metrics.r.initial < .01)
  assert.throws(()=>verifyOrigin(report), /jump/)
  const stale = trial({modify(p,i){if(!i) { p.r-=.2; p.a=.2 }}})
  assert.throws(()=>verifyOrigin(compareOrigin(stale,guest())), /Stale center/)
})

test('an isolated drift later in the first second is rejected', ()=>{
  const off = guest({modify(p,i){if(i===18) p.r+=2.2}})
  assert.throws(()=>verifyOrigin(compareOrigin(trial(),off)), /First-second/)
})

test('a jump between two poses at the same UT is visible on either screen', ()=>{
  const spike = {repeat:6,modify(p,i){if(i===6) p.r+=4}}
  for (const [a,b] of [[trial(spike),guest()],[trial(),guest(spike)]]) {
    assert.throws(()=>verifyOrigin(compareOrigin(a,b)), /jump/)
  }
})

test('gaps and short traces do not validate even when the measurements match', ()=>{
  for (const bad of [{count:19}, {skip:[7,8,9]}]) {
    assert.throws(()=>verifyOrigin(compareOrigin(trial(bad),guest())),/coverage|Incomplete/)
    assert.throws(()=>verifyOrigin(compareOrigin(trial(),guest(bad))),/coverage|Incomplete/)
  }
})

test('missing origin, extrapolation, invalid values, IDs and instrumentation errors fail', ()=>{
  const a = trial(), b = guest()
  assert.throws(()=>compareOrigin(a,guest({skip:[0]})),/LAYOUT/)
  assert.throws(()=>compareOrigin(b,a),/precedes/)
  assert.throws(()=>compareOrigin(a,b.replace('up=7.85','up=NaN')),/invalid/)
  assert.throws(()=>compareOrigin(a,b.replace('top base','top other')),/pair/)
  assert.throws(()=>compareOrigin(a,b.replace('16,17','16,18')),/Different/)
  assert.throws(()=>compareOrigin(a,b+'\n0 ERROR bad frame'),/Instrumentation/)
})
