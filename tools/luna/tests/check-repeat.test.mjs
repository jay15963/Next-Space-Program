import assert from 'node:assert/strict'
import test from 'node:test'
import {verify,clients} from '../check-repeat.mjs'

function fixture(){
  const B='9007199254740992',C1='9007199254740993',C2='9007199254740994'
  const low='c'.repeat(32),top='b'.repeat(32)
  const ids='1,2,3,4,5',tanks='6,7,8,9,10,11,12,13,14,15,16,17'
  const fleet=[top,ids,low,tanks].join('/')
  function bits(n){const a=Buffer.alloc(8);a.writeDoubleLE(n);return a.readBigInt64LE().toString()}
  const first=['C',7,1,low,7,C1,11,bits(100.000000000001)].join('/')
  const key=[12,2,12,12,C2,7,low,B,bits(119)].join('/')
  const marker=['repeat-v1',C2,low,120,'200.000000','117.000000','17.000000',1,'32000.000','95.000','0.000000','0.000000',B,C1].join(' ')
  const proof={session:C2,booster:low,serial:'120',qpc:200,ut:117,elapsed:17,stage:1,height:32000,
    vertical:95,thrust:0,throttle:0,sessionB:B,sessionC1:C1}
  const ready={event:'ready',start:.5,delayMs:40,jitterMs:10,loss:.01}
  const pulse={start:200,end:202.6,proof,droppedUp:4,droppedDown:4}
  function buckets(c){
    return Array.from({length:211},(_,n)=>{
      const lost=c&&((n>=10&&n<70)||n===200||n===201)
      const counter=()=>({received:2,dropped:lost?2:0,sent:lost?0:2})
      return {event:'second',start:n+.5,up:counter(),down:counter(),
        lostUp:lost?[n+.51,n+.96]:[],lostDown:lost?[n+.52,n+.94]:[]}
    })
  }
  const final=dropped=>({event:'final',start:.5,end:211.4,
    up:{received:422,dropped,sent:422-dropped},down:{received:422,dropped,sent:422-dropped}})
  const old={start:10.5,end:70.5,droppedUp:120,droppedDown:120}
  const data={
    marker,proofs:{B:'revoked',C:'revoked'},initialProofs:{B:'revoked',C:'revoked'},returnMarker:C1+' '+low,
    pair:['pair-end-v1',B,C2,first,fleet].join(' '),
    request:['repeat-submit-v1','B',[first,key,fleet].join('/'),130,132,130,131,206,'ok'].join(' '),
    BLink:[ready,...buckets(false),final(0)],CLink:[{...ready,pause:true,disconnect:true},
      {event:'outage-start',start:10.5},{event:'outage-end',...old},{event:'guest-rebound',at:100},
      {...pulse,event:'pause-start'}, {...pulse,event:'pause-end',observed:202.61},...buckets(true),
      {...final(124),outage:old,stoppedDuringCut:false,stoppedDuringPause:false,disconnect:{rebound:true},pause:{...pulse,seen:true}}],
    host:['emergency 7 vessel=True ut=100','resumed incident=7 ut=100','fuel freeze transfer=12 seq=7 ut=117 tanks=6 LF=2',
      'emergency 12 vessel=True ut=119','r=12 n=2 ut=119 rate=0 alarm=Infinity','resumed incident=12 ut=119'].map(x=>'[NSP.Clock] '+x).join('\n'),
    C1:'10.5 CUT MARK 98 id='+low+' session='+C1+' n=12 phase=ascent pilotAge=4.51'
  }
  for(const c of [false,true]){
    const role=c?'C':'B',session=c?C2:B,focus=c?low:top,n=c?12:5,who='NSP_KSP'+role
    const lines=[],log=(q,x)=>lines.push(q.toFixed(4)+' '+x)
    const pilot='role='+role+' session='+session,lock='focus='+focus+' own='+who+' upd='+who
    const epoch='incident=12 warning=2 rev=12'
    const claim=[epoch,'transfer=12 source='+C2+' seq=7 booster='+low,pilot,lock].join(' ')
    if(c){
      log(115,'REJOIN source='+C1+' id='+low)
      log(125,'ARMED 100 id='+low+' session='+C2+' source='+C1+' transfer=7 seq=11 incident=7 warning=1 landing=False')
    }
    log(127,'PAIR START '+pilot+' base=100.000000000 booster='+low+' incident=7 warning=1')
    log(127,'RELIEF PROOF role='+role+' active=True incident=7 warning=1')
    log(128,'REPEAT BASE role='+role+' b='+B+' c2='+C2+' source='+C1+' seq=11 booster='+low+' incident=7')
    if(c)log(184,'PILOT cccccccc')
    else log(183,'QUEUED resume incident=7 warning=1 role=B both=True')
    log(184,'RELIEF PROOF role='+role+' active=False incident=0 warning=0')
    log(184,'LAYOUT UT=101 bbbbbbbb/True/False['+ids+'] ; cccccccc/True/False['+tanks+']')
    log(184,'REPEAT FLIGHT '+pilot+' '+lock)
    log(199,'PAIR END ut=116 k=800 post=800 miss=0')
    log(199,'PROBEIO dropped=0')
    if(c)log(200,'PAUSE MARK '+marker+' own=NSP_KSPC upd=NSP_KSPC upper='+top+' controlB=NSP_KSPB updateB=NSP_KSPB stageSpent=True dec=8 planned=0 agl=31000 gap=6000 rev=11')
    else log(199,'PAIR ACK '+pilot+' upper='+top+' booster='+low)
    log(c?202.7:202,'REPEAT HOLD '+epoch+' '+pilot+' serial=125 prior=7 base=100.000000000 ut=119.000000000')
    function ask(q,verb,extra=''){
      const command=verb+' '+role+'/'+key+'/125/1'+extra
      log(q,'REPEAT REQUEST role='+role+' serial=128 command='+command)
      log(q+.01,'cmd '+command)
    }
    function held(q,k,proof=false){
      log(q,'HOLD 119 '+pilot+' '+epoch+' serial='+k+' rate=0 n=2 total=1 fresh=True focus='+focus+' clock=119 scale=0')
      log(q,'LOSS 119 serial='+k+' incident=12 warning=2 transfer=12 id='+low+' who=C source='+C2+
        ' seq=7 sample=True landing=False back=True ready='+(proof?'True':'False')+' received=True reconciled=True claimed='+(c&&proof?'True':'False'))
      log(q,'CRAFT 119 id='+focus+' n='+n+' own='+who+' upd='+who+' packed=False loaded=True stage=1 spec=False v=95'+
        ' h=31000 agl=30000 speed=98 pos=0,0 LF=10 Ox=12 ec=99 tanks='+
        (c?'1,2,3,4,5,6 t=0 thrust=0':'1,2,3,4 t=1 thrust=60'))
    }
    held(202.75,125)
    if(c){ask(203,'retake');log(203.02,'REPEAT QUEUED take '+claim+' serial=128')}
    held(203.2,128);held(204,129,true);held(204.7,130,true)
    ask(205,'rearm')
    log(205.01,'REPEAT ARMED '+claim+' serial=130')
    log(205.02,'REPEAT PROOF role='+role+' active=True '+epoch+' armSerial=130')
    held(205.4,131,true)
    if(!c){ask(205.98,'reresume','/130/130');log(206,'REPEAT QUEUED resume '+claim+' both=True serial=132')}
    log(206.1,'REPEAT PROOF role='+role+' active=False '+epoch)
    log(206.15,'REPEAT RELEASE '+pilot+' authorized=True incident=12 serial=133 rev=13 ut=119')
    log(206.2,'CLOCK 119 '+pilot+' n=2 incident=0 warning=0 rate=1 focus='+focus)
    if(c){
      log(250,'BRAKE 150')
      const thrust=' id='+low+' n=12 stage=1 own='+who+' upd='+who+' v=-12 t=0.3 thrust=60'
      log(251,'CRAFT 151'+thrust+' agl=20 LF=7 Ox=8')
      log(252,'CRAFT 152'+thrust+' agl=12 LF=6 Ox=7')
      log(309,'TOUCH ut=220 v=0.78')
    }
    else log(290,'ORBIT CUT 200 pe=80100 ap=83700')
    log(311,'M 222 '+focus.slice(0,8)+' '+(c?'LANDED':'ORBITING')+' st=1 n='+n+' '+who+'/'+who+' thrust=0 LF=1 Ox=2 vel=0 pe=80100 ap=83700 chute=')
    data[c?'C2':'B']=lines.join('\n')
  }
  return data
}
for(const mode of ['release','landed','final'])test('fresh C2 consent and two releases, '+mode,()=>{
  const result=verify(fixture(),mode)
  assert.equal(result.mode,mode)
  assert.equal(result.complete,mode==='final')
  assert.equal(result.history.B.readySerials,2)
  assert.equal(result.second,'12')
})
const mutations=[
  d=>d.B=d.B.replace('ec=99','ec=98'),d=>d.C2=d.C2.replace('pos=0,0','pos=0,1'),
  d=>d.B=d.B.replaceAll('thrust=60','thrust=0'),d=>d.C2=d.C2.replace('LF=6','LF=7'),
  d=>d.C2=d.C2.replace('Ox=7','Ox=8'),d=>d.C2=d.C2.replace('tanks=1,2','tanks=2,1'),
  d=>d.C2=d.C2.replace('v=-12','v=12'),d=>d.C2=d.C2.replace('speed=98','speed=97'),
  d=>d.CLink[5].droppedUp=0,d=>d.CLink[5].end=204,d=>d.CLink[5].observed=205,
  d=>d.CLink[2].end=69.999,d=>d.CLink.push(d.CLink[4]),d=>d.CLink.pop(),
  d=>d.BLink.push({event:'pause-start'}),d=>d.request=d.request.replace('130 131','130 134'),
  d=>d.pair=d.pair.replace('1,2,3','1,2,4'),d=>d.marker=d.marker.replace('117.0','118.0'),
  d=>d.C2=d.C2.replace('stageSpent=True','stageSpent=False'),d=>d.C2=d.C2.replace('post=800','post=700'),
  d=>d.C2=d.C2.replace('cmd retake','cmd arm'),d=>d.C2=d.C2.replace('cmd rearm','cmd arm'),
  d=>d.B=d.B.replace('cmd reresume','cmd resume'),d=>d.B=d.B.replace('HOLD 119','HOLD 117'),
  d=>d.C2=d.C2.replace('claimed=True','claimed=False'),d=>d.C2=d.C2.replaceAll('reconciled=True','reconciled=False'),
  d=>d.B=d.B.replace('active=False','active=True'),d=>d.B=d.B.replace('authorized=True','authorized=False'),
  d=>d.proofs.C='cached',d=>d.host=d.host.replace('r=12 n=2','r=12 n=1'),
  d=>d.C2=d.C2.replace(' LANDED ',' FLYING '),d=>d.B=d.B.replace(' ORBITING ',' SUB_ORBITAL '),
  d=>d.initialProofs.B='stale',d=>d.returnMarker=d.returnMarker.replace('993','992'),
  d=>d.CLink.find(x=>x.start===200.5).up.sent=1,d=>d.CLink.find(x=>x.start===201.5).lostDown.pop(),
  d=>d.BLink.splice(9,1),d=>d.CLink.at(-1).up.sent++,d=>d.BLink.at(-1).end+=3,
  d=>d.C2=d.C2.replace('CRAFT 119','CRAFT 118'),d=>d.C2=d.C2.replace('thrust=0','thrust=0.9'),
  d=>d.B=d.B.replace('serial=129 rate','serial=122 rate'),
  d=>d.C2=d.C2.replace('serial=130 rate','serial=130 serial=130 rate'),
  d=>d.B=d.B.split('\n').filter(x=>!x.startsWith('205.4000 ')).join('\n'),
  d=>d.C2=d.C2.replace('205.4000 HOLD','205.4000 CLOCK'),
  d=>d.request=d.request.replace('9007199254740993','9007199254740992'),
  d=>d.request=d.request.replace('206 ok','202 ok'),
  d=>d.B=d.B.replace('REPEAT RELEASE','ERROR telemetry\n206.1500 REPEAT RELEASE')
]
for(const change of mutations)test('reject mutation '+String(change).slice(3),()=>{
  const d=fixture()
  change(d)
  assert.throws(()=>verify(d))
})
function metadata(){
  return ['B','C','C'].map((Role,i)=>{
    const Tag='00000'+i,Number=i+1,Rejoin=i===2
    return [Role+'-'+Tag+'.client.json',{Role,Number,Tag,StartTicks:String(Number),
      Rejoin,ReplayRegistration:false,ClientSHA256:'a'.repeat(64),ProbeSHA256:'b'.repeat(64),
      Trace:'/network/traces/T-'+Number+'.log'}]
  })
}
test('metadata maps exact roles, builds and PIDs even in reverse directory order',()=>{
  assert.equal(clients(metadata().reverse()).C2.Number,3)
  for(const patch of [{Number:2},{Tag:'999999'},{Role:'B'},{StartTicks:'1'},{Rejoin:false},
    {ReplayRegistration:true},{ClientSHA256:'f'.repeat(64)},{ProbeSHA256:''},{Trace:'wrong.log'}]){
    const rows=metadata();Object.assign(rows[2][1],patch)
    assert.throws(()=>clients(rows))
  }
  assert.throws(()=>clients(metadata().slice(1)))
})
