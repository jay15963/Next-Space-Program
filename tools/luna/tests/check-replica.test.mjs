import assert from 'node:assert/strict'
import test from 'node:test'
import {checkReplica, requireContinuity, checkZeroSpeed} from '../check-replica.mjs'

const top = 'a'.repeat(32), id = 'b'.repeat(32)
function log(guest) {
  const hold = ' HOLD 20 scale=0 incident=7 id='+id+' back=True ships='+top+','+id+
    ' own=NSP_KSPB/NSP_KSPB loaded=True n=12 ec='
  // Host UT overshoots on the way into the pause. Never use this older frame.
  const lines = guest ? [] : ['1 NEAR 20.4 aaaaaaaa bbbbbbbb 12 up=800 r=800']
  lines.push('2'+hold+'100.00000', '3'+hold+(guest ? '100.02500' : '100.00000'))
  if (guest) lines.push('4 cmd resume')
  lines.push('4.01 M 20.040 '+(guest ? 'bbbbbbbb FLYING n=12' : 'aaaaaaaa FLYING n=5')+' spec=False ec=99.7')
  for (let i=1; i<=24; i++) {
    const up = i === 8 ? 340 : i > 20 ? 900 : 100
    lines.push((4+i/20)+' NEAR '+(20+i/20)+' aaaaaaaa bbbbbbbb '+i+' up='+up+' r=999')
  }
  return lines.join('\n')
}

test('keep game-time windows separate and report EC changes without requiring a match', () => {
  const {host,guest,charge} = checkReplica(log(false),log(true))
  assert.equal(host.largest.delta,240)
  assert.equal(guest.largest.seconds,.4)
  assert.equal(guest.followUpTo1250ms.delta,800)
  assert.equal(charge.guest.drift,.025)
  assert.equal(charge.guestMinusHost,.025)
  assert.equal(charge.firstMMinusGuest,-.325)
  assert(!charge.withinRounding)
})

test('require matching zero-speed injection and projection at the receiver', () => {
  const guest = log(true)+'\n5.3 ZERO SAMPLE ut=20.040000 age=0.040000 sent=0 actual=312.24 id='+id
  const host = log(false)+'\n5.4 RX 20.4000 bbbbbbbb lead=112.3 vel=0.00 heldVel=312.56 target=20.04000'
  assert.equal(checkZeroSpeed(host,guest).projected,1)
  for (const bad of [host.replace('lead=112.3','lead=0.00'),host.replace('vel=0.00','vel=312.24'),
    host.replace('heldVel=312.56','heldVel=0'),host.replace('20.04000','20.02000'),log(false)])
    assert.throws(() => checkZeroSpeed(bad,guest))
  assert.throws(() => checkZeroSpeed(host,guest.replace('age=0.040000','age=0.200000')))
})

test('strict profile fails on a discontinuity, incomplete follow-up or a battery mismatch', () => {
  const clean = s => s.replaceAll(/up=\d+/g,'up=100').replace('100.02500','100.00000').replace('ec=99.7','ec=100.0')
  const a = clean(log(false)), b = clean(log(true))
  requireContinuity(checkReplica(a,b))
  for (const bad of [b.replace('8 up=100','8 up=116'), b.replace('22 up=100','22 up=84'),
    b.split('5.15 NEAR')[0], b.replace('ec=100.0','ec=99.0'), b.replaceAll('100.00000','100.01000')])
    assert.throws(() => requireContinuity(checkReplica(a,bad)), {name:'AssertionError'})
})

test('reject missing frames, short coverage, wrong IDs, reversed time or reversed stages', () => {
  const a = log(false), b = log(true)
  for (const invalid of [
    b.replace('20.4 aaaaaaaa','20.1 aaaaaaaa'),
    b.replace('bbbbbbbb 8 up','bbbbbbbb 10 up'),
    b.replace('up=340','up=-1'), b.replace('up=340','up=NaN'),
    b.replace('aaaaaaaa bbbbbbbb','bbbbbbbb aaaaaaaa'),
    b.replace('id='+id,'id='+top), b.split('4.8 NEAR')[0],
    b.replace('ec=99.7','ec=NaN')
  ]) assert.throws(() => checkReplica(a,invalid), {name:'AssertionError'})
  assert.throws(() => checkReplica(b,b))
})
