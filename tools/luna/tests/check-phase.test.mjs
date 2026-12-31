import {test} from 'node:test'
import assert from 'node:assert/strict'
import {compare,firstRelease} from '../check-phase.mjs'

const upper='a'.repeat(32),lower='b'.repeat(32)
const ut=i=>(100+i/50).toFixed(9)
function trace(role,scale=1,change=()=>{},end=750){
  const b=role==='B',session=b?'101001000000000001':'101001000000000003'
  const pre=b?['0.001 GO id='+upper]:['0.001 REJOIN source=101001000000000002 id='+lower,
    '0.002 ARMED 100 id='+lower+' n=12 own=NSP_KSPC upd=NSP_KSPC incident=7 warning=1 source=101001000000000002 session='+session]
  const lines=[...pre,'1.100 PAIR START base='+ut(0)+' role='+role+' incident=7 warning=1 session='+session+' booster='+lower,
    '1.120 RELIEF PROOF role='+role+' active=True incident=7 warning=1']
  if(b)lines.push('1.200 cmd resume 7 1','1.201 QUEUED resume incident=7 warning=1 frames=3 role=B both=True')
  lines.push('1.250 CLOCK 100 role='+role+' session='+session+' incident=0 warning=0')
  for(let i=1;i<=end;i++){
    for(const phase of ['pre','post'])for(const n of [5,12]){
      const top=n===5,pilot=b===top,name=top?'NSP_KSPB':'NSP_KSPC'
      const e=pilot?0:(top?1:-1)*i/100*scale
      const owner=25000+(top?300+i*(i+1)/200:0)
      const f={k:i,frame:20+i,phase,dt:'0.020000',role,id:top?upper:lower,n,root:n+100,
        own:name,upd:name,loaded:'True',packed:'False',active:pilot?'True':'False',body:'Kerbin',
        R:600000,h:owner,agl:owner-2,v:200,com:'0,0,'+owner,
        pos:'0,0,'+(owner+e),phys:'0,0,'+(owner-3+e*0.5)}
      change(f)
      lines.push((2+i/50).toFixed(4)+' PAIR '+ut(i)+' '+Object.entries(f).map(([k,v])=>k+'='+v).join(' '))
    }
  }
  lines.push('18.000 PAIR END ut='+ut(end)+' k='+end+' post='+end+' miss=0')
  return lines.join('\n')
}
const B=trace('B'),C=trace('C')
test('same tick, four dynamic metrics, signs and P95, without reuse of cached h or com',()=>{
  const {flight:f}=compare([B,C])
  assert.equal(f.dynamic,698)
  assert.deepEqual(f.bodies.upperRoot.altitude,{max:7.5,at:15,signed:7.5,p95:7.16})
  assert.equal(f.bodies.boosterPhys.altitude.signed,-3.75)
  assert.equal(f.segments[0].roots.upperMinusOpening.max,0)
  assert.equal(f.segments[0].roots.minusBoosterOpening,1)
})
test('independent windows and strictly common dynamic intervals',()=>{
  const next=trace('C',.5,f=>{
    if(f.k===100&&f.n===5){f.packed='True';f.phys='NA'}
  })
  const {common,next:n}=compare([B,C],[B,next])
  assert.equal(n.complete,false)
  assert.equal(common.n,697)
  assert.deepEqual(common.windows,[[1.06,1.98],[2.02,15]])
  assert.equal(common.upperRoot.altitude.deltaMax,-3.75)
  assert.equal(common.boosterRoot.altitude.deltaMax,0)
})
test('absence before 1.06 stays visible, absence at 1.06 fails',()=>{
  const unloaded=k=>trace('C',1,f=>{
    if(f.k===k&&f.n===5){f.loaded='False';f.root=0;f.com=f.pos=f.phys='NA';f.packed='True'}
  })
  const {flight:f}=compare([B,unloaded(10)])
  assert.equal(f.complete,true)
  assert.equal(f.wholeFlight.complete,false)
  assert.throws(()=>compare([B,unloaded(53)]),/Incomplete dynamic/)
})
test('rejects changed pilot, missing physical witness, failed reacquisition, and shifted UT',()=>{
  const change=(k,v)=>trace('C',1,f=>{if(f.k===55&&f.phase==='post'&&f.n===12)f[k]=v})
  assert.throws(()=>compare([B,change('own','unknown')]),/authority/)
  assert.throws(()=>compare([B,change('phys','NA')]),/dynamic centre/)
  assert.throws(()=>compare([B,C.replace('REJOIN source=101001000000000002','REJOIN source=101001000000000003')]),/Rejoin/)
  assert.throws(()=>compare([B,C.replaceAll('PAIR 102.000000000','PAIR 102.000000001')]),/different post UT/)
})

test('returning booster changes meridian before the dynamic window',()=>{
  const shift=f=>{
    if(f.n!==12 || (f.role==='B' && f.k<23))return
    f.pos='0,-0.04583,'+f.pos.split(',')[2]
  }
  const result=compare([trace('B',1,shift),trace('C',1,shift)]).flight
  assert(result.bodies.boosterRoot.side.max<.001)
  const m=result.arrival
  assert.equal(m.samples,53)
  assert(m.lateral.max>499 && m.lateral.max<501)
  assert.equal(m.hostStep.at,.46)
  assert(m.hostStep.max>499 && m.guestStep.max<.001)
})
test('early loss of the booster cannot silently become a good meridian',()=>{
  const missing=f=>{
    if(f.k!==3 || f.n!==12)return
    Object.assign(f,{loaded:'False',packed:'True',root:0,com:'NA',phys:'NA',pos:'NA'})
  }
  const m=compare([trace('B',1,missing),trace('C')]).flight.arrival
  assert.equal(m.samples,52)
  assert.deepEqual(m.missing,[3])
  assert.equal(m.complete,false)
  assert.equal(m.adjacent,50)
})

test('extended release measures all 91 late ticks, even with a separately reported second pause',()=>{
  const first=trace('B',1,undefined,800), second=trace('C',1,undefined,800)
  const good=firstRelease(first,second)
  assert.equal(good.fullLogResume.valid,true)
  assert.equal(good.initialCoverage.expected,800)
  assert.equal(good.late.samples,91)
  assert.equal(good.late.metrics.boosterPhys.radial.signed,-4)
  const next='\n19.000 BLOCK stale arm, rearm required'
  const observed=firstRelease(first,second+next)
  assert.deepEqual(observed.late,good.late)
  assert.equal(observed.fullLogResume.valid,false)
  assert.throws(()=>firstRelease(first,second.replace('18.000 PAIR END',next+'\n18.000 PAIR END')),/stale arm/)
  assert.throws(()=>firstRelease(first,second+'\n20.000 PAIR START '),/after END/)
  assert.throws(()=>firstRelease(B,C),/END mismatch/)
})
test('extended release rejects an identity change or wrong authority in the final second',()=>{
  const full=trace('B',1,undefined,800)
  for(const key of ['root','own','id']){
    const next=trace('C',1,f=>{if(f.k===769&&f.n===5)f[key]=key==='root'?333:'c'.repeat(32)},800)
    assert.throws(()=>firstRelease(full,next),/identity|authority|mismatch/)
  }
  const interrupted=trace('C',1,f=>{if(f.k===795&&f.n===12)f.packed='True'},800)
  const {late}=firstRelease(full,interrupted)
  assert.equal(late.complete,false)
  assert.equal(late.samples,90)
  assert.deepEqual(late.times,[[14.2,15.88],[15.92,16]])
})

test('only one host acknowledgment for the measured pair may follow the window',()=>{
  const b=trace('B',1,undefined,800),c=trace('C',1,undefined,800)
  const ack='\n18.005 PAIR ACK role=B session=101001000000000001 serial=238 ut=116.000000 elapsed=16.000000 upper='+upper+' booster='+lower
  assert.equal(firstRelease(b+ack,c).late.samples,91)
  for(const bad of [ack+ack,ack.replace(lower,upper),ack.replace('116.','117.'),ack.replace('18.005','17.805')]){
    assert.throws(()=>firstRelease(b+bad,c),/after END|acknowledgment/)
  }
  assert.throws(()=>firstRelease(b,c+ack),/acknowledgment/)
})
