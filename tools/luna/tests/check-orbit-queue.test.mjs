import test from 'node:test'
import assert from 'node:assert/strict'
import {inspectOrbitQueue} from '../check-orbit-queue.mjs'

const id='ab'.repeat(16)
const trace='217.0000 TAKE abababab ut=13.422 id='+id
const mark=(t,detail)=>'[NSP] split-orbit vessel='+id+' ut='+t+' '+detail
const split='[LMP]: NSP spent split part=42 count=17->5+12'
const begin=mark('10.000000','begin split=9.899999 root=42 center=True lost=False')
const seed=mark('10.000000','seed queued=True r=620000 speed=400')
const physics=mark('10.020000','physical queued=True center=True kinematic=False pos=620000 vel=400 vD=350 sma=317000 ecc=0.995 body=1')
const applied=mark('10.020000','applied source=9.959999 queuedFirst=True')
const menu='[LMP]: NSP spent applied part=42'
const focus='[FLIGHT GLOBALS]: Switching To Vessel NSP Tandem Lab Probe --------'
const lost=mark('13.442000','lost context')
const log=[split,begin,seed,physics,applied,menu,focus,lost].join('\n')
const check=(text,tr=trace)=>inspectOrbitQueue(tr,text)

test('same-tick physical state before applied, lost context only after takeover',()=>{
  const proof=check(log.replaceAll('\n','\r\n'))
  assert.equal(proof.status,'passed')
  assert.equal(proof.seedToAppliedMs,20)
  assert.equal(proof.sourceOffsetMs,60)
  assert.equal(proof.appliedBeforeTakeMs,3402)
  assert.equal(proof.lostAfterApplied,true)
  assert.equal(check(log.replace(lost,'')).ok,true)
})

test('queuedFirst and physical do not prove queued seed',()=>{
  for(const changed of [log.replace(seed,''),log.replace('seed queued=True','seed queued=False'),'']){
    const result=check(changed)
    assert.equal(result.ok,false)
    assert.equal(result.status,'inconclusive')
  }
})

for(const [label,from,to] of [
  ['wrong GUID',id,'cd'.repeat(16)],['wrong part','root=42','root=9'],
  ['initially lost','lost=False','lost=True'],['no center','center=True','center=False'],
  ['duplicate field','queued=True','queued=False queued=True'],
  ['NaN speed','speed=400','speed=NaN'],['infinite axis','sma=317000','sma=Infinity'],
  ['other SOI','body=1','body=4'],['kinematic','kinematic=False','kinematic=True'],
  ['unbound trajectory','ecc=0.995','ecc=1'],['no physics',physics,''],
  ['reversed UT','10.020000','9.990000'],['stale target','source=9.959999','source=9.899997'],
  ['stale context',physics,mark('10.020000','lost context')+'\n'+physics],
  ['invalid target',lost,mark('10.020000','invalid target source=9.000000')],
  ['not queued','queuedFirst=True','queuedFirst=False'],['unapplied',applied,''],
  ['repeated',applied,applied+'\n'+applied],
  ['wrong event order',physics+'\n'+applied,applied+'\n'+physics],
  ['menu before position',applied+'\n'+menu,menu+'\n'+applied],
  ['pilot before menu',menu+'\n'+focus,focus+'\n'+menu],
  ['unexpected SOI event',lost,'[LMP]: NSP stop soi'],
]){
  test(label,()=>{
    assert.ok(log.includes(from))
    assert.equal(check(log.replace(from,to)).status,'failed')
  })
}

test('TAKE has rounded UT to milliseconds, not QPC',()=>{
  assert.equal(check(log,trace.replace('13.422','10.019')).status,'failed')
  assert.equal(check(log,trace.replace('13.422','10.020')).ok,true)
})

test('missing queue cannot hide invalid state or a context loss before application',()=>{
  const noQueue=log.replace(seed,'')
  assert.equal(check(noQueue.replace(physics,mark('10.020000','lost context'))).status,'failed')
  assert.equal(check(noQueue.replace('vel=400','vel=-Infinity')).status,'failed')
})
