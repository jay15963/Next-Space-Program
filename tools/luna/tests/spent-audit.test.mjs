import {test} from 'node:test'
import assert from 'node:assert/strict'
import {auditSpent} from '../spent-audit.mjs'

// Synthetic QPC. The split changes GUID, and the rescued craft can have an
// enabled PAW item on the first packed frame before the stock OnStart runs.
const parent='a'.repeat(32),child='b'.repeat(32),other='f'.repeat(32)
const base=[
  '0 STOBS-EVENT onStageActivate bound=True',
  '0.1 STOBS-HOOK StageManager.ActivateNextStage count=1',
  '0.2 STOBS-HOOK ModuleDecouplerBase.Decouple count=1',
  '0.3 STOBS-HOOK ModuleDecouple.OnDecouple count=1',
  '0.4 SEP-CHECK hook=ModuleDecouple.OnDecouple intervalMs=500 ok=True',
  '0.5 STOBS-READY'
]
const full=2,short=1
function fixture({top=2,booster=3}={}) {
  const total=top+booster
  const flags=(spent,loading=false,enabled=true)=>
    ' active='+(spent&&!loading?'False':'True')+' staged=True stagingEnabled='+(enabled?'True':'False')+' checked=True'
  function row(t,tag,id,n,spent,extra='',options={}){
    const {loading=false,packed=false,ready=true,paused=false,f=100,enabled=true}=options
    const phase=' packed='+(packed?'True':'False')+' ready='+(ready?'True':'False')+' paused='+(paused?'True':'False')
    const sep=spent==null?'- active=- staged=- stagingEnabled=- checked=False':
      '37/'+(enabled?short:-1)+'/'+(spent?'True':'False')+flags(spent,loading,enabled)
    return t+' STOBS '+tag+' frame='+f+' '+id+' st=2 proto=2 n='+n+phase+' motor=87/'+full+'/True/0.0000 sep='+sep+extra
  }
  const b=[...base,'1 STAGING 44.4',
    row(1.1,'ActivateNextStage-in',parent,total,false),
    row(1.1,'event',parent,total,false,' activated=1'),
    '1.1 SEP-HIT edge=in frame=100 id='+parent+' part=37 spent=False'+flags(false),
    row(1.1,'ModuleDecouple.OnDecouple-in',parent,total,false,' part=37'),
    row(1.11,'RecalculateVesselStaging-in',child,booster,false),
    row(1.11,'RecalculateVesselStaging-out',child,booster,false),
    '1.12 SEP-HIT edge=out frame=100 id='+child+' part=37 spent=True'+flags(true),
    row(1.12,'ModuleDecouple.OnDecouple-out',child,booster,true,' part=37'),
    row(1.12,'ActivateNextStage-out',parent,top,null),'1.2 UPPER 44.6'].join('\n')
  const c=[...base,row(1,'tick',parent,total,false),
    row(1.3,'tick',parent,top,null),row(2,'SetCurrentStage-in',child,booster,true,'',{ready:false}),
    '2.1 TAKE bbbbbbbb ut=45 id='+child,
    row(2.2,'tick',child,booster,true,'',{f:101}),'2.4 PILOT bbbbbbbb ut=45.1 own=Guest upd=Guest n='+booster,
    ...[2.7,3.2,3.7,4.2].map((t,i)=>row(t,'tick',child,booster,true,'',{f:102+i})),
    '4.5 CUT MARK 48 id='+child+' n='+booster+' owner=C'].join('\n')
  const a=[...base,'5 QUEUED take id='+child,
    row(5.1,'tick',child,booster,true,'',{f:201,packed:true,ready:false,paused:true,loading:true,enabled:false}),
    row(5.3,'tick',child,booster,true,'',{f:202,packed:true,ready:false,paused:true,enabled:false}),
    '5.4 ARMED 48 id='+child+' n='+booster+' own=Host upd=Host incident=7 warning=9 landing=True',
    '5.5 RELIEF PROOF role=A active=True incident=7 warning=9',
    row(5.8,'tick',child,booster,true,'',{f:203,packed:true,ready:false,paused:true,enabled:false}),
    row(6.1,'tick',child,booster,true,'',{f:204,packed:true,ready:true,enabled:false}),
    row(6.3,'tick',child,booster,true,'',{f:205,enabled:false}),
    '6.4 PILOT bbbbbbbb ut=49 own=Host upd=Host n='+booster,
    row(6.8,'tick',child,booster,true,'',{f:206,enabled:false}),
    '7 CONTACT 50 n='+booster,'7 TOUCH ut=50',
    row(7.3,'tick',child,booster,true,'',{f:207,enabled:false})].join('\n')
  const diag=['split part=37 count='+total+'->'+top+'+'+booster,
    'validated remaps count='+booster,'accepted child','validated remaps count='+top,'accepted parent',
    'applied part=37'].map(x=>'[LMP]: NSP spent '+x).join('\n')
  return {A:a,B:b,C:c,logs:{C:diag}}
}
test('split between GUIDs in one frame, transient A, distinct stagingEnabled and variable partition',()=>{
  for(const opts of [{},{top:5,booster:12},{top:2,booster:2}]){
    const f=fixture(opts),result=auditSpent(f)
    assert.equal(result.status,'passed',JSON.stringify(result))
    assert.equal(result.ok,true)
    assert.equal(result.complete,true)
    assert.equal(result.signals.A.firstLoaded.active,'True')
    assert.equal(result.signals.A.paused.active,'False')
    assert.equal(result.signals.C.focus.spent,'True')
    assert.deepEqual(result.hits,{A:0,B:2,C:0})
    assert.deepEqual(result.partition,[(opts.top??2)+(opts.booster??3),opts.top??2,opts.booster??3])
    assert.deepEqual(result.coverage.A.stagingEnabled,['False'])
    assert.deepEqual(result.coverage.C.stagingEnabled,['True'])
    delete f.logs
    assert.equal(auditSpent(f).ok,true)
  }
})
const change=(pattern,from,to)=>s=>s.split('\n').map(l=>l.includes(pattern)?l.replace(from,to):l).join('\n')
const drop=pattern=>s=>s.split('\n').filter(l=>!l.includes(pattern)).join('\n')
const extra=tag=>s=>s+'\n9 '+tag
const negatives=[
  ['absent setup','B',drop('SEP-CHECK')],
  ['missing hook','A',drop('STOBS-HOOK ModuleDecouple.OnDecouple')],
  ['hook after ready','C',s=>s.replace('0.4 SEP-CHECK','0.51 SEP-CHECK')],
  ['corrupt marker','A',s=>s.replace('ok=True','ok=False')],
  ['instrumentation failed','C',extra('STOBS-INVALID step=setup')],
  ['missing callback','B',drop('SEP-HIT edge=out')],
  ['second separation','B',extra('SEP-HIT edge=in frame=212 id='+parent+' part=37 spent=False')],
  ['different part','B',change('SEP-HIT edge=out','part=37','part=38')],
  ['same vessel after split','B',change('SEP-HIT edge=out',child,parent)],
  ['unequal frames','B',change('SEP-HIT edge=out','frame=100','frame=101')],
  ['different live id','B',change('OnDecouple-in frame=',parent,other)],
  ['unexpected receiver callback','C',extra('SEP-HIT edge=in frame=302 id='+child+' part=37 spent=False')],
  ['A callback','A',extra('SEP-HIT edge=out frame=302 id='+child+' part=37 spent=True')],
  ['B never set spent','B',change('SEP-HIT edge=out','spent=True','spent=False')],
  ['B repeated field','B',change('SEP-HIT edge=out','active=False','active=True active=False')],
  ['B staged changed','B',change('SEP-HIT edge=out','staged=True','staged=False')],
  ['B no menu event','B',change('SEP-HIT edge=out','checked=True','checked=False')],
  ['B count wrong','B',change('ActivateNextStage-out','n=2','n=3')],
  ['B reversed','B',s=>s.replace('edge=in','edge=tmp').replace('edge=out','edge=in').replace('edge=tmp','edge=out')],
  ['receiver fake prior spent','C',change('1 STOBS tick','/1/False','/1/True')],
  ['remanent absent','C',drop('1.3 STOBS tick')],
  ['late repair after focus','C',change('SetCurrentStage-in','active=False','active=True')],
  ['receiver changed later','C',change('3.7 STOBS tick','/1/True','/1/False')],
  ['rearmed after first load','A',change('frame=203','active=False','active=True')],
  ['unchecked is not inactive','A',change('frame=204','checked=True','checked=False')],
  ['placeholder is not inactive','C',change('frame=103','active=False','active=-')],
  ['A early load is already ready','A',change('frame=201','ready=False','ready=True')],
  ['C wrong UID','C',change('frame=103','sep=37','sep=38')],
  ['C gap','C',s=>s.split('\n').filter(l=>!/^([23]\.[727]) STOBS tick/.test(l)).join('\n')],
  ['C no post-control sample','C',s=>s.split('\n').filter(l=>!l.includes('STOBS tick')||+l.split(' ')[0]<2.4).join('\n')],
  ['A stale post-touch','A',drop('frame=207')],
  ['A changed owner','A',change(' PILOT ','upd=Host','upd=Unknown')],
  ['C no authority','C',change(' PILOT ','own=Guest','own=')],
  ['hidden B action','B',extra('STOBS ModuleDecouplerBase.Decouple frame=201 '+parent+' st=2 proto=2 n=2 packed=False ready=True paused=False sep=- part=37')],
  ['A wrong child','A',change(' ARMED ',child,other)],
  ['A no completed opening','A',s=>s.replaceAll('packed=False','packed=True')],
  ['A no focus proof','A',drop('RELIEF PROOF')],
  ['A invalid session','A',change('RELIEF PROOF','warning=9','warning=7')],
  ['A and C unrelated','A',s=>s.replaceAll(child,other)]
]
for(const [label,role,edit] of negatives)test(label,()=>{
  const f=fixture(),before=f[role]
  f[role]=edit(before)
  assert.notEqual(f[role],before,'mutation did not apply')
  assert.equal(auditSpent(f).ok,false)
})
test('optional diagnostics must agree with observed state',()=>{
  const f=fixture()
  for(const log of ['',drop('applied part')(f.logs.C),f.logs.C+'\nNSP spent reject event.missing',
    f.logs.C+'\nNSP spent applied part=37',f.logs.C.replace('applied part=37','applied part=91')]){
    assert.equal(auditSpent({...f,logs:{C:log}}).ok,false)
  }
  assert.equal(auditSpent({...f,logs:{A:f.logs.C}}).ok,false)
})
test('legacy snapshots are insufficient',()=>{
  const f=fixture()
  for(const role of ['A','B','C'])f[role]=f[role].split('\n').filter(l=>!l.includes(' SEP-')).join('\n')
  const result=auditSpent(f)
  assert.equal(result.ok,false)
  assert.equal(result.status,'incomplete')
  assert.equal(result.complete,false)
  assert.equal(auditSpent({}).ok,false)
})

// Parent and child receipts have independent per-vessel queues. Source packet
// stamp checks belong to Control65, whose decision is visible via reject.
const split='split part=37 count=5->2+3',apply='applied part=37'
const P='accepted parent',C='accepted child'
function receipts(...records){
  const f=fixture()
  f.logs.C=records.map(x=>'[LMP]: NSP spent '+x).join('\r\n')
  return auditSpent(f)
}
test('valid parent-first drain with remaps and identical repeats on both sides',()=>{
  const r=receipts(split,'validated remaps count=2',P,P,'validated remaps count=3',C,C,P,apply)
  assert.equal(r.status,'passed')
  assert.equal(r.diagnostic,'applied')
  assert.deepEqual(r.receipts,{child:2,parent:3})
})
test('every receipt sequence of up to six markers requires both sides and permits repeats',()=>{
  for(let size=0;size<=6;size++)for(let bits=0;bits<(1<<size);bits++){
    const order=Array.from({length:size},(_,i)=>bits&(1<<i)?P:C)
    const expected=order.includes(C)&&order.includes(P)
    const r=receipts(split,...order,apply)
    assert.equal(r.ok,expected,order.join(','))
    assert.equal(r.diagnostic,expected?'applied':'unproven')
  }
})
for(const [label,...events] of [
  ['receipt before split',P,split,C,P,apply],
  ['repeated receipt after application',split,P,C,apply,C],
  ['premature application',split,C,apply,P],
  ['wrong marker on repeat',split,C,P,'accepted child changed',apply],
  ['unknown receipt',split,C,P,'accepted other',apply],
  ['mismatched split among valid markers',split,P,'split part=88 count=5->2+3',C,apply],
  ['duplicate split',split,C,split,P,apply],
  ['application for a different part',split,C,P,'applied part=38'],
  ['two matching applications',split,P,C,apply,apply],
  ['second application elsewhere',split,P,C,apply,'applied part=38'],
  ['rejected packet stamps',split,P,C,'reject order.pair',apply],
  ['rejected duplicate identity',split,P,C,'reject proto.parts child',apply]
])test('invalid diagnostic sequence - '+label,()=>{
  const r=receipts(...events)
  assert.equal(r.status,'failed')
  assert.equal(r.ok,false)
  assert.notEqual(r.diagnostic,'applied')
})
test('incomplete diagnostic without application',()=>{
  const r=receipts(split,P,C,P)
  assert.equal(r.status,'incomplete')
  assert.ok(r.missing.includes('C.trace.applied'))
})
test('coverage deadline stays at three intervals of 500 ms',()=>{
  const f=fixture()
  f.C=drop('2.7 STOBS tick')(drop('3.2 STOBS tick')(f.C))
  const boundary=auditSpent(f)
  assert.equal(boundary.coverage.C.maxGap,1.5)
  assert.equal(boundary.status,'passed')
  f.C=f.C.replace('3.7 STOBS tick','3.7001 STOBS tick')
  const late=auditSpent(f)
  assert.equal(late.status,'incomplete')
  assert.deepEqual(late.missing,['C.coverage-gap'])
})
function returned(wire='True'){
  const f=fixture()
  f.A=f.A.replaceAll('Host','Guest').replace('RELIEF PROOF role=A','RELIEF PROOF role=C')
    .replace('landing=True','landing=True source=9223372036854775806 session=9223372036854775807 seq=23 pose=True')
  f.C=f.C.replace('owner=C','owner=C session=9223372036854775806').split('\n').map(s=>s.includes(' '+child+' ')?s.replace('stagingEnabled=True','stagingEnabled=False'):s).join('\n')
  f.logs.C=f.logs.C.replace('accepted child','wire staging='+wire+'\n[LMP]: NSP spent accepted child')
  return {...f,returning:true,requireDisabled:true}
}
test('same pilot with different int64 sessions and observable wire, including the pre-LateUpdate value',()=>{
  for(const wire of ['True','False']){
    const f=returned(wire)
    const r=auditSpent(f)
    assert.equal(r.ok,true,JSON.stringify(r))
    assert.equal(r.staging.C.disabled,true)
    assert.equal(r.staging.C2.disabled,true)
    assert.deepEqual(r.wire,[wire])
    assert.equal(auditSpent({...f,returning:false}).ok,false)
  }
})
test('repeated wire proofs belong to their own accepted child, not the parent',()=>{
  const f=returned()
  f.logs.C=f.logs.C.replace('accepted child','accepted child\n[LMP]: NSP spent wire staging=False\n[LMP]: NSP spent accepted child')
  assert.deepEqual(auditSpent(f).wire,['True','False'])
  assert.equal(auditSpent(f).ok,true)
})
for(const [label,damage] of [
  ['old session',f=>f.A=f.A.replace('session=9223372036854775807','session=9223372036854775806')],
  ['unknown source',f=>f.C=f.C.replace('9223372036854775806','9223372036854775805')],
  ['invalid source',f=>f.C=f.C.replace('session=','x=')],
  ['overflow session',f=>f.A=f.A.replace('9223372036854775807','9223372036854775808')],
  ['invalid sequence',f=>f.A=f.A.replace('seq=23','seq=0')],
  ['no position proof',f=>f.A=f.A.replace('pose=True','pose=False')],
  ['other player',f=>f.A=f.A.replaceAll('Guest','Another')],
  ['wrong proof role',f=>f.A=f.A.replace('role=C','role=A')],
  ['C staging still enabled',f=>f.C=f.C.replace('stagingEnabled=False','stagingEnabled=True')],
  ['C2 staging still enabled',f=>f.A=f.A.split('\n').map(s=>s.includes('frame=205 ')?s.replace('stagingEnabled=False','stagingEnabled=True'):s).join('\n')],
  ['no C wire trace',f=>f.logs={}],
  ['no wire',f=>f.logs.C=f.logs.C.replace('wire staging=True','other')],
  ['invalid wire',f=>f.logs.C=f.logs.C.replace('wire staging=True','wire staging=unknown')],
  ['delayed wire',f=>f.logs.C=f.logs.C.replace('wire staging=True\n[LMP]: NSP spent accepted child','accepted child\n[LMP]: NSP spent wire staging=True')],
  ['duplicate wire',f=>f.logs.C=f.logs.C.replace('wire staging=True','wire staging=True\n[LMP]: NSP spent wire staging=False')],
  ['duplicate accepted child without its own packet',f=>f.logs.C=f.logs.C.replace('accepted child','accepted child\n[LMP]: NSP spent accepted child')],
  ['wrong cut owner',f=>f.C=f.C.replace('owner=C','owner=A')]
])test('reject returning pilot: '+label,()=>{
  const f=returned()
  damage(f)
  assert.equal(auditSpent(f).ok,false)
})
