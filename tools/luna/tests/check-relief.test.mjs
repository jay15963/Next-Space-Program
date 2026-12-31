import test from 'node:test'
import assert from 'node:assert/strict'
import {bridge,localFreeze,manifest,hostProof,inventory,sameLever} from '../check-relief.mjs'
import {stageRows,transitions} from '../stages.mjs'
import {handoffParity,atSameTime} from '../check-relief.mjs'

test('Same-machine clock comparison bounds touchdown without bridging a gap or a pause',()=>{
  const a={at:100.25,ut:54}
  const x={at:100,ut:55,rate:'1',incident:'0',n:'2',session:'42'}
  const y={...x,at:100.5,ut:55.5}
  assert.deepEqual(atSameTime([x,y],a),{lower:1,upper:1.5,estimated:1.25,span:.5})
  for (const change of [{at:100.51},{ut:53},{session:'41'},{n:'1'},{incident:'3'},{rate:'0'}])
    assert.equal(atSameTime([x,{...y,...change}],a),null)
  for (const sparse of [[x],[y],[]]) assert.equal(atSameTime(sparse,a),null)
})

test('Handoff requires the same spent decoupler and armed engine in both crews',()=>{
  const ship={engine:'91',decoupler:'79',spent:'True',armed:'True'}
  const sample={n:12, part:'91', ign:true, decoupler:'79/1/True'}
  const ok={sameLayout:true,paused:ship,disk:ship,lastBeforeCut:sample,
    firstFlight:{...sample,decoupler:'79/-1/True'}}
  assert.equal(handoffParity(ok),true)
  for (const problem of [{sameLayout:false},{paused:null},{disk:null},{firstFlight:null},
      {lastBeforeCut:{...sample,decoupler:'79/1/False'}},{firstFlight:{...sample,ign:false}},
      {disk:{...ship,engine:'92'}},{firstFlight:{...sample,decoupler:'78/-1/True'}}])
    assert.equal(handoffParity({...ok,...problem}),false)
})
const id='a'.repeat(32),upper='b'.repeat(32)
test('Six-place throttle tolerance accepts one reported unit, never two',()=>{
  assert.equal(sameLever('0.606613','0.606614'),true)
  assert.equal(sameLever('0.606613','0.606615'),false)
  assert.equal(sameLever('0.606613','0.6066'),false)
  assert.equal(sameLever('1.000001','1.000000'),false)
})
const line=(when,tag,stage,n,ign=true,part=1,inv=2,proto=2)=>when+' STOBS '+tag+' frame='+n+' '+id+
  ' st='+stage+' proto='+proto+' n=12 packed=True ready=False paused=True motor='+part+'/'+inv+'/'+
  (ign?'True':'False')+'/0.0000 sep=9/1/True'
test('A changed index while the same engine stayed armed does not prove ignition',()=>{
  const text=[line(1,'tick',2,20),line(1.2,'tick',1,21,true,1,0),line(1.3,'tick',1,22,true,1,0,1)].join('\n')
  const p=stageRows(text),out=transitions(p.rows)
  assert.equal(p.ok,false)
  assert.deepEqual(out[0].delta,['st 2→1','engine index 2→0'])
  assert.equal(out.length,1)
  assert.equal(out[0].evidence,'between observations')
  assert.throws(()=>stageRows(text+'\n'+line(1.25,'tick',1,23)))
})
test('Hook pairs, event registration and wire attempts stay distinct',()=>{
  const log=['1 STOBS-EVENT onStageActivate bound=True','1 STOBS-INVALID step=focus',
    line(2,'RecalculateVesselStaging-in',2,5),line(2,'RecalculateVesselStaging-out',1,5),
    line(3,'wire-in',1,6)+' incoming=3',line(3,'tick',3,7),
    line(3.1,'tick',3,8,false,5),line(4,'tick',3,9,true,5)].join('\n')
  const p=stageRows(log),observed=transitions(p.rows)
  assert.equal(p.invalid.length,1)
  assert.equal(observed[0].evidence,'within RecalculateVesselStaging')
  assert.equal(observed[1].evidence,'matches preceding incoming index')
  assert.deepEqual(observed[2].delta,['ign false→true'])
  assert.equal(observed.length,3)
})
test('Changes between nested calls stay attributed to the tightest observed interval',()=>{
  const log=[line(8,'DeleteEmptyStages-in',2,6),line(8,'DecrementCurrentStage-in',2,6),
    line(8,'DecrementCurrentStage-out',1,6),line(8,'DeleteEmptyStages-out',1,6),
    line(9,'tick',0,7)].join('\n')
  const out=transitions(stageRows(log).rows)
  assert.deepEqual(out[0].within,['DeleteEmptyStages','DecrementCurrentStage'])
  assert.deepEqual(out[1].within,[])
  assert.equal(out[1].evidence,'between observations')
})
test('Unbound or missing stage listeners are not evidence of no activation',()=>{
  const hooks=['FlightDriver.StartAndFocusVessel','ProtoVessel.Load','StageManager.RecalculateVesselStaging',
    'StageManager.ActivateNextStage','EmergencyPanel.PrepareArrival','VesselUpdate.ProcessVesselUpdate',
    'ModuleEngines.Activate','ModuleDecouplerBase.Decouple','StageManager.OnVesselSwitching',
    'StageManager.SetCurrentStage','StageManager.DecrementCurrentStage','StageManager.IncrementCurrentStage','StageManager.DeleteEmptyStages']
  const setup=['1 STOBS-EVENT onStageActivate bound=True',...hooks.map(h=>'1 STOBS-HOOK '+h+' count='+(h==='ProtoVessel.Load'?2:1)),
    '1 STOBS-READY'].join('\n')
  assert.equal(stageRows(setup).ok,true)
  assert.equal(stageRows(setup.slice(setup.indexOf('\n'))).ok,false)
  assert.equal(stageRows(setup.replace('count=2','count=1')).ok,false)
  assert.equal(stageRows(setup+'\n2 STOBS-INVALID NullReferenceException').ok,false)
})
test('A decoupler call belongs to its own part, not to the displayed engine',()=>{
  const s=line(1,'ModuleDecouplerBase.Decouple',2,17,true,2)+' part=9'
  const x=stageRows(s).rows[0]
  assert.equal(x.invokedPart,'9')
  assert.equal(x.part,'2')
})
test('Only C may experience exactly one sustained blackout',()=>{
  const stats=x=>({received:x,dropped:x,sent:0})
  const ready={event:'ready',start:10,loss:.01,delayMs:40,jitterMs:10,disconnect:true}
  const ok={received:10,dropped:1,sent:9}
  const stop={event:'final',start:10,end:15,up:{received:14,dropped:5,sent:9},down:{received:14,dropped:5,sent:9},
    stoppedDuringCut:true,disconnect:{rebound:false},outage:{start:10.8,droppedUp:4,droppedDown:4}}
  const rows=[ready,{event:'outage-start',start:10.8},{event:'second',start:10,up:ok,down:ok},
    ...Array.from({length:4},(_,i)=>({event:'second',start:i+11,up:stats(1),down:stats(1)})),stop]
  assert.equal(bridge(rows,'C',6).cut,10.8)
  assert.throws(()=>bridge(rows,'B',6))
  assert.throws(()=>bridge([...rows,{event:'guest-rebound'}],'C',6))
  const changed=structuredClone(rows);changed[3].up.sent=1
  assert.throws(()=>bridge(changed,'C',2))
  assert.throws(()=>bridge(rows.slice(0,-1),'C',6))
})
test('A receives C, not a reconnected original pilot',()=>{
  const C={session:'639343000000000010'}
  const host={ut:'15.0',incident:'4',f:{seq:'7',transfer:'4'}}
  const loss={who:'C',source:C.session,seq:'7',transfer:'4',sample:'True',landing:'True',back:'False',id,ready:'True',received:'True'}
  const frame={incident:'4',warning:'2',total:'1',rate:'0',clock:'15.0',loss:[loss],fresh:'True',value:'15.0',
    scale:'0',link:'False',periodic:{paused:'True'}}
  manifest(frame,host,C,id)
  for(const d of [{id:upper},{who:'B'},{received:'False'},{back:'True'},{source:'639343000000000011'},{seq:'8'}])
    assert.throws(()=>manifest({...frame,loss:[{...loss,...d}]},host,C,id))
  assert.throws(()=>manifest({...frame,scale:'1'},host,C,id))
})
test('Server must release C first, keep B, give both locks to A, and resume once',()=>{
  const ids={B:upper,C:id}
  const lines=['Loaded plugin: Nsp.Time.ClockPlugin','Address 127.0.0.1 Port 8800',
    ...['113','B','C'].map(n=>'Client NSP_KSP'+n+' test handshake successful')]
  const add=(n,k,i)=>{for(const type of ['Control','Update'])lines.push('NSP_KSP'+n+' '+k+' lock '+type+' - '+i+' - NSP_KSP'+n)}
  add('B','acquired',upper);add('C','acquired',id)
  lines.push('[NSP.Clock] fuel freeze transfer=7 seq=9 ut=10 tanks=6 LF=99',
    '[NSP.Clock] landing freeze transfer=7 seq=9 alt=380 agl=320 throttle=.6 ox=121',
    '[NSP.Clock] emergency 7 vessel=True ut=12','[NSP.Clock] r=7 n=3 ut=12 rate=0',
    'NSP_KSPC sent Connection end message, reason: Connection timed out','[NSP.Clock] r=8 n=2 ut=12 rate=0')
  add('C','released',id);add('113','acquired',id)
  lines.push('[NSP.Clock] resumed incident=7 ut=12','[NSP.Clock] r=9 n=2 ut=12 rate=1')
  const log=lines.join('\n')
  hostProof(log,ids,4)
  for(const t of [log.replace('NSP_KSP113 acquired lock Update','NSP_KSPC acquired lock Update'),
    log.replace('released lock Control','acquired lock Control'),log.replace('n=2 ut=12 rate=0','n=2 ut=13 rate=0'),
    log.replace('seq=9 alt','seq=8 alt'),log+'\nClient NSP_KSPC extra handshake successful'])
    assert.throws(()=>hostProof(t,ids,4))
})
test('An isolated flight cannot move on the local clock',()=>{
  const rows=Array.from({length:25},(_,i)=>({at:11+i/5,UT:'153',scene:'FLIGHT',scale:'0',link:'True',focus:id}))
  const check=periodic=>localFreeze({periodic},{cut:10},'C',id)
  check(rows)
  for(const d of [{scale:'1'},{UT:'153.001'},{focus:upper}]){
    const copy=structuredClone(rows);Object.assign(copy[10],d);assert.throws(()=>check(copy))
  }
  assert.throws(()=>check(rows.slice(0,16)))
})
test('Per-part fuel and charge accounting rejects substitutions',()=>{
  const parts=['1','2','3','4','5']
  const r={LF:12,Ox:14,ec:10,tanks:'1/LiquidFuel/12,1/Oxidizer/14,1/ElectricCharge/5,2/ElectricCharge/5'}
  inventory(r,parts)
  assert.throws(()=>inventory({...r,tanks:r.tanks.replace('2/','9/')},parts))
  assert.throws(()=>inventory({...r,tanks:r.tanks.replace('2/E','1/E')},parts))
  assert.throws(()=>inventory({...r,ec:11},parts))
})
