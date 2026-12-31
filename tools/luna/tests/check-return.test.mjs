import {test} from 'node:test'
import assert from 'node:assert/strict'
import {distinctGround,exitCharge,timeJumps,coastProof,certify,bridge,manifest,hostProof,recovery,inventory,localFreeze,restart,checkpoint,landing,checkSnapshot,diskCharge,stageIntent,clientProblems} from '../check-return.mjs'

const B='b'.repeat(32),C='c'.repeat(32),ids={B,C}
const source='639343075263733545',back='639343075263733547'
const parts=Array.from({length:12},(_,i)=>String(i+1)),upper=['13','14','15','16','17']
const pos='-0.01000000,-74.76559532'
const f={ut:'10',seq:'9',LF:'99',tanks:'6',transfer:'7'}
const pose={alt:'380',agl:'320',throttle:'0.600000',ox:'121'}
const host={ut:'12',incident:'7',f,pose}
const pilot=(n='C')=>'NSP_KSP'+n
const packet=(x=1)=>({received:1,sent:x,dropped:1-x})
const relay=()=>{
  const rows=[{event:'ready',delayMs:40,jitterMs:10,loss:.01,disconnect:true,start:0,seeds:{up:1,down:2}}]
  for(let i=0;i<100;i++){
    if(i===5)rows.push({event:'outage-start',start:i})
    if(i===65)rows.push({event:'outage-end',start:5,end:i,droppedUp:60,droppedDown:60})
    if(i===68)rows.push({event:'guest-rebound',at:i})
    const sent=+(i<5||i>=65)
    rows.push({event:'second',start:i,up:packet(sent),down:packet(sent)})
  }
  const stats={received:100,sent:40,dropped:60}
  rows.push({event:'final',start:0,end:100,disconnect:{rebound:true},stoppedDuringCut:false,
    outage:{start:5,end:65},up:{...stats},down:{...stats}})
  return rows
}
test('60 s measured C outage, real rebound and both directions accounted',()=>{
  assert.equal(bridge(relay(),'C',7).restore,65)
  for(const damage of [
    r=>r.find(x=>x.event==='outage-end').end=64.999,
    r=>r.find(x=>x.event==='second'&&x.start===20).up.sent=1,
    r=>r.find(x=>x.event==='guest-rebound').at=62,
    r=>r.splice(21,1),
    r=>r.at(-1).down.sent++,
    r=>r.push(r[0])
  ]){const r=relay();damage(r);assert.throws(()=>bridge(r,'C',7))}
})
test('first client locally stopped, fixed UT and id',()=>{
  const xs=Array.from({length:27},(_,i)=>({scene:'FLIGHT',at:11+i*.2,focus:C,UT:'10',scale:'0',link:'True'}))
  const run=periodic=>localFreeze({periodic},{cut:10,restore:70},'C',C)
  run(xs)
  for(const bad of [{UT:'10.001'},{focus:B},{scale:'1'}]){
    const rows=structuredClone(xs);Object.assign(rows[16],bad);assert.throws(()=>run(rows))
  }
})

const log=()=>{
  const h=['Loaded plugin: Nsp.Time.ClockPlugin','Address 127.0.0.1 Port 8800',
    'Client NSP_KSPB test handshake successful','Client NSP_KSPC test handshake successful']
  const locks=(r,k)=>['Control','Update'].forEach(t=>h.push(pilot(r)+' '+k+' lock '+t+' - '+ids[r]+' - '+pilot(r)))
  locks('B','acquired'); locks('C','acquired')
  h.push('[NSP.Clock] fuel freeze transfer=7 seq=9 ut=10 tanks=6 LF=99',
    '[NSP.Clock] landing freeze transfer=7 seq=9 alt=380 agl=320 throttle=0.600000 ox=121',
    '[NSP.Clock] emergency 7 vessel=True ut=12','[NSP.Clock] r=7 n=2 ut=12 rate=0',
    'NSP_KSPC sent Connection end message, reason: Connection timed out','[NSP.Clock] r=8 n=1 ut=12 rate=0')
  locks('C','released')
  h.push('[NSP.Clock] r=9 n=2 ut=12 rate=0','Client NSP_KSPC test handshake successful')
  locks('C','acquired')
  h.push('[NSP.Clock] resumed incident=7 ut=12','[NSP.Clock] r=10 n=2 ut=12 rate=1')
  return h.join('\n')
}
test('server phases require release, same pilot returning, new locks and unique unpause',()=>{
  const h=log()
  hostProof(h.split('[NSP.Clock] r=9')[0],ids,2)
  hostProof(h,ids,5)
  for(const wrong of [
    h.replace('r=8 n=1','r=8 n=2'),h.replace('r=8 n=1 ut=12','r=8 n=1 ut=13'),
    h.replace('r=9 n=2 ut=12 rate=0','r=9 n=2 ut=12 rate=1'),
    h.replace('released lock Control','acquired lock Control'),
    h.replace('released lock Update','acquired lock Update'),
    h.replace('Client NSP_KSPC','Client NSP_KSP113'),h.replace('transfer=7 seq=9 alt','transfer=7 seq=8 alt'),
    h+'\nClient NSP_KSPC another handshake successful',h+'\n[NSP.Clock] resumed incident=7 ut=12',
    h+'\n[NSP.Clock] fuel freeze transfer=7 seq=9 ut=10 tanks=6 LF=99',
    h.replace('[NSP.Clock] resumed','NSP_KSPB released lock Update - '+B+' - NSP_KSPB\n[NSP.Clock] resumed'),
    h.replace('[NSP.Clock] resumed','NSP_KSPB acquired lock Control - '+C+' - NSP_KSPB\n[NSP.Clock] resumed')
  ])assert.throws(()=>hostProof(wrong,ids,5))
})
const frame=()=>({incident:'7',warning:'4',total:'1',rate:'0',clock:'12',fresh:'True',
  value:'12',scale:'0',link:'False',periodic:{paused:'True'},n:'2',loss:[{id:C,who:'C',source,seq:'9',
  sample:'True',landing:'True',transfer:'7',back:'True',received:'True',claimed:'True',reconciled:'True',ready:'True'}]})
test('one frozen incident always points to original session, vessel and stock',()=>{
  const run=x=>manifest(x,host,{session:source},C)
  run(frame())
  for(const changed of [{id:B},{seq:'10'},{source:back},{transfer:'8'},{received:'False'},{back:'False'},{landing:'False'}]){
    const h=frame();Object.assign(h.loss[0],changed);assert.throws(()=>run(h))
  }
  for(const changed of [{value:'12.001'},{clock:'13'},{scale:'1'},{incident:'9'},{periodic:{paused:'False'}}])
    assert.throws(()=>run({...frame(),...changed}))
})
const tanks='1/LiquidFuel/49,1/Oxidizer/60,2/LiquidFuel/50,2/Oxidizer/61,3/ElectricCharge/1000,4/ElectricCharge/15'
const row=(at,extra={})=>({at,ut:12,value:'12',id:C,n:'12',own:pilot(),upd:pilot(),loaded:'True',spec:'False',
  packed:'True',LF:'99',Ox:'121',ec:'1015',tanks,stage:'2',pos,h:'380',agl:'320',speed:'100',v:'-100',thrust:'0',t:'0.6000',...extra})
const ctx=()=>{
  const take={at:90,id:C,incident:'7',transfer:'7',warning:'4'}
  const arm={at:95,id:C,incident:'7',transfer:'7',warning:'4',value:'12',session:back,source,pose:'True',seq:'9',
    landing:'True',own:pilot(),upd:pilot(),n:'12'}
  const events={'QUEUED take':[take],ARMED:[arm],'cmd take':[{at:89.9,body:'cmd take 7 '+C+' 7 4'}],
    'cmd arm':[{at:94.98,body:'cmd arm '+C}]}
  const ksc={...frame(),at:89.8,scene:'SPACECENTER',focus:'-'}
  ksc.loss[0].ready='False'
  const craft=[row(94.9),row(95.3)]
  const log='NSP landing pose id='+C+' seq=9 sample=10 ut=12 loaded=True alt=380 agl=320 speed=100 throttle=0.60000\n'+
    'NSP fuel matched=True acquired=True transfer=7 seq=9 ut=10 tanks=6 LF=99 vessel='+C+' EC=1015 applied=True'
  const C2={role:'C',key:'C2',log,events,session:back,craft,rows:[],hold:[ksc,{...frame(),focus:C,scene:'FLIGHT',at:94.8}],
    layout:[{ships:[{id:B,parts:upper},{id:C,parts}]}],single:k=>events[k][0],event:k=>events[k]??[]}
  const bound=[row(8,{ut:9.9,h:'390',agl:'330',thrust:'101'}),row(9,{ut:10.1,h:'370',agl:'310',thrust:'101'})]
  return {ids,banks:[{part:'3',capacity:1000},{part:'4',capacity:15}],sets:{B:upper,C:parts},net:{C:{cut:10}},before:{stage:'2'},host,result:{},src:{
    C2,C:{session:source,craft:bound},B:{event:()=>[]}}}
}
test('quiet position and the original per-part checkpoint are mandatory',()=>{
  const c=ctx();recovery(c)
  assert.equal(c.result.checkpoint.horizontal,0)
  assert.equal(c.result.take.samples,2)
})
for(const [label,damage] of [
  ['duplicate acquired delivery',x=>x.C2.log+='\n'+x.C2.log.split('\n')[1]],
  ['duplicate delivery under another transfer',x=>x.C2.log+='\n'+x.C2.log.split('\n')[1].replace('transfer=7','transfer=8')],
  ['extra delivery without transfer ID',x=>x.C2.log+='\n'+x.C2.log.split('\n')[1].replace('transfer=7 ','')],
  ['foreign landing pose',x=>x.C2.log+='\n'+x.C2.log.split('\n')[0].replace(C,B)],
  ['acquisition ambiguous',x=>x.C2.log=x.C2.log.replace('acquired=True','acquired=-')],
  ['wrong receipt',x=>x.C2.log=x.C2.log.replace('matched=True','matched=False')],
  ['wrong original session',x=>x.C2.events.ARMED[0].source=back],
  ['wrong returning session',x=>x.C2.events.ARMED[0].session=source],
  ['unverified pose',x=>x.C2.events.ARMED[0].pose='False'],
  ['wrong inventory on first sample',x=>x.C2.craft[0].tanks=tanks.replace('/49,','/50,').replace('2/LiquidFuel/50','2/LiquidFuel/49')],
  ['missing per-part battery',x=>x.C2.craft[1].tanks=tanks.split(',').slice(0,-1).join(',')],
  ['source altitude wrong',x=>x.C.craft[1].h='374'],
  ['source speed wrong',x=>x.C.craft[1].speed='102'],
  ['source altitude radar wrong',x=>x.C.craft[1].agl='312'],
  ['source bracket missing',x=>x.C.craft.shift()],
  ['checkpoint lateral drift',x=>x.C2.craft[0].pos='-0.01300000,-74.76559532'],
  ['old coordinates',x=>x.C2.craft[1].pos='-0.010,-74.766'],
  ['unknown focus',x=>x.C2.craft[1].id=B],
  ['wrong controller',x=>x.C2.craft[1].own='Other'],
  ['early thrust',x=>x.C2.craft[0].thrust='1']
])test(label,()=>{const c=ctx();damage(c.src);assert.throws(()=>recovery(c))})

function idle(at,ut,extra={}){
  const ec=1015-(ut-12)*.051
  return row(at,{ut,ec:ec.toFixed(9),tanks:tanks.replace('/1000,','/'+(1000*ec/1015).toFixed(9)+',')
    .replace('/15','/'+(15*ec/1015).toFixed(9)),...extra})
}
test('an already powered first unpacked sample preserves the same pilot and position',()=>{
  const c=ctx(); recovery(c)
  const first=row(97.1,{ut:13,h:'378',packed:'False',thrust:'100',LF:'98.91',Ox:'120.89',tanks:tanks.replace('/49,','/48.91,').replace('/60,','/59.89,')})
  const packed=[idle(96.2,12),idle(96.6,12.5),idle(97,12.98)]
  c.src.C2.craft.push(...packed,first)
  const run=()=>restart(c,96,first,first,{ut:13,ign:'True'})
  assert.equal(run().altitude,0)
  for(const [r,k,v] of [[packed[1],'speed','80'],[packed[1],'h','377'],[first,'thrust','0'],[first,'own','Other'],[first,'h','373']]){
    const old=r[k];r[k]=v;assert.throws(run);r[k]=old
  }
})
test('persisted fuel and individual battery slots are verifiable',()=>{
  const stock=inventory(row(1),parts)
  const file='pid = '+C+'\nsit = LANDED\nlanded = True\nstg = 2\nlastUT = 30\n'+parts.map(id=>
    'PART\n{\nuid = '+id+'\n'+[...stock].filter(([k])=>k.startsWith(id+'/')).map(([k,v])=>'name = '+k.split('/')[1]+'\namount = '+v).join('\n')+'\n}\n').join('')
  checkSnapshot(file,C,parts,'C',stock)
  assert.equal(diskCharge(file,stock).length,2)
  for(const altered of [file.replace('amount = 49','amount = 50'),file.replace('uid = 7','uid = 8'),file.replace('LANDED','FLYING')])
    assert.throws(()=>checkSnapshot(altered,C,parts,'C',stock))
})

function activations(){
  const rows=[]
  function add(at,body,extra={}){
    const [kind,value]=body.split(' ')
    rows.push({at,body,kind,value,...extra})
  }
  function callback(at,frame,st){
    const base={frame,n:'17',st:String(st),packed:'False',paused:'False',ready:'True'}
    add(at,'STOBS ActivateNextStage-in frame='+frame+' '+B,base)
    add(at+.02,'STOBS event frame='+frame+' '+B,{...base,activated:String(st-1)})
    add(at+.03,'STOBS ActivateNextStage-out frame='+frame+' '+B,{...base,n:st===3?'17':'5',st:String(st-1)})
  }
  add(1,'GO',{id:B})
  add(1.05,'start stage')
  add(1.06,'M 90 '+B.slice(0,8)+' FLYING')
  callback(1.2,'120',3)
  add(1.6,'STOBS SetCurrentStage-in frame=152 '+B)
  add(2,'M 91 '+B.slice(0,8)+' FLYING')
  add(105,'MECO 191')
  add(113,'STAGING 199',{h:'25320',atm:'70000'})
  callback(113.2,'9000',2)
  return {rows,single:k=>rows.find(r=>r.kind===k)}
}
test('only actual stage activations consume a fresh intent, regardless of flight flag',()=>{
  const b=activations()
  assert.deepEqual(stageIntent(b).map(x=>x.kind),['launch','split'])
  b.rows=b.rows.slice(0,8)
  assert.equal(stageIntent(b,false).length,1)
  assert.throws(()=>stageIntent(b,true))
})
for(const [label,damage] of [
  ['second stage replay before coast',r=>r.splice(8,0,{...r[3],at:2.1,frame:'121',st:'2'})],
  ['missing launch',r=>r.splice(1,1)],
  ['missing staging',r=>r.splice(9,1)],
  ['staging without coast',r=>r.splice(8,1)],
  ['two commands one call',r=>r.splice(9,0,r[9])],
  ['activation after 1.5 s',r=>r[3].at=r[1].at+1.5],
  ['orphan callback',r=>r.splice(4,1)],
  ['premature separation',r=>r[9].h='90'],
  ['wrong vessel',r=>r[10].body=r[10].body.replace(B,C)],
  ['cross-frame result',r=>r[12].frame='9001'],
  ['stale extra input',r=>r.push({...r[10],at:114,frame:'9999'})]
])test(label,()=>{
  const b=activations()
  damage(b.rows)
  assert.throws(()=>stageIntent(b))
})
test('a crash or explosion blocks approval even if thrust and touchdown otherwise look correct',()=>{
  for(const log of ['probeStackSmall Exploded!!','blast awesomeness: 0.5','vessel abc crashed','crashed through terrain','NSP fuel matched=False'])
    assert.match(clientProblems(log,'C'),/^C explosion/)
  assert.equal(clientProblems('NSP fuel matched=True','B'),null)
})

function landed(){
  const session='20'
  const metric=(at,ut,role,extra={})=>({at,ut,owners:pilot(role)+'/'+pilot(role),fi:'True',spec:'False',n:role==='B'?'5':'12',
    short:ids[role].slice(0,8),pe:'78000',ap:'84000',LF:'64',Ox:'78',state:role==='B'?'ORBITING':'LANDED',
    thrust:'0',chute:'',st:'1',pitch:'88',vel:'0.02',...extra})
  const b=[metric(9.5,9,'B'),metric(93,20,'B'),metric(106,33,'B')]
  const c=[metric(90.2,17.2,'C',{state:'FLYING',agl:'310',v:'-100',thrust:'99',t:'.6'}),
    metric(92.9,19.9,'C',{state:'FLYING',agl:'1',v:'-1.8',vel:'1.9',thrust:'85',leg:'1.0,1.0,1.0,1.0'}),
    ...Array.from({length:61},(_,i)=>metric(93+i*.2,20+i*.2,'C'))]
  const events={INSERT:{at:5},'ORBIT CUT':{at:6},PILOT:{at:90.02},BRAKE:{at:90.1,h:'319',speed:'-99'},
    CONTACT:{at:92.98,value:'19.98',n:'12',vert:'-1.6',lat:'0.2'},TOUCH:{at:92.99,ut:'19.98',land:'FLYING',v:'1.61'}}
  const s=metrics=>({metrics,single:k=>events[k],clock:metrics.slice(1).map(r=>({...r,session,rate:'1',incident:'0'}))})
  return {ids,src:{B:s(b),C2:s(c)},events,net:{C:{cut:10}},result:{resume:{at:90},stageParity:true,take:{before:1,LF:99,Ox:121}}}
}
test('powered landing, no chute, settled ten seconds, simultaneous orbit',()=>{
  const still=landed()
  landing(still);assert.equal(still.result.flight.pe,78000)
  for(const damage of [
    c=>c.src.B.metrics[1].pe='68000',
    c=>c.src.B.metrics[1].ut=21,
    c=>c.src.B.metrics[2].LF=70,
    c=>c.src.C2.metrics[1].thrust='0',
    c=>c.src.C2.metrics[1].chute='True',
    c=>c.src.C2.metrics[1].leg='1.0,1.0',
    c=>c.src.C2.metrics[1].vel='3.1',
    c=>c.src.C2.metrics[23].pitch='28',
    c=>c.src.C2.metrics.splice(20),
    c=>c.events.CONTACT.vert='-4'
  ]){const c=landed();damage(c);assert.throws(()=>landing(c))}
})

test('the entire rollout is unapproved across even one 1.0000 s observation hole',()=>{
  const check=points=>coastProof(points[0],points.slice(1,-1).map(at=>({at})),points.at(-1))
  const good=check([0,.25,1.2499,1.6])
  assert.equal(certify({coastCoverage:good}).coastCoverage.ok,true)
  for(const stamps of [[0,1,1.6],[0,.2,1.2,1.8],[0,.2,1.2],[72209,72209.0118,72210.1188,72210.3]]){
    const result={approved:true,complete:true,coastCoverage:check(stamps),phase:'final'}
    assert.throws(()=>certify(result),e=>e.observations===result&&e.message.includes('gap'))
    assert.equal(result.approved,false)
    assert.equal(result.complete,false)
  }
})

function deliveries(lines){
  const c=ctx()
  const [pose,m]=c.src.C2.log.split('\n')
  const receipt=(acquired,applied)=>m.replace('acquired=True','acquired='+acquired).replace(' applied=True',applied==null?'':' applied='+applied)
  c.src.C2.log=[pose,...lines.map(x=>receipt(...x))].join('\n')
  return c
}
test('one write and several positive confirmations, including a delayed lock callback',()=>{
  for(const entries of [
    [['True','True']],
    [['True','True'],['True','False']],
    [['False','True'],['True','False'],['True','False']]
  ]){
    const r=recovery(deliveries(entries))
    assert.equal(r.delivery.applied,1)
    assert.equal(r.delivery.ok,true)
    assert.equal(r.delivery.confirmations,entries.length)
  }
})
for(const [why,lines] of [
  ['no primary write',[['True','False']]],
  ['missing owned confirmation',[['False','True']]],
  ['ambiguous acquired flag',[['False','True'],['-','False']]],
  ['duplicate application',[['False','True'],['True','True']]],
  ['no proof in earlier instrument',[['True',null]]],
  ['multiple confirmations with no applied evidence',[['False',null],['True',null],['True',null]]],
  ['mixed instrument versions',[['False','True'],['True',null]]],
  ['write after acquisition',[['True','False'],['True','True']]],
  ['garbled value',[['False','True'],['True','-']]]
])test('delivery rejected: '+why,()=>assert.throws(()=>recovery(deliveries(lines))))

test('time adjustment in flight is fatal independently of observed touchdown',()=>{
  const event='[LMP] Adjusted time from: 170.2 to: 173.8 due to error: -3600'
  const scene=name=>'[LMP][HEARTBEAT] tick t=0.0s scene='+name+' vessels=7 frame=101'
  const jump=timeJumps([scene('SPACECENTER'),event,scene('FLIGHT'),event,scene('SPACECENTER'),event].join('\n'),'B')
  assert.equal(jump.length,1)
  assert.equal(jump[0].lineNumber,4)
  assert.equal(jump[0].scene,'FLIGHT')
  assert.ok(Math.abs(jump[0].seconds-3.6)<1e-8)
  assert.throws(()=>certify({timeJumps:jump,complete:true,approved:true}),/Adjusted time from/)
  assert.equal(timeJumps(scene('SPACECENTER')+'\n'+event,'C2').length,0)
  assert.equal(timeJumps(event,'C2')[0].scene,'UNKNOWN')
  const back=timeJumps(scene('FLIGHT')+'\n'+event.replace('173.8','161.9'),'C')
  assert.ok(back[0].seconds<0)
  assert.throws(()=>certify({timeJumps:back}))
})

function returnEdge(){
  const c=ctx();recovery(c)
  const packed=[idle(96.1,12),idle(96.55,12.5),idle(97,13)]
  const first=idle(97.01,13,{packed:'False'})
  const echo={...first,at:97.015}
  const burn=row(97.03,{ut:13.02,packed:'False',thrust:'100',h:'378',LF:'98.91',Ox:'120.89',
    tanks:tanks.replace('/49,','/48.91,').replace('/60,','/59.89,')})
  c.src.C2.craft.push(...packed,first,echo,burn)
  return {c,packed,first,echo,burn,check:()=>restart(c,96,first,burn,{ut:13,ign:'True'})}
}
test('an interrupted fixed-step trace cannot pass on display altitude alone',()=>{
  const fixture=returnEdge()
  fixture.c.src.C2.rows.push({kind:'UPSYNC',value:'begin'})
  assert.throws(fixture.check,/UPSYNC/)
})
test('repeated render samples at unpack register no physical step before first powered movement',()=>{
  const r=returnEdge().check()
  assert.equal(r.transitionSamples,2)
  assert.equal(r.generation.charge,1015)
  assert.ok(r.battery>0&&Math.abs(r.firstStep-.02)<1e-7)
})
for(const [label,damage] of [
  ['a step advanced without thrust',f=>{f.echo.ut=13.02;f.burn.ut=13.04}],
  ['moved in first powerless sample',f=>f.first.h=379.99],
  ['velocity changed before power',f=>f.echo.v=-99.9],
  ['motion after two physics ticks',f=>f.burn.ut=13.04],
  ['stale fuel at same UT',f=>f.echo.LF=98],
  ['late energy drain at same UT',f=>Object.assign(f.echo,idle(f.echo.at,13.01,{ut:13,packed:'False'}))],
  ['battery drain beyond wheel capacity',f=>Object.assign(f.packed[1],idle(96.55,32,{ut:12.5}))],
  ['spontaneous recharge during coast',f=>Object.assign(f.packed[2],row(97,{ut:13}))],
  ['idle drain missing',f=>Object.assign(f.packed[1],row(96.55,{ut:12.5}))],
  ['impossible alternator output',f=>f.burn.thrust=10],
  ['unknown battery capacity',f=>f.c.banks[0].capacity=1100],
  ['moved without propellant',f=>Object.assign(f.burn,{LF:99,Ox:121,tanks})],
  ['same thrust and no displacement',f=>f.burn.h=380],
  ['two tanks switched resources',f=>f.burn.tanks=f.burn.tanks.replace('/59.89,','/60,').replace('/61,','/60.89,')],
  ['lost ownership on same UT',f=>f.echo.upd='Other'],
  ['incompatible battery transfer',f=>f.echo.tanks=f.echo.tanks.replace(/3\/ElectricCharge\/[\d.]+,4\/ElectricCharge\/[\d.]+/,'3/ElectricCharge/999.949,4/ElectricCharge/15')]
])test(label,()=>{const f=returnEdge();damage(f);assert.throws(f.check)})

test('ambiguous fields or a second unnumbered delivery cannot hide a second application',()=>{
  const d=deliveries([['True','True']])
  d.src.C2.log+=' applied=True'
  assert.throws(()=>recovery(d),/ambiguous fuel fields/)
  const c=deliveries([['True','True']])
  c.src.C2.log+='\n'+c.src.C2.log.split('\n')[1].replace('transfer=7','transfer=0')
  assert.throws(()=>recovery(c))
})

function exitProof(){
  const session=back,id=C
  const batteries='3/999.99/1000,4/14.99/15'
  const receipt={session,vessel:id,seq:'32',ut:'100.1000004',batteries,i:45}
  const host={end:20,exitFreezes:[{i:31},{i:41,tanks:'6',LF:'99',ut:'100.100000',seq:'32'}],
    departures:[{i:35,session:'32'},{i:47,session}],states:[{ut:'100.2'}],receipts:[{i:33},receipt]}
  const byTank=[{part:'4',saved:14.99,capacity:15,observed:15},{part:'3',saved:999.99,capacity:1000,observed:1000}]
  const last={ut:99.96,n:'12',LF:99}
  function check(){
    const r=receipt
    r.line='[NSP.Clock] fuel exit vessel='+r.vessel+' session='+r.session+' seq='+r.seq+' ut='+r.ut+' batteries='+r.batteries
    return exitCharge(host,session,id,last,byTank)
  }
  return {host,receipt,last,byTank,check}
}
test('the exact accepted battery slots take precedence over an older render',()=>{
  const f=exitProof()
  const a=f.check()
  assert.equal(a.parity,true)
  assert.equal(a.difference,0)
  assert.equal(a.session,back)
  assert.equal(f.byTank[0].accepted,14.99)
  assert.equal(f.byTank[0].observed,15)
  assert.notEqual(f.byTank[0].acceptedMinusObserved,0)
  f.byTank[0].saved=14.98
  f.byTank[1].saved=1000
  assert.equal(f.check().parity,false)
})
for(const [label,damage] of [
  ['wrong vessel',f=>f.receipt.vessel=B],
  ['previous session',f=>f.receipt.session=source],
  ['wrong sequence',f=>f.receipt.seq='31'],
  ['wrong time',f=>f.receipt.ut=100.3],
  ['wrong fuel',f=>f.host.exitFreezes[1].LF=98],
  ['wrong tank count',f=>f.host.exitFreezes[1].tanks='4'],
  ['after departure',f=>f.receipt.i=48],
  ['before freeze',f=>f.receipt.i=40],
  ['duplicate record',f=>f.host.receipts.push(f.receipt)],
  ['missing record',f=>f.host.receipts.shift()],
  ['missing battery',f=>f.receipt.batteries='3/999.99/1000'],
  ['duplicate battery',f=>f.receipt.batteries='3/999.99/1000,3/14.99/15'],
  ['foreign battery',f=>f.receipt.batteries='3/999.99/1000,6/14.99/15'],
  ['wrong capacity',f=>f.receipt.batteries='3/999.99/2000,4/14.99/15'],
  ['over capacity',f=>f.receipt.batteries='3/1001/1000,4/14.99/15'],
  ['invalid decimal',f=>f.receipt.batteries='3/NaN/1000,4/14.99/15'],
  ['stale time',f=>f.last.ut=100.2],
  ['energy changed at identical UT',f=>f.last.ut=100.1000004],
  ['missing disk capacity',f=>delete f.byTank[0].capacity]
])test('reject exit receipt: '+label,()=>{const f=exitProof();damage(f);assert.throws(f.check)})

test('ground duplicates need an identical full pair and never extend coverage',()=>{
  const metrics=[1,1.01,1.02,1.2].map((at,i)=>({at,ut:i===3?20.2:20,body:'M landed'}))
  const craft=metrics.map(x=>({...x,at:x.at-.001,body:'CRAFT identical'}))
  assert.equal(distinctGround(metrics,craft).length,2)
  for(const alter of [
    (m,c)=>m[1].body='M exploded',
    (m,c)=>c[2].body='CRAFT changed',
    (m,c)=>c.splice(1,1),
    (m,c)=>c[2].ut=20.0001,
    (m,c)=>m[2].at=1.7
  ]){
    const a=structuredClone(metrics),b=structuredClone(craft)
    alter(a,b);assert.throws(()=>distinctGround(a,b))
  }
})
test('restoring the requested throttle at frozen release is distinguishable from same-UT input replay',()=>{
  const f=returnEdge()
  f.c.restoredThrottle='0.600000'
  const prev={...f.packed[0],at:96.02,t:'0.55'}
  f.c.src.C2.craft.splice(2,0,prev)
  assert.equal(f.check().restored,true)
  f.c.restoredThrottle='0.7'
  assert.throws(f.check,/unexplained input/)
  f.c.restoredThrottle='0.600000'
  f.c.src.C2.craft.splice(3,0,{...prev,at:96.03,t:'0.4'})
  assert.throws(f.check,/unexplained input/)
})
for(const [k,x] of [['t','0.61'],['stage',1],['h',379.99999],['v','-99.99999'],['speed','100.00001'],['agl','320.00001'],
  ['pos','-0.01000001,-74.76559532'],['LF','99.000000001'],['ec','1014.949000001']])
  test('identical UT rejects any change to '+k,()=>{const f=returnEdge();f.echo[k]=x;assert.throws(f.check)})
