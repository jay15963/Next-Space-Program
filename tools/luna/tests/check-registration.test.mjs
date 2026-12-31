import test from 'node:test'
import assert from 'node:assert/strict'
import {checkRegistration,auditRegistration,orbitFailures} from '../check-registration.mjs'

const parent='a'.repeat(32),child='b'.repeat(32),session='9007199254740993'
const common=[
  '0 STOBS-EVENT onStageActivate bound=True',
  ...['StageManager.ActivateNextStage','ModuleDecouplerBase.Decouple','ModuleDecouple.OnDecouple']
    .map(tag=>'0 STOBS-HOOK '+tag+' count=1'),
  '0 SEP-CHECK hook=ModuleDecouple.OnDecouple intervalMs=500 ok=True','0 STOBS-READY'
]
const flags=spent=>' staged=True stagingEnabled=True checked=True active='+(spent?'False':'True')
function row(t,tag,id,n,state=false,more='',frame=47,hold=false){
  const holdFlag=hold?'True':'False'
  return t+' STOBS '+tag+' frame='+frame+' '+id+' n='+n+' ready=True packed='+holdFlag+' paused='+holdFlag+
    ' sep='+(state===null?'-':'37/1/'+(state?'True':'False'))+flags(state)+more
}
const hit=(t,edge,id,spent)=>t+' SEP-HIT frame=47 part=37 id='+id+' edge='+edge+' spent='+(spent?'True':'False')+flags(spent)
const clock=(t,scene,ser)=>[
  t+' UT='+t+' '+scene+' role=C scene='+scene+' focus=- scale=1',
  t+' CLOCK '+t+' role=C scene='+scene+' focus=- scale=1 rate=1 clock='+t+' incident=0 total=0 warning=0 session='+session+' serial='+ser
]
function fixture(){
  const label=' known=False port=18802 role=C frame=20 id='+parent+' n=17 scene=SPACECENTER state=PRELAUNCH'
  const B=[...common,'4 STAGING',row(4,'ActivateNextStage-in',parent,17),row(4,'event',parent,17,false,' activated=1'),
    hit(4,'in',parent,false),row(4,'ModuleDecouple.OnDecouple-in',parent,17,false,' part=37'),
    hit(4,'out',child,true),row(4,'ModuleDecouple.OnDecouple-out',child,12,true,' part=37'),
    row(4,'ActivateNextStage-out',parent,5,null),'4 UPPER'].join('\n')
  const C=[...common,'0 ready role=C wire=3','0 Instrumentation ready',...clock(1,'SPACECENTER',1),
    row(1,'load-in',parent,-1,null,'',20),'1 REGISTRATION before count=0'+label,'1 REGISTRATION sent count=1'+label,
    row(1,'load-out',parent,0,null,'',20),'2 cmd join','2 JOIN id='+parent,row(2,'focus',parent,-1,null),
    row(2,'load-in',parent,-1,null),...clock(3,'FLIGHT',2),row(3.9,'tick',parent,17),row(4,'tick',parent,5,null),
    row(4.1,'SetCurrentStage-in',child,12,true),'4.2 TAKE id='+child,row(4.3,'tick',child,12,true),
    '4.4 PILOT bbbbbbbb n=12 own=C upd=C',row(5,'tick',child,12,true),'5.3 CUT MARK 6 owner=C id='+child+' n=12 session='+session].join('\n')
  const tick=(t,held)=>row(t,'tick',child,12,true,'',100,held)
  const A=[...common,'6 QUEUED take id='+child,tick(6.1,true),
    '6.2 ARMED id='+child+' own=A upd=A n=12 incident=6 warning=8 landing=True',
    '6.3 RELIEF PROOF role=A active=True incident=6 warning=8',tick(6.4,true),tick(6.6,false),
    '6.7 PILOT bbbbbbbb own=A upd=A n=12','7 CONTACT n=12','7.1 TOUCH',tick(7.2,false)].join('\n')
  const sync=['# session_start_utc=2026-01-01T00:00:00.000Z ksp_pid=45',...[
    'ARRIVED | SPACECENTER | '+parent+' |  | ? | ? | bytes=62004 gameTime=10.20 forceReload=True senderReason=Flight ready',
    'LOADED | SPACECENTER | '+parent+' | NSP Tandem Lab | 17 | PRELAUNCH | ',
    'ARRIVED | SPACECENTER | '+parent+' |  | ? | ? | bytes=62203 gameTime=0.00 forceReload=False',
    'SWAPPED | SPACECENTER | '+parent+' | NSP Tandem Lab | 17 | PRELAUNCH | lightweight-scene proto-swap',
    'ARRIVED | FLIGHT | '+child+' |  | ? | ? | bytes=43002 gameTime=50.10 forceReload=False senderReason=Part decoupled (new vessel)',
    'ARRIVED | FLIGHT | '+parent+' |  | ? | ? | bytes=21030 gameTime=50.60 forceReload=False senderReason=Part decoupled'
  ].map((s,i)=>'2026-01-01T00:00:00.'+i+'00Z | '+s)].join('\n')
  const spent=s=>'[LMP]: NSP spent '+s
  const log=[spent('origin periodic'),spent('origin captured n=17'),
    ...Array.from({length:17},(_,i)=>'[FlightGlobals]: ProtoPartSnapShot persistentId changed from '+(100+i)+' to '+(200+i)+'. Vessel persistentId 987'),
    ...['origin swap n=17 changed=17','origin loaded n=17 stale=True','origin linked n=17 part=37 wire=105 local=205',
      'split part=37 count=17->5+12','accepted parent','accepted child','applied part=37'].map(spent)].join('\n')
  return {A,B,C,host:'Sending NSP_KSPC 1 vessels',logs:{A:'',B:'',C:log},sync,
    meta:{Role:'C',Number:45,StartTicks:'639028223900000000',ReplayRegistration:true}}
}

test('joint registration and split evidence with parent-first receipts',()=>{
  const r=checkRegistration(fixture())
  assert.equal(r.ok,true)
  assert.equal(r.request.calls,1)
  assert.equal(r.origin.remapped,17)
  assert.equal(r.swap.replayToSwapMs,100)
  assert.deepEqual(r.receipts,{child:1,parent:1})
})
for(const [reason,field,from,to] of [
  ['duplicate request','C','1 REGISTRATION sent','1 REGISTRATION sent\n1 REGISTRATION sent'],
  ['already known','C','known=False','known=True'],
  ['wrong frame','C','before count=0 known=False port=18802 role=C frame=20','before count=0 known=False port=18802 role=C frame=21'],
  ['another clock session','C','session='+session,'session=9007199254740992'],
  ['old process','sync','ksp_pid=45','ksp_pid=44'],
  ['observed but never applied','sync','SWAPPED','UNCHANGED'],
  ['different ship','sync','SWAPPED | SPACECENTER | '+parent,'SWAPPED | SPACECENTER | '+child],
  ['not a periodic snapshot','sync','gameTime=0.00','gameTime=20.00'],
  ['snapshot missing','sync','Part decoupled (new vessel)','other'],
  ['wrong remap count','log','changed=17','changed=16'],
  ['wrong local ID','log','local=205','local=204'],
  ['different part','log','part=37 wire','part=91 wire'],
  ['repeated local ID','log','to 206.','to 207.'],
  ['missing remap','log','changed from 106','changed elsewhere 106'],
  ['different roster','log','Vessel persistentId 987','Vessel persistentId 984'],
  ['no flight binding','log','origin loaded','other loaded'],
  ['one receipt missing','log','accepted parent','ignored'],
  ['two applications','log','applied part=37','applied part=37\n[LMP]: NSP spent applied part=37'],
  ['application on A','A','6 QUEUED','6 SEP-HIT edge=in\n6 QUEUED']
])test('reject '+reason,()=>{
  const f=fixture(),obj=field==='log'?f.logs:f,k=field==='log'?'C':field
  assert.ok(obj[k].includes(from))
  obj[k]=obj[k].replace(from,to)
  assert.throws(()=>checkRegistration(f))
})

for(const role of ['A','B','C'])for(const field of ['rPos','rVel'])for(const bad of ['NaN','Infinity','-Infinity']){
  test('reject '+role+' '+field+' '+bad+' even if handoff succeeded',()=>{
    const f=fixture()
    f.logs[role]+='\n'+field+': [1.2e7, '+bad+', -3.4]'
    const result=auditRegistration(f)
    assert.equal(result.ok,false)
    assert.equal(result.diagnostic,'applied')
    assert.equal(result.failures.length,1)
    assert.ok(result.failures[0].startsWith(role+'.nonfinite-'+field+'@'))
  })
}
test('independent Moho progression refusal',()=>{
  const f=fixture()
  f.logs.C+='\n[Progress Node Reached]: Flyby\n[Progress Node Reached]: Moho\n[Progress Node Complete]: Flyby'
  assert.throws(()=>checkRegistration(f),/unexpected-Moho-progress/)
})
test('preserve all failures including failed spent audit',()=>{
  const f=fixture()
  f.logs.C+='\nrPos: [NaN, NaN, NaN]   rVel: [NaN, NaN, NaN] |NaN|'+
    '\n[Progress Node Complete]: Moho\n[LMP]: NSP spent reject authority.session'
  const result=auditRegistration(f)
  assert.equal(result.ok,false)
  assert.equal(result.origin.linked,true)
  assert.equal(result.diagnostic,'rejected')
  assert.equal(orbitFailures(f.logs).length,3)
  assert.ok(result.failures.includes('C.trace.rejected-or-repeated'))
})
test('ignore asset names, discovery metadata and unrelated velocity fields',()=>{
  const f=fixture()
  f.logs.C+='\nAssets/Moho.png\n[FlightGlobals]: moving (sqrVel = Infinity)\n'+
    "DISCOVERY/lifetime='Infinity'\nrPos: [100, -5e4, +8] rVel: [1, -2, 3] |108|"
  assert.equal(checkRegistration(f).ok,true)
})
