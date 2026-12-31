import test from 'node:test'
import assert from 'node:assert/strict'
import { inspectRepeatReturn } from '../check-repeat-return.mjs'
// Synthetic vehicle and descent profiles follow check-braking-return.test.mjs.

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
  ' t=0.65 force='+force+' live=0.65 ign=True stage=1'

function mission(){
  const check=' CHECK 12 id='+b+' alt=585 orbit=579 EPH=12'
  const hold=' HOLD 12 scale=0 incident=7 id='+b+' back='
  const ships=' ships='+a+','+b+' own='+B+'/'+B
  const orbit=' aaaaaaaa ORBITING n=5 '+A+'/'+A+' spec=False pe=80000 ap=85000 thrust=0 LF=9 Ox=11 lfParts=1=9'
  const lock=verb=>lines(['Control','Update'].map(kind=>B+' '+verb+' lock '+kind+' - '+b+' - '+B))
  const connect='Client '+B+' (guest) handshake successful'
  const ended=B+' sent Connection end message, reason: '
  const timeout='[LMP]: Disconnected, reason: Connection timed out'
  const clock=(r,n,ut=12,rate=0)=>' r='+r+' n='+n+' ut='+ut+' rate='+rate+' alarm=Infinity'
  const guest=lines(['[LMP]: Handshake successful','Loading proto vessel '+a+' test','Loading proto vessel '+b+' test'])
  const player=lines([guest,'NSP clock r=9 rate=0 UT=12','NSP pause #7 UT=12',boosterSwitch,pose,fuel+' EC=100','NSP takeover confirmed'])
  const pick=at=>periodic(9,i=>lines([at+i/2+check,at+i/2+hold+'True'+ships+' loaded=True n=12 h=585 LF=90 Ox=110 ec=100',
    (at+.05+i/2)+' UT=12 FLIGHT scale=0 paused=True sub=0']))
  const out1={cycle:1,start:10,end:35,droppedUp:300,droppedDown:500}
  const out2={cycle:2,start:42,end:67,droppedUp:200,droppedDown:150}
  const out=state=>[{event:'outage-start',cycle:state.cycle,start:state.start},{event:'outage-end',...state},
    {event:'guest-rebound',cycle:state.cycle,at:state.end+2}]
  const rejoin={cycle:3,at:91,droppedUp:0,droppedDown:0}
  const lowerLF=87, lowerOx=lowerLF*11/9
  return {
    traceA:lines(['0 LAYOUT UT=0 '+stack,'1 UPPER 1','1.1 LAYOUT UT=1 '+split,'5 ORBIT CUT 5','9.8 M 9.8'+orbit,
      periodic(126,i=>lines([12+i/2+check,12+i/2+hold+((i>=52 && i<70)||i>=116?'True':'False')+ships+' loaded=False n=0',
        12+i/2+' UT=12 FLIGHT id=aaaaaaaa fuel=9 force=0 scale=0 paused=True'])),
      '76 M 13'+orbit,'104 M 41'+orbit]),
    traceB:lines(['0 LAYOUT UT=0 '+stack,'1 LAYOUT UT=1 '+split,'2 PILOT bbbbbbbb ut=2 '+claim,
      '7 BRAKE 7',flight(9.8,9.8,'FLYING',90,90,-100),'10 CUT MARK 10 id='+b+' n=12 v=-99 agl=480 thrust=92 LF=89.1 Ox=108.9',
      periodic(31,i=>11+.5*i+' UT=11 FLIGHT id=bbbbbbbb scale=0 fuel=85 force=100 sub='+(i>=18?-1:0))]),
    traceB2:lines([pick(38.1),periodic(40,i=>42.5+i/2+' UT=12 FLIGHT scale=0 paused='+(i<25?'True sub=0':'False sub=-1'))]),
    traceB3:lines([pick(70),'74.1 ARMED 12 id='+b+' '+claim,'75 cmd resume','75.1 LAYOUT UT=12 '+split,
      '75.2 PILOT bbbbbbbb ut=12.2 '+claim,flight(75.3,12.3,'FLYING',89,92,-90),status(75.31,12.3,89,92),
      flight(75.8,12.8,'FLYING',88,40,-1),'75.9 CONTACT 12.9 vert=-.9 n=12',
      periodic(22,i=>flight(76+i/2,13+i/2,'LANDED',87,0,0))]),
    traceB4:lines(['98 UT=35 SPACECENTER rate=1 scale=1.2 paused=False','99 UT=36 SPACECENTER rate=1 scale=1.2 paused=False',
      '100 FLEET 37 id='+a+' sit=ORBITING n=5 ids='+top+' LF=9 Ox=11 ec=0 pe=80000 ap=85000',
      '100 TANKS 37 id='+a+' 1/LiquidFuel=9;1/Oxidizer=11',
      '100 FLEET 37 id='+b+' sit=LANDED n=12 ids='+lower+' LF=87 Ox='+lowerOx+' ec=0',
      '100 TANKS 37 id='+b+' 6/LiquidFuel=43.5;6/Oxidizer='+lowerOx/2+';7/LiquidFuel=43.5;7/Oxidizer='+lowerOx/2]),
    playerA:lines([stackSwitch,a,b,pose.replace('True','False')]),playerB:lines([stackSwitch,a,b,boosterSwitch,timeout]),
    playerB2:lines([player,timeout]),playerB3:lines([player,control]),playerB4:lines([guest,'NSP clock r=14 rate=1 UT=30']),
    host:lines([connect,lock('acquired'),' fuel freeze transfer=7 seq=8 ut=9.8 tanks=6 LF=90',' '+landing,
      ' emergency 7 vessel=True ut=12',clock(7,2),ended+'Connection timed out',clock(8,1),lock('released'),
      clock(9,2),connect,lock('acquired'),ended+'Connection timed out','repeat disconnect during incident=7, preserving checkpoint',
      clock(10,1),lock('released'),clock(11,2),connect,lock('acquired'),' resumed incident=7 ut=12',
      clock(12,2,12,1),' voluntary departure session=99',ended+'Disconnected',clock(13,1,26,1),lock('released'),clock(14,2,30,1),connect]),
    link:lines([{event:'ready',start:0,disconnect:true,repeat:true},...out(out1),...out(out2),
      {event:'guest-rejoin',...rejoin},{event:'guest-rebound',cycle:3,at:96},
      {event:'final',repeat:true,end:105,disconnect:{rebound:true},stoppedDuringCut:false,outages:[out1,out2],rejoin}].map(e=>JSON.stringify(e))),
    paused:snapshot(b,'FLYING',lower,{6:48,7:48}),
    saved:{[a+'.txt']:snapshot(a,'ORBITING',top,{1:9}),[b+'.txt']:snapshot(b,'LANDED',lower,{6:43.5,7:43.5})}
  }
}
// This small fixture starts physics immediately. The packed coast is tested
// separately in the single-cut suite and required by the CLI by default.
const audit=input=>inspectRepeatReturn(input,{holdPhase:false})
test('shadow needs a unique committed split in addition to the crew and KSC reports',()=>{
  const start='[NSP.Fleet] memory observer ready'
  const intent='[NSP.Fleet] intent kind=Decouple observed=1'
  const split='[NSP.Fleet] observed kind=Decouple group=1 revision=1 parts=17->5+12'
  const check=(...events)=>{
    const data=mission()
    data.host=events.join('\n')+'\n'+data.host
    return inspectRepeatReturn(data,{holdPhase:false,shadow:true})
  }
  assert.deepEqual(check(start,intent,split).failures,[])
  for(const rows of [[],[start,intent],[start,intent,split,split],[start,split,intent],
    [start,intent,split.replace('5+12','4+13')],[start,intent,split,'[NSP.Fleet] observer disabled']])
    assert.ok(check(...rows).failures.some(f=>f.includes('observer:')))
})
test('two timeouts, one emergency, one landing, fresh KSC',()=>assert.deepEqual(audit(mission()).failures,[]))
for(const [key,from,to,reason] of [
  ['host','incident=7, preserving','incident=8, preserving','checkpoint'],
  ['host',' r=10 n=1',' r=10 n=2','player counts'],
  ['link','"cycle":2,"start":42','"cycle":1,"start":42','misordered'],
  ['traceB2','incident=7','incident=9','paused owner'],
  ['playerB2','NSP takeover confirmed','absent','takeover'],
  ['playerB2','EC=100','EC=99.98','balances'],
  ['playerB3','transfer=7 seq=8','transfer=7 seq=9','sample'],
  ['traceB2','60 UT=12 FLIGHT scale=0','60 UT=12 FLIGHT scale=1','unauthorized resume'],
  ['traceB4','6/LiquidFuel=43.5','6/LiquidFuel=43.4','tank or fuel mismatch'],
  ['traceB4','sit=LANDED','sit=FLYING','part list'],
  ['traceB4','ids=6,7','ids=6,6','part list'],
  ['playerB4','rate=1','rate=0','login evidence']
]) test('reject '+key+' '+to,()=>{
  const data=mission()
  data[key]=data[key].replace(from,to)
  const result=audit(data)
  assert(result.failures.some(x=>x.includes(reason)),JSON.stringify(result.failures))
})
