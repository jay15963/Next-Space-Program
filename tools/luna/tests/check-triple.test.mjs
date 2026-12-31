import test from 'node:test'
import assert from 'node:assert/strict'
import {bridge,verifyManifest,localFreeze,layouts,inventory,hostProof,checkSnapshot,trace,verify} from '../check-triple.mjs'
const ids={B:'1'.repeat(32),C:'2'.repeat(32)}
const parts={B:['1','2','3','4','5'],C:Array.from({length:12},(_,i)=>String(i+6))}
parts.stack=[...parts.B,...parts.C]
const samples={B:{transfer:'7',seq:'4904'},C:{transfer:'9',seq:'9'}}
const server={first:'7',incident:'9',ut:'153.004258',samples}
const clients={B:{session:'9007199254740992'},C:{session:'9007199254740993'}}
function frame(){
  const f={role:'A',ut:+server.ut,value:server.ut,scale:'0.000',periodic:{paused:'True'},clock:server.ut,rate:'0',fresh:'True',link:'False',
    total:'2',serial:'1200',warning:'4',incident:'9'}
  f.loss=['B','C'].map(who=>({who,...samples[who],id:ids[who],source:clients[who].session,sample:'True',landing:'False',back:'True',ready:'True',claimed:'False',
    reconciled:'False',received:'True',serial:f.serial,incident:f.incident,warning:f.warning}))
  return f
}
test('two snapshots retain old session identity at 64-bit precision',()=>{
  assert.equal(+clients.B.session,+clients.C.session)
  verifyManifest(frame(),server,clients,ids)
  for(const change of [
    f=>f.loss.pop(), f=>f.loss.reverse(), f=>f.loss[0].source=clients.C.session,
    f=>f.loss[1].id=ids.B, f=>f.loss[0].seq='4905', f=>f.loss[0].transfer='9',
    f=>f.loss[1].sample='False',f=>f.loss[1].serial='1199',f=>f.loss[0].warning='5',
    f=>f.loss[1].back='False',f=>f.scale='1',f=>f.clock='153.004259',f=>f.value='153.004259',
    f=>f.periodic.paused='False',f=>f.total='3',f=>f.incident='10']){
    const f=frame();change(f);assert.throws(()=>verifyManifest(f,server,clients,ids))
  }
})
test('do not infer disconnect mode, a bidirectional blackout or a complete sortie',()=>{
  const side={sent:12,received:13,dropped:1}
  const rows=[{event:'ready',disconnect:true,start:1,loss:.01,delayMs:40,jitterMs:10},
    {event:'outage-start',start:40},{event:'outage-end',start:40,end:55,droppedUp:10,droppedDown:7},
    {event:'guest-rebound',at:80},{event:'second',start:82,up:side,down:side},
    {event:'final',disconnect:{rebound:true},end:90,stoppedDuringCut:false,outage:{start:40,end:55},up:side,down:side}]
  bridge(rows,'C',7)
  for(const change of [
    a=>a[0].disconnect=false,a=>a[2].droppedDown=0,a=>a[2].start=41,a=>a[3].at=54,a=>a.pop(),
    a=>a.push(a[1]),a=>a[5].stoppedDuringCut=true,a=>a[5].disconnect.rebound=false]){
    const copy=structuredClone(rows);change(copy);assert.throws(()=>bridge(copy,'C',7))
  }
  assert.throws(()=>verify({clients:{}},'final'))
})
test('IDs and contents must survive the 17-to-5+12 transition even on a packed replica',()=>{
  const layout=[{ships:[{id:ids.B,parts:parts.stack}]},{ships:[{id:ids.C,parts:parts.C},{id:ids.B,parts:parts.B}]}]
  const check=layout=>layouts({role:'C',layout},ids,parts)
  check(layout)
  for(const change of [a=>a.pop(),a=>a[1].ships[0].parts.pop(),a=>a[1].ships[0].id=ids.B,
    a=>a[1].ships[1].parts[1]='1',a=>a.push(a[0])]){
    const copy=structuredClone(layout);change(copy);assert.throws(()=>check(copy))
  }
})
test('per-part tank presence and conservation, including charge',()=>{
  const r={tanks:'1/ElectricCharge/10,2/ElectricCharge/50,3/LiquidFuel/20,3/Oxidizer/24',ec:'60',Ox:'24',LF:'20'}
  const stock=inventory(r,parts.B)
  assert.equal(stock.size,4)
  for(const delta of [{ec:59},{LF:21},{Ox:25},{tanks:r.tanks.replace('1/','2/')},{tanks:r.tanks.replace('1/','6/')},{tanks:r.tanks.split(',').slice(1).join(',')}]){
    assert.throws(()=>inventory({...r,...delta},parts.B))
  }
  const saved='pid = '+ids.B+'\nsit = ORBITING\nSMA = 705000\nECC = 0.01\nstg = 1\nlastUT = 330\n'+parts.B.map(part=>
    'PART\n{\n uid = '+part+'\n'+[...stock].filter(([k])=>k.startsWith(part+'/')).map(([k,v])=>' name = '+k.split('/')[1]+'\n amount = '+v+'\n').join('')+'}\n').join('')
  checkSnapshot(saved,ids.B,parts.B,'B',stock)
  for(const [a,b] of [['ORBITING','FLYING'],['705000','625000'],['uid = 2','uid = 1'],['amount = 20','amount = 19'],[ids.B,ids.C]]){
    assert.throws(()=>checkSnapshot(saved.replace(a,b),ids.B,parts.B,'B',stock))
  }
})
test('local flight freeze needs fixed UT on the right vessel',()=>{
  const rows=Array.from({length:21},(_,i)=>({at:11+i/5,UT:'153',scene:'FLIGHT',scale:'0',link:'True',focus:ids.C}))
  const check=periodic=>localFreeze({periodic},{cut:10,restore:40},'C',ids.C)
  check(rows)
  for(const delta of [{scale:'1'},{UT:'153.001'},{focus:ids.B}]){
    const copy=structuredClone(rows);Object.assign(copy[10],delta);assert.throws(()=>check(copy))
  }
  assert.throws(()=>check(rows.slice(0,-1)))
})
test('host must not resume the first incident or change time before the second takeover',()=>{
  const hello=r=>'Client NSP_KSP'+r+' (lab) handshake successful'
  const pair=(r,verb='acquired')=>['Control','Update'].map(kind=>'NSP_KSP'+r+' '+verb+' lock '+kind+' - '+ids[r]+' - NSP_KSP'+r).join('\n')
  const clock=(r,n,rate=0)=>'[NSP.Clock] r='+r+' n='+n+' ut=153.004258 rate='+rate
  const loss=r=>'[NSP.Clock] fuel freeze transfer='+samples[r].transfer+' seq='+samples[r].seq+' ut=151.000000 tanks='+(r==='B'?4:6)+' LF=135\n[NSP.Clock] emergency '+samples[r].transfer+' vessel=True ut=153.004258'
  const timeout=r=>'NSP_KSP'+r+' sent Connection end message, reason: Connection timed out'
  const text=['Loaded plugin: Nsp.Time.ClockPlugin','Address 127.0.0.1 Port 8800',hello('B'),hello('C'),pair('B'),pair('C'),loss('B'),clock(7,3),
    timeout('B'),clock(8,2),pair('B','released'),timeout('C'),loss('C'),clock(10,1),pair('C','released'),
    hello('C'),clock(11,2),pair('C'),hello('B'),clock(12,3),pair('B'),'[NSP.Clock] resumed incident=9 ut=153.004258',clock(13,3,1)].join('\n')
  hostProof(text,ids,5)
  for(const [a,b] of [['incident=9','incident=7'],['transfer=7','transfer=9'],['emergency 9','emergency 7'],['n=1 ut=153','n=1 ut=154'],
    [clock(11,2),clock(11,2,1)],['Connection timed out','Disconnected'],[pair('C','released'),''],['acquired lock Update','unclaimed'],['tanks=6','tanks=4'],[clock(13,3,1),'']]){
    assert.throws(()=>hostProof(text.replace(a,b),ids,5),a)
  }
})
