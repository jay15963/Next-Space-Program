import test from 'node:test'
import assert from 'node:assert/strict'
import {inspectDetachedGuest} from '../check-repeat-return.mjs'

const timeout='[LMP]: Disconnected, reason: Connection timed out'
const series=(count,fn)=>Array.from({length:count},(_,i)=>fn(i)).join('\n')
function loss({paused=false,move=false,explode=false,drift=false}={}) {
  // During a normal loss the first second of local motion is allowed. Once
  // already paused, the clock must stay frozen from the very first sample.
  const connected=series(61,i=>
    (10+i/4)+' UT='+(paused?100:Math.min(100,99+i/4))+' FLIGHT sub=0 scale='+
    (paused||i>=4?0:1)+' paused='+(paused?'True':'False'))
  // On teardown the panel can disappear. Local time must remain stopped.
  const detached=series(25,i=>
    (25.25+i/4)+' UT='+(100+(move?i/4:drift ? .001 : 0))+' FLIGHT sub=-2147483648 scale='+
    (move?1:0)+' paused=False')
  const parts=explode?5:12
  const trace=connected+'\n'+detached+'\n31.30 M 100 bbbbbbbb FLYING n='+parts
  const player=timeout+(explode?'\n'+'part Exploded!!\n'.repeat(7):'')
  return {trace,player,start:10,end:42,pausedUT:paused?100:undefined}
}

test('ordinary link loss freezes locally before timeout',()=>{
  const result=inspectDetachedGuest(loss())
  assert.deepEqual(result.failures,[])
  assert.equal(result.initialUT,100)
  assert.equal(result.finalParts,12)
  assert.equal(result.detachedFrames,25)
  assert.equal(result.detachedSeconds,6)
})
test('same guest drops while paused, panel closes but clock remains frozen',()=>{
  const result=inspectDetachedGuest(loss({paused:true}))
  assert.deepEqual(result.failures,[])
  assert.equal(result.firstLocalAdvance,null)
})
test('second timeout releases local physics while server remains paused',()=>{
  const result=inspectDetachedGuest(loss({paused:true,move:true,explode:true}))
  assert.equal(result.ok,false)
  assert.equal(result.firstLocalAdvance,25.25)
  assert.equal(result.firstAdvanceDetached,true)
  assert.equal(result.explosions,7)
  assert.equal(result.finalParts,5)
  assert.equal(result.finalUT,106)
  assert.match(result.failures.join(),/unauthorized resume/)
  assert.match(result.failures.join(),/local explosion/)
})
test('even 1 ms of UT drift fails without an explosion',()=>{
  assert(!inspectDetachedGuest(loss({paused:true,drift:true})).ok)
})
test('local explosion fails even if UT did not advance',()=>{
  assert(!inspectDetachedGuest(loss({paused:true,explode:true})).ok)
})
test('ordinary motion allowance does not apply to an existing pause',()=>{
  const value=loss()
  value.pausedUT=100
  assert(!inspectDetachedGuest(value).ok)
})
for(const [name,modify] of [
  ['timeout omitted',x=>x.player=''],
  ['disconnect state missing',x=>x.trace=x.trace.replaceAll('sub=-2147483648','sub=0')],
  ['stopped log before timeout',x=>x.trace=x.trace.split('25.25 UT=')[0]],
  ['too little detached coverage',x=>x.trace=x.trace.split('28.25 UT=')[0]],
  ['gap in detached trace',x=>x.trace=x.trace.replace(/26\.25 UT=[\s\S]*?29\.5 UT=/,'29.5 UT=')],
  ['guest reconnected in stale process',x=>x.trace=x.trace.replace('30 UT=100 FLIGHT sub=-2147483648','30 UT=100 FLIGHT sub=0')],
  ['trace overlaps rebound',x=>x.end=30],
  ['new telemetry error',x=>x.trace+='\n31.5 ERROR probe failed']
]) test('reject '+name,()=>{
  const value=loss({paused:true})
  modify(value)
  assert(!inspectDetachedGuest(value).ok)
})
