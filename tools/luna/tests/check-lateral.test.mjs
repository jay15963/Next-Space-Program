import test from 'node:test'
import assert from 'node:assert/strict'
import {analyze,profile,compare} from '../check-lateral.mjs'

const base='1 HOLD 135.000000 scale=0 incident=7 id=bbbbbbbb back=True ships=aaaaaaaa,bbbbbbbb'
const near=(t,y)=>'2 NEAR '+t+' aaaaaaaa bbbbbbbb 2 up=100 r='+Math.hypot(y,100)
const lines=(...x)=>x.join('\n')
const noProbe=lines(base,near(135.5,6),near(135.52,44))
test('A control without a probe exposes only the observed magnitudes',()=>{
  const b=lines(base,near(135.49,44),near(135.53,44))
  const result=analyze(noProbe,b)
  assert.equal(result.probe,false)
  assert.equal(result.largestHostChange.interpolated,true)
  assert.equal(result.largestHostChange.extraHorizontal,-38)
  assert.equal(result.switch,undefined)
})
const freeze=(phase,p)=>'1 LATFREEZE 135 bbbbbbbb phase='+phase+
  ' geo='+p+' root='+p+' center='+p+' angle=12 xyzGeo='+p+' xzyGeo='+p
const rx=' bbbbbbbb radius=600000 from=135.14 to=135.20 a=0,179.999,27000 b=0,-179.999,27000 input=0,179.999,27000'
const a=lines('0 LATREADY',base,freeze('held','0,179.999,27000'),
  '2 LATRX 135.50'+rx+' mode=held calls=2 projected=0,179.999,27000',near(135.50,6),
  '2 LATRX 135.52'+rx+' mode=packet calls=1 projected=0,-179.999,27000',near(135.52,44))
const b=lines('0 LATREADY',base,freeze('before','0,179.999,27000'),
  freeze('after','0,-179.999,27000'),freeze('held','0,-179.999,27000'),
  '2 LATTX 135.14 bbbbbbbb sent=0,179.999,27000 angle=13 root=0,179.999,27000 center=0,179.999,27000',
  '2 LATTX 135.20 bbbbbbbb sent=0,-179.999,27000',near(135.50,44),near(135.52,44))
test('Checks switch time, antimeridian wrapping and exact wire timestamps',()=>{
  const result=analyze(a,b)
  assert.deepEqual(result.switch,result.largestHostChange)
  assert.equal(result.projection.firstInputWireError.horizontal,0)
  assert.equal(result.projection.secondInputWireError.horizontal,0)
  assert.ok(Math.abs(result.arrival.prepareRootChange.east-21.8864)<.0001)
  assert.equal(analyze(a,b.replace('135.20','135.23')).projection.secondInputWireError,null)
})
test('Rejects missing coverage and contradictory probe evidence',()=>{
  for(const x of [noProbe,a.replace('mode=held','mode=unknown'),a.replace('LATREADY','LATFAIL bad'),
    a.replace('135.52 bbbbbbbb','135.75 bbbbbbbb'),a.replace('incident=7','incident=8')])
    assert.throws(()=>analyze(x,b))
})

function flight({badA=false,badB=false,sameSide=false,gap=0,phase=0,skip=()=>false}={}){
  const side=guest=>{
    const log=guest?b.replaceAll('0,-179.999,27000','0,179.999,27000'):a
    const rows=[log]
    for(let ms=80+(guest?phase:0);ms<=1199;ms+=guest?40:20){
      if(guest && skip(ms))continue
      const root=8+ms*.0001+(!guest&&badA&&ms>=780?40:0)+(guest?gap:0)
      const x=guest&&badB&&ms===80+phase?-40:0
      const center=sameSide&&guest&&ms<130?-root:root+x
      const lon=root*180/(Math.PI*627000)
      rows.push('2 LATPAIR '+(135+ms/1000).toFixed(6)+' bbbbbbbb upper=aaaaaaaa radius=600000'+
        ' east='+center+' north=0 root=0,'+lon+',27000 upperRoot=0,0,27000')
    }
    return rows.join('\n')
  }
  return [side(false),side(true)]
}
const control=profile(...flight({badA:true,badB:true}))
test('Compares lateral motion in metres at matching UT despite different render phases',()=>{
  assert.ok(control.center.host.m>40 && control.center.guest.m>40 && control.root.host.m>40)
  assert.ok(control.root.guest.m<.01)
  const trial=profile(...flight({phase:7}))
  const result=compare(control,trial)
  assert.equal(result.improved,true)
  assert.equal(result.deltaMeters['center.host'],-40)
  assert.equal(trial.center.gap.m,0)
})
test('A host improvement cannot hide a guest centre jump or a persistent position error',()=>{
  for(const [options,name] of [
    [{badB:true},'center.guest'],[{sameSide:true},'center.guest'],[{gap:2},'root.gap']
  ]){
    const result=compare(control,profile(...flight(options)))
    assert.equal(result.improved,false)
    assert.ok(result.failures.some(f=>f.name===name))
    assert.equal(result.deltaMeters['center.host'],-40)
  }
})
test('Rejects incomplete, malformed and wrong-vessel probe evidence',()=>{
  const [host,guest]=flight()
  for(const bad of [guest.replace('upper=aaaaaaaa','upper=cccccccc'),guest.replace('east=8.008','east=NaN'),
    flight({skip:t=>t<=160})[1],flight({skip:t=>t>1000})[1],flight({skip:t=>t>=560&&t<=680})[1]])
    assert.throws(()=>profile(host,bad))
})
