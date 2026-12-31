import test from 'node:test'
import assert from 'node:assert/strict'
import {measure,compare} from '../check-step.mjs'

const upper='a'.repeat(32),pilot='b'.repeat(32)
function flight({trial=false,phase=0,stride=20,repeat=1,extra=()=>0,probe=true}={}){
  function side(b){
    const lines=['0 HOLD 135.000000 incident=7 scale=0 back=True id='+pilot+' ships='+upper+','+pilot]
    if(b)lines.push('0 cmd resume')
    if(trial&&b&&probe)lines.unshift('0 STEPREADY')
    let frame=0
    for(let t=80+(b?phase:0);t<=1700;t+=b?stride:20){
      const ut=(135+t/1000).toFixed(6)
      const x=Math.min(1,Math.max(0,(t-500)/500))
      const shift=b&&trial&&t<1020?1.2*x*x*(3-2*x):0
      const value=200+.060*t+(t>=(b?1020:620)?1.2:0)+shift+(b?extra(t):0)
      if(shift && probe)lines.push('1 STEP '+ut+' aaaaaaaa pilot=bbbbbbbb m='+shift+' up='+shift+' packed=True pilotPacked=True')
      for(let j=0;j<(b?repeat:1);j++)lines.push('2 NEAR '+ut+' aaaaaaaa bbbbbbbb '+(++frame)+
        ' r='+value+' up='+value+' geom='+value+' roots='+(value-4)+' a=0 b=0')
    }
    return lines.join('\n')
  }
  return [side(false),side(true)]
}
const control=measure(...flight())
test('A last frozen sample may follow the real resume command for the same incident',()=>{
  const [a,b]=flight({trial:true})
  const hold=b.split('\n').find(x=>x.includes(' HOLD '))
  const late=b.replace('0 cmd resume','0 cmd resume\n'+hold)
  assert.deepEqual(measure(a,late),measure(a,b))
  for(const bad of [
    late.replace('0 cmd resume','0 cmd wait'),
    late.replace('0 cmd resume','0 note cmd resume'),
    late.replace('0 cmd resume','0 cmd resume\n0 cmd resume'),
    late.replace('0 cmd resume','0 cmd resume\n0 resume blocked'),
    late.replace(hold+'\n',''),
    late.replace(hold,hold.replace('back=True','back=False')),
    late.replace(hold,hold.replace('incident=7','incident=8')),
    late.replace(hold,hold.replace('135.000000','135.005000')),
    late.replace(hold,hold.replace(upper,'9'.repeat(32))),
    late.replace('0 cmd resume','0 NEAR 135.020000 aaaaaaaa bbbbbbbb 10\n0 cmd resume'),
    late.replace('0 cmd resume','0 cmd resume\n0 NEAR 135.020000 aaaaaaaa bbbbbbbb 10')
  ])assert.throws(()=>measure(a,bad))
})
test('Finds both changes and rejects an inactive experiment',()=>{
  assert.equal(control.early.up.direct.delta,-1.2)
  assert.equal(control.late.up.direct.delta,1.2)
  assert.equal(compare(control,control).improved,false)
  assert.equal(compare(control,measure(...flight({trial:true,probe:false}))).improved,false)
  assert.equal(compare(control,measure(...flight({trial:true}))).improved,true)
})
test('Different frame rates, UT phases and duplicate rendered frames',()=>{
  const alt=measure(...flight({trial:true,phase:7,stride:40,repeat:3}))
  assert.equal(alt.common,0)
  assert.equal(alt.late.up.direct,null)
  assert.equal(alt.maxGapB,.04)
  assert.equal(compare(control,alt).improved,true)
  const b=measure(...flight({phase:7,stride:40}))
  assert.equal(b.late.up.peak.delta,1.2)
})
test('Rejects a displaced jump, a boundary jump and rapid alternating errors',()=>{
  for(const extra of [t=>t>=360&&t<550?.7:0,t=>t>=800&&t<840?.8:0,t=>t%40===0?.07:-.07]){
    const shifted=measure(...flight({trial:true,extra}))
    assert.equal(compare(control,shifted).improved,false)
  }
})
test('Can detect a centre mismatch even when the coordinates are smooth',()=>{
  const [a,b]=flight({trial:true})
  const result=measure(a,b.replace(' a=0 b=0',' a=0.5 b=0'))
  assert.equal(compare(control,result).improved,false)
})
test('Rejects wrong incidents, malformed or missing evidence and extrapolation',()=>{
  const [a,b]=flight({trial:true})
  for(const bad of [b.replace('incident=7','incident=8'),b.replace('cmd resume',''),
    b.replace('pilotPacked=True','pilotPacked=False'),b.replace('STEPREADY','STEPFAIL'),
    b.replace('NEAR 135.500000','OTHER 135.500000'),b.split('NEAR 136.400000')[0]]){
    assert.throws(()=>measure(a,bad))
  }
  assert.throws(()=>measure(...flight({stride:100})))
})
