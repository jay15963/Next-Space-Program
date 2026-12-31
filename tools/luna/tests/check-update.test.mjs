import {test} from 'node:test'
import assert from 'node:assert/strict'
import {checkUpdate} from '../check-update.mjs'

const top='1'.repeat(32),lower='2'.repeat(32)
function trace(role,opts={}){
  const B=role==='B',s=B?'71':'73',id='incident=7 warning=1'
  const rows=B?['1 GO id='+top]:['1 REJOIN source=72 id='+lower,
    '2 ARMED 101.000000 id='+lower+' n=12 own=NSP_KSPC upd=NSP_KSPC transfer=7 '+id+' landing=False source=72 session=73 seq=3 pose=False']
  rows.push('3 PAIR START base=101.000000000 '+id+' session='+s+' role='+role+' booster='+lower,
    '4 RELIEF PROOF role='+role+' active=True '+id)
  if(B)rows.push('5 cmd resume 7 1','6 QUEUED resume '+id+' frames=12 role=B both=True')
  let frame=30
  for(let k=1;k<=70;k++){
    const q=(7+k*.02).toFixed(4),u=(101+k*.02).toFixed(6)
    let d=20+k
    if(!B&&k>=53)d+=.0757
    if(opts.skip===k)frame++
    for(const t of [true,false])rows.push(q+' PAIR '+u+'000 k='+k+' frame='+frame+' phase=post dt=0.020000 role='+role+
      ' id='+(t?top:lower)+' n='+(t?5:12)+' root='+(t?123:456)+' own=NSP_KSP'+(t?'B':'C')+' upd=NSP_KSP'+(t?'B':'C')+
      ' loaded=True packed=False active='+(t===B?'True':'False')+' body=Kerbin R=600000.000')
    if(opts.omit?.includes(k))continue
    const pose='0,0,'+(500+d).toFixed(6)
    rows.push(q+' LATPAIR '+u+' 22222222 upper=11111111 radius=600000 now='+u+' frame='+frame+' center=0,0,500 root=0,0,500 packed=False upperRoot='+pose+' upperCom='+pose+
      ' east=0 north=0 k='+k+' upperId='+top+' boosterId='+lower+' upperPacked=False')
    function sample(x){
      rows.push(q+' NEAR '+u+' 11111111 22222222 '+(frame++)+' r='+x+' up='+x+' geom='+x+' roots='+x+' before='+x+
        ' k='+k+' resumed=True getterA=ready getterB='+(opts.unsafe===k?'would-write':'ready')+
        ' packedA=False packedB=False physUp='+x+' rootUp='+x+' rbUp='+x+' axis=1 upperRoot=123 boosterRoot=456')
    }
    sample(d)
    if(opts.repeat===k)sample(d+(opts.extra??0))
  }
  rows.push('26 PAIR END ut=117.000000000 k=800 post=800 miss=0',
    '26.1 PROBEIO role='+role+' dropped=0')
  return rows.join('\n')
}
const compare=opts=>checkUpdate(trace('B'),trace('C',opts))
test('legacy movement and simultaneous signed difference',()=>{
  const r=compare()
  assert.equal(r.comparable,true)
  assert.equal(r.C2.followUpTo1250ms.delta,1.0757)
  assert.equal(r.C2.followUpTo1250ms.seconds,1.06)
  assert.equal(r.direct.C2minusB.up,.0757)
  assert.equal(r.B.tailSteps,12)
})
test('raw metric retains a repeated UT step without pretending it is new physics',()=>{
  const r=compare({repeat:54,extra:4})
  assert.equal(r.C2.repeated,1)
  assert.equal(r.C2.followUpTo1250ms.dt,0)
  assert.equal(r.C2.followUpTo1250ms.delta,4)
})
test('direct unavailable for a missing Update even if the next step is near',()=>{
  const r=compare({omit:[52]})
  assert.equal(r.direct.C2minusB,null)
  assert.equal(r.C2.maxGap,.04)
})
test('frame hole and UT hole are not interpolated',()=>{
  const f=compare({skip:53})
  assert.equal(f.comparable,false)
  assert.equal(f.direct.C2minusB,null)
  assert.equal(f.C2.gaps.length,1)
  const t=compare({omit:[51,52,53,54,55]})
  assert.equal(t.C2.gaps[0].seconds,.12)
  assert.equal(t.comparable,false)
})
test('non-equivalent getter is explicitly identified',()=>{
  const r=compare({unsafe:53})
  assert.equal(r.comparable,false)
  assert.equal(r.C2.getter.wouldWrite,1)
  assert.equal(r.direct.getterEquivalent,false)
})
test('ambiguous same UT does not yield a direct estimate',()=>{
  assert.equal(compare({repeat:52,extra:1}).direct.C2minusB,null)
})
for(const [key,a,b] of [
 ['proof','active=True incident=7','active=False incident=7'],['frame','post dt=0.020000 role=C','post dt=0.030000 role=C'],
 ['session','session=73 role=C','session=71 role=C'],['owner','own=NSP_KSPC','own=NSP_KSPB'],
 ['drop','dropped=0','dropped=1'],['body','radius=600000','radius=610000'],['lat','east=0','east=50'],
 ['clock','base=101.','base=102.'],['id','boosterId='+lower,'boosterId='+top]
])test('refuses wrong '+key,()=>assert.throws(()=>checkUpdate(trace('B'),trace('C').replace(a,b))))
