// Offline only. QPC seconds align processes on one PC. Sessions are decimal strings,
// never rounded JS numbers. Host line order is independent of client QPC.
import {readdirSync,existsSync} from 'node:fs'
import {join,basename} from 'node:path'
import {roundFiles} from './round-files.mjs'
import {pathToFileURL} from 'node:url'
export const phases=['launch','split','cut','back','arm','resume','flight','final']
const pilots=['B','C'], name=r=>'NSP_KSP'+r[0], count={C2:12,B:5,C:12}
const route={B:18801,C:18802}, root={B:'KSP-B',C:'KSP-C'}
import {uid,positive,same,close,fields,need,one,ordered,readText,jsonLines,sameStock,trace,inventory,layouts,localFreeze,checkSnapshot} from './flight-evidence.mjs'
export {trace,inventory,layouts,localFreeze,checkSnapshot}

import {stageRows} from './stages.mjs'
import {unpackMotion} from './unpack-motion.mjs'
import {bridge as stableBridge,stageProof,atSameTime,diskStage,handoffParity,sameLever} from './check-relief.mjs'
import {bridge as reconnectBridge} from './check-triple.mjs'
import {plausibleBurn} from './check-braking-return.mjs'
import {auditSpent} from './spent-audit.mjs'
import {orbitFailures} from './check-registration.mjs'
const owner=(x,role,id)=>x?.id===id && x.own===name(role)&&x.upd===name(role)&&x.spec==='False'&&x.loaded==='True'
const control=(m,role,id)=>m?.short===id.slice(0,8)&&m.owners===name(role)+'/'+name(role)&&m.spec==='False'&&m.fi==='True'&&+m.n===count[role]


export function readRound(folder){
  const meta= readdirSync(folder).filter(f=>/^[ABC]-\d{6}\.client\.json$/.test(f))
    .map(f=>JSON.parse(readText(join(folder,f)))).sort((x,y)=>x.StartTicks.localeCompare(y.StartTicks))
  const data={host:readText(join(folder,'host-out.log')),links:{},clients:{},saved:{}}
  need(new Set(meta.map(x=>x.Number)).size===meta.length,'client PID reused')
  for(const m of meta){
    const role=m.Role,key=data.clients[role]?role+'2':role
    // Reconstruct only the expected local names. Never follow absolute paths from metadata.
    need(Object.hasOwn(root,role)&&!data.clients[key]&&key!=='A2','bad client metadata '+key)
    const file=roundFiles(folder,m,root[role])

    need((key==='C2'?(m.Rejoin===true&&m.ReplayRegistration!==true):key===role&&m.Rejoin!==true)&&/^[A-Fa-f0-9]{64}$/.test(m.ClientSHA256)&&/^[A-Fa-f0-9]{64}$/.test(m.ProbeSHA256),'duplicate role or invalid build metadata')
    for(const prop of ['ClientSHA256','ProbeSHA256']){
      if(!data[prop])data[prop]=m[prop].toUpperCase()
      need(data[prop]===m[prop].toUpperCase(),'inconsistent '+prop)
    }
    const marker=key==='C2'?readText(join(folder,'traces','return-C-'+m.Number+'.once')).trim():null
    data.clients[key]={marker,pid:m.Number,log:()=>readText(file.log),text:()=>readText(file.trace)}
  }
  for(const r of pilots)data.links[r]=jsonLines(readText(join(folder,r,'link.jsonl')))
  const dir=join(folder,'LMPServer','Universe','Vessels')
  if(existsSync(join(folder,'booster-paused.txt')))data.paused=readText(join(folder,'booster-paused.txt'))
  data.clock=()=>readText(join(folder,'LMPServer','Universe','NSP-Clock.txt'))
  data.saved=()=>Object.fromEntries(readdirSync(dir).filter(f=>f.endsWith('.txt')).map(f=>[basename(f,'.txt').replaceAll('-',''),readText(join(dir,f))]))
  return data
}
// Each intentional command may consume exactly one activation. Observe the
// call itself, not a changed stage number, focus or a delayed UI notification.
// The launch-to-flight transition can occur between the input and callback.
export function stageIntent(B,splitRequired=true){
  const go=B.single('GO'),events=[],stack=go.id
  let started=false,pending=null,open=null,coast=null
  for(const x of B.rows){
    if(x===go){started=true;continue}
    if(x.kind==='MECO'&&started)coast=x
    const launch=x.body==='start stage',split=x.kind==='STAGING'
    if(launch||split){
      need(started&&!pending&&!open&&events.length===(launch?0:1),'duplicate or out-of-order stage command')
      if(split)need(coast&&+x.value>+coast.value+1.2&&+x.h>=25300&&+x.h<+x.atm,'early staging before ascent/coast')
      pending={kind:launch?'launch':'split',at:x.at}
      continue
    }
    if(x.kind!=='STOBS'||!['ActivateNextStage-in','ActivateNextStage-out','event'].includes(x.value))continue
    const vessel=x.body.split(' ')[3]
    need(started&&vessel===stack&&positive(x.frame),'stage callback outside controlled flight')
    if(x.value==='ActivateNextStage-in'){
      need(pending&&!open,'B ActivateNextStage-in without unused command at frame '+x.frame)
      const launch=pending.kind==='launch'
      need(x.at>=pending.at&&x.at<pending.at+1.5&&x.n==='17'&&x.st===(launch?'3':'2')&&
        x.packed==='False'&&x.paused==='False'&&x.ready==='True','late or mismatched stage input')
      open={...pending,frame:x.frame,delay:x.at-pending.at}
      pending=null
    }else if(x.value==='event'){
      need(open&&!open.event&&x.frame===open.frame&&x.activated===(open.kind==='launch'?'2':'1'),'orphan or duplicate stage event')
      open.event=true
    }else{
      need(open?.event&&open.frame===x.frame&&x.st===(open.kind==='launch'?'2':'1')&&
        x.n===(open.kind==='launch'?'17':'5'),'unfinished or mismatched stage')
      events.push(open)
      open=null
    }
  }
  need(!open&&!pending&&events.length>=(splitRequired?2:1)&&events.length<=2,'missing commanded activation')
  return events
}

export function clientProblems(log,label){
  const fail=log.split(/\r?\n/).find(x=>/\bExploded!!|blast awesomeness|vessel [^\r\n]* crashed|crashed through terrain|NSP fuel matched=False/i.test(x))
  return fail?label+' explosion, crash or unmatched fuel: '+fail.slice(0,160):null
}

export function timeJumps(log,role){
  const jumps=[]
  let scene='UNKNOWN',lineNumber=0
  for(const line of log.split(/\r?\n/)){
    lineNumber++
    const beat=line.match(/\[LMP\]\[HEARTBEAT\]\s+tick\b.*?\bscene=(\w+)/)
    if(beat)scene=beat[1]
    if(!/\bAdjusted time from\b/i.test(line))continue
    if(['SPACECENTER','MAINMENU','EDITOR','TRACKSTATION'].includes(scene))continue
    const values=line.match(/Adjusted time from:\s*([\d.]+)\s+to:\s*([\d.]+)/i)
    jumps.push({role,scene,lineNumber,from:values?.[1],to:values?.[2],
      seconds:values?Number(values[2])-Number(values[1]):null})
  }
  return jumps
}
export function assemble(data,phase){
  need(phase>=0,'unknown phase')
  const expected=phase>=3?['B','C','C2']:['B','C']
  need(Object.keys(data.clients).every(x=>['B','C','C2'].includes(x)),'unexpected client')
  need(new Set(expected.map(k=>data.clients[k]?.pid)).size===expected.length,'reused PID')
  const src={},net={},sessions=new Set(),issues=[]
  for(const k of expected){
    const role=k[0],file=data.clients[k]
    if(!file&&k==='C2')continue
    need(file,'missing client record '+k)
    const log=file.log(),text=file.text(),r=trace(text,role),stages=stageRows(text)
    need(log.includes('[NSP] triple '+role+' via loopback '+route[role])&&log.includes('[LMP]: Connected to 127.0.0.1:'+route[role])&&log.includes('[LMP]: Handshake successful'),k+' missing loopback or handshake')
    const issue=clientProblems(log,k)
    if(issue)issues.push(issue)
    need(!sessions.has(r.session),'session reused '+k)
    sessions.add(r.session)
    src[k]={...r,log,pid:file.pid,stages,text,marker:file.marker,key:k}
  }
  let activations
  try{activations=stageIntent(src.B,phase>=1)}catch(e){issues.unshift(e.message)}
  need(!issues.length,issues.join(' / '))
  if(phase>=3)need(src.C2,'missing client record C2')
  for(const r of pilots)net[r]=bridge(data.links[r],r,phase)
  need(net.B.seeds.up!==net.C.seeds.up&&net.B.seeds.down!==net.C.seeds.down,'bridge seeds reused')
  const {B,C,C2}=src
  const go=B.single('GO'),join=C.single('JOIN')
  need(uid(go.id)&&join.id===go.id,'different launch IDs')
  ordered([B.single('cmd launch').at,join.at,C.single('CLAIM armed').at,go.at],'launch or claim ordering')
  need(B.craft.some(r=>r.id===go.id&&r.n==='17'&&owner(r,'B',go.id)&&r.at<go.at)&&
    C.craft.some(r=>r.id===go.id&&r.n==='17'&&r.spec==='True'&&r.own===name('B')&&r.at<go.at),'shared stack')
  const stack=B.layout.find(x=>x.ships.length===1&&x.ships[0].id===go.id)?.ships[0]?.parts
  need(stack?.length===17&&new Set(stack).size===17&&stack.every(positive),'17 unique launch IDs')
  need(B.metrics.some(x=>x.short===go.id.slice(0,8)&&x.n==='17'&&x.crew==='2'&&+x.v>2&&+x.thrust>0&&x.at>go.at),'launch thrust or crew')
  for(const v of [B,C])need(v.clock.some(x=>x.at<go.at&&go.at-x.at<2&&x.n==='2'&&x.rate==='1'),v.role+' missing two-player clock')
  need(!B.event('REJOIN').length&&!C.event('REJOIN').length,'unexpected return marker')
  need(!C2||!C2.event('REGISTRATION').length,'unexpected second registration')
  const result={phase:phases[phase],complete:false,activations,timeJumps:expected.flatMap(k=>timeJumps(src[k].log,k)),client:data.ClientSHA256,probe:data.ProbeSHA256,stack:go.id,blocks:expected.flatMap(k=>src[k].blocked.map(b=>k+' '+b))}
  if(phase===0)return {src,net,result}
  const upper=B.single('UPPER'),take=C.single('TAKE'),staging=B.single('STAGING')
  const ids={B:go.id,C:take.id}
  need(uid(ids.C)&&ids.C.slice(0,8)!==ids.B.slice(0,8)&&take.value===ids.C.slice(0,8),'bad booster ID')
  need(staging.at>go.at&&upper.at>=staging.at&&take.at>staging.at&&+staging.h>0&&+staging.h<+staging.atm,'not an atmospheric split')
  const split=B.layout.find(x=>x.ships.length===2)?.ships
  const sets={stack}
  for(const role of pilots){
    const members=split?.find(x=>x.id===ids[role])?.parts
    need(members?.length===count[role],role+' missing split layout')
    sets[role]=members
  }
  need(same([...sets.B,...sets.C],stack),'part ledger split')
  const pre=B.craft.findLast(x=>x.id===ids.B&&x.n==='17'&&x.at<=upper.at&&+x.thrust===0)
  need(pre,'no pre-split coast')
  const preTank=inventory(pre,stack),merged=new Map()
  for(const role of pilots){
    const s=src[role],id=ids[role]
    layouts(s,ids,sets)
    const craft=s.craft.find(x=>+x.n===count[role]&&owner(x,role,id)&&x.at<=(net[role].cut??Infinity))
    need(craft&&+craft.v>0&&+craft.h>0&&+craft.h<+staging.atm,role+' no authority on ascent')
    // Pilot.cs logs PILOT on a change of active vessel. B keeps the stack GUID throughout.
    need(s.metrics.some(x=>control(x,role,id)&&x.at<=(net[role].cut??Infinity)),role+' no post-split control')
    for(const [k,v] of inventory(craft,sets[role]))merged.set(k,v)
    need(s.event('PILOT').some(x=>x.value===id.slice(0,8)&&+x.n===(role==='B'?17:12)&&x.own===name(role)&&x.upd===name(role)&&x.at<=(net[role].cut??Infinity)),role+' no pilot')
  }
  sameStock(preTank,merged,false,'separation')
  result.split={booster:ids.C,upperUT:+upper.value,altitude:+staging.h,atmosphere:+staging.atm,parts:[5,12],takeAfterUpper:take.at-upper.at}
  if(C2){
    const r=C2.single('REJOIN')
    need(r.source===C.session&&r.id===ids.C&&C2.marker===C.session+' '+ids.C&&
      r.at>C.rows.at(-1).at&&r.at<=C2.clock[0].at,'wrong return marker, session or chronology')
  }
  return {src,net,result,ids,sets,upper}
}





// The existing uncut bridge proof covers B and the disconnect bridge covers C.
// Additionally prove that the channel was closed for every whole second of the cut.
export function bridge(rows,role,phase){
  if(role==='B')return stableBridge(rows,'B',phase===7?6:Math.min(5,phase))
  const r=reconnectBridge(rows,'C',phase)
  const seconds=rows.filter(x=>x.event==='second')
  need(rows[0].event==='ready'&&seconds.every((s,i)=>close(s.start,r.start+i,1e-6)),'C missing bridge seconds')
  if(phase>=2){
    const full=seconds.filter(x=>x.start>=r.cut&&x.start+1<=(r.restore??Infinity))
    const down=full.filter(x=>x.start+1<=(rows.find(y=>y.event==='outage-end')?.end??Infinity))
    need(down.length>=3&&down.every(x=>x.up.sent===0&&x.down.sent===0)&&
      down.some(x=>x.up.dropped>0)&&down.some(x=>x.down.dropped>0),'C traffic during cut or unmeasured cut')
    if(phase>=3)need(r.restore-r.cut>=60&&down.length>=Math.floor(r.restore-r.cut)-1&&
      down[0].start-r.cut<1&&r.restore-down.at(-1).start<2,'less than 60 s of verified outage')
  }
  if(phase===7)need(rows.at(-1).event==='final'&&rows.at(-1).start===r.start,'invalid bridge end')
  return r
}


export function hostProof(text,ids,phase){
  const lines=text.replace(/[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}/ig,s=>s.replaceAll('-','')).split(/\r?\n/)
  const find=re=>lines.flatMap((line,i)=>{const m=line.match(re);return m?[{...fields(line),line,i,m}]:[]})
  need(!/clock startup failed|Unhandled exception|Master server registration is active/i.test(text)&&
    text.includes('Loaded plugin: Nsp.Time.ClockPlugin')&&text.includes('Address 127.0.0.1 Port 8800'),'host fault or wrong endpoint')
  const em=one(find(/\[NSP.Clock\] emergency (\d+) vessel=True ut=/),'one emergency')
  const f=one(find(/\[NSP.Clock\] fuel freeze transfer=[1-9]\d* /),'one fuel sample')
  const pose=one(find(/\[NSP.Clock\] landing freeze transfer=[1-9]\d* /),'one landing sample')
  const incident=em.m[1],ut=em.ut
  need(incident===f.transfer&&positive(incident)&&pose.transfer===incident&&positive(f.seq)&&f.seq===pose.seq&&
    f.tanks==='6'&&+f.LF>0&&+pose.ox>0&&+pose.agl>0&&+pose.throttle>0&&+pose.throttle<=1&&
    +f.ut<=+ut+.25&&+ut-f.ut<=6,'invalid frozen state')
  const timeout=one(find(/(\w+) sent Connection end message, reason: Connection timed out/),'one timeout')
  need(timeout.m[1]===name('C'),'wrong timeout')
  ordered([f.i,pose.i,em.i,timeout.i],'late or out-of-order freeze')
  const states=find(/\[NSP.Clock\] r=\d+ n=\d+ ut=/),resumed=find(/\[NSP.Clock\] resumed incident=/)
  const end=resumed[0]?.i??Infinity
  const paused=states.filter(x=>x.i>em.i&&x.i<end)
  const hello=find(/Client (\w+) .*handshake successful/)
  const before=hello.filter(x=>x.i<f.i),after=hello.filter(x=>x.i>f.i)
  need(same(before.map(x=>x.m[1]),pilots.map(name))&&after.length<=1&&
    after.every(x=>x.m[1]===name('C')&&x.i>timeout.i&&x.i<end),'unexpected pilot or duplicate handshake')
  need(paused[0]?.r===incident&&paused[0].n==='2'&&paused[0].i<timeout.i&&
    paused.every(x=>x.rate==='0'&&x.ut===ut)&&paused.some(x=>x.i>timeout.i&&x.n==='1'),'server not frozen through timeout')
  const counts=paused.map(x=>x.n).filter((n,i)=>!i||n!==paused[i-1].n)
  const rejoined=after.length===1
  need(counts.join() ===(rejoined?'2,1,2':'2,1')&&(!rejoined||after[0].i>paused.find(x=>x.n==='1').i),'wrong occupancy sequence')
  if(phase>=3)need(rejoined,'C did not rejoin')
  need(states.every((s,i)=>!i||BigInt(s.r)>BigInt(states[i-1].r)),'clock revision reset')
  for(const type of ['Control','Update']){
    function changes(role,id){
      return find(new RegExp(name(role)+' (acquired|released) lock '+type+' - '+id+' - '+name(role)))
    }
    const old=changes('C',ids.C),off=old.find(x=>x.i>f.i&&x.m[1]==='released')
    need(old.findLast(x=>x.i<f.i)?.m[1]==='acquired'&&off?.i>timeout.i&&off.i<end&&
      (!rejoined||off.i<after[0].i),'C did not relinquish '+type)
    const upper=changes('B',ids.B)
    need(upper.findLast(x=>x.i<f.i)?.m[1]==='acquired'&&
      !upper.some(x=>x.i>f.i&&x.i<end&&x.m[1]==='released'),'B lost '+type+' during pause')
    for(const [r,id] of [['B',ids.C],['C',ids.B]])
      need(!changes(r,id).some(x=>x.i>f.i&&x.i<end&&x.m[1]==='acquired'),'wrong pilot '+type)
    if(phase>=4){
      const reacq=old.find(x=>x.i>off.i&&x.m[1]==='acquired')
      need(reacq&&reacq.i>after[0].i&&reacq.i<end&&
        !old.some(x=>x.i>reacq.i&&x.i<end&&x.m[1]==='released'),'C2 missed or lost '+type)
    }
  }
  if(phase>=5){
    const r=one(resumed,'single global resume'),first=states.find(x=>x.i>r.i)
    need(r.ut===ut&&r.incident===incident&&first?.ut===ut&&first.rate==='1'&&first.n==='2','bad global release')
  }
  return {ut,incident,f,pose,states,end,departures:find(/voluntary departure session=/),
    exitFreezes:find(/\[NSP.Clock\] fuel freeze transfer=-1 /),receipts:find(/\[NSP.Clock\] fuel exit\b/)}
}

export function manifest(frame,host,C,id){
  const loss=one(frame.loss,'only C can be absent'),f=host.f
  need(frame.incident===host.incident&&frame.total==='1'&&frame.rate==='0'&&frame.clock===host.ut&&
    positive(frame.warning)&&loss.id===id&&loss.who==='C'&&loss.source===C.session&&loss.seq===f.seq&&
    loss.transfer===f.transfer&&loss.sample==='True'&&loss.landing==='True'&&['True','False'].includes(loss.back),'wrong incident or sample')
  if(frame.fresh==='True') need(frame.value===host.ut&&+frame.scale===0&&frame.link==='False'&&frame.periodic.paused==='True','fresh pause advanced')
  for(const key of ['ready','received','reconciled','claimed'])need(['True','False'].includes(loss[key]),'missing '+key)
  if(loss.ready==='True')need(loss.received==='True'&&loss.back==='True','ready without receipt or return')
}

// Collect a coverage failure separately so later measurements can be read
// even though that run must fail. The same <1.0000 s wall-clock limit applies
// to every interval, including the edges. The clock is printed in 0.1 ms.
export function coastProof(start,series,end){
  const points=[start,...series.map(x=>x.at),end],holes=[]
  let maxGap=0
  for(let i=1;i<points.length;i++){
    const a=points[i-1],b=points[i],duration=(Math.round(1e4*b)-Math.round(1e4*a))/1e4
    need(Number.isFinite(duration)&&duration>=0,'bad C coast time')
    if(duration>=1)holes.push({a,b,duration})
    maxGap=Math.max(duration,maxGap)
  }
  return {maxGap,holes,ok:holes.length===0}
}
export function interruption(ctx,text,phase){
  const {src,net,ids,result}=ctx,{C2,B,C}=src,id=ids.C
  const host=ctx.host=hostProof(text,ids,phase)
  const mark=C.single('CUT MARK'),brake=C.single('BRAKE'),cut=net.C.cut
  need(mark.id===id&&mark.session===C.session&&mark.owner==='C'&&mark.n==='12'&&positive(mark.serial)&&
    +mark.thrust>1&&+mark.agl>=300&&+mark.agl<=325&&+mark.t>0&&+mark.t<=1&&+mark.v<0&&
    mark.body.startsWith('CUT MARK ')&&cut-mark.at>=-.02&&cut-mark.at<1,'invalid cut marker or timing')
  const ut=+mark.body.split(' ')[2]
  const pilotAt=C.single('PILOT').at
  ordered([pilotAt,brake.at,mark.at],'brake before cut')
  const coast=C.craft.filter(x=>x.at>=pilotAt&&x.at<brake.at)
  need(coast.length>=100,'too few C samples before BRAKE')
  need(coast.every(x=>x.n==='12'&&owner(x,'C',id)),'C lost ownership before BRAKE')
  need(coast.every(x=>+x.thrust===0&&+x.t===0&&close(x.LF,coast[0].LF)&&close(x.Ox,coast[0].Ox)),
    'unrequested booster burn or changed fuel before BRAKE')
  result.coastCoverage=coastProof(pilotAt,coast,brake.at)
  result.coast={samples:coast.length,firstStage:+coast[0].stage,lastStage:+coast.at(-1).stage,
    seconds:coast.at(-1).ut-coast[0].ut,requestedAt:+brake.value,
    firstPositiveUT:C.craft.find(x=>x.at>=brake.at&&x.at<mark.at&&+x.thrust>1)?.ut}
  need(Number.isFinite(result.coast.firstPositiveUT),'first burn on C not observed')
  need(ut>+brake.value&&Math.abs(ut-host.f.ut)<1&&+mark.h>0&&+mark.LF>0&&+mark.Ox>0,'cut not near sample')
  const last=C.craft.findLast(x=>x.at<=mark.at)
  need(owner(last,'C',id)&&last.n==='12'&&+last.v<0&&+last.thrust>0&&mark.at-last.at<.55,'no live C at cut')
  need(B.metrics.some(x=>x.at<=cut&&x.at>cut-1&&x.state==='ORBITING'&&+x.pe>70000&&control(x,'B',ids.B)),'B not in orbit at cut')
  need(!C.hold.length&&!C.event('QUEUED').length&&!C.event('ARMED').length,'C participated after cut')
  const early=B.hold[0],alone=B.hold.find(h=>h.n==='1')
  need(early&&early.at>cut&&early.at<cut+5&&alone&&alone.at>early.at&&
    B.hold.some(h=>h.n==='1'&&h.loss[0].received==='True'&&h.fresh==='True'),'missing pause or sole remaining B')
  for(const s of C2?[B,C2]:[B]){
    for(const h of s.hold)manifest(h,host,C,id)
    need(s.hold.every((x,i)=>!i||BigInt(x.warning)>=BigInt(s.hold[i-1].warning)),'warning regression')
    const span=s.clock.filter(x=>x.at>=s.hold[0]?.at&&x.at<=s.hold.at(-1)?.at)
    need(span.length>0&&span.every(h=>h.kind==='HOLD'),'no hold or running clock in pause '+s.key)
  }
  need(B.hold.every((x,i)=>x.scene==='FLIGHT'&&x.focus===ids.B&&x.value===host.ut&&+x.scale===0&&
    x.periodic.paused==='True'&&(!i||x.at-B.hold[i-1].at<1)),'B pause movement, gap or changed focus')
  const local=localFreeze(C,net.C,'C',id)
  result.cut={ut,radar:+mark.agl,thrust:+mark.thrust,delay:cut-mark.at,sampleUT:+host.f.ut,serverUT:+host.ut,
    frozenAltitude:+host.pose.alt,serverPauseAfterCut:early.at-cut,local}
  ctx.before=last
  if(!C2)return
  const link=net.C
  const back=B.hold.find(x=>x.loss[0].back==='True')
  need(back&&back.n==='2'&&back.at>=link.rebound&&back.at>alone.at&&
    B.hold.every(x=>x.at<back.at?x.loss[0].back==='False':x.loss[0].back==='True'&&x.n==='2'),
    'missing or unstable return on B')
  need(early.at<link.restore&&alone.at<link.restore&&
    B.hold.some(x=>x.at>=link.restore-1&&x.at<=link.restore&&x.n==='1'),'B did not stay alone until restoration')
  const first=C2.hold[0],available=C2.hold.find(x=>x.fresh==='True'&&x.loss[0].received==='True')
  need(C.clock.at(-1).at<link.restore&&C.rows.at(-1).at<C2.rows[0].at&&
    first&&first.at>=link.rebound&&first.scene==='SPACECENTER'&&first.focus==='-'&&
    C2.clock[0]===first&&available?.scene==='SPACECENTER'&&
    C2.hold.every(x=>x.n==='2'&&(x.loss[0].back==='True'||(x.at<available.at&&x.ack==='0'&&
     x.scene==='SPACECENTER'&&x.loss[0].ready==='False'&&x.loss[0].claimed==='False'))),'C2 did not rejoin paused at KSC')
  result.rejoin={source:C.session,returned:C2.session,outage:link.restore-cut,
    untilRebound:link.rebound-cut,onlyB:back.at-alone.at,holdFrames:B.hold.length}
}


const stable=f=>f.fresh==='True'&&f.n==='2'&&f.loss[0].received==='True'
const ownedReturn=(x,id)=>stable(x)&&x.focus===id&&x.scene==='FLIGHT'&&
    ['claimed','ready','reconciled'].every(k=>x.loss[0][k]==='True')
export function recovery(ctx){
  measureRecovery(ctx)
  return certify(ctx.result)
}
function measureRecovery(ctx){
  const {src,sets,ids,host,result}=ctx,{C2,B,C}=src,id=ids.C,{ut,f,pose}=host
  const take=C2.single('QUEUED take'),arm=C2.single('ARMED')
  const command=(prefix,when)=>C2.event('cmd '+prefix).findLast(x=>x.at<=when)
  need(take.id===id&&take.incident===host.incident&&take.transfer===f.transfer&&
    command('take',take.at)?.body==='cmd take '+[f.transfer,id,host.incident,take.warning].join(' '),'bad takeover request')
  const before=C2.hold.findLast(x=>x.at<=take.at&&stable(x)&&x.warning===take.warning&&x.scene==='SPACECENTER')
  need(before&&before.loss[0].ready==='False'&&take.at-before.at<2,'take not confirmed from KSC')
  const ready=C2.hold.findLast(x=>x.at<=arm.at&&ownedReturn(x,id)&&x.warning===arm.warning)
  need(ready&&arm.at-ready.at<2&&arm.value===ut&&arm.id===id&&arm.incident===host.incident&&arm.transfer===f.transfer&&
    arm.source===C.session&&arm.session===C2.session&&arm.session!==C.session&&arm.pose==='True'&&arm.seq===f.seq&&
    arm.own===name('C2')&&arm.upd===name('C2')&&arm.landing==='True'&&arm.n==='12'&&
    command('arm',arm.at)?.body==='cmd arm '+id,'arm without readiness')
  ordered([ctx.net.C.cut,take.at,ready.at,arm.at],'take/arm chronology')
  layouts(C2,ids,sets,true)
  const logs=C2.log.split(/\r?\n/)
  const matched=logs.filter(s=>s.includes('NSP fuel matched=')).map(line=>{
    const names=[...line.matchAll(/(?:^|\s)(\w+)=/g)].map(m=>m[1])
    need(names.length===new Set(names).size,'ambiguous fuel fields on C2')
    return fields(line)
  })
  need(matched.length>0&&matched.every(x=>x.transfer===f.transfer&&['True','False'].includes(x.acquired))&&matched.at(-1).acquired==='True'&&matched.every(x=>x.matched==='True'&&x.ut===f.ut&&
    x.seq===f.seq&&x.tanks===f.tanks&&x.vessel===id&&close(x.LF,f.LF,2e-9)&&+x.EC>0&&x.EC===matched[0].EC),
    'no stock matched on C2')
  // Old clients log every confirmation, even when the stock writer was
  // not called. Require one actual application and a positive confirmation
  // from the owner. Older instruments cannot prove the number of writes.
  const acquired=matched.filter(x=>x.acquired==='True').length
  const counted=matched.every(x=>['True','False'].includes(x.applied))
  const applied=counted?matched.filter(x=>x.applied==='True').length:null
  const ok=counted&&applied===1&&matched[0].applied==='True'&&acquired>=1
  result.delivery={ok,confirmations:matched.length,acquired,applied}
  const poses=logs.filter(s=>s.includes('NSP landing pose ')).map(fields)
  need(poses.every(x=>x.id===id&&['True','False'].includes(x.loaded))&&poses.some(x=>x.loaded==='True')&&poses.every(x=>x.seq===f.seq&&x.sample===f.ut&&x.ut===ut&&x.alt===pose.alt&&x.agl===pose.agl&&
    +x.speed>0&&close(x.throttle,pose.throttle,1e-5)),'landing checkpoint not installed')
  const quiet=C2.craft.filter(x=>x.at>=ready.at&&x.at<Math.min(C2.event('QUEUED resume')[0]?.at??Infinity,B.event('QUEUED resume')[0]?.at??Infinity))
  need(quiet.length&&quiet.every(x=>x.value===ut&&owner(x,'C2',id)&&x.n==='12'&&close(x.LF,f.LF,2e-9)&&
    close(x.Ox,pose.ox,2e-9)&&close(x.ec,matched[0].EC,2e-9)&&+x.thrust===0&&x.packed==='True'),'paused C2 ownership or stock')
  const initial=quiet[0],stock=inventory(initial,sets.C)
  for(const v of quiet)sameStock(stock,inventory(v,sets.C),true,'paused C2')
  const bound=C.craft.filter(x=>owner(x,'C',id)&&x.n==='12')
  const lo=bound.findLast(x=>x.ut<=+f.ut),hi=bound.find(x=>x.ut>=+f.ut)
  need(lo&&hi&&hi.ut-lo.ut<.55,'missing source bracket')
  const prior=inventory(lo,sets.C),later=inventory(hi,sets.C)
  for(const [k,v] of stock)need(v>=Math.min(prior.get(k),later.get(k))-2e-8&&
    v<=Math.max(prior.get(k),later.get(k))+2e-8,'outside C bracket: '+k)
  ctx.stock=stock;ctx.source={lo,hi,quiet,pose:poses.at(-1)}
  result.checkpoint=checkpoint(ctx)
  result.take={before:+ctx.before.stage,after:+initial.stage,armedUT:+arm.value,
    samples:quiet.length,LF:+initial.LF,Ox:+initial.Ox,EC:+initial.ec,radar:+pose.agl,throttle:+pose.throttle}
  result.stageParity=ctx.before.stage===initial.stage
}

export function release(ctx){
  const {src,ids,result,host}=ctx,{C2,B}=src,id=ids.C
  const command=one([...C2.event('QUEUED resume'),...B.event('QUEUED resume')],'single accepted resume')
  const {warning,incident,role,at}=command
  need(role==='B'&&incident===host.incident&&positive(warning)&&command.both==='True'&&+command.frames>=2&&
    src[role].event('cmd resume').findLast(x=>x.at<=at)?.body==='cmd resume '+incident+' '+warning,'stale resume')
  const arm=C2.single('ARMED')
  need(arm.at<at&&arm.warning===warning,'unarmed or stale C2')
  for(const s of [C2,B]){
    const tail=s.hold.filter(x=>x.at<=at&&x.warning===warning&&stable(x)&&x.loss[0].ready==='True')
    const last=tail.at(-1),proof=s.event('RELIEF PROOF').findLast(x=>x.at<=at)
    need(last&&+last.readyFrames>=2&&at-last.at<1&&new Set(tail.map(x=>x.serial)).size>=2&&
      proof?.active==='True'&&proof.incident===incident&&proof.warning===warning&&proof.role===s.role,'missing witness '+s.role)
    if(s===C2)need(ownedReturn(last,id)&&proof.at>=arm.at,'C2 lost authority')
    else need(last.focus===ids.B&&s.craft.some(x=>x.at<=at&&at-x.at<1&&x.n==='5'&&owner(x,'B',ids.B)),'B lost upper')
    const normal=s.clock.find(x=>x.at>at&&x.kind==='CLOCK'&&x.rate==='1'&&x.n==='2'&&x.ut>+host.ut)
    need(normal&&normal.at-at<3&&!s.clock.some(x=>x.at>normal.at&&x.kind==='HOLD'),'no stable resume '+s.role)
    need(!s.hold.some(x=>x.at>=last.at&&x.at<at&&x.loss[0].ready!=='True'),'unstable readiness '+s.key)
    const stableRows=s.clock.filter(x=>x.at>=(s===C2?arm.at:s.hold[0].at)&&x.at<at)
    need(stableRows.length&&stableRows.every((x,i)=>x.kind==='HOLD'&&x.value===host.ut&&
      +x.scale===0&&x.periodic.paused==='True'&&(!i||x.at-stableRows[i-1].at<1)),'pause movement or gap '+s.role)
  }
  const pilot=C2.single('PILOT')
  need(pilot.at>at&&pilot.value===id.slice(0,8)&&pilot.own===name('C2')&&pilot.upd===name('C2')&&pilot.n==='12','C2 not flying')
  const flight=C2.craft.filter(x=>x.at>at&&x.ut>=+host.ut&&owner(x,'C2',id))
  const unpack=flight.find(x=>x.packed==='False'),thrust=flight.find(x=>+x.thrust>1)
  need(unpack&&thrust&&thrust.at>=unpack.at&&thrust.at-at<5,'no restored thrust after unpack')
  const controlLog=C2.log.split(/\r?\n/).filter(s=>s.includes('NSP landing control ')).map(fields)
  const controlReading=one(controlLog.filter(x=>x.id===id),'one restored throttle command')
  need(sameLever(controlReading.throttle,host.pose.throttle),'no throttle restoration')
  const phaseEnd=one(C2.log.split(/\r?\n/).filter(s=>s.includes('NSP landing phase finished')).map(fields),'one phase release')
  need(phaseEnd.packed==='False'&&+phaseEnd.dt>0&&+phaseEnd.dt<=2&&Math.abs(phaseEnd.alt-host.pose.alt)<.5,
    'no successful packed phase release')
  const progress=x=>({afterResumeUT:x.ut-host.ut,heightLost:host.pose.alt-x.h,LFSpent:host.f.LF-x.LF,OxSpent:host.pose.ox-x.Ox,
    stage:+x.stage,throttle:+x.t,thrust:+x.thrust})
  result.resume={by:role,at,delay:at-B.hold[0].at,throttle:[host.pose.throttle,controlReading.throttle],
    phaseEnd:{dt:+phaseEnd.dt,heightLost:host.pose.alt-phaseEnd.alt},unpack:progress(unpack),thrust:progress(thrust)}
  ctx.restoredThrottle=controlReading.throttle
  result.restart=measureRestart(ctx,at,unpack,thrust,pilot)
  result.stageParity&&=+unpack.stage===result.take.after&&+thrust.stage===result.take.after
}



function compareClocks(C2,B,start,touch) {
  const result={contact:atSameTime(B.clock,touch),descent:null,after:null,compared:0,missing:0}
  for (const a of C2.clock) {
    if (a.at<start || a.at>touch.at+25 || a.rate!=='1' || a.incident!=='0') continue
    const band=atSameTime(B.clock,a)
    if (!band) { result.missing++; continue }
    const period=a.at<=touch.at?'descent':'after'
    result.compared++
    if (!result[period] || Math.abs(band.estimated)>Math.abs(result[period].estimated))
      result[period]={...band,relativeToTouch:a.at-touch.at}
  }
  return result
}

// Rendered duplicates do not extend the ten-second ground proof. Require
// the identical full measurements at CRAFT (6 decimals) and M (3 decimals).
// A repeated timestamp with any change or a missing witness remains a failure.
export function distinctGround(rows,craft){
  const unique=[]
  for(const [i,x] of rows.entries()){
    const last=rows[i-1]
    if(!last||x.ut!==last.ut){unique.push(x);continue}
    const left=craft?.findLast(r=>r.at<=last.at)
    const right=craft?.findLast(r=>r.at<=x.at)
    need(x.body&&x.body===last.body&&left?.body&&left.body===right?.body&&left!==right&&
      left.ut===right.ut&&close(right.ut,x.ut,.000501)&&right.at>=last.at&&x.at>last.at&&
      x.at-unique.at(-1).at<=.6,'conflicting or unsupported duplicate ground UT')
  }
  return unique
}
export function landing(ctx){
  const {src,ids,result}=ctx,{C2,B}=src,at=result.resume.at
  const u=B.metrics.filter(x=>x.at>at&&control(x,'B',ids.B))
  const v=C2.metrics.filter(x=>x.at>at&&control(x,'C2',ids.C))
  const burn=v.find(x=>x.state==='FLYING'&&+x.agl>0&&+x.v< -2&&+x.thrust>0)
  const land=v.find(x=>x.state==='LANDED'),air=v.findLast(x=>x.ut<land?.ut)
  const above=u.find(x=>x.state==='ORBITING'&&+x.pe>70000&&+x.ap>=+x.pe&&Math.abs(x.ut-land?.ut)<.5)
  need(burn&&land&&air&&burn.ut<land.ut&&air.state==='FLYING'&&land.ut-air.ut<.5&&
    +air.vel<3&&+air.thrust>0&&air.leg==='1.0,1.0,1.0,1.0'&&+air.pitch>85,'no controlled powered landing')
  const request=C2.single('BRAKE'),touch=C2.single('TOUCH'),contact=C2.single('CONTACT')
  need(v.every(x=>x.chute==='')&&['FLYING','LANDED'].includes(touch.land)&&contact.value===touch.ut&&contact.n==='12'&&
    Math.abs(+contact.vert)<3&&+contact.lat<1&&touch.at<=land.at&&land.ut>=+touch.ut&&request.at>at&&request.at<=burn.at&&
    +request.h>0&&+request.speed<0&&close(+touch.ut,land.ut,.5)&&+touch.v<3&&+burn.t>0,'parachute or missing thrust after brake')
  const render=v.filter(x=>x.ut>=land.ut+2&&x.ut<=land.ut+10)
  const rest=distinctGround(render,C2.craft)
  need(rest.length>10&&rest[0].ut<land.ut+2.6&&rest.at(-1).ut>land.ut+9.4&&
    rest.every((x,i)=>x.state==='LANDED'&&+x.pitch>85&&+x.vel<.1&&+x.thrust===0&&(!i||(x.ut>rest[i-1].ut&&x.ut-rest[i-1].ut<=.6))),'insufficient stable ground interval')
  const orbit=u.at(-1),ground=v.at(-1)
  need(above&&orbit.state==='ORBITING'&&+orbit.pe>70000&&+orbit.ap>=+orbit.pe&&+orbit.thrust===0,'unsafe orbit or no simultaneous orbit')
  need(ground.state==='LANDED'&&ground.ut-land.ut>=10&&+ground.thrust===0,'booster did not remain on ground')
  ordered([B.single('INSERT').at,B.single('ORBIT CUT').at,ctx.net.C.cut,at,land.at],'orbit must precede outage')
  const pre=B.metrics.findLast(x=>x.at<ctx.net.C.cut&&control(x,'B',ids.B))
  for(const k of ['LF','Ox'])need(+ground[k]>0&&+ground[k]<result.take[k]&&close(orbit[k],pre[k]),'fuel tracking '+k)
  result.flight={groundUTs:rest.length,repeatedGround:render.length-rest.length,brakeAgl:+burn.agl,contactUT:+touch.ut,contactSpeed:+touch.v,landingUT:land.ut,lastAirSpeed:+air.vel,
    landedSeconds:ground.ut-land.ut,pe:+orbit.pe,ap:+orbit.ap,atTouchdownPe:+above.pe,LF:[+orbit.LF,+ground.LF]}
  result.clockComparison=compareClocks(C2,B,C2.single('PILOT').at,{at:touch.at,ut:+touch.ut})
  result.stageParity&&=v.every(x=>+x.st===result.take.before)
}


// Coordinates are surface latitude/longitude in degrees. Reject the old
// three-decimal format. Only the frozen instant is interpolated, never beyond
// the old pilot's observations.
function point(r){
  need(/^-?\d+\.\d{8},-?\d+\.\d{8}$/.test(r.pos),'missing precise coordinate')
  const [lat,lon]=r.pos.split(',').map(Number)
  need(Math.abs(lat)<=90&&Math.abs(lon)<=360,'invalid coordinate')
  return [lat*Math.PI/180,lon*Math.PI/180]
}
function distance([a,b],[c,d]){
  const h=Math.sin((a-c)/2)**2+Math.cos(a)*Math.cos(c)*Math.sin((b-d)/2)**2
  return 1200000*Math.asin(Math.sqrt(Math.min(1,h)))
}
export function checkpoint({source:{lo,hi,quiet,pose},host:{f,pose:state}}){
  const time=+f.ut,span=hi.ut-lo.ut
  need(0<=span&&span<.55&&lo.ut<=time&&time<=hi.ut&&quiet.length>0,'missing source bracket')
  const a=point(lo),b=point(hi),k=span?(time-lo.ut)/span:0
  const lerp=(x,y)=>+x+k*(y-x)
  const ref=[lerp(a[0],b[0]),a[1]+k*Math.atan2(Math.sin(b[1]-a[1]),Math.cos(b[1]-a[1]))]
  for(const r of [lo,hi])need(+r.v<0&&+r.speed>0&&+r.thrust>1&&+r.t>0&&+r.agl>0,'missing source burn')
  const error=(key,expected)=>Math.abs(lerp(lo[key],hi[key])-expected)
  const altitude=error('h',state.alt),radar=error('agl',state.agl),speed=error('speed',pose.speed)
  need(altitude<.5&&radar<.5&&speed<.5,'frozen pose outside source bracket')
  const anchor=point(quiet[0])
  const horizontal=distance(ref,anchor)
  need(horizontal<5&&quiet.every(x=>Math.abs(x.h-state.alt)<.5&&distance(point(x),anchor)<.5),'position changed on return')
  return {sourceSpan:span,altitude,radar,speed,horizontal}
}

export function restart(...args){
  const data=measureRestart(...args)
  need(!data.failures.length,data.failures.join(' / '))
  return data
}
// In the laboratory craft the probe consumes 0.05 EC/s. Its wheel may
// draw 0.03 and two inline stabilizers up to 0.45 each. The Swivel's
// alternator follows normalized engine output (6 EC/s at 215 kN).
// Capacity and battery identity come from the paused vessel, never an
// inferred ordering of live resources. A duplicate render cannot consume EC.
function powerStep(previous,current,dt,banks,force){
  need(dt>=0&&Number.isFinite(dt)&&force>=0&&force<=215.00001,'invalid power interval')
  const maxDrain=.05+.03+2*.45,generated=Math.min(215,force)*6/215
  const capacities=banks.map(x=>x.capacity)
  need(same(capacities,[15,1000])&&new Set(banks.map(x=>x.part)).size===2,'unrecognized battery layout')
  let charge=0,before=0,maxChange=0
  for(const b of banks){
    const key=b.part+'/ElectricCharge',p=previous.get(key),q=current.get(key)
    need(p>=0&&p<=b.capacity&&q>=0&&q<=b.capacity,'unknown battery or capacity exceeded')
    charge+=q;before+=p;maxChange=Math.max(maxChange,Math.abs(p-q))
  }
  // Generation may precede or follow consumption on the saturation tick.
  const lower=Math.min(1015,before+generated*dt)-maxDrain*dt
  const upper=Math.min(1015,before+(generated-.05)*dt)
  need(charge>=lower-2e-8&&charge<=upper+2e-8,'battery change inconsistent with elapsed UT and engine')
  for(const b of banks){
    const key=b.part+'/ElectricCharge',delta=current.get(key)-previous.get(key)
    need(Math.abs(delta-(charge-before)*b.capacity/1015)<=2e-8,'battery changed disproportionately')
  }
  return {charge,before,dt,generated:generated*dt,maxChange}
}
function measureRestart(ctx,at,unpack,thrust,pilot){
  const {host,src:{C2},sets,ids,stock,source,banks}=ctx,ut=+host.ut
  const initial=source.quiet[0],ref=point(initial)
  const interval=C2.craft.filter(x=>x.at>at&&x.at<=thrust.at&&x.ut>=ut)
  const k=interval.indexOf(unpack)
  const packed=interval.slice(0,k),edge=interval.slice(k,-1),last=packed.at(-1)
  const failures=[]
  need(k>=1&&interval.at(-1)===thrust&&pilot.ign==='True'&&+thrust.thrust>1&&
    pilot.ut>=ut&&pilot.ut-ut<=1.5&&Math.abs(unpack.ut-pilot.ut)<.001&&
    unpack.ut-ut<=1.5&&thrust.ut-ut<=1.5&&+unpack.v<0&&+unpack.t>0&&Math.abs(unpack.h-host.pose.alt)<5,
    'missing ignition, late or unpowered first live sample')
  need(interval[0].ut-ut<=.65&&interval.every((x,i)=>x.n==='12'&&owner(x,'C',ids.C)&&
    x.packed===(i<k?'True':'False')&&(!i||x.ut>=interval[i-1].ut&&x.at-interval[i-1].at<.65)),
    'handoff coverage or authority')
  // No physical state may change on an identical timestamp. During
  // release the recorded control input itself is restored once at rest.
  let repeated=0,restored=false
  for(let i=1;i<interval.length;i++){
    const a=interval[i-1],b=interval[i]
    if(a.ut!==b.ut)continue
    repeated++
    for(const field of ['id','n','own','upd','spec','loaded','stage','h','pos','v','speed','agl','thrust','LF','Ox','ec','tanks'])
      need(a[field]===b[field],'state changed at identical UT: '+field)
    if(a.t!==b.t){
      need(!restored&&b.ut===ut&&a.packed==='True'&&b.packed==='True'&&+b.thrust===0&&
        close(b.t,ctx.restoredThrottle,.000051)&&close(ctx.restoredThrottle,host.pose.throttle,.000001),
        'unexplained input change at identical UT')
      restored=true
    }
  }
  let horizontal=0,speedError=0,altitude=0,battery=0,prior=stock,priorUT=ut
  for(const x of [...packed,...edge]){
    horizontal=Math.max(horizontal,distance(ref,point(x)))
    altitude=Math.max(altitude,Math.abs(x.h-host.pose.alt))
    if(+x.speed===0)need(x.packed==='True'&&x.ut-ut<=.04+1e-6,'missing packed velocity')
    else speedError=Math.max(speedError,Math.abs(x.speed-source.pose.speed))
    need(+x.thrust===0,'unexpected early thrust')
    const inventoryNow=inventory(x,sets.C)
    sameStock(stock,inventoryNow,false,'before physics')
    powerStep(prior,inventoryNow,x.ut-priorUT,banks,0)
    for(const [key,amount] of stock)if(key.endsWith('/ElectricCharge'))
      battery=Math.max(battery,Math.abs(inventoryNow.get(key)-amount))
    prior=inventoryNow;priorUT=x.ut
  }
  // The unpack notification itself may be emitted several times before
  // the next physics tick. It must describe the same motionless checkpoint.
  // No advancing step with zero thrust counts as a successful handoff.
  if(edge.some(x=>x.ut!==unpack.ut||distance(point(x),point(last))>.002||
      ['v','speed','h'].some(key=>!close(x[key],last[key],.002))))
    failures.push('motion or UT advanced without thrust')
  const step=thrust.ut-priorUT
  if(!close(step,.02,2e-6))failures.push('missing thrust on first physical step')
  horizontal=Math.max(horizontal,distance(ref,point(thrust)))
  need(packed.some(x=>+x.speed>0)&&horizontal<5&&speedError<.5&&altitude<.5,'packed state drift')
  const previous=edge.at(-1)??last
  // A fixed-step probe records forces and the rigid body immediately.
  // KSP refreshes the displayed altitude and speed after that callback.
  // Require proof of this exact phase relationship for the entire series.
  // A partial UPSYNC cannot fall back to an apparently good display sample.
  const physics=C2.rows.some(r=>r.kind==='UPSYNC')
    ? unpackMotion(C2,previous,thrust,host.incident) : null
  const displayResidual=Math.abs(thrust.h-previous.h-thrust.v*step)
  const motionError=physics ? physics.motionError : displayResidual
  if(!(motionError<.002&&+thrust.v<0&&+thrust.t>0))failures.push('altitude inconsistent with powered step')
  const burning=inventory(thrust,sets.C)
  const generation=powerStep(prior,burning,step,banks,+thrust.thrust)
  need(plausibleBurn({...initial,ut:priorUT},thrust)&&+thrust.LF<+initial.LF&&+thrust.Ox<+initial.Ox&&
    initial.LF-thrust.LF<=8*step+2e-8,'missing or implausible propellant burn at first thrust')
  for(const [key,amount] of stock)if(!key.endsWith('/ElectricCharge')){
    need(burning.get(key)<=amount+2e-8,'propellant created at unpack')
    if(key.endsWith('/LiquidFuel')){
      const other=key.replace('/LiquidFuel','/Oxidizer')
      need(close(stock.get(other)-burning.get(other),(amount-burning.get(key))*11/9,2e-8),'incorrect per-tank burn ratio')
    }
  }
  return {samples:packed.length,horizontal,altitude,speedError,pilotUT:+pilot.ut,unpack:unpack.ut,
    firstThrust:thrust.ut,unpowered:thrust.ut-unpack.ut,battery,failures,
    transitionSamples:edge.length,repeated,restored,firstStep:step,motionError,generation,
    ...(physics ? {physics,displayResidual} : {})}
}
export function finish(ctx,data){
  const {src,ids,sets,result,host}=ctx
  need(same(host.departures.map(x=>x.session),[src.C2.session,src.B.session])&&host.departures.every(x=>x.i>host.end),'missing voluntary exit or wrong session')
  const end=host.states.at(-1)
  need(end.n==='0'&&end.rate==='0'&&end.i>host.departures.at(-1).i&&+end.ut>result.flight.landingUT,'empty universe did not stop')
  need((data.host.match(/\[NSP.Fleet\] observed kind=Decouple group=\d+ revision=\d+ parts=17->5\+12/g)??[]).length===1,'missing independent decoupling witness')
  for(const r of ['C','B'])need(data.host.includes(name(r)+' sent Connection end message, reason: Disconnected'),'missing departure '+r)
  const [fmt,stopped,rev]=data.clock().trim().split('|')
  need(fmt==='NSP1'&&close(stopped,end.ut,1e-6)&&rev===end.r,'clock file persistence')
  const saved=data.saved()
  const related=Object.entries(saved).filter(([,v])=>/^name = NSP Tandem/m.test(v)||[...v.matchAll(/^\s*uid = (\d+)/gm)].some(m=>sets.stack.includes(m[1])))
  need(same(related.map(([id])=>id),[ids.B,ids.C]),'missing or duplicate vessel on disk')
  result.saved={}
  for(const role of pilots){
    const id=ids[role],pilot=role==='C'?'C2':'B'
    const last=src[pilot].craft.findLast(x=>owner(x,pilot,id)&&x.at>result.resume.at)
    need(last&&+last.n===count[role]&&last.ut>result.flight.landingUT,role+' missing final crew state')
    const snap=checkSnapshot(saved[id],id,sets[role],role,inventory(last,sets[role]))
    need(Number.isInteger(snap.stage)&&snap.lastUT>result.flight.landingUT,'invalid saved stage or time')
    const byTank=diskCharge(saved[id],inventory(last,sets[role]))
    const receipt=host.receipts.length?exitCharge(host,src[pilot].session,id,last,byTank):null
    result.saved[pilot]={...snap,byTank,lastObservedUt:last.ut,chargeDifference:snap.charge-snap.lastObservedCharge,receipt}
    if(snap.stage!==+last.stage)result.stageParity=false
  }
  const disk=diskStage(saved[ids.C],ids.C,sets.C)
  result.stages.disk={...disk,layout:undefined}
  if(data.paused){
    const prior=diskStage(data.paused,ids.C,sets.C)
    result.stages.paused={...prior,layout:undefined}
    result.stages.sameLayout=JSON.stringify(prior.layout)===JSON.stringify(disk.layout)
    result.stageParity&&=result.stages.sameLayout&&prior.index===disk.index
  }
  need(data.paused,'missing paused booster snapshot')
  result.complete=true
  result.observedChargeParity=Object.values(result.saved).every(x=>close(x.charge,x.lastObservedCharge,2e-8)&&x.byTank.every(t=>close(t.saved,t.observed,2e-8)))
  result.chargeParity=Object.values(result.saved).every(x=>x.receipt?.parity===true)
  result.handoffParity=handoffParity(result.stages)
  // Existing helpers call the recovering seat A. Pass original C2 bytes
  // with an explicit same-pilot mode. Never modify the logs or fake a name.
  const {C2,B,C}=src
  const logs={A:C2.log,B:B.log,C:C.log}
  result.spent=auditSpent({A:C2.text,B:B.text,C:C.text,logs,returning:true,requireDisabled:true})
  result.orbitIssues=orbitFailures(logs).map(x=>({...x,role:x.role==='A'?'C2':x.role}))
  result.approved=result.orbitIssues.length===0&&result.spent.ok&&result.spent.diagnostic==='applied'&&result.handoffParity&&result.stageParity&&result.chargeParity&&result.stages.valid&&result.stages.launched&&
    result.stages.boosterStages.length===0&&!!result.stages.firstLoaded
  result.exitUT=+end.ut
}


// The last render is not the exit sample. Tie the authoritative receipt
// to its own freeze and departure on the server, then compare per battery.
// An equal total cannot hide amount swaps or capacity changes.
export function exitCharge(host,session,id,last,byTank){
  const {receipts,exitFreezes,departures}=host
  need([receipts,exitFreezes,departures].every(rows=>rows.length===2),'incomplete or duplicate voluntary exits')
  const j=departures.findIndex(x=>x.session===session)
  need(j>=0&&new Set(departures.map(x=>x.session)).size===2,'wrong departing session')
  const d=departures[j],r=receipts[j],f=exitFreezes[j]
  const match=r.line.match(/\[NSP.Clock\] fuel exit vessel=([0-9a-f]{32}) session=(\d+) seq=(\d+) ut=(\S+) batteries=(\S+)\s*$/)
  need(match&&r.vessel===id&&r.session===session&&r.seq===f.seq&&positive(r.seq)&&
    f.tanks===(last.n==='12'?'6':'4')&&close(f.LF,last.LF,2e-8)&&close(f.ut,r.ut,5.1e-7)&&
    +r.ut>=last.ut-5.1e-7&&+r.ut<=+host.states.at(-1).ut+.25,'wrong final session, fuel, sequence, or UT')
  ordered([j?departures[j-1].i:host.end,f.i,r.i,d.i],'wrong exit receipt order')
  const accepted=r.batteries.split(',').map(x=>{
    const [part,amount,capacity,...extra]=x.split('/')
    need(positive(part)&&+part<=4294967295&&!extra.length&&[amount,capacity].every(x=>
      /^\d+(?:\.\d+)?(?:[eE][+-]?\d+)?$/.test(x)&&Number.isFinite(+x))&&
      +capacity>0&&+amount>=0&&+amount<=+capacity,'invalid battery receipt')
    return {part,amount:+amount,capacity:+capacity}
  })
  need(byTank.length===2&&same(accepted.map(x=>x.part),byTank.map(x=>x.part))&&
    +accepted[0].part<+accepted[1].part,'battery receipt IDs')
  for(const b of byTank){
    const a=accepted.find(x=>x.part===b.part)
    need(b.capacity===a.capacity&&b.saved>=0&&b.saved<=b.capacity&&b.observed>=0&&b.observed<=b.capacity,'battery receipt capacity mismatch')
    b.accepted=a.amount
    b.savedMinusAccepted=b.saved-b.accepted
    b.acceptedMinusObserved=b.accepted-b.observed
    if(close(r.ut,last.ut,5.1e-7))need(close(b.accepted,b.observed,2e-8),'changed battery at identical exit UT')
  }
  const charge=accepted.reduce((n,x)=>n+x.amount,0)
  const difference=byTank.reduce((n,x)=>n+x.savedMinusAccepted,0)
  return {session,seq:r.seq,ut:+r.ut,elapsedSinceLast:+r.ut-last.ut,charge,difference,
    parity:Math.abs(difference)<=2e-8&&byTank.every(x=>Math.abs(x.savedMinusAccepted)<=2e-8)}
}

export function diskCharge(text,stock){
  const battery=[]
  for(const part of text.split(/^PART\s*\r?\n\{/m).slice(1)){
    const id=part.match(/^\s*uid = (\d+)/m)?.[1]
    for(const item of part.matchAll(/\bname = ElectricCharge\s+amount = ([^\s]+)(?:\s+maxAmount = ([^\s]+))?/g)){
      battery.push({part:id,saved:+item[1],capacity:+item[2],observed:stock.get(id+'/ElectricCharge')})
    }
  }
  need(battery.length===2&&new Set(battery.map(x=>x.part)).size===2&&
    battery.every(x=>Number.isFinite(x.observed)&&Number.isFinite(x.saved)),'missing disk battery')
  return battery
}

export function verify(data,through='final'){
  const phase=phases.indexOf(through)
  const ctx=assemble(data,phase)
  if(phase>=2)interruption(ctx,data.host,phase)
  if(phase>=4){
    const {B,C,C2}=ctx.src
    stageProof({...ctx,src:{B,C,A:{...C2,role:'C2'}}})
    measureRecovery(ctx)
  }
  if(phase>=5){
    need(data.paused,'missing paused battery identity')
    ctx.banks=diskCharge(data.paused,ctx.stock)
    release(ctx)
  }
  if(phase>=6)landing(ctx)
  if(phase===7)finish(ctx,data)
  return certify(ctx.result)
}
export function certify(result){
  const failures=[...(result.restart?.failures??[])]
  if(result.saved&&Object.values(result.saved).some(x=>!x.receipt))failures.push('missing voluntary exit battery receipt')
  if(result.timeJumps?.length)failures.push('Adjusted time from in flight or unidentified scene: '+result.timeJumps.map(x=>x.role+' '+x.seconds).join(', '))
  if(result.delivery&&!result.delivery.ok)failures.push('ambiguous or repeated fuel delivery C2')
  if(result.coastCoverage&&!result.coastCoverage.ok)
    failures.push('C telemetry gap before BRAKE, '+result.coastCoverage.maxGap.toFixed(4)+' s')
  if(failures.length){
    result.approved=false
    result.complete=false
    throw Object.assign(Error(failures.join(' / ')),{observations:result})
  }
  return result
}
if(process.argv[1]&&pathToFileURL(process.argv[1]).href===import.meta.url){
  try{
    const [key,path,tag,step,...more]=process.argv.slice(2)
    need(key==='--round'&&path&&(!tag||(tag==='--through'&&phases.includes(step)))&&!more.length,'node check-return.mjs --round NETWORK [--through '+phases.join('|')+']')
    const result=verify(readRound(path),step)
    console.log(JSON.stringify(result,null,2))
    if(!result.complete)console.log('PARTIAL ONLY: final acceptance pending')
    else if(!result.approved){console.error('FLIGHT OBSERVED: orbital data, staging, spent decoupler, instrumentation or charge unresolved');process.exitCode=2}
  }catch(e){if(e.observations)console.log(JSON.stringify(e.observations,null,2));console.error('INCOMPLETE OR FAILED: '+e.message);process.exitCode=1}
}
