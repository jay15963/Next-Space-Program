// Read-only evidence for a coasting booster, a full C -> C2 rejoin followed
// by a transport-preserving C2 outage. QPC is shared on one machine only.
// This does not grade separation distance, battery persistence or another PC.
// Sessions, sequence numbers and raw UT bits stay decimal strings.
import assert from 'node:assert/strict'
import {readFileSync,readdirSync,lstatSync} from 'node:fs'
import {resolve,join,basename} from 'node:path'
import {pathToFileURL} from 'node:url'
export const phases=['release','landed','final']
const ok=assert.ok, eq=assert.equal
const numeric=v=>typeof v==='number'?Number.isFinite(v):typeof v==='string'&&/^-?\d+(?:\.\d+)?$/.test(v)&&Number.isFinite(+v)
const near=(a,b,tag)=>ok(numeric(a)&&numeric(b)&&Math.abs(+a - +b)<=1.1e-6,tag)
const pos=s=>typeof s==='string' && /^[1-9]\d{0,18}$/.test(s) && BigInt(s)<=9223372036854775807n
const gt=(a,b)=>pos(a)&&pos(b)&&BigInt(a)>BigInt(b)
const guid=s=>/^[0-9a-f]{32}$/.test(s)&&!/^0+$/.test(s)
const one=(a,k)=>{eq(a.length,1,k+' count');return a[0]}
const list=(a,k)=>a.filter(x=>x.text.startsWith(k))
const get=(a,k)=>one(list(a,k),k)
const event=(a,k)=>one(a.filter(x=>x.event===k),k)
function check(d,e,why){for(const [k,v] of Object.entries(e))eq(d[k],v,why+' '+k)}
function order(...rows){for(let i=1;i<rows.length;i++)ok(rows[i-1].i<rows[i].i&&rows[i-1].q<=rows[i].q,'event order')}
// The proof retains the raw double bits. F9 is rounded for display and is
// not a round-trip representation. Validate the rendering, then keep the bits.
function wireUT(raw,decimal){
  ok(pos(raw)&&/^\d+\.\d{9}$/.test(decimal),'invalid UT witness')
  const buf=Buffer.alloc(8);buf.writeBigInt64LE(BigInt(raw))
  eq(buf.readDoubleLE().toFixed(9),decimal,'UT wire rendering')
  return raw
}
const pathkey=(...a)=>a.join('/')
function parse(text){
  ok(typeof text==='string'&&!/^\d+\.\d+ (?:ERROR |REPEAT ERROR |PAIR ERROR |BLOCK repeat |BLOCK PAIR signal )/m.test(text),'probe error')
  return text.split(/\r?\n/).filter(x=>/^\d+\.\d+ (?:REPEAT |PAIR (?:START|END|ERROR|ACK)|CUT MARK |PAUSE MARK |REJOIN |ARMED |QUEUED |RELIEF PROOF |cmd |CLOCK |HOLD |LOSS |CRAFT |LAYOUT |TOUCH |BRAKE |M |ORBIT CUT |ERROR |PILOT |PROBEIO )/.test(x)).map((x,i)=>{
    const [q,...p]=x.trimEnd().split(' ')
    const d=Object.create(null)
    for(const token of p){
      const sep=token.indexOf('=')
      if(sep<=0)continue
      const name=token.slice(0,sep)
      ok(!Object.hasOwn(d,name),'duplicate evidence field')
      d[name]=token.slice(sep+1)
    }
    return {q:+q,p,i,text:p.join(' '),d}
  })
}
function coverage(start,rows,stop,label){
  let max=0
  const points=[start,...rows,stop]
  for(let i=1;i<points.length;i++){
    const span=points[i].q-points[i-1].q
    ok(span>=0&&span<=1,label+' gap over one second or clock regression')
    max=Math.max(max,span)
  }
  return +max.toFixed(4)
}
// Cancellations can be assigned to the preceding bucket. Compare timestamped
// drops across all buckets and inspect only whole seconds inside the outage.
function packetEvidence(rows,down){
  const buckets=rows.filter(x=>x.event==='second')
  const full=buckets.filter(x=>x.start>=down.start&&x.start+1<=down.end)
  ok(full.length>=1,'no complete second of outage evidence')
  for(const key of ['Up','Down']){
    const times=buckets.flatMap(x=>x['lost'+key]??[]).filter(t=>t>=down.start&&t<down.end)
    eq(times.length,down['dropped'+key],key+' omitted packet losses')
    for(const x of full){
      const bin=x[key.toLowerCase()]
      ok(Number.isSafeInteger(bin?.received)&&bin.received>0&&bin.sent===0&&
        bin.received===bin.dropped&&bin.dropped===x['lost'+key]?.length,key+' traffic during outage')
    }
  }
  return full.length
}
function reconcileRelay(rows,role){
  const ready=event(rows,'ready'),end=event(rows,'final')
  const buckets=rows.filter(x=>x.event==='second')
  ok(rows[0]===ready&&rows.at(-1)===end&&Number.isFinite(ready.start)&&ready.start===end.start,role+' relay interval')
  // The final event uses the close callback's QPC, after the last period.
  const span=end.end-end.start
  ok(span>buckets.length-1&&span<=buckets.length+.5,role+' relay coverage')
  for(const dir of ['up','down']){
    const totals={received:0,sent:0,dropped:0}
    const key=dir==='up'?'lostUp':'lostDown'
    for(const [i,bucket] of buckets.entries()){
      near(bucket.start,ready.start+i,role+' missing or reordered second')
      for(const stat of Object.keys(totals)){
        const n=bucket[dir]?.[stat]
        ok(Number.isSafeInteger(n)&&n>=0,role+' invalid '+stat)
        totals[stat]+=n
      }
      const counts=bucket[dir],losses=bucket[key]
      eq(counts.received,counts.sent+counts.dropped,'packet count')
      ok(Array.isArray(losses)&&losses.length===counts.dropped&&
         losses.every(t=>Number.isFinite(t)&&t>=bucket.start&&t<=end.end),'packet timestamp')
    }
    check(end[dir],totals,role+' '+dir+' totals')
  }
  return end
}
function fleet(rows,t,low,top){
  const s=list(rows,'LAYOUT ').filter(x=>x.q<t).at(-1)
  ok(s,'no layout')
  const ships=[...s.text.matchAll(/([0-9a-f]{8})\/True\/False\[([\d,]+)\]/g)]
  eq(ships.length,2,'both ships dynamic')
  function parts(id,n){
    const ids=one(ships.filter(x=>x[1]===id.slice(0,8)),id)[2].split(',')
    eq(ids.length,n,'parts');ok(ids.every(pos),'ID');return ids
  }
  const a=parts(top,5),b=parts(low,12)
  eq(new Set([...a,...b]).size,17,'duplicate piece')
  return {key:pathkey(top,a,low,b),upper:a,booster:b}
}
function cmd(rows,role,verb,key){
  const action=get(rows,'cmd '+verb+' ')
  const prompt=list(rows,'REPEAT REQUEST role='+role+' ').filter(x=>x.i<action.i&&x.text.split('command=')[1]===action.text.slice(4)).at(-1)
  ok(prompt,'missing explicit token '+verb)
  const p=action.p[2].split('/')
  eq(p.length,verb==='reresume'?14:12,'token length '+verb)
  eq(p[0],role,'command role');eq(p.slice(1,10).join('/'),key,'command binding')
  ok(gt(prompt.d.serial,p[10]),'two distinct serials '+verb)
  return {...action,token:p}
}
function ending(b,c,top,low){
  const orbit=get(b,'ORBIT CUT '),touch=get(c,'TOUCH '),brake=get(c,'BRAKE ')
  order(get(c,'REPEAT RELEASE '),brake,touch)
  order(get(b,'REPEAT RELEASE '),orbit)
  ok(+orbit.d.pe>=78000 && +orbit.d.ap>=+orbit.d.pe,'orbit cut')
  ok(+touch.d.v>=0 && +touch.d.v<=5,'touchdown speed')
  const burning=list(c,'CRAFT ').filter(x=>x.i>brake.i&&x.i<touch.i&&x.d.id===low&&
    x.d.own==='NSP_KSPC'&&x.d.upd==='NSP_KSPC'&&x.d.n==='12'&&x.d.stage==='1'&&
    ['agl','v','t','thrust','LF','Ox'].every(k=>numeric(x.d[k]))&&
    +x.d.agl>0&&+x.d.v<0&&+x.d.t>0&&+x.d.t<=1&&+x.d.thrust>0)
  const start=burning[0],end=burning.at(-1)
  ok(burning.length>=2&&start.q<end.q&&+start.d.agl>+end.d.agl&&
     +start.d.LF>+end.d.LF&&+start.d.Ox>+end.d.Ox,'no powered descent with propellant use')
  function last(rows,after,id,state,name,n){
    const x=list(rows,'M ').filter(r=>r.i>after.i).at(-1)
    ok(x,'final position');eq(x.p[2],id.slice(0,8));eq(x.p[3],state);eq(x.p[6],name+'/'+name)
    eq(x.d.n,n);ok(+x.d.thrust===0 && +x.d.LF>=0 && +x.d.Ox>=0,'final controls')
    return x.d
  }
  const hi=last(b,orbit,top,'ORBITING','NSP_KSPB','5'),lo=last(c,touch,low,'LANDED','NSP_KSPC','12')
  ok(+hi.pe>70000&&+hi.ap>=+hi.pe,'orbit');ok(+lo.vel<=1 && lo.chute==='','propulsive landing')
  return {pe:+hi.pe,ap:+hi.ap,landingSpeed:+touch.d.v,boosterLF:+lo.LF,boosterOx:+lo.Ox}
}
export function verify(d,mode='final'){
  ok(phases.includes(mode),'mode')
  const b=parse(d.B),c=parse(d.C2),original=parse(d.C1)
  const cut=get(original,'CUT MARK '),start=get(c,'PAIR START '),initial=get(c,'ARMED '),base=+start.d.base
  const ack=one([...list(b,'PAIR ACK '),...list(b,'REPEAT ACK ')],'upper receipt'),signal=get(c,'PAUSE MARK ')
  eq(signal.p.slice(2,16).join(' '),d.marker,'marker vs trace')
  const [version,C2,low,serial,qpc,ut,elapsed,stage,height,vertical,thrust,throttle,B,C1]=d.marker.split(' ')
  const top=signal.d.upper
  eq(version,'repeat-v1')
  ok([B,C1,C2,serial].every(pos)&&new Set([B,C1,C2]).size===3,'sessions')
  ok(guid(low)&&guid(top)&&low!==top,'vessel pair')
  eq(d.returnMarker,C1+' '+low,'C2 marker')
  ok([qpc,ut,elapsed,height,vertical,thrust,throttle,signal.d.agl,signal.d.gap,signal.d.planned].every(numeric),'marker number')
  check(signal.d,{own:'NSP_KSPC',upd:'NSP_KSPC',controlB:'NSP_KSPB',updateB:'NSP_KSPB',stageSpent:'True'},'pulse')
  eq(stage,'1','stage')
  ok(+height>=20000 && +height<=35000 && +vertical>=30 && +signal.d.agl>0 &&
      +signal.d.gap>=1000 && [thrust,throttle,signal.d.planned].every(x=>+x>=0&&+x<=.001),'coast')
  ok(+elapsed>=17 && +elapsed<=17.2 && Math.abs(signal.q- +qpc)<.1,'signal timing')
  near(+ut-base,elapsed,'signal UT')
  check(cut.d,{id:low,session:C1,n:'12',phase:'ascent'},'initial cut')
  ok(+cut.d.pilotAge>=4.5&&+cut.d.pilotAge<=4.7,'first cut')
  check(get(c,'REJOIN ').d,{id:low,source:C1},'return')
  check(initial.d,{source:C1,session:C2,id:low,incident:start.d.incident,warning:start.d.warning,landing:'False'},'first arm')
  check(get(b,'QUEUED resume ').d,{role:'B',both:'True',incident:start.d.incident,warning:start.d.warning},'first vote')
  check(ack.d,{upper:top,booster:low,session:B,role:'B'},'B receipt')
  ok(ack.q<=signal.q+.001,'B receipt delayed')
  order(initial,start,get(c,'PILOT '),get(c,'PAIR END '),signal)
  order(get(b,'PAIR END '),ack)
  const ships=fleet(c,signal.q,low,top)
  assert.deepEqual(fleet(b,signal.q,low,top),ships,'fleet')
  ok(ships.booster.includes(signal.d.dec),'decoupler')
  const first=pathkey('C',start.d.incident,start.d.warning,low,initial.d.transfer,C1,initial.d.seq,wireUT(d.pair.split(' ')[3]?.split('/')[7],start.d.base))
  eq(d.pair,['pair-end-v1',B,C2,first,ships.key].join(' '),'PAIR receipt')
  const up=event(d.CLink,'pause-start'),down=event(d.CLink,'pause-end')
  const old=event(d.CLink,'outage-end'),rebound=event(d.CLink,'guest-rebound')
  const nominal={delayMs:40,jitterMs:10,loss:.01}
  check(event(d.CLink,'ready'),{...nominal,pause:true,disconnect:true},'C relay')
  check(event(d.BLink,'ready'),nominal,'B relay')
  ok(!d.BLink.some(x=>/^(outage-|pause-|guest-rebound)/.test(x.event)),'B interrupted')
  ok(!d.CLink.some(x=>x.event==='pause-rejected'),'rejected pause')
  ok(old.start===event(d.CLink,'outage-start').start && old.end-old.start>=60 && old.end<=rebound.at &&
    old.start>=cut.q-.1 && old.start<=cut.q+.5 &&
    rebound.at<up.start && up.start>=+qpc && up.start- +qpc<=.5,'relay order')
  eq(up.start,down.start);near(down.end-down.start,2.6,'duration')
  ok(down.observed>=down.end&&down.observed-down.start<5&&down.droppedUp>0&&down.droppedDown>0,'pulse')
  const fullSeconds=packetEvidence(d.CLink,down)
  const proof={session:C2,booster:low,serial,qpc:+qpc,ut:+ut,elapsed:+elapsed,stage:1,height:+height,
    vertical:+vertical,thrust:+thrust,throttle:+throttle,sessionB:B,sessionC1:C1}
  for(const e of [up,down])assert.deepEqual(e.proof,proof,'relay proof')
  const h=get(c,'REPEAT HOLD '),hb=get(b,'REPEAT HOLD '),{incident,warning,rev}=h.d
  ok(gt(incident,start.d.incident)&&gt(warning,start.d.warning)&&gt(rev,signal.d.rev)&&
    gt(h.d.serial,serial)&&hb.q>up.start&&hb.q<=down.observed+.5&&h.q>=down.end-.001,'incident chronology')
  const arm=get(c,'REPEAT ARMED '),armB=get(b,'REPEAT ARMED '),both=get(b,'REPEAT QUEUED resume ')
  const {seq,transfer}=arm.d
  eq(transfer,incident,'transfer');ok(pos(seq),'seq')
  const epoch={incident,warning,rev},claim={...epoch,transfer,source:C2,seq,booster:low}
  const key=pathkey(incident,warning,rev,transfer,C2,seq,low,B,wireUT(d.request.split(' ')[2]?.split('/')[16],h.d.ut))
  const req=d.request.split(' ')
  eq(req.length,9,'request length')
  const [kind,agent,shared,ba,bs,ca,cs,when,status]=req
  eq(kind,'repeat-submit-v1');eq(agent,'B');eq(status,'ok')
  eq(shared,pathkey(first,key,ships.key),'receipt')
  eq(ba,armB.d.serial);eq(ca,arm.d.serial);eq(bs,both.d.serial)
  ok([ba,bs,ca,cs].every(pos)&&BigInt(ca)<=BigInt(cs)&&BigInt(ba)<=BigInt(bs)&&
    Math.abs(Number(BigInt(cs)-BigInt(bs)))<=3&&Math.abs(both.q- +when)<.1,'receipt serials')
  const take=cmd(c,'C','retake',key),click=cmd(b,'B','reresume',key)
  eq(click.token[12],ba);eq(click.token[13],ca)
  const picked=get(c,'REPEAT QUEUED take ')
  check(picked.d,{...claim,role:'C',session:C2,focus:low,own:'NSP_KSPC',upd:'NSP_KSPC'},'new takeover')
  order(signal,h,take,picked,arm)
  order(hb,armB,click,both)
  check(both.d,{...claim,role:'B',both:'True',session:B},'new release')
  const history={}
  for(const [role,rows,session,focus,n] of [['B',b,B,top,'5'],['C',c,C2,low,'12']]){
    const who='NSP_KSP'+role
    check(get(rows,'REPEAT BASE ').d,{role,b:B,c2:C2,source:C1,booster:low,incident:start.d.incident,seq:initial.d.seq},'binding')
    const relief=list(rows,'RELIEF PROOF ')
    eq(relief.length,2,'original proof count')
    check(relief[0].d,{role,active:'True',incident:start.d.incident,warning:start.d.warning},'original proof')
    check(relief[1].d,{role,active:'False',incident:'0',warning:'0'},'initial revocation')
    eq(d.initialProofs[role],'revoked','original proof still live')
    const p=get(rows,'PAIR START '),end=get(rows,'PAIR END '),fly=get(rows,'REPEAT FLIGHT '),held=get(rows,'REPEAT HOLD ')
    check(p.d,{role,session,booster:low,base:start.d.base,incident:start.d.incident,warning:start.d.warning},'PAIR')
    ok(!list(rows,'PAIR ERROR').length&&+end.d.post>=750&&end.d.post===end.d.k&&end.d.miss==='0'&&
        +end.d.ut-base>=15.999999&&+end.d.ut-base<16.05,'incomplete PAIR')
    check(get(rows,'PROBEIO ').d,{dropped:'0'},'dropped records')
    check(fly.d,{role,session,focus,own:who,upd:who},'intervening flight')
    order(relief[0],relief[1],fly)
    check(held.d,{...epoch,role,session,prior:start.d.incident,base:start.d.base,ut:h.d.ut},'hold')
    order(p,fly,end,held)
    const adv=list(rows,'REPEAT PROOF ')
    eq(adv.length,2,'one proof and one revocation')
    const consent=cmd(rows,role,'rearm',key),armed=get(rows,'REPEAT ARMED '),release=get(rows,'REPEAT RELEASE ')
    check(armed.d,{...claim,role,session,focus,own:who,upd:who},'rearm')
    check(adv[0].d,{...epoch,role,active:'True',armSerial:armed.d.serial},'proof')
    check(adv[1].d,{...epoch,role,active:'False'},'revocation')
    check(release.d,{role,session,incident,authorized:'True'},'authorization')
    near(release.d.ut,h.d.ut,'resume UT')
    order(held,consent,armed,adv[0],adv[1],release)
    ok(adv[0].q<=both.q&&both.q<=release.q&&release.q>=+when&&release.q- +when<2.001&&
       gt(release.d.rev,rev)&&gt(release.d.serial,bs)&&gt(release.d.serial,cs),'stale release')
    eq(d.proofs[role],'revoked','live proof')
    const during=x=>x.i>=held.i&&x.i<release.i
    const holds=list(rows,'HOLD ').filter(during),losses=list(rows,'LOSS ').filter(during)
    eq(holds.length,losses.length,'unpaired loss');ok(holds.length>1,'hold coverage')
    const maxHoldGap=coverage(held,holds,release,role+' clock')
    ok(!list(rows,'CLOCK ').some(during),'unobserved intermediate release')
    const confirmed=new Set()
    for(const [i,line] of holds.entries()){
      if(i)ok(BigInt(line.d.serial)>=BigInt(holds[i-1].d.serial),'server serial regression')
      check(line.d,{...epoch,session,role,rate:'0',n:'2',total:'1',focus},'paused clock')
      near(line.p[1],h.d.ut,'UT during pause')
      near(line.d.clock,h.d.ut,'host UT');eq(+line.d.scale,0,'scale')
      const x=losses[i]
      order(line,x,holds[i+1]??release)
      check(x.d,{serial:line.d.serial,incident,warning,transfer,id:low,who:'C',source:C2,seq,sample:'True',landing:'False'},'sample')
      if(x.d.ready==='True'&&x.d.back==='True'&&x.d.received==='True'&&line.d.fresh==='True'){
        if(role==='C')check(x.d,{claimed:'True',reconciled:'True'},'source')
        ok(x.q>=picked.q,'ready before explicit takeover')
        if(x.i<armed.i)confirmed.add(line.d.serial)
      } else ok(x.i<armed.i,'lost readiness after arm')
    }
    ok(confirmed.size>=2,'readiness evidence')
    const crafts=list(rows,'CRAFT ').filter(during)
    ok(crafts.length>=2,'insufficient paused vessel readings')
    const frozen=crafts[0].d
    ok(['h','agl','speed','v','t','thrust','LF','Ox','ec'].every(k=>numeric(frozen[k]))&&
      frozen.pos?.split(',').length===2&&frozen.pos.split(',').every(numeric)&&
      frozen.tanks?.split(',').length===(role==='B'?4:6),'missing paused state')
    if(role==='B')ok(+frozen.t===1&&+frozen.thrust>0,'inactive upper stage')
    const maxCraftGap=coverage(held,crafts,release,role+' vessel')
    for(const craft of crafts){
      check(craft.d,{id:focus,n,own:who,upd:who,packed:'False',loaded:'True',stage:'1',spec:'False'},'paused vessel')
      near(craft.p[1],h.d.ut,'craft UT')
      assert.deepEqual(craft.d,frozen,'vessel changed during pause')
      ok(+craft.d.v>0,'expected ascent during second pause')
      if(role==='C')ok([craft.d.t,craft.d.thrust].every(v=>numeric(v)&&+v>=0&&+v<=.001),'power')
    }
    const next=list(rows,'CLOCK ').find(x=>x.i>release.i)
    ok(next,'no resumed clock')
    check(next.d,{session,role,n:'2',incident:'0',warning:'0',rate:'1',focus},'running')
    history[role]={holds:holds.length,maxHoldGap,maxCraftGap,readySerials:confirmed.size,releaseUT:+release.d.ut,armSerial:armed.d.serial}
  }
  const host=d.host.split(/\r?\n/).filter(x=>x.startsWith('[NSP.Clock] '))
  const pauses=host.filter(x=>x.includes(' emergency ')),runs=host.filter(x=>x.includes(' resumed incident='))
  eq(pauses.length,2,'emergencies');eq(runs.length,2,'resume count')
  for(const [i,generation,t] of [[0,start.d.incident,base],[1,incident,h.d.ut]]){
    ok(pauses[i].includes(' emergency '+generation+' vessel=True ')&&runs[i].includes(' resumed incident='+generation+' '),'host records')
    for(const x of [pauses[i],runs[i]])near(x.split('ut=')[1],t,'server UT')
  }
  ok(host.indexOf(runs[0])<host.indexOf(pauses[1])&&host.indexOf(pauses[1])<host.indexOf(runs[1]),'host order')
  const rates=host.slice(host.indexOf(pauses[1]),host.indexOf(runs[1])).filter(x=>x.startsWith('[NSP.Clock] r='))
  ok(rates.length&&rates.every(x=>x.includes(' n=2 ')&&x.includes(' rate=0 ')),'lost transport')
  const freeze=one(host.filter(x=>x.includes(' fuel freeze transfer='+transfer+' ')),'freeze')
  ok(freeze.includes(' seq='+seq+' ')&&freeze.includes(' tanks=6 '),'checkpoint')
  if(mode==='final'){
    const end=reconcileRelay(d.CLink,'C')
    eq(end.stoppedDuringCut,false);eq(end.stoppedDuringPause,false);eq(end.disconnect.rebound,true)
    check(end.outage,{start:old.start,end:old.end,droppedUp:old.droppedUp,droppedDown:old.droppedDown},'initial outage')
    check(end.pause,{seen:true,start:up.start,end:down.end,droppedUp:down.droppedUp,droppedDown:down.droppedDown},'final')
    assert.deepEqual(end.pause.proof,proof);reconcileRelay(d.BLink,'B')
  }
  return {mode,complete:mode==='final',fullSeconds,first:start.d.incident,second:incident,warning,transfer,seq,secondUT:+h.d.ut,elapsed:+elapsed,
    altitude:+height,vertical:+vertical,gap:+signal.d.gap,observedSeconds:down.observed-down.start,
    droppedUp:down.droppedUp,droppedDown:down.droppedDown,history,...(mode==='release'?{}:ending(b,c,top,low))}
}
// Require exactly this round's archived traces. No shared-folder fallback,
// absolute paths from metadata, installation access, or network requests.
export function clients(files){
  eq(files.length,3,'expected B, C and C2')
  const ids=new Set(),result={}
  for(const [file,m] of files){
    const role=m.Role==='B'?'B':m.Rejoin?'C2':'C1'
    ok((m.Role==='C'||m.Role==='B') && m.Rejoin===(role==='C2') &&
      (role==='C1'||m.ReplayRegistration===false) && /^\d{6}$/.test(m.Tag)&&
      file===m.Role+'-'+m.Tag+'.client.json'&&pos(m.StartTicks),'invalid metadata')
    ok(Number.isSafeInteger(m.Number)&&m.Number>0&&!ids.has(m.Number)&&!result[role],'duplicate client')
    ok(typeof m.Trace==='string'&&m.Trace.replaceAll('\\','/').endsWith('/network/traces/T-'+m.Number+'.log'),'trace origin')
    ids.add(m.Number)
    result[role]=m
  }
  for(const k of ['ClientSHA256','ProbeSHA256']){
    const values=Object.values(result).map(m=>m[k])
    ok(values.every(v=>typeof v==='string'&&/^[a-f0-9]{64}$/i.test(v))&&
       new Set(values.map(v=>v.toLowerCase())).size===1,'inconsistent client or probe build')
  }
  ok(gt(result.C2.StartTicks,result.C1.StartTicks)&&gt(result.C2.StartTicks,result.B.StartTicks),'client order')
  return result
}
export function readRound(folder){
  const net=resolve(folder),probe=resolve(net,'..','probe')
  ok(basename(net)==='network','expected the network archive directory')
  for(const dir of [net,probe,...['B','C','traces'].map(name=>join(net,name))])
    ok(lstatSync(dir).isDirectory(),'expected an ordinary directory')
  function read(dir,file){
    const path=join(dir,file)
    ok(lstatSync(path).isFile(),'missing archived input')
    return readFileSync(path,'utf8')
  }
  const meta=clients(readdirSync(net).filter(x=>x.endsWith('.client.json')).map(x=>[x,JSON.parse(read(net,x))]))
  const d={}
  for(const [role,m] of Object.entries(meta))d[role]=read(net,'traces/T-'+m.Number+'.log')
  d.returnMarker=read(net,'traces/return-C-'+meta.C2.Number+'.once').trim()
  d.host=read(net,'host-out.log')
  d.marker=read(net,'C/guest-link.pause')
  for(const role of ['B','C'])d[role+'Link']=read(net,role+'/link.jsonl').trim().split(/\r?\n/).map(x=>JSON.parse(x))
  const files=readdirSync(probe).filter(x=>x.startsWith('repeat-'))
  eq(files.length,4,'unexpected proof files')
  const marker=d.marker.split(' '),c=marker[1],b=marker[12]
  const incident=get(parse(d.C2),'REPEAT HOLD ').d.incident
  ok([c,b,incident].every(pos),'unsafe proof names')
  const pair='-'+b+'-'+c,second=pair+'-'+incident
  d.initialProofs={B:read(probe,'relief-B.proof'),C:read(probe,'relief-C.proof')}
  d.proofs={B:read(probe,'repeat-B'+second+'.proof'),C:read(probe,'repeat-C'+second+'.proof')}
  d.pair=read(probe,'repeat-B'+pair+'.pair')
  d.request=read(probe,'repeat-B'+second+'.request')
  return d
}
if(process.argv[1]&&import.meta.url===pathToFileURL(process.argv[1]).href){
  try{
    const [key,root,tag,step,...extra]=process.argv.slice(2)
    if(key!=='--round'||!root||extra.length||(tag!==undefined&&(tag!=='--through'||!phases.includes(step))))
      throw Error('node check-repeat.mjs --round NETWORK [--through '+phases.join('|')+']')
    const result=verify(readRound(root),step)
    console.log(JSON.stringify(result,null,2))
    if(!result.complete)console.error('PARTIAL ONLY: final relay evidence pending')
  }catch(e){console.error('FAIL '+e.message);process.exitCode=1}
}
