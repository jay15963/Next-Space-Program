import {test} from 'node:test'
import assert from 'node:assert/strict'
import {audit} from '../check-clock-pair.mjs'

const id='a'.repeat(32),sB='90071992547409920',sC='90071992547409921'
function source(role,opt={}){
  const B=role==='B',session=B?sB:sC
  const rows=[]
  function add(t,line){rows.push({t,line})}
  if(B){
    add(1.15,'GO id='+id)
    add(3.65,'SEP-HIT edge=in frame=222 id='+id)
    add(3.651,'SEP-HIT edge=out frame=222 id='+'b'.repeat(32))
  }
  const d=opt.offset??(B?0:.03),du=opt.skew??(B?0:.04)
  for(let i=0;i<=15;i++){
    if(opt.omit?.includes(i))continue
    const wall=1+.2*i+d
    const ut=10+.2*i+du+(i>=(opt.stepAt??Infinity)?opt.step:0)
    const held=i===opt.holdAt
    add(wall,(held?'HOLD':'CLOCK')+' '+ut.toFixed(6)+' role='+role+' scene=FLIGHT scale='+(held?'0':'1')+
      ' link=False focus='+id+' clock=654.123 rate='+(held?'0':'1')+' n=2 session='+session+' serial='+(i+1)+' incident='+(held?'7':'0'))
  }
  if(opt.key)add(B?3.649:3.632,'STKEY '+(B?'activate':'reply')+' frame=222 role='+role+' id='+id+' session='+session+' ut=12.64')
  return rows.sort((a,b)=>a.t-b.t).map(x=>x.t.toFixed(4)+' '+x.line).join('\n')
}
const run=(b,c)=>audit(source('B',b),source('C',c))
test('same QPC estimate distinguishes raw skew and the host timestamp',()=>{
  const r=run({key:true},{key:true})
  assert.equal(r.coverageComplete,true)
  assert.equal(r.separation.interpolated.underOneTick,true)
  assert.equal(r.nearestWithin100ms.peak.deltaMs,40)
  assert.equal(r.nearestWithin20ms.pairs,0)
  assert.equal(r.stageKeyCrosscheck.underOneTick,true)
  assert.equal(r.C.session,sC)
})
test('signed separation and peak rounded to 20 ms',()=>{
  const r=run({},{offset:.01,skew:-.06})
  assert.equal(r.interpolated.peak.deltaMs,-80)
  assert.equal(r.separation.interpolated.deltaMs,-80)
  assert.equal(r.nearestWithin20ms.peak.deltaMs,-60)
})
test('no overstating a sub-tick offset',()=>{
  const r=run({},{offset:.008,skew:.02})
  assert.equal(r.separation.interpolated.deltaMs,0)
  assert.equal(r.separation.interpolated.underOneTick,true)
})
test('one second is the inclusive bracketing limit',()=>{
  const r=run({},{omit:[5,6,7,8]})
  assert.equal(r.coverageComplete,true)
  assert.equal(r.C.maxGapMs,1000)
})
test('overlong gap cannot become a valid interpolation or nearest pair',()=>{
  const r=run({},{omit:[10,11,12,13,14]})
  assert.equal(r.C.maxGapMs,1200)
  assert.equal(r.C.gaps.length,1)
  assert.equal(r.coverageComplete,false)
  assert.equal(r.separation.interpolated,null)
  assert.equal(r.separation.nearest,null)
})
test('cannot extrapolate at either boundary',()=>{
  assert.equal(run({omit:[0]},{}).start.interpolated,null)
  assert.equal(run({},{omit:[14,15]}).separation.interpolated,null)
})
test('holds and intervening clock jumps cannot be bridged',()=>{
  const r=run({holdAt:5},{stepAt:9,step:.5})
  assert.equal(r.B.holds[0].kind,'HOLD')
  assert.equal(r.C.outsideNominalEnvelope[0].adjacentEnvelopeFits,false)
  assert.equal(r.coverageComplete,false)
  assert.equal(r.missing.length,2)
})
test('local reverse UT fails coverage even if adjacent endpoints look normal',()=>{
  const r=run({},{stepAt:8,step:-.22})
  assert.equal(r.C.outsideNominalEnvelope[0].reverse,true)
  assert.equal(r.coverageComplete,false)
})
test('distinct identities and roles are required',()=>{
  assert.throws(()=>audit(source('B'),source('C').replaceAll(sC,sB)),/mixed sessions/)
  assert.throws(()=>audit(source('B'),source('B')),/malformed/)
  assert.throws(()=>audit(source('B').replace('edge=in','edge=other'),source('C')),/single GO/)
  assert.throws(()=>audit(source('B').replace('GO id=a','GO id=b'),source('C')),/mismatched/)
})
test('a long row from an unrelated focus cannot supply the missing edge',()=>{
  const r=audit(source('B'),source('C').replaceAll(id,'c'.repeat(32)))
  assert.equal(r.coverageComplete,false)
  assert.equal(r.interpolated.pairs,0)
})
