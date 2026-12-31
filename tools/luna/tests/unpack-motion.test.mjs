import {test} from 'node:test'
import assert from 'node:assert/strict'
import {unpackMotion} from '../unpack-motion.mjs'

// Synthetic trace objects only. The first three physics steps share a
// rendered frame, then each fixed step has a matching rendered observation.
function fixture(){
  const rows=[],session='90071992547409922',id='a'.repeat(32)
  const ut=k=>(310+k*.02).toFixed(6)
  const h=[400],v=[-100]
  for(let k=1;k<=15;k++){v[k]=-100+.25*k;h[k]=h[k-1]+v[k]*.02}
  const add=(kind,value,data={})=>{
    const r={kind,value,...data,at:507+rows.length*.003}
    rows.push(r)
    return r
  }
  const sync=(value,data)=>add('UPSYNC',value,data)
  const clock=k=>add('CLOCK',ut(k),{session,focus:id,rate:'1',scene:'FLIGHT',link:'False',incident:'0'})
  function craft(k,published){
    const lf=50-k*.045,ox=60-k*.055,ec=k?1000:999.95
    return add('CRAFT',ut(k),{id,n:'12',own:'NSP_KSPC',upd:'NSP_KSPC',spec:'False',packed:'False',
      loaded:'True',stage:'1',ut:+ut(k),h:h[published].toFixed(5),agl:(h[published]-63).toFixed(5),
      v:v[published].toFixed(5),speed:(.003-v[published]).toFixed(5),pos:'0.00000000,0.00000000',
      t:'0.6000',thrust:k?'100.00000':'0.00000',LF:(2*lf).toFixed(9),Ox:(2*ox).toFixed(9),
      ec:(ec+15).toFixed(9),tanks:[1,2].map(i=>i+'/LiquidFuel/'+lf+','+i+'/Oxidizer/'+ox).join(',')+
        ',3/ElectricCharge/'+ec+',4/ElectricCharge/15'})
  }
  const observed={},renders={},posts={},frames={}
  function sample(k,post,frame){
    const c=craft(k,post?k-1:k)
    const link={ut:ut(k),frame:String(frame),post:post?'True':'False'}
    if(k&&!post)sync('conflict',link)
    const s=sync('sample',{...link,k:String(k),duplicate:'False',dt:'0.020000',h:c.h,
      root:h[k].toFixed(7),rb:h[k].toFixed(7),phys:(h[k]-6).toFixed(7),com:(h[k]-6-(post ? .01 : 0)).toFixed(7)})
    if(post){observed[k]=c;posts[k]=s}else{renders[k]=c;frames[k]=s}
    return c
  }
  clock(0)
  const begin=sync('begin',{ut:ut(0),id,session,transfer:'7'})
  sample(0,false,1)
  clock(0)
  const previous=sample(0,false,2)
  for(let k=1;k<=15;k++){
    const frame=Math.max(k,3)
    sample(k,true,frame)
    if(k>=3&&k<15){clock(k);sample(k,false,frame)}
  }
  const end=sync('end',{start:ut(0),posts:'15',ut:ut(15)})
  clock(15)
  renders[15]=craft(15,15)
  return {C2:{role:'C',rows,session},rows,begin,end,previous,thrust:observed[1],observed,
    renders,posts,frames,transfer:'7'}
}
const run=x=>unpackMotion(x.C2,x.previous,x.thrust,x.transfer)
test('15 distinct powered steps with several within one frame',()=>{
  const r=run(fixture())
  assert.equal(r.posts,15)
  assert.equal(r.renderedSteps,13)
  assert.equal(r.reconciledConflicts,12)
  assert.equal(r.firstVelocity,-99.75)
  assert.ok(r.motionError<1e-9&&r.maxMotionError<1e-9)
})
test('sub-2mm kinematic mismatch remains measurable',()=>{
  const x=fixture()
  x.observed[2].v='-99.66000'
  const r=run(x)
  assert.ok(Math.abs(r.motionError-.0018)<1e-10)
})

const mutations={
  'wrong session': x=>x.begin.session='639343125612281146',
  'numeric session': x=>x.C2.session=Number(x.C2.session),
  'wrong transfer': x=>x.transfer='6',
  'wrong role': x=>x.C2.role='B',
  'unrelated booster': x=>x.begin.id='b'.repeat(32),
  'cloned previous': x=>x.previous={...x.previous},
  'cloned thrust': x=>x.thrust={...x.thrust},
  'wrong unpack record': x=>x.previous=x.rows.find(r=>r.kind==='CRAFT'),
  'wrong first thrust record': x=>x.thrust=x.observed[2],
  'zero thrust': x=>x.thrust.thrust='0',
  'unpowered second tick': x=>x.observed[2].thrust='0',
  'late ignition': x=>x.thrust.ut+=.02,
  'bad first speed by more than 2 mm per step': x=>x.observed[2].v='-99.64000',
  'exactly 2 mm is not less than 2 mm': x=>x.observed[2].v='-99.65000',
  'cached speed from the wrong step': x=>x.observed[2].v=x.previous.v,
  'horizontal attribute disagrees': x=>x.observed[4].pos='1.000,2.000',
  'inconsistent post property height': x=>x.posts[2].h=x.posts[1].h,
  'wrong root': x=>x.posts[1].root='397.0000000',
  'root and rb both wrong': x=>x.posts[1].rb=x.posts[1].root='397.0000000',
  'missing rigidbody': x=>x.posts[1].rb='NaN',
  'missing physical center': x=>delete x.posts[2].phys,
  'render physical position changes at same UT': x=>x.frames[4].phys='377.0000000',
  'render cached center displaced': x=>x.frames[4].com='377.0000000',
  'stale render speed': x=>x.renders[4].v=x.observed[4].v,
  'render thrust changes': x=>x.renders[4].thrust='110',
  'render battery changes': x=>x.renders[4].ec='1000',
  'render tank changes preserving total': x=>x.renders[4].tanks=x.renders[4].tanks.replace(
    '3/ElectricCharge/1000,4/ElectricCharge/15','3/ElectricCharge/1001,4/ElectricCharge/14'),
  'mismatched tank UID': x=>x.observed[2].tanks=x.observed[2].tanks.replace('3/ElectricCharge','9/ElectricCharge'),
  'lost controller': x=>x.observed[2].own='',
  'lost updater': x=>x.observed[2].upd='NSP_KSPB',
  'another stage': x=>x.observed[2].stage='2',
  'another frame': x=>x.frames[7].frame='8',
  'missing intermediate Update': x=>x.rows.splice(x.rows.indexOf(x.renders[7]),3),
  'spurious duplicate': x=>x.posts[8].duplicate='True',
  'missing conflict': x=>x.rows.splice(x.rows.indexOf(x.frames[7])-1,1),
  'foreign conflict': x=>x.rows[x.rows.indexOf(x.frames[7])-1].ut='300.000000',
  'unmarked CRAFT': x=>x.rows.splice(x.rows.indexOf(x.observed[4]),0,{...x.observed[4]}),
  'missing post': x=>x.rows.splice(x.rows.indexOf(x.observed[2]),2),
  'duplicated post': x=>x.rows.splice(x.rows.indexOf(x.posts[7]),0,{...x.posts[7]}),
  'wrong fixed step duration': x=>x.posts[6].dt='0.040000',
  'skipped index': x=>x.posts[6].k='7',
  'incorrect elapsed time': x=>x.posts[10].ut='311.000000',
  'QPC reversal': x=>x.posts[6].at=480,
  'unexpected hold': x=>x.rows.splice(x.rows.indexOf(x.observed[7]),0,{kind:'HOLD',at:x.observed[7].at}),
  'missing begin': x=>x.rows.splice(x.rows.indexOf(x.begin),1),
  'duplicate begin': x=>x.rows.unshift({...x.begin}),
  'missing end': x=>x.rows.splice(x.rows.indexOf(x.end),1),
  'wrong post count': x=>x.end.posts='14',
  'wrong end time': x=>x.end.ut='310.301000',
  'missing final witness': x=>x.rows.pop(),
  'foreign final clock': x=>x.rows.at(-2).session='123',
  'late final witness': x=>x.renders[15].value='310.320000',
  'final render velocity': x=>x.renders[15].v='-90.00000'
}
for(const [label,mutate] of Object.entries(mutations))test(label,()=>{
  const x=fixture()
  mutate(x)
  assert.throws(()=>run(x),/UPSYNC:/)
})
