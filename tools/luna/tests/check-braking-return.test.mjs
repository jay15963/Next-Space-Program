import test from 'node:test'
import assert from 'node:assert/strict'
import { inspectBrakingReturn } from '../check-braking-return.mjs'

const a='a'.repeat(32), b='b'.repeat(32), A='NSP_KSP113', B='NSP_KSPB'
const range = (n,fn) => Array.from({length:n},(_,i)=>fn(i))
const parts = range(17,i=>i+1), top=parts.slice(0,5), lower=parts.slice(5)
const lines = rows => rows.join('\n')
const periodic = (n,fn) => lines(range(n,fn))
const stack = 'aaaaaaaa/True/False['+parts+']'
const split = 'aaaaaaaa/False/True['+top+'] ; bbbbbbbb/True/False['+lower+']'
const claim = 'n=12 own='+B+' upd='+B
const stackSwitch = 'Switching To Vessel NSP Tandem Lab --'
const boosterSwitch = 'Switching To Vessel NSP Tandem Lab Probe --'
const pose = 'NSP landing pose id='+b+' seq=8 sample=9.8 ut=12 loaded=True alt=585 orbit=579 agl=515 speed=100 throttle=0.65'
const landing = 'landing freeze transfer=7 seq=8 alt=585 agl=515 throttle=0.65 ox=110'
const fuel = 'NSP fuel matched=True acquired=True transfer=7 seq=8 ut=9.8 tanks=6 LF=90 vessel='+b
const control = 'NSP landing control id='+b+' throttle=0.65'
function snapshot(id,state,parts,tanks) {
  const dump = ['pid = '+id,'sit = '+state,'alt = 585','EPH = 12','SMA = 685000','ECC = 0','stg = 2']
  for (const uid of parts) {
    dump.push('PART','{','uid = '+uid)
    if (uid in tanks) dump.push('name = LiquidFuel','amount = '+tanks[uid],'name = Oxidizer','amount = '+tanks[uid]*11/9)
    dump.push('}')
  }
  return lines(dump)
}
function flight(at,ut,state,lf,thrust,v) {
  return at+' M '+ut+' bbbbbbbb '+state+' st='+(ut<12?2:1)+' n=12 '+B+'/'+B+' spec=False v='+v+' vel='+Math.abs(v)+
    ' t=0.65'+
    ' agl=500 h=585 thrust='+thrust+' LF='+lf+' Ox='+lf*11/9+' pitch=89 leg=1.0,1.0,1.0,1.0 lfParts=6='+lf/2+',7='+lf/2
}
const status = (at,ut,lf,force) => at+' UT='+ut+' FLIGHT id=bbbbbbbb fuel='+lf+
  ' t=0.65 force='+force+' live='+(force>0?0.65:0)+' ign=True stage=1'
function fixture() {
  const check=' CHECK 12 id='+b+' alt=585 orbit=579 EPH=12'
  const hold=' HOLD 12 scale=0 incident=7 id='+b+' back='
  const ships=' ships='+a+','+b
  const orbit=' aaaaaaaa ORBITING n=5 '+A+'/'+A+' spec=False pe=80000 ap=85000 thrust=0 LF=9 Ox=11 lfParts=1=9'
  const lock=' lock Control - '+b+' - '+B
  return {
    traceA:lines(['0 LAYOUT UT=0 '+stack,'1 UPPER 1','1.1 LAYOUT UT=1 '+split,'5 ORBIT CUT 5',
      '9.8 M 9.8'+orbit,'12'+hold+'False'+ships+' loaded=False n=0',
      periodic(60,i=>12+.5*i+' UT=12 FLIGHT id=aaaaaaaa fuel=9 force=0 scale=0 paused=True'),
      '41.6'+check,'41.6'+hold+'True'+ships+' loaded=False n=0','43 M 13'+orbit,'54 M 24'+orbit]),
    oldB:lines(['0 LAYOUT UT=0 '+stack,'1 LAYOUT UT=1 '+split,'2 PILOT bbbbbbbb ut=2 '+claim,
      '7 BRAKE 7',flight(9.8,9.8,'FLYING',90,90,-100),
      '10 CUT MARK 10 id='+b+' n=12 v=-99 agl=480 thrust=92 LF=89.1 Ox=108.9',
      periodic(13,i=>11+.5*i+' UT=11 FLIGHT id=bbbbbbbb scale=0 fuel=85 force=100')]),
    newB:lines(['40 ARMED 12 id='+b+' '+claim,'41'+check,
      '41'+hold+'True'+ships+' own='+B+'/'+B+' loaded=True n=12 LF=90 Ox=110','42 cmd resume',
      '42.1 LAYOUT UT=12 '+split,'42.2 PILOT bbbbbbbb ut=12.2 '+claim,
      flight(42.3,12.3,'FLYING',89,92,-90),status(42.31,12.3,89,92),flight(42.8,12.8,'FLYING',88,40,-1),
      '42.9 CONTACT 12.9 vert=-.9 n=12',periodic(22,i=>flight(43+i/2,13+i/2,'LANDED',87,0,0))]),
    host:lines([B+' acquired'+lock,'fuel freeze transfer=7 seq=8 ut=9.8 tanks=6 LF=90',landing,
      ' emergency 7 vessel=True ut=12',' r=7 n=2 ut=12 rate=0 alarm=Infinity',B+' sent Connection timed out',
      ' r=8 n=1 ut=12 rate=0 alarm=Infinity',B+' released'+lock,' r=9 n=2 ut=12 rate=0 alarm=Infinity',
      B+' acquired'+lock,' resumed incident=7 ut=12',' r=10 n=2 ut=12 rate=1 alarm=Infinity']),
    link:lines([{event:'ready',start:0,disconnect:true},{event:'outage-start',start:10},
      {event:'outage-end',start:10,end:35,droppedUp:300,droppedDown:500},{event:'guest-rebound',at:37},
      {event:'final',end:60,disconnect:{rebound:true}}].map(x=>JSON.stringify(x))),
    playerA:lines([stackSwitch,a,b,pose.replace('True','False')]),playerOldB:lines([stackSwitch,a,b,boosterSwitch]),
    playerNewB:lines([boosterSwitch,a,b,pose,fuel,control]),paused:snapshot(b,'FLYING',lower,{6:48,7:48}),
    saved:{[a+'.txt']:snapshot(a,'ORBITING',top,{1:9}),[b+'.txt']:snapshot(b,'LANDED',lower,{6:43.5,7:43.5})}
  }
}

test('accepts a server sample before CUT and unloaded A, fuel burns again after takeover',()=>{
  const result=inspectBrakingReturn(fixture())
  assert.deepEqual(result.failures,[])
  assert.equal(result.restored.deltaLF,-1)
  assert.equal(result.views.A.loaded,0)
  assert.equal(result.snapshot.deltaToServer,-6)
  assert.deepEqual(result.restart.failures,[])
  assert.deepEqual(result.restart.stage,{before:2,disk:2,initial:1,powered:1,final:1})
  assert(inspectBrakingReturn(fixture(),{strictStart:true}).ok)
  const hold=inspectBrakingReturn(fixture(),{holdPhase:true})
  assert(hold.missionOK && !hold.ok && hold.failures.some(f=>f.includes('--hold-phase: PILOT')))
})

test('pair by unique sampled UT in order even if the second log write stalls',()=>{
  const data=fixture()
  data.newB=data.newB.replace('42.31 UT=12.3','42.46 UT=12.3')
  assert(inspectBrakingReturn(data,{strictStart:true}).ok)
  const line=data.newB.split(/\r?\n/).find(s=>s.startsWith('42.46 UT=12.3'))
  data.newB=data.newB.replace(line,line+'\n'+line)
  assert(!inspectBrakingReturn(data,{strictStart:true}).ok)
})

test('packed coast is counted from frozen UT, independent of successful landing',()=>{
  const data=fixture()
  const packed = split.replace('bbbbbbbb/True/False','bbbbbbbb/True/True')
  data.newB=data.newB.replace('42.1 LAYOUT UT=12 '+split,lines([
    '42.01 LAYOUT UT=12 '+packed,flight(42.1,12.1,'FLYING',90,0,-100).replace('h=585','h=575'),
    status(42.11,12.1,90,0),'42.2 LAYOUT UT=12.2 '+split
  ])).replace('h=585 thrust=92','h=555 thrust=92')
  const {ok,restart}=inspectBrakingReturn(data)
  assert(ok && !restart.ok)
  assert.equal(restart.zeroSamples,1)
  assert.equal(restart.lastZero.altitudeLoss,10)
  assert.equal(restart.firstThrust.altitudeLoss,30)
  assert(Math.abs(restart.unpack.estimatedAltitudeLoss-20)<.001)
  assert(Math.abs(restart.firstThrust.elapsedUT-.3)<.001)
  assert(Math.abs(restart.firstThrust.afterUnpackUT-.1)<.001)
  assert.equal(restart.firstThrust.deltaLF,-1)
  assert.equal(restart.firstUnpackedForce,92)
  assert(restart.throttleRestored)
  const both=inspectBrakingReturn(data,{strictStart:true,holdPhase:true})
  assert(!both.ok && both.missionOK)
  assert(both.failures.some(f=>f.includes('--strict-start: UT')))
  assert(both.failures.some(f=>f.includes('--hold-phase: PILOT')))
})
for (const [key,from,to,want] of [
  ['playerNewB',control,control.replace('0.65','0.53'),/landing throttle/],
  ['newB','force=92','force=0',/confirmed force/],
  ['newB','live=0.65','live=0',/confirmed force/],
  ['newB','ign=True','ign=False',/confirmed force/],
  ['newB','stage=1','stage=2',/inconsistent/],
  ['newB','42.31 UT=12.3','42.31 UT=12.4',/inconsistent/]
]) test('strict start rejects '+to+' without changing mission checks',()=>{
  const data=fixture()
  data[key]=data[key].replace(from,to)
  const {ok,restart}=inspectBrakingReturn(data)
  assert(ok && !restart.ok)
  assert.match(restart.failures.join(),want)
})
for (const [key,from,to,want] of [
  ['oldB','thrust=92','thrust=0',/powered descent/],
  ['oldB','11.5 UT=11','11.5 UT=11.2',/isolated B/],
  ['host','n=1 ut=12','n=1 ut=13',/clock during/],
  ['host',landing,'',/landing freeze/],
  ['host',landing,landing.replace('seq=8','seq=7'),/landing freeze/],
  ['host',landing,landing.replace('transfer=7','transfer=6'),/landing freeze/],
  ['host',landing,landing.replace('ox=110','ox=110.000012'),/oxidizer/],
  ['host',landing,landing.replace('alt=585','alt=587'),/pose does not match/],
  ['host',landing,landing.replace('agl=515','agl=525'),/pose does not match/],
  ['host',landing,landing.replace('throttle=0.65','throttle=0.6'),/pose does not match/],
  ['host','tanks=6 LF=90','tanks=6 LF=89.1',/pre-cut/],
  ['link','"droppedDown":500','"droppedDown":0',/long cut/],
  ['traceA','orbit=579','orbit=560',/phase/],
  ['newB','42 cmd resume','39 cmd resume',/takeover/],
  ['newB','[6,7,8','[6,6,8',/5\+12/],
  ['newB','LF=89 ','LF=87 ',/excessive/],
  ['newB','6=44.5,7=44.5','6=45,7=44',/tank swap/],
  ['playerOldB',boosterSwitch,boosterSwitch+' Exploded!!',/explosion/],
  ['playerNewB','matched=True','matched=False',/last server fuel sample/],
  ['playerA','seq=8 sample','seq=7 sample',/frozen orbital phase/],
  ['playerNewB','alt=585','alt=580',/divergent landing pose/],
  ['newB','vert=-.9','vert=-10',/powered landing/]
]) test('rejects '+key+' change to '+to,()=>{
  const data=fixture()
  data[key]=data[key].replace(from,to)
  assert.match(inspectBrakingReturn(data).failures.join(),want)
})

test('phase preservation requires direct telemetry at unpack and no ballistic drop',()=>{
  const data=fixture()
  const packed=split.replace('bbbbbbbb/True/False','bbbbbbbb/True/True')
  data.newB=data.newB.replace('42.1 LAYOUT UT=12 '+split,lines([
    '42.01 LAYOUT UT=12 '+packed,flight(42.1,12.1,'FLYING',90,0,-100)+' phys=False pos=0.00000000,0.00000000',
    status(42.11,12.1,90,0),'42.2 LAYOUT UT=12.2 '+split
  ])).replace('ut=12.2 n=', 'ut=12.2 pos=0.00000000,0.00000000 h=585 ign=True n=').replace('thrust=92','phys=True thrust=92')
  const r=inspectBrakingReturn(data)
  assert(r.ok && !r.restart.ok && r.restart.held)
  assert(inspectBrakingReturn(data,{holdPhase:true}).ok)
  assert(!inspectBrakingReturn(data,{strictStart:true}).ok)
  for (const [from,to] of [['h=585 ign','h=578 ign'],['phys=False','phys=True'],
    ['h=585 thrust=0','h=574 thrust=0'],['ign=True n=','ign=False n=']]) {
    const modified=data.newB.replace(from,to)
    assert.notEqual(modified,data.newB)
    assert.equal(inspectBrakingReturn({...data,newB:modified}).restart.held,false)
  }
})

for (const [from,to] of [['seq=8 sample','seq=7 sample'],['sample=9.8','sample=9.799999']])
  test('rejects both clients agreeing on stale '+to,()=>{
    const data=fixture()
    for (const key of ['playerA','playerNewB']) data[key]=data[key].replace(from,to)
    const r=inspectBrakingReturn(data)
    assert(!r.ok && !r.missionOK)
    assert.equal(r.failures.filter(f=>f.includes('pose does not match')).length,2)
  })

test('coast speed relative to pose and horizontal extent including PILOT, across longitude wrap',()=>{
  const data=fixture(), packed=split.replace('bbbbbbbb/True/False','bbbbbbbb/True/True')
  data.newB=data.newB.replace('42.1 LAYOUT UT=12 '+split,lines([
    '42.01 LAYOUT UT=12 '+packed,flight(42.05,12.05,'FLYING',90,0,-100)+' phys=False pos=0.00000000,179.99999000',
    status(42.06,12.05,90,0),flight(42.1,12.1,'FLYING',90,0,-102.5)+' phys=False pos=0.00000000,179.99998000',
    status(42.11,12.1,90,0),'42.2 LAYOUT UT=12.2 '+split
  ])).replace('ut=12.2 n=', 'ut=12.2 h=585 ign=True pos=0.00000000,-179.99999000 n=')
    .replace('thrust=92','phys=True thrust=92')
  const r=inspectBrakingReturn(data,{holdPhase:true})
  assert(!r.ok && r.missionOK && r.failures.some(x=>x.includes('speed delta')))
  const drift=r.restart.drift
  assert.equal(drift.speedSamples,2)
  assert.equal(drift.maxSpeedDeltaMps,2.5)
  assert.equal(drift.coastPositions,2)
  assert(drift.pilotPosition)
  assert(Math.abs(drift.maxHorizontalM-Math.PI/10)<.000001)
  assert(Math.abs(drift.firstToPilotM-Math.PI/15)<.000001)
  data.newB=data.newB.replaceAll(/pos=\S+/g,'pos=0.000,180.000')
  const old=inspectBrakingReturn(data)
  assert(old.ok)
  assert(!old.restart.held)
  assert.equal(old.restart.drift.maxHorizontalM,null)
  assert.equal(old.restart.drift.firstToPilotM,null)
})
