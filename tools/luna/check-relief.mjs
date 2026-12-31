// Offline only. QPC seconds align processes on one PC. Sessions are decimal strings,
// never rounded JS numbers. Host line order is independent of client QPC.
import {readdirSync,existsSync} from 'node:fs'
import {join,basename} from 'node:path'
import {roundFiles} from './round-files.mjs'
import {pathToFileURL} from 'node:url'
export const phases=['launch','split','cut','arm','resume','flight','final']
const pilots=['B','C'], name=r=>'NSP_KSP'+(r==='A'?'113':r), count={A:12,B:5,C:12}, tanks={B:4,C:6}
const route={A:8800,B:18801,C:18802}, root={A:'KSP-113',B:'KSP-B',C:'KSP-C'}
import {uid,positive,same,close,fields,need,one,ordered,readText,jsonLines,sameStock,trace,inventory,layouts,localFreeze,checkSnapshot} from './flight-evidence.mjs'
export {trace,inventory,layouts,localFreeze,checkSnapshot}

import {stageRows,transitions} from './stages.mjs'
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

    need(key===role&&/^[A-Fa-f0-9]{64}$/.test(m.ClientSHA256)&&/^[A-Fa-f0-9]{64}$/.test(m.ProbeSHA256),'duplicate role or invalid build metadata')
    for(const prop of ['ClientSHA256','ProbeSHA256']){
      if(!data[prop])data[prop]=m[prop].toUpperCase()
      need(data[prop]===m[prop].toUpperCase(),'inconsistent '+prop)
    }
    data.clients[key]={pid:m.Number,log:()=>readText(file.log),text:()=>readText(file.trace)}
  }
  for(const r of pilots)data.links[r]=jsonLines(readText(join(folder,r,'link.jsonl')))
  const dir=join(folder,'LMPServer','Universe','Vessels')
  if(existsSync(join(folder,'booster-paused.txt')))data.paused=readText(join(folder,'booster-paused.txt'))
  data.clock=()=>readText(join(folder,'LMPServer','Universe','NSP-Clock.txt'))
  data.saved=()=>Object.fromEntries(readdirSync(dir).filter(f=>f.endsWith('.txt')).map(f=>[basename(f,'.txt').replaceAll('-',''),readText(join(dir,f))]))
  return data
}
export function assemble(data,phase){
  need(phase>=0,'unknown phase')
  const expected=['A','B','C']
  need(same(Object.keys(data.clients),expected),'expected only one A, B and C')
  const src={},net={},sessions=new Set()
  for(const k of expected){
    const role=k[0],file=data.clients[k]
    need(file,'missing client record '+k)
    const log=file.log(),text=file.text(),r=trace(text,role),stages=stageRows(text)
    need(log.includes('[NSP] triple '+role+' via loopback '+route[role])&&log.includes('[LMP]: Connected to 127.0.0.1:'+route[role])&&log.includes('[LMP]: Handshake successful'),k+' missing loopback or handshake')
    need(!/Exploded!!|blast awesomeness|vessel [^\r\n]* crashed|crashed through terrain|NSP fuel matched=False/i.test(log),k+' explosion, crash or unmatched fuel')
    need(!sessions.has(r.session),'session reused '+k)
    sessions.add(r.session)
    src[k]={...r,log,pid:file.pid,stages,text}
  }
  for(const r of pilots)net[r]=bridge(data.links[r],r,phase)
  need(net.B.seeds.up!==net.C.seeds.up&&net.B.seeds.down!==net.C.seeds.down,'bridge seeds reused')
  const {A,B,C}=src
  const go=B.single('GO'),join=C.single('JOIN')
  need(uid(go.id)&&join.id===go.id,'different launch IDs')
  ordered([B.single('cmd launch').at,join.at,C.single('CLAIM armed').at,go.at],'launch or claim ordering')
  need(B.craft.some(r=>r.id===go.id&&r.n==='17'&&owner(r,'B',go.id)&&r.at<go.at)&&
    C.craft.some(r=>r.id===go.id&&r.n==='17'&&r.spec==='True'&&r.own===name('B')&&r.at<go.at),'shared stack')
  const stack=B.layout.find(x=>x.ships.length===1&&x.ships[0].id===go.id)?.ships[0]?.parts
  need(stack?.length===17&&new Set(stack).size===17&&stack.every(positive),'17 unique launch IDs')
  need(B.metrics.some(x=>x.short===go.id.slice(0,8)&&x.n==='17'&&x.crew==='2'&&+x.v>2&&+x.thrust>0&&x.at>go.at),'launch thrust or crew')
  for(const v of [A,B,C])need(v.clock.some(x=>x.at<go.at&&go.at-x.at<2&&x.n==='3'&&x.rate==='1'),v.role+' missing three-player clock')
  need(A.clock.filter(x=>x.at<=go.at).every(x=>x.scene==='SPACECENTER'&&x.focus==='-'),'A left KSC before launch')
  const result={phase:phases[phase],complete:false,client:data.ClientSHA256,probe:data.ProbeSHA256,stack:go.id,blocks:expected.flatMap(k=>src[k].blocked.map(b=>k+' '+b))}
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
  return {src,net,result,ids,sets,upper}
}





export function bridge(rows,role,phase){
  const all=k=>rows.filter(x=>x.event===k),event=k=>one(all(k),role+' '+k)
  const start=event('ready'),seconds=all('second'),c=role==='C'
  need(start===rows[0]&&!!start.disconnect===c&&!start.repeat&&start.loss===.01&&
    start.delayMs===40&&start.jitterMs===10&&seconds.some(x=>x.up.sent&&x.down.sent),role+' wrong profile or no traffic')
  need(seconds.every((s,i)=>close(s.start,start.start+i,1e-6)),role+' lost seconds')
  need(!all('outage-end').length&&!all('guest-rebound').length,'unexpected rejoin')
  const out={seeds:start.seeds}
  if(!c)need(!all('outage-start').length,'B must stay connected')
  if(c&&phase>=2){
    const mark=event('outage-start')
    out.cut=mark.start
    const after=seconds.filter(x=>x.start>=out.cut)
    need(out.cut>start.start&&after.length>=3&&after.every(x=>!x.up.sent&&!x.down.sent)&&
      after.some(r=>r.up.dropped>0)&&after.some(r=>r.down.dropped>0),'C outage incomplete')
  }
  if(phase===6){
    const end=event('final')
    need(end===rows.at(-1)&&end.start===start.start&&end.end>start.start,'bad bridge end')
    if(c)need(end.stoppedDuringCut===true&&end.outage.start===out.cut&&!end.outage.end&&
      end.disconnect.rebound===false&&end.outage.droppedUp>0&&end.outage.droppedDown>0,'C not cut through exit')
    for(const d of ['up','down']){
      const sum=k=>seconds.reduce((n,r)=>n+r[d][k],0)
      need(['received','sent','dropped'].every(k=>sum(k)===end[d][k])&&
        sum('received')===sum('dropped')+sum('sent'),role+' incomplete traffic accounting')
    }
    out.end=end.end
  }
  return out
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
  need(paused[0]?.r===incident&&paused[0]?.n==='3'&&paused.at(-1).n==='2'&&paused.at(-1).i>timeout.i&&
    paused.every(x=>x.rate==='0'&&x.ut===ut&&x.n===(x.i>timeout.i?'2':'3')),'host must freeze across departure')
  const hello=find(/Client (NSP_KSP\w+) .*handshake successful/)
  need(same(hello.map(x=>x.m[1]),['A','B','C'].map(name))&&hello.every(h=>h.i<f.i),'reconnection or duplicate session')
  for(const type of ['Control','Update']){
    function changes(role,id){
      return find(new RegExp(name(role)+' (acquired|released) lock '+type+' - '+id+' - '+name(role)))
    }
    const old=changes('C',ids.C),off=old.find(x=>x.i>f.i&&x.m[1]==='released')
    need(old.findLast(x=>x.i<f.i)?.m[1]==='acquired'&&off?.i>timeout.i&&off.i<end&&
      !old.some(x=>x.i>off.i&&x.m[1]==='acquired'),'C did not relinquish '+type)
    const upper=changes('B',ids.B)
    need(upper.findLast(x=>x.i<f.i)?.m[1]==='acquired'&&
      !upper.some(x=>x.i>f.i&&x.i<end&&x.m[1]==='released'),'B lost '+type+' during pause')
    if(phase>=3){
      const next=changes('A',ids.C)
      need(next.find(x=>x.m[1]==='acquired')?.i>off.i&&next.findLast(x=>x.i<end)?.m[1]==='acquired',
        'A did not take '+type+' from C')
    }
  }
  if(phase>=4){
    const r=one(resumed,'single global resume'),first=states.find(x=>x.i>r.i)
    need(r.ut===ut&&r.incident===incident&&first.ut===ut&&first.rate==='1'&&first.n==='2','bad global release')
  }
  return {ut,incident,f,pose,states,end,departures:find(/voluntary departure session=/)}
}

export function manifest(frame,host,C,id){
  const loss=one(frame.loss,'only C can be absent'),f=host.f
  need(frame.incident===host.incident&&frame.total==='1'&&frame.rate==='0'&&frame.clock===host.ut&&
    positive(frame.warning)&&loss.id===id&&loss.who==='C'&&loss.source===C.session&&loss.seq===f.seq&&
    loss.transfer===f.transfer&&loss.sample==='True'&&loss.landing==='True'&&loss.back==='False','wrong incident or sample')
  if(frame.fresh==='True') need(frame.value===host.ut&&+frame.scale===0&&frame.link==='False'&&frame.periodic.paused==='True','fresh pause advanced')
  if(loss.ready==='True')need(loss.received==='True','ready without receipt')
}

export function interruption(ctx,text,phase){
  const {src,net,ids,result}=ctx,{A,B,C}=src,id=ids.C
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
  const maxGap=coast.reduce((gap,x,i)=>Math.max(gap,x.at-(i?coast[i-1].at:pilotAt)),brake.at-coast.at(-1).at)
  need(maxGap<1,'C telemetry gap before BRAKE, '+maxGap.toFixed(4)+' s')
  result.coast={samples:coast.length,firstStage:+coast[0].stage,lastStage:+coast.at(-1).stage,
    seconds:coast.at(-1).ut-coast[0].ut,requestedAt:+brake.value,
    firstPositiveUT:C.craft.find(x=>x.at>=brake.at&&x.at<mark.at&&+x.thrust>1)?.ut}
  need(Number.isFinite(result.coast.firstPositiveUT),'first burn on C not observed')
  need(ut>+brake.value&&Math.abs(ut-host.f.ut)<1&&+mark.h>0&&+mark.LF>0&&+mark.Ox>0,'cut not near sample')
  const last=C.craft.findLast(x=>x.at<=mark.at)
  need(owner(last,'C',id)&&last.n==='12'&&+last.v<0&&+last.thrust>0&&mark.at-last.at<.55,'no live C at cut')
  need(A.clock.filter(x=>x.at<=A.hold[0]?.at).every(x=>x.scene==='SPACECENTER'&&x.focus==='-')&&
    A.hold[0]?.scene==='SPACECENTER','A must remain at KSC until pause')
  need(B.metrics.some(x=>x.at<=cut&&x.at>cut-1&&x.state==='ORBITING'&&+x.pe>70000&&control(x,'B',ids.B)),'B not in orbit at cut')
  need(!C.hold.length&&!C.event('QUEUED').length&&!C.event('ARMED').length,'C participated after cut')
  for(const s of [A,B]){
    need(s.hold[0]?.at>cut&&s.hold[0].at<cut+5&&s.hold.some(h=>h.n==='2'&&h.loss[0].received==='True'&&h.fresh==='True'),'missing pause or receipt '+s.role)
    for(const h of s.hold)manifest(h,host,C,id)
    need(s.hold.every((x,i)=>!i||BigInt(x.warning)>=BigInt(s.hold[i-1].warning)),'warning regression')
  }
  need(B.hold.every(x=>x.scene==='FLIGHT'&&x.focus===ids.B),'B changed focus')
  const local=localFreeze(C,net.C,'C',id)
  result.cut={ut,radar:+mark.agl,thrust:+mark.thrust,delay:cut-mark.at,sampleUT:+host.f.ut,serverUT:+host.ut,
    frozenAltitude:+host.pose.alt,serverPauseAfterCut:A.hold[0].at-cut,local}
  ctx.before=last
}


export function stageProof(ctx){
  const {src,ids,result}=ctx,{A,B,C}=src
  const rows=(s,id)=>s.stages.rows.filter(x=>x.id===id)
  const stack=rows(B,ids.B),old=rows(C,ids.C),rescued=rows(A,ids.C)
  const brief=x=>x?{at:x.at,stage:x.st,proto:x.proto,n:x.n,tag:x.tag,ign:x.ign,thrust:x.force,
    part:x.part,engineStage:x.part?+x.motor.split('/')[1]:null,decoupler:x.sep,
    invokedPart:x.invokedPart,packed:x.packed,paused:x.paused}:null
  const valid=[A,B,C].every(s=>s.stages.ok)
  const activated=stack.find(r=>r.tag==='event'&&r.n===17&&r.activated==='2')
  const launched=!!activated&&['ActivateNextStage-in','ModuleEngines.Activate','ActivateNextStage-out'].every(
    tag=>stack.some(r=>r.tag===tag&&r.frame===activated.frame))
  const hooks=Object.fromEntries([A,B,C].map(s=>[s.role,{ok:s.stages.ok,bound:s.stages.bound,
    missing:s.stages.missing,errors:s.stages.invalid}]))
  const invokes=r=>r.filter(x=>['event','ActivateNextStage-in','ModuleDecouplerBase.Decouple'].includes(x.tag)).map(brief)
  result.stages={valid,launched,hooks,changes:Object.fromEntries([A,B,C].map(s=>[s.role,transitions(s.stages.rows)])),
    activeLaunch:brief(stack.find(x=>x.n===17&&x.ign===true)),
    spectator:brief(rows(C,ids.B).find(x=>x.n===17&&x.st===2)),
    firstBooster:brief(old.find(x=>x.n===12)),lastBeforeCut:brief(old.findLast(x=>x.n===12&&x.at<(ctx.net.C.cut??Infinity))),
    previousIgnition:brief(old.find(x=>x.n===12&&x.ign===true)),boosterInPilotC:brief(old.find(x=>x.tag==='tick'&&x.n===12)),
    firstFocus:brief(rescued.find(x=>x.tag==='focus')),firstLoaded:brief(rescued.find(x=>x.n===12)),
    firstTick:brief(rescued.find(x=>x.tag==='tick'&&x.n===12)),firstFlight:brief(rescued.find(x=>x.n===12&&x.tag==='tick'&&x.packed==='False')),
    boosterStages:[...invokes(old),...invokes(rescued)],splitTrigger:brief(stack.find(x=>x.tag.endsWith('.Decouple'))),
    engineCalls:[...old,...rescued].filter(x=>x.tag==='ModuleEngines.Activate').map(brief)}
}


const stable=f=>f.fresh==='True'&&f.n==='2'&&f.loss[0].received==='True'
const ownedA=(x,id)=>stable(x)&&x.focus===id&&x.scene==='FLIGHT'&&
    ['claimed','ready','reconciled'].every(k=>x.loss[0][k]==='True')
export function recovery(ctx){
  const {src,sets,ids,host,result}=ctx,{A,B,C}=src,id=ids.C,{ut,f,pose}=host
  const take=A.single('QUEUED take'),arm=A.single('ARMED')
  const command=(prefix,when)=>A.event('cmd '+prefix).findLast(x=>x.at<=when)
  need(take.id===id&&take.incident===host.incident&&take.transfer===f.transfer&&
    command('take',take.at)?.body==='cmd take '+[f.transfer,id,host.incident,take.warning].join(' '),'bad takeover request')
  const before=A.hold.findLast(x=>x.at<=take.at&&stable(x)&&x.warning===take.warning&&x.scene==='SPACECENTER')
  need(before&&before.loss[0].ready==='False'&&take.at-before.at<2,'take not confirmed from KSC')
  const ready=A.hold.findLast(x=>x.at<=arm.at&&ownedA(x,id)&&x.warning===arm.warning)
  need(ready&&arm.at-ready.at<2&&arm.value===ut&&arm.id===id&&arm.incident===host.incident&&arm.transfer===f.transfer&&
    arm.own===name('A')&&arm.upd===name('A')&&arm.landing==='True'&&arm.n==='12'&&
    command('arm',arm.at)?.body==='cmd arm '+id,'arm without readiness')
  ordered([ctx.net.C.cut,take.at,ready.at,arm.at],'take/arm chronology')
  layouts(A,ids,sets,true)
  const logs=A.log.split(/\r?\n/)
  const matched=logs.filter(s=>s.includes('NSP fuel matched=')).map(fields).filter(x=>x.transfer===f.transfer)
  need(matched.some(x=>x.acquired==='True')&&matched.every(x=>x.matched==='True'&&x.ut===f.ut&&
    x.seq===f.seq&&x.tanks===f.tanks&&x.vessel===id&&close(x.LF,f.LF,2e-9)&&+x.EC>0&&x.EC===matched[0].EC),
    'no stock matched on A')
  const poses=logs.filter(s=>s.includes('NSP landing pose ')).map(fields).filter(x=>x.id===id)
  need(poses.length&&poses.every(x=>x.seq===f.seq&&x.sample===f.ut&&x.ut===ut&&x.alt===pose.alt&&x.agl===pose.agl&&
    +x.speed>0&&close(x.throttle,pose.throttle,1e-5)),'landing checkpoint not installed')
  const quiet=A.craft.filter(x=>x.at>=ready.at&&x.at<Math.min(A.event('QUEUED resume')[0]?.at??Infinity,B.event('QUEUED resume')[0]?.at??Infinity))
  need(quiet.length&&quiet.every(x=>x.value===ut&&owner(x,'A',id)&&x.n==='12'&&close(x.LF,f.LF,2e-9)&&
    close(x.Ox,pose.ox,2e-9)&&close(x.ec,matched[0].EC,2e-9)&&+x.thrust===0&&x.packed==='True'),'paused A ownership or stock')
  const initial=quiet[0],stock=inventory(initial,sets.C)
  for(const v of quiet)sameStock(stock,inventory(v,sets.C),true,'paused A')
  const bound=C.craft.filter(x=>owner(x,'C',id)&&x.n==='12')
  const lo=bound.findLast(x=>x.ut<=+f.ut),hi=bound.find(x=>x.ut>=+f.ut)
  need(lo&&hi&&hi.ut-lo.ut<.55,'missing source bracket')
  const prior=inventory(lo,sets.C),later=inventory(hi,sets.C)
  for(const [k,v] of stock)need(v>=Math.min(prior.get(k),later.get(k))-2e-8&&
    v<=Math.max(prior.get(k),later.get(k))+2e-8,'outside C bracket: '+k)
  result.take={before:+ctx.before.stage,after:+initial.stage,armedUT:+arm.value,
    samples:quiet.length,LF:+initial.LF,Ox:+initial.Ox,EC:+initial.ec,radar:+pose.agl,throttle:+pose.throttle}
  result.stageParity=ctx.before.stage===initial.stage
}

// Host and guest format a float independently to six places. Compare their
// reported decimal units, avoiding binary subtraction at the one-unit limit.
export function sameLever(a,b){
  const micro=s=>/^(?:0\.\d{6}|1\.000000)$/.test(s)?Number(s.replace('.','')):NaN
  return Math.abs(micro(a)-micro(b))<=1
}
export function release(ctx){
  const {src,ids,result,host}=ctx,{A,B}=src,id=ids.C
  const command=one([...A.event('QUEUED resume'),...B.event('QUEUED resume')],'single accepted resume')
  const {warning,incident,role,at}=command
  need(['A','B'].includes(role)&&incident===host.incident&&positive(warning)&&command.both==='True'&&+command.frames>=2&&
    src[role].event('cmd resume').findLast(x=>x.at<=at)?.body==='cmd resume '+incident+' '+warning,'stale resume')
  const arm=A.single('ARMED')
  need(arm.at<at&&arm.warning===warning,'unarmed or stale A')
  for(const s of [A,B]){
    const tail=s.hold.filter(x=>x.at<=at&&x.warning===warning&&stable(x)&&x.loss[0].ready==='True')
    const last=tail.at(-1),proof=s.event('RELIEF PROOF').findLast(x=>x.at<=at)
    need(last&&+last.readyFrames>=2&&at-last.at<1&&new Set(tail.map(x=>x.serial)).size>=2&&
      proof?.active==='True'&&proof.incident===incident&&proof.warning===warning&&proof.role===s.role,'missing witness '+s.role)
    if(s===A)need(ownedA(last,id)&&proof.at>=arm.at,'A lost authority')
    else need(last.focus===ids.B&&s.craft.some(x=>x.at<=at&&at-x.at<1&&x.n==='5'&&owner(x,'B',ids.B)),'B lost upper')
    const normal=s.clock.find(x=>x.at>at&&x.kind==='CLOCK'&&x.rate==='1'&&x.n==='2'&&x.ut>+host.ut)
    need(normal&&normal.at-at<3&&!s.clock.some(x=>x.at>normal.at&&x.kind==='HOLD'),'no stable resume '+s.role)
    const stableRows=s.clock.filter(x=>x.at>=(s===A?arm.at:s.hold[0].at)&&x.at<at)
    need(stableRows.length&&stableRows.every((x,i)=>x.kind==='HOLD'&&x.value===host.ut&&
      +x.scale===0&&x.periodic.paused==='True'&&(!i||x.at-stableRows[i-1].at<1)),'pause movement or gap '+s.role)
  }
  const pilot=A.single('PILOT')
  need(pilot.at>at&&pilot.value===id.slice(0,8)&&pilot.own===name('A')&&pilot.upd===name('A')&&pilot.n==='12','A not flying')
  const flight=A.craft.filter(x=>x.at>at&&x.ut>=+host.ut&&owner(x,'A',id))
  const unpack=flight.find(x=>x.packed==='False'),thrust=flight.find(x=>+x.thrust>1)
  need(unpack&&thrust&&thrust.at>=unpack.at&&thrust.at-at<5,'no restored thrust after unpack')
  const controlLog=A.log.split(/\r?\n/).filter(s=>s.includes('NSP landing control ')).map(fields)
  const controlReading=one(controlLog.filter(x=>x.id===id),'one restored throttle command')
  need(sameLever(controlReading.throttle,host.pose.throttle),'no throttle restoration')
  const phaseEnd=one(A.log.split(/\r?\n/).filter(s=>s.includes('NSP landing phase finished')).map(fields),'one phase release')
  need(phaseEnd.packed==='False'&&+phaseEnd.dt>0&&+phaseEnd.dt<=2&&Math.abs(phaseEnd.alt-host.pose.alt)<.5,
    'no successful packed phase release')
  const progress=x=>({afterResumeUT:x.ut-host.ut,heightLost:host.pose.alt-x.h,LFSpent:host.f.LF-x.LF,OxSpent:host.pose.ox-x.Ox,
    stage:+x.stage,throttle:+x.t,thrust:+x.thrust})
  result.resume={by:role,at,delay:at-A.hold[0].at,throttle:[host.pose.throttle,controlReading.throttle],
    phaseEnd:{dt:+phaseEnd.dt,heightLost:host.pose.alt-phaseEnd.alt},unpack:progress(unpack),thrust:progress(thrust)}
  result.stageParity&&=+unpack.stage===result.take.after&&+thrust.stage===result.take.after
}



// The probe timestamps every process with the same monotonic clock on
// this machine. Bound the offset with the preceding and following ticks.
// A missing bracket is unknown, never zero. Do not compare PCs this way.
export function atSameTime(peer, here) {
  if (!Number.isFinite(here?.at) || !Number.isFinite(here?.ut)) return null
  const i=peer.findIndex(r=>r.at>here.at)
  if (i<1) return null
  const x=peer[i-1], y=peer[i], span=y.at-x.at
  if (!(span>0 && span<=.5 && x.at<=here.at && y.ut>=x.ut) ||
      ![x,y].every(r=>r.rate==='1' && r.incident==='0' && Number.isFinite(r.ut)) ||
      x.session!==y.session || x.n!==y.n) return null
  const lower=x.ut-here.ut, upper=y.ut-here.ut
  return {lower,upper,estimated:lower+(upper-lower)*(here.at-x.at)/span,span}
}

function compareClocks(A,B,start,touch) {
  const result={contact:atSameTime(B.clock,touch),descent:null,after:null,compared:0,missing:0}
  for (const a of A.clock) {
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

export function landing(ctx){
  const {src,ids,result}=ctx,{A,B}=src,at=result.resume.at
  const u=B.metrics.filter(x=>x.at>at&&control(x,'B',ids.B))
  const v=A.metrics.filter(x=>x.at>at&&control(x,'A',ids.C))
  const burn=v.find(x=>x.state==='FLYING'&&+x.agl>0&&+x.v< -2&&+x.thrust>0)
  const land=v.find(x=>x.state==='LANDED'),air=v.findLast(x=>x.ut<land?.ut)
  const above=u.find(x=>x.state==='ORBITING'&&+x.pe>70000&&+x.ap>=+x.pe&&Math.abs(x.ut-land?.ut)<.5)
  need(burn&&land&&air&&burn.ut<land.ut&&air.state==='FLYING'&&land.ut-air.ut<.5&&
    +air.vel<3&&+air.thrust>0&&air.leg==='1.0,1.0,1.0,1.0'&&+air.pitch>85,'no controlled powered landing')
  const request=A.single('BRAKE'),touch=A.single('TOUCH'),contact=A.single('CONTACT')
  need(v.every(x=>x.chute==='')&&['FLYING','LANDED'].includes(touch.land)&&contact.value===touch.ut&&contact.n==='12'&&
    Math.abs(+contact.vert)<3&&+contact.lat<1&&touch.at<=land.at&&land.ut>=+touch.ut&&request.at>at&&request.at<=burn.at&&
    +request.h>0&&+request.speed<0&&close(+touch.ut,land.ut,.5)&&+touch.v<3&&+burn.t>0,'parachute or missing thrust after brake')
  const rest=v.filter(x=>x.ut>=land.ut+2&&x.ut<=land.ut+10)
  need(rest.length>10&&rest[0].ut<land.ut+2.6&&rest.at(-1).ut>land.ut+9.4&&
    rest.every((x,i)=>x.state==='LANDED'&&+x.pitch>85&&+x.vel<.1&&+x.thrust===0&&(!i||(x.ut>rest[i-1].ut&&x.ut-rest[i-1].ut<=.6))),'insufficient stable ground interval')
  const orbit=u.at(-1),ground=v.at(-1)
  need(above&&orbit.state==='ORBITING'&&+orbit.pe>70000&&+orbit.ap>=+orbit.pe&&+orbit.thrust===0,'unsafe orbit or no simultaneous orbit')
  need(ground.state==='LANDED'&&ground.ut-land.ut>=10&&+ground.thrust===0,'booster did not remain on ground')
  ordered([B.single('INSERT').at,B.single('ORBIT CUT').at,ctx.net.C.cut,at,land.at],'orbit must precede outage')
  const pre=B.metrics.findLast(x=>x.at<ctx.net.C.cut&&control(x,'B',ids.B))
  for(const k of ['LF','Ox'])need(+ground[k]>0&&+ground[k]<result.take[k]&&close(orbit[k],pre[k]),'fuel tracking '+k)
  result.flight={brakeAgl:+burn.agl,contactUT:+touch.ut,contactSpeed:+touch.v,landingUT:land.ut,lastAirSpeed:+air.vel,
    landedSeconds:ground.ut-land.ut,pe:+orbit.pe,ap:+orbit.ap,atTouchdownPe:+above.pe,LF:[+orbit.LF,+ground.LF]}
  result.clockComparison=compareClocks(A,B,A.single('PILOT').at,{at:touch.at,ut:+touch.ut})
  result.stageParity&&=v.every(x=>+x.st===result.take.before)
}

export function diskStage(text,id,parts){
  const val=(s,k)=>s.match(new RegExp('^\\s*'+k+' = (\\S+)','m'))?.[1]
  need(val(text,'pid')===id,'saved booster id mismatch')
  const blocks=text.split(/^PART\s*\r?\n\{/m).slice(1)
  const layout=blocks.map(s=>['uid','parent','istg','dstg','sepI','sqor','sidx'].map(k=>val(s,k)??'-'))
  need(same(layout.map(x=>x[0]),parts),'saved stage layout')
  const motor=one(blocks.filter(s=>/\bname = ModuleEngines/.test(s)),'one booster engine')
  const dec=one(blocks.filter(s=>/\bname = ModuleDecouple/.test(s)),'one decoupler')
  return {index:+val(text,'stg'),ut:+val(text,'lastUT'),engine:val(motor,'uid'),engineStage:+val(motor,'istg'),
    armed:val(motor,'EngineIgnited'),decoupler:val(dec,'uid'),decouplerStage:+val(dec,'istg'),spent:val(dec,'isDecoupled'),layout}
}
// Compare the same physical engine and spent decoupler across pilots. An
// engine at zero thrust may still be armed. Staging indices alone do not
// prove that either part is safe to use after a switch.
export function handoffParity({lastBeforeCut, firstFlight, paused, disk, sameLayout}) {
  if (!sameLayout || !paused || !disk || !lastBeforeCut || !firstFlight) return false
  const {engine, decoupler} = paused
  if (!positive(engine) || !positive(decoupler) || engine === decoupler ||
      disk.engine !== engine || disk.decoupler !== decoupler ||
      paused.spent !== 'True' || disk.spent !== 'True' || paused.armed !== 'True') return false
  return [lastBeforeCut, firstFlight].every(x =>
    x.n === 12 && x.part === engine && x.ign === true &&
    x.decoupler?.split('/')[0] === decoupler && x.decoupler?.split('/')[2] === 'True')
}

export function finish(ctx,data){
  const {src,ids,sets,result,host}=ctx
  need(same(host.departures.map(x=>x.session),[src.A.session,src.B.session])&&host.departures.every(x=>x.i>host.end),'missing voluntary exit or wrong session')
  const end=host.states.at(-1)
  need(end.n==='0'&&end.rate==='0'&&end.i>host.departures.at(-1).i&&+end.ut>result.flight.landingUT,'empty universe did not stop')
  need((data.host.match(/\[NSP.Fleet\] observed kind=Decouple group=\d+ revision=\d+ parts=17->5\+12/g)??[]).length===1,'missing independent decoupling witness')
  for(const r of ['A','B'])need(data.host.includes(name(r)+' sent Connection end message, reason: Disconnected'),'missing departure '+r)
  const [fmt,stopped,rev]=data.clock().trim().split('|')
  need(fmt==='NSP1'&&close(stopped,end.ut,1e-6)&&rev===end.r,'clock file persistence')
  const saved=data.saved()
  const related=Object.entries(saved).filter(([,v])=>/^name = NSP Tandem/m.test(v)||[...v.matchAll(/^\s*uid = (\d+)/gm)].some(m=>sets.stack.includes(m[1])))
  need(same(related.map(([id])=>id),[ids.B,ids.C]),'missing or duplicate vessel on disk')
  result.saved={}
  for(const role of pilots){
    const id=ids[role],pilot=role==='C'?'A':'B'
    const last=src[pilot].craft.findLast(x=>owner(x,pilot,id)&&x.at>result.resume.at)
    need(last&&+last.n===count[role]&&last.ut>result.flight.landingUT,role+' missing final crew state')
    const snap=checkSnapshot(saved[id],id,sets[role],role,inventory(last,sets[role]))
    need(Number.isInteger(snap.stage)&&snap.lastUT>result.flight.landingUT,'invalid saved stage or time')
    result.saved[pilot]={...snap,lastObservedUt:last.ut,chargeDifference:snap.charge-snap.lastObservedCharge}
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
  result.complete=true
  result.chargeParity=Object.values(result.saved).every(x=>close(x.charge,x.lastObservedCharge,2e-8))
  result.handoffParity=handoffParity(result.stages)
  const {A,B,C}=src
  const logs={A:A.log,B:B.log,C:C.log}
  result.spent=auditSpent({A:A.text,B:B.text,C:C.text,logs})
  result.orbitIssues=orbitFailures(logs)
  result.approved=result.orbitIssues.length===0&&result.spent.ok&&result.handoffParity&&result.stageParity&&result.chargeParity&&result.stages.valid&&result.stages.launched&&
    result.stages.boosterStages.length===0&&!!result.stages.firstLoaded
  result.exitUT=+end.ut
}

export function verify(data,through='final'){
  const phase=phases.indexOf(through)
  const ctx=assemble(data,phase)
  if(phase>=1)stageProof(ctx)
  if(phase>=2)interruption(ctx,data.host,phase)
  if(phase>=3)recovery(ctx)
  if(phase>=4)release(ctx)
  if(phase>=5)landing(ctx)
  if(phase===6)finish(ctx,data)
  return ctx.result
}
if(process.argv[1]&&pathToFileURL(process.argv[1]).href===import.meta.url){
  try{
    const [key,path,tag,step,...more]=process.argv.slice(2)
    need(key==='--round'&&path&&(!tag||(tag==='--through'&&phases.includes(step)))&&!more.length,'node check-relief.mjs --round NETWORK [--through '+phases.join('|')+']')
    const result=verify(readRound(path),step)
    console.log(JSON.stringify(result,null,2))
    if(!result.complete)console.log('PARTIAL ONLY: final acceptance pending')
    else if(!result.approved){console.error('FLIGHT OBSERVED: orbital data, staging, spent decoupler, instrumentation or charge unresolved');process.exitCode=2}
  }catch(e){console.error('INCOMPLETE OR FAILED: '+e.message);process.exitCode=1}
}
