// Offline only. QPC seconds align processes on one PC. Sessions are decimal strings,
// never rounded JS numbers. Host line order is independent of client QPC.
import {readFileSync,readdirSync} from 'node:fs'
import {join,resolve,basename} from 'node:path'
import {pathToFileURL} from 'node:url'
export const phases=['launch','split','cut','C','B','resume','flight','final']
const pilots=['B','C'], name=r=>'NSP_KSP'+(r==='A'?'113':r), count={B:5,C:12}, tanks={B:4,C:6}
const route={A:8800,B:18801,C:18802}, root={A:'KSP-113',B:'KSP-B',C:'KSP-C'}
const uid=s=>/^[a-f0-9]{32}$/.test(s), positive=s=>/^[1-9]\d*$/.test(s)
const same=(a,b)=>a.length===b.length && [...a].sort().join(',')===[...b].sort().join(',')
const close=(a,b,e=2e-5)=>Number.isFinite(+a)&&Number.isFinite(+b)&&Math.abs(a-b)<=e
const fields=x=>Object.fromEntries([...x.matchAll(/(?:^|\s)([a-zA-Z]\w*)=([^\s]*)/g)].map(m=>[m[1],m[2]]))
function need(ok,reason){if(!ok)throw Error(reason)}
function one(rows,reason){need(rows.length===1,reason+' (found '+rows.length+')');return rows[0]}
function ordered(rows,reason) {need(rows.every((v,i)=>Number.isFinite(v)&&(!i||v>rows[i-1])),reason)}
function readText(f){return readFileSync(f,'utf8').replace(/^\uFEFF/,'')}
function jsonLines(text){return text.trim().split(/\r?\n/).filter(Boolean).map(line=>JSON.parse(line))}
export function trace(text,role){
  const data={role,rows:[],layout:[],hold:[],clock:[],craft:[],metrics:[],periodic:[],blocked:[]}
  let last=-1,h=null,layout=null,utRow=null
  for (const line of text.trim().split(/\r?\n/)){
    const m=line.match(/^(\d+\.\d+|\d+) (.+)$/)
    need(m && +m[1]>=last,role+' bad trace time or incomplete line: '+line.slice(0,65));last=+m[1]
    const body=m[2]
    if (/^(ERROR|claim timeout|cmd halt)/.test(body)) throw Error(role+' probe failure: '+line)
    if (/^(RX |NEAR )/.test(body))continue
    const [kind,value,short,state,, ,owners]=body.split(' ')
    const r={...fields(body),at:last,kind,value,body}
    data.rows.push(r)
    if (kind==='BLOCK')data.blocked.push(body)
    if (kind.startsWith('UT=')){
      need(r.role===role&&Number.isFinite(+r.UT)&&r.scene===value,role+' invalid periodic trace')
      data.periodic.push(utRow=r)
    }
    if(kind==='CLOCK'||kind==='HOLD'){
      need(r.role===role && positive(r.session)&&positive(r.serial)&&Number.isFinite(+r.clock)&&
        utRow && utRow.UT===value && utRow.focus===r.focus && utRow.scale===r.scale && utRow.scene===r.scene,role+' mismatched clock or UT line')
      r.ut=+value;r.loss=[];r.periodic=utRow;data.clock.push(r)
      h=kind==='HOLD'?r:null
      if(h)data.hold.push(h)
      else need(r.incident==='0'&&r.total==='0'&&r.warning==='0',role+' stale normal frame')
    }
    if(kind==='LOSS'){
      need(h && h.serial===r.serial&&h.incident===r.incident&&h.warning===r.warning&&h.value===r.value,role+' orphan LOSS')
      h.loss.push(r)
    }
    if(kind==='CRAFT'){r.ut=+value;data.craft.push(r)}
    if(kind==='M'){r.ut=+value;r.short=short;r.state=state;r.owners=owners;data.metrics.push(r)}
    if(kind==='LAYOUT'){
      need(!layout,role+' missing IDS')
      const content=body.slice(body.indexOf(' ',7)+1).trim()
      layout={at:last,ut:+r.UT,ships:content.split(' ; ').map(s=>{
        const hit=s.match(/^([a-f0-9]{8})\/(True|False)\/(True|False)\[([\d,]*)\]$/)
        need(hit,role+' unreadable layout: '+s)
        return {short:hit[1],parts:hit[4]?hit[4].split(','):[]}
      })}
    }
    if(kind==='IDS'){
      const ids=value?.split(',')??[]
      need(layout&&layout.ships.length===ids.length&&new Set(ids).size===ids.length&&ids.every((id,i)=>uid(id)&&id.startsWith(layout.ships[i].short)),role+' wrong LAYOUT/IDS')
      layout.ships.forEach((v,i)=>v.id=ids[i]);data.layout.push(layout);layout=null
    }
  }
  need(!layout,role+' incomplete layout')
  for(const f of data.hold) need(f.loss.length===+f.total,role+' incomplete LOSS snapshot')
  data.event=prefix=>data.rows.filter(x=>x.body===prefix||x.body.startsWith(prefix+' '))
  data.single=prefix=>one(data.event(prefix),role+' '+prefix)
  data.single('ready role='+role+' wire=3');data.single('Instrumentation ready')
  need(data.clock.length>=2 && new Set(data.clock.map(r=>r.session)).size===1,role+' missing or mixed sessions')
  need(data.clock.every((r,i)=>!i||BigInt(r.serial)>=BigInt(data.clock[i-1].serial)),role+' reordered serial')
  data.session=data.clock[0].session
  return data
}
export function bridge(rows,role,phase){
  const event=key=>one(rows.filter(r=>r.event===key),role+' bridge '+key)
  const ready=event('ready')
  need(ready.disconnect===true&&!ready.repeat&&ready.loss===.01&&ready.delayMs===40&&ready.jitterMs===10,role+' wrong disconnect profile')
  const samples=rows.filter(r=>r.event==='second')
  need(samples.length&&samples.some(r=>r.up.sent>0&&r.down.sent>0),role+' no two-way traffic')
  const out={start:ready.start,seeds:ready.seeds}
  if (phase>=2) {
    const cut=event('outage-start')
    need(cut.start>ready.start,role+' missing cut')
    out.cut=cut.start
  }
  if (phase>=phases.indexOf(role)){
    const end=event('outage-end'),returned=event('guest-rebound')
    need(end.start===out.cut&&end.end-end.start>5&&end.droppedUp>0&&end.droppedDown>0&&returned.at>=end.end,role+' missing restoration or bidirectional drops')
    out.restore=end.end;out.rebound=returned.at
  }
  if(phase===7){
    const final=event('final')
    need(final.disconnect?.rebound===true&&final.stoppedDuringCut===false&&final.end>out.rebound&&
      final.outage?.start===out.cut&&final.outage.end===out.restore&&samples.some(r=>r.start>=out.rebound&&r.up.sent>0&&r.down.sent>0),role+' incomplete final bridge')
    for(const dir of ['up','down']){
      const sum=key=>samples.reduce((n,r)=>n+r[dir][key],0)
      const t=final[dir]
      need(t.received===sum('received')&&t.sent===sum('sent')&&t.dropped===sum('dropped')&&t.received===t.sent+t.dropped,role+' invalid traffic accounting')
    }
    out.end=final.end
  }
  return out
}
const owner=(x,role,id)=>x?.id===id && x.own===name(role)&&x.upd===name(role)&&x.spec==='False'&&x.loaded==='True'
const control=(m,role,id)=>m?.short===id.slice(0,8)&&m.owners===name(role)+'/'+name(role)&&m.spec==='False'&&m.fi==='True'&&+m.n===count[role]
export function inventory(row,parts){
  const inv=new Map(),sum={LiquidFuel:0,Oxidizer:0,ElectricCharge:0}
  for(const entry of row.tanks.split(',')){
    const [part,k,v,...extra]=entry.split('/'),key=part+'/'+k
    need(!extra.length&&parts.includes(part)&&Object.hasOwn(sum,k)&&!inv.has(key)&&v!==''&&Number.isFinite(+v)&&+v>=0,'bad resource or duplicate '+key)
    sum[k]+=+v;inv.set(key,+v)
  }
  const engines=parts.length===5?1:parts.length===12?2:3
  for(const k of Object.keys(sum))need([...inv.keys()].filter(x=>x.endsWith('/'+k)).length===(k==='ElectricCharge'?(engines===3?4:2):engines),'missing tanks '+k)
  need(close(sum.LiquidFuel,row.LF,5e-9)&&close(sum.Oxidizer,row.Ox,5e-9)&&close(sum.ElectricCharge,row.ec,5e-9),'resource totals differ')
  return inv
}
function sameStock(a,b,charge,label){
  const keys=x=>[...x.keys()].filter(k=>charge||!k.endsWith('/ElectricCharge'))
  need(same(keys(a),keys(b))&&keys(a).every(k=>close(a.get(k),b.get(k),2e-8)),label+' amounts by part')
}
export function layouts(data,ids,partsets,returned=false){
  let split=returned
  need(data.layout.length,data.role+' no layout')
  for(const {ships,at} of data.layout){
    if(ships.length===2)split=true
    const expected=split?pilots:['B']
    need(same(ships.map(v=>v.id),expected.map(r=>ids[r])),data.role+' wrong vessels at '+at)
    for (const v of ships)need(same(v.parts,split?partsets[v.id===ids.B?'B':'C']:partsets.stack),data.role+' part mismatch at '+at)
  }
  need(split,data.role+' no separation')
}

export function readRound(folder){
  const lab=resolve(folder,'../..'),meta= readdirSync(folder).filter(f=>/^[ABC]-\d{6}\.client\.json$/.test(f))
    .map(f=>JSON.parse(readText(join(folder,f)))).sort((x,y)=>x.StartTicks.localeCompare(y.StartTicks))
  const data={host:readText(join(folder,'host-out.log')),links:{},clients:{},saved:{}}
  need(new Set(meta.map(x=>x.Number)).size===meta.length,'client PID reused')
  for(const m of meta){
    const role=m.Role,key=data.clients[role]?role+'2':role
    // Reconstruct only the expected local names. Never follow absolute paths from metadata.
    const logName=root[role]+'-player-'+m.Tag+'.log',traceName='T-'+m.Number+'.log'
    need(Object.hasOwn(root,role)&&!data.clients[key]&&key!=='A2'&&/^\d{6}$/.test(m.Tag)&&Number.isSafeInteger(m.Number)&&m.Number>0&&
      m.Trace.replaceAll('\\','/').endsWith('/'+root[role]+'/'+traceName)&&m.Log.replaceAll('\\','/').endsWith('/'+logName),'bad client metadata '+key)
    need(m.ClientSHA256==='B502C63142A32FE82B3BE2FF8D53BC86A4D632C1386B5BB4CBA00A6AEB21E011'&&
      m.ProbeSHA256==='638F95F66A4725911DBB95F5D2641CCE43713FD9E880273E8BADCB5F867065D7','wrong build')
    data.clients[key]={pid:m.Number,log:()=>readText(join(lab,logName)),text:()=>readText(join(lab,root[role],traceName))}
  }
  for(const r of pilots)data.links[r]=jsonLines(readText(join(folder,r,'link.jsonl')))
  const dir=join(folder,'LMPServer','Universe','Vessels')
  data.clock=()=>readText(join(folder,'LMPServer','Universe','NSP-Clock.txt'))
  data.saved=()=>Object.fromEntries(readdirSync(dir).filter(f=>f.endsWith('.txt')).map(f=>[basename(f,'.txt').replaceAll('-',''),readText(join(dir,f))]))
  return data
}
export function assemble(data,phase){
  need(phase>=0,'unknown phase')
  const expected=['A','B','C',...(phase>=3?['C2']:[]),...(phase>=4?['B2']:[])]
  const src={},net={},sessions=new Set()
  for(const k of expected){
    const role=k[0],file=data.clients[k]
    need(file,'missing client record '+k)
    const log=file.log(),r=trace(file.text(),role)
    need(log.includes('[NSP] triple '+role+' via loopback '+route[role])&&log.includes('[LMP]: Connected to 127.0.0.1:'+route[role])&&log.includes('[LMP]: Handshake successful'),k+' missing loopback or handshake')
    need(!/Exploded!!|blast awesomeness|vessel [^\r\n]* crashed|crashed through terrain|NSP fuel matched=False/i.test(log),k+' explosion, crash or unmatched fuel')
    need(!sessions.has(r.session),'session reused '+k)
    sessions.add(r.session)
    src[k]={...r,log,pid:file.pid}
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
  need(A.clock.every(x=>x.scene==='SPACECENTER'&&x.focus==='-'),'A left KSC')
  const result={phase:phases[phase],complete:false,players:expected.map(k=>[k,src[k].pid,src[k].session]),stack:go.id,blocks:expected.flatMap(k=>src[k].blocked.map(b=>k+' '+b))}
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

export function hostProof(text,ids,phase){
  const lines=text.replace(/[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}/ig,s=>s.replaceAll('-','')).split(/\r?\n/)
  const find=re=>lines.flatMap((s,i)=>{const m=s.match(re);return m?[{...fields(s),line:s,i,m}]:[]})
  need(!/clock startup failed|Unhandled exception|Master server registration is active/i.test(text),'host fault')
  need(text.includes('Loaded plugin: Nsp.Time.ClockPlugin')&&text.includes('Address 127.0.0.1 Port 8800'),'host binding or plugin')
  const emergency=find(/\[NSP.Clock\] emergency (\d+) vessel=True ut=/)
  const freeze=find(/\[NSP.Clock\] fuel freeze transfer=[1-9]\d* /)
  const resumed=find(/\[NSP.Clock\] resumed incident=/)
  const states=find(/\[NSP.Clock\] r=\d+ n=\d+ ut=/)
  const handshakes=find(/Client (NSP_KSP[BC]|NSP_KSP113) .*handshake successful/)
  need(emergency.length===2&&freeze.length===2,'expected two distinct host losses and freezes')
  const [u,v]=emergency,ut=u.ut,incident=v.m[1],first=u.m[1]
  need(+first<+incident&&positive(first)&&positive(incident)&&+ut>0&&v.ut===ut,'different UT or repeated incident')
  const samples={B:freeze[0],C:freeze[1]}
  need(samples.B.transfer===first&&samples.C.transfer===incident,'transfer changed across incidents')
  ordered([freeze[0].i,u.i,freeze[1].i,v.i],'lost or reordered checkpoint')
  const end=resumed[0]?.i??Infinity
  const paused=states.filter(x=>x.i>u.i&&x.i<end)
  need(paused.length>=2 &&paused.every(s=>s.rate==='0'&&s.ut===ut)&&paused.some(s=>s.n==='1'),'host not frozen through both departures')
  // A watchdog can open the first incident before transport timeout. A transport
  // disconnect opens its own incident and increments revision once for Leave.
  const firstState=paused.find(s=>s.i>u.i),secondState=paused.find(s=>s.i>v.i)
  need(firstState?.r===first&&firstState.n==='3'&&secondState?.n==='1'&&+secondState.r===+incident+1,'host incident/leave revision mismatch')
  const timeouts={},locks={},returns={}
  for(const r of pilots){
    const f=samples[r]
    need(positive(f.seq)&&+f.tanks===tanks[r]&&+f.LF>0&&+f.ut<=+ut+.25&&+ut-f.ut<=6,r+' bad freeze')
    const timeout=one(find(new RegExp(name(r)+' sent Connection end message, reason: Connection timed out')),r+' timeout')
    timeouts[r]=timeout.i
    const h=handshakes.filter(x=>x.m[1]===name(r))
    need(h[0]?.i<u.i&&timeout.i>u.i&&timeout.i<secondState.i&&(r==='C'?timeout.i<f.i:timeout.i>f.i),r+' timeout chronology')
    locks[r]={}
    for (const type of ['Control','Update']){
      const l=find(new RegExp(name(r)+' (acquired|released) lock '+type+' - '+ids[r]+' - '+name(r)))
      const before=l.findLast(x=>x.i<f.i),off=l.find(x=>x.i>f.i&&x.m[1]==='released')
      need(before?.m[1]==='acquired'&&off&&off.i>=timeout.i,r+' missing first '+type+' or release')
      if(phase>=phases.indexOf(r)){
        const reacq=l.find(x=>x.i>off.i&&x.m[1]==='acquired')
        need(h[1]&&h[1].i>off.i&&reacq&&reacq.i>h[1].i&&reacq.i<end,r+' missing returned '+type)
        need(l.filter(x=>x.i>reacq.i&&x.i<end).every(x=>x.m[1]!=='released'),r+' lost lock again before resume')
        returns[r]=h[1].i;locks[r][type]=reacq.i
      }
    }
  }
  if(phase>=3)need(returns.C>Math.max(...Object.values(timeouts)),'C reconnect before timeouts')
  if(phase>=4)need(returns.B>Math.max(...Object.values(locks.C)),'B reconnect before C takeover')
  if(phase>=5){
    const done=one(resumed,'one global resume'),next=states.find(s=>s.i>done.i)
    need(done.ut===ut&&done.incident===incident&&next?.rate==='1'&&next.ut===ut&&next.n==='3','resume did not release both at frozen UT')
    need(paused.some(x=>x.n==='3'&&x.i>returns.C),'three occupants never seen while paused')
  }
  return {samples,ut,first,incident,states,end,handshakes,departures:find(/voluntary departure session=/)}
}
export function verifyManifest(frame,host,src,ids) {
  const {ut,first,incident,samples}=host
  const who=frame.incident===first?['B']:pilots
  need([first,incident].includes(frame.incident)&&positive(frame.warning)&&frame.rate==='0'&&frame.clock===ut&&
    +frame.total===who.length&&frame.loss.length===who.length,'clock, warning or incomplete manifest')
  for(const [i,role] of who.entries()){
    const l=frame.loss[i],f=samples[role]
    need(l.who===role&&l.id===ids[role]&&l.transfer===f.transfer&&l.seq===f.seq&&l.source===src[role].session&&
      l.sample==='True'&&l.landing==='False'&&l.serial===frame.serial&&l.warning===frame.warning&&l.incident===frame.incident,role+' wrong checkpoint/session or vessel')
    for(const flag of ['back','ready','received','reconciled','claimed'])need(['True','False'].includes(l[flag]),role+' missing '+flag)
    need(l.ready!=='True'||l.back==='True',role+' ready while absent')
  }
  if(frame.fresh==='True')need(+frame.scale===0&&frame.value===ut&&frame.link==='False'&&frame.periodic.paused==='True',frame.role+' world running during fresh HOLD')
}
export function localFreeze(data,link,role,id) {
  const rows=data.periodic.filter(x=>x.at>=link.cut&&x.at<(link.restore??Infinity)&&x.scene==='FLIGHT')
  const first=rows.findIndex(x=>x.scale!==''&&+x.scale===0)
  need(first>=0&&rows[first].at-link.cut<=2,role+' not locally paused within 2 s')
  const freeze=rows.slice(first)
  need(freeze.at(-1).at-freeze[0].at>=4&&freeze.some(r=>r.link==='True'),role+' short local freeze')
  need(freeze.every(r=>r.focus===id&&+r.scale===0&&r.UT===freeze[0].UT),role+' local UT/focus movement')
  return {delay:freeze[0].at-link.cut,seconds:freeze.at(-1).at-freeze[0].at,ut:+freeze[0].UT,reads:freeze.length}
}
export function lost(ctx,text,phase){
  const {src,net,ids,result}=ctx
  const host=hostProof(text,ids,phase)
  const holds=src.A.hold
  const second=holds.find(x=>x.incident===host.incident)
  need(holds[0]?.incident===host.first&&second&&holds[0].at>net.B.cut&&second.at>net.C.cut,'two separate warnings not observed at KSC')
  need(holds[0].at<net.B.cut+8&&second.at<net.C.cut+8,'late pause')
  need(holds.every((x,i)=>!i||(+x.incident>=+holds[i-1].incident&&+x.warning>=+holds[i-1].warning)),'regressed host warning or incident')
  need(holds.some(f=>f.n==='1'&&f.loss.length===2&&f.loss.every(x=>x.back==='False'&&x.ready==='False'&&x.received==='True')),'both absent checkpoints never delivered')
  need(holds.every(f=>f.value===host.ut&&+f.scale===0&&f.periodic.paused==='True'),'KSC HOLD moved')
  const gap=net.C.cut-net.B.cut
  need(gap>0&&gap<2,'lost overlapping cut order')
  result.cutGap=gap
  result.freeze={ut:+host.ut,incidents:[host.first,host.incident],local:{}}
  for(const r of pilots){
    need(src[r].craft.some(c=>c.at<=net[r].cut&&c.at>net[r].cut-1&&owner(c,r,ids[r])&&+c.n===count[r]),r+' no active authority at outage')
    result.freeze.local[r]=localFreeze(src[r],net[r],r,ids[r])
  }
  for (const trace of [src.A,src.C2,src.B2].filter(Boolean))for(const f of trace.hold)verifyManifest(f,host,src,ids)
  ctx.host=host
}

const complete=f=>f.fresh==='True'&&f.loss.length===2&&f.loss.every(x=>x.received==='True')
const restored=(f,role)=>complete(f)&&f.loss.some(x=>x.who===role&&x.back==='True'&&x.ready==='True'&&x.reconciled==='True'&&x.claimed==='True')
export function recover(ctx,role){
  const {src,net,host,sets,ids,result,upper}=ctx
  const s=src[role+'2'],id=ids[role],f=host.samples[role]
  const take=s.single('QUEUED take'),arm=s.single('ARMED')
  ordered([net[role].restore,net[role].rebound,take.at,arm.at],role+' rejoin or arm order')
  if(role==='B')need(net.B.restore>src.C2.single('ARMED').at,'B restored before C was armed')
  need(take.id===id && take.transfer===f.transfer&&take.incident===host.incident&&positive(take.warning),role+' wrong take tuple')
  const click=s.event('cmd take').findLast(x=>x.at<=take.at)
  need(click?.body==='cmd take '+[f.transfer,id,host.incident,take.warning].join(' '),role+' take not linked to command')
  const ksc=s.hold.findLast(x=>x.at<=take.at&&complete(x)&&x.scene==='SPACECENTER'&&x.warning===take.warning)
  need(ksc&&ksc.incident===host.incident&&take.at-ksc.at<2&&ksc.loss.some(l=>l.who===role&&l.ready==='False'&&l.back==='True'),role+' incomplete KSC selection')
  const pilot=s.hold.findLast(x=>x.at<=arm.at&&x.at>take.at&&x.scene==='FLIGHT'&&x.focus===id&&restored(x,role))
  need(pilot&&arm.at-pilot.at<2&&arm.value===host.ut&&arm.id===id&&arm.transfer===f.transfer&&
    +arm.n===count[role]&&arm.own===name(role)&&arm.upd===name(role),role+' arming without claimed, reconciled vessel')
  const requested=s.event('cmd arm').findLast(x=>x.at<=arm.at)?.body.split(' ')
  need(requested?.[2]===id&&(role==='C'?requested.length===3:requested.length===4&&+requested[3]===+upper.value&&+arm.upperUT===+upper.value),role+' original upper UT or armed ID')
  layouts(s,ids,sets,true)
  const matched=s.log.split(/\r?\n/).filter(line=>line.includes('NSP fuel matched=')).map(fields).filter(m=>m.transfer===f.transfer)
  need(matched.some(x=>x.acquired==='True')&&matched.every(m=>m.matched==='True'&&m.seq===f.seq&&m.vessel===id&&m.ut===f.ut&&m.tanks===f.tanks&&
    close(m.LF,f.LF,1e-9)&&+m.EC>0&&m.EC===matched[0].EC),role+' no matching server delivery and charge')
  const deadline=src.A.event('QUEUED resume')[0]?.at??Infinity
  const quiet=s.craft.filter(x=>x.at>=pilot.at&&x.at<deadline)
  need(quiet.length&&quiet.every(x=>x.value===host.ut&&owner(x,role,id)&&+x.n===count[role]),role+' lost paused ownership, composition or UT')
  const before=src[role].craft.findLast(x=>owner(x,role,id)&&+x.n===count[role]&&x.at<=net[role].cut)
  const prior=inventory(before,sets[role]),stock=inventory(quiet[0],sets[role])
  need(same([...stock.keys()],[...prior.keys()]),role+' inventory part mapping changed')
  for(const x of quiet) {
    need(close(x.LF,f.LF,2e-9)&&close(x.ec,matched[0].EC,2e-9),role+' incorrect restored fuel or charge')
    sameStock(stock,inventory(x,sets[role]),true,role+' paused')
  }
  const bound=src[role].craft.filter(x=>owner(x,role,id)&&+x.n===count[role])
  const lo=bound.findLast(x=>x.ut<=+f.ut),hi=bound.find(x=>x.ut>=+f.ut)
  need(lo&&hi&&hi.ut-lo.ut<.55,role+' no source-side bracket for frozen tank data')
  const earlier=inventory(lo,sets[role]),later=inventory(hi,sets[role])
  for(const [key,qty] of stock)need(qty>=Math.min(earlier.get(key),later.get(key))-2e-8&&qty<=Math.max(earlier.get(key),later.get(key))+2e-8,role+' quantity outside source observations '+key)
  const receipt=src.A.hold.find(x=>x.at>=take.at&&complete(x)&&x.loss.some(l=>l.who===role&&l.ready==='True'&&l.back==='True'))
  need(receipt,role+' KSC never saw readiness')
  result[role+'2']={id,transfer:f.transfer,seq:f.seq,sampleUT:+f.ut,arm:arm.at,stageBefore:+before.stage,
    stageAfter:+quiet[0].stage,tanks:stock.size,LF:+quiet[0].LF,Ox:+quiet[0].Ox,EC:+quiet[0].ec,quiet:quiet.length}
}
export function resume(ctx){
  const {src,host,ids,result}=ctx
  const a=src.A,command=a.single('QUEUED resume'),click=a.event('cmd resume').findLast(x=>x.at<=command.at)
  need(command.incident===host.incident&&positive(command.warning)&&+command.frames>=2&&click?.body==='cmd resume '+host.incident+' '+command.warning,'stale resume tuple')
  const witness=a.hold.filter(f=>f.at<command.at&&f.warning===command.warning&&f.incident===command.incident&&f.n==='3'&&complete(f)&&f.loss.every(l=>l.back==='True'&&l.ready==='True'))
  const last=witness.at(-1)
  need(last&&+last.readyFrames>=2&&command.at-last.at<2&&new Set(witness.map(x=>x.serial)).size>=2,'no independent two-frame readiness barrier')
  const ksc=a.clock.filter(x=>x.at>=a.hold[0].at&&x.at<command.at)
  need(ksc.at(-1).at>command.at-1&&ksc.every((r,i)=>r.kind==='HOLD'&&r.value===host.ut&&r.scale!==''&&+r.scale===0&&
    r.periodic.paused==='True'&&(!i||r.at-ksc[i-1].at<=1)),'A paused clock/coverage')
  for(const label of ['A','C2','B2']){
    const s=src[label],r=s.role
    const normal=s.clock.find(x=>x.at>command.at&&x.kind==='CLOCK'&&x.rate==='1'&&x.n==='3'&&x.ut>+host.ut)
    need(normal&&normal.at-command.at<3&&s.clock.every(x=>x.at<=normal.at||x.kind!=='HOLD'),label+' no common release or emergency replay')
    if(label==='A')continue
    const armed=s.single('ARMED')
    const stable=s.clock.filter(x=>x.at>=armed.at&&x.at<command.at)
    need(stable.length>=2&&stable[0].at-armed.at<1&&stable.every((x,i)=>x.kind==='HOLD'&&x.value===host.ut&&x.focus===ids[r]&&
      +x.scale===0&&x.periodic.paused==='True'&&(!i||x.at-stable[i-1].at<=1)),r+' paused pilot UT or coverage')
    need(armed.at<command.at&&s.hold.some(x=>x.at<=command.at&&command.at-x.at<1&&restored(x,r)),r+' no readiness through resume')
    const pilot=s.single('PILOT')
    need(pilot.at>command.at&&pilot.value===ids[r].slice(0,8)&&pilot.own===name(r)&&pilot.upd===name(r)&&+pilot.n===count[r],r+' missing actual pilot after resume')
    const fly=s.craft.find(x=>x.at>=pilot.at&&x.ut>+host.ut&&x.packed==='False'&&owner(x,r,ids[r]))
    need(fly&&fly.at-command.at<4&&+fly.n===count[r],r+' failed to exit frozen flight')
    result[label].firstUnpackedSample=fly.at-command.at
    result[label].stageFlying=+fly.stage
    result[label].firstPilotUT=+pilot.ut
    result[label].firstThrust=+fly.thrust
    if(r==='C'){
      result[label].initialPilotIgnition=src.C.single('PILOT').ign
      result[label].returnedPilotIgnition=pilot.ign
    }
  }
  result.stageParity=pilots.every(r=>{
    const p=result[r+'2']
    return p.stageBefore===p.stageAfter&&p.stageBefore===p.stageFlying
  })
  result.resume={warning:command.warning,barrier:+command.frames,at:command.at,pauseSeconds:command.at-a.hold[0].at}
}

export function flight(ctx){
  const {src,ids,result}=ctx
  const {B2:b,C2:c}=src,launch=result.resume.at
  const after=(r)=>src[r+'2'].metrics.filter(x=>x.at>launch&&x.ut>result.freeze.ut&&control(x,r,ids[r]))
  const u=after('B'),v=after('C')
  const burn=v.find(x=>x.state==='FLYING'&&+x.agl>0&&+x.v< -2&&+x.thrust>0)
  const land=v.find(x=>x.state==='LANDED')
  const air=v.findLast(x=>x.ut<land?.ut)
  const above=u.find(x=>x.state==='ORBITING'&&+x.pe>70000&&+x.ap>=+x.pe&&Math.abs(x.ut-land?.ut)<.5)
  need(burn&&land&&air&&burn.ut<land.ut&&air.state==='FLYING'&&land.ut-air.ut<.5&&
    +air.vel<3&&+air.thrust>0&&air.leg==='1.0,1.0,1.0,1.0'&&+air.pitch>85,'no controlled powered landing')
  // BRAKE logs the request immediately before motor.Activate. The sampled thrust proves ignition.
  const request=c.single('BRAKE'),touch=c.single('TOUCH'),contact=c.single('CONTACT')
  // Both probe events use LandedOrSplashed. Require the actual LANDED transition independently in M.
  need(v.every(x=>x.chute==='')&&['FLYING','LANDED'].includes(touch.land)&&contact.value===touch.ut&&contact.n==='12'&&
    Math.abs(+contact.vert)<3&&+contact.lat<1&&touch.at<=land.at&&land.ut>=+touch.ut&&request.at>launch&&request.at<=burn.at&&
    +request.h>0&&+request.speed<0&&close(+touch.ut,land.ut,.5)&&+touch.v<3&&+burn.t>0,'parachute or missing thrust after brake')
  const rest=v.filter(x=>x.ut>=land.ut+2&&x.ut<=land.ut+10)
  need(rest.length>10&&rest[0].ut<land.ut+2.6&&rest.at(-1).ut>land.ut+9.4&&
    rest.every((x,i)=>x.state==='LANDED'&&+x.pitch>85&&+x.vel<.1&&+x.thrust===0&&(!i||(x.ut>rest[i-1].ut&&x.ut-rest[i-1].ut<=.6))),'insufficient stable ground interval')
  const orbit=u.at(-1),ground=v.at(-1)
  need(u.some(x=>+x.thrust>0&&x.ut<land.ut)&&above&&orbit.state==='ORBITING'&&+orbit.pe>70000&&+orbit.ap>=+orbit.pe&&+orbit.thrust===0,'unsafe orbit or no simultaneous orbit')
  need(ground.state==='LANDED'&&ground.ut-land.ut>=10&&+ground.thrust===0,'booster did not remain on ground')
  need(b.single('ORBIT CUT').at>launch&&b.single('INSERT').at>launch,'no orbit insertion')
  for(const r of pilots){
    const final=r==='B'?orbit:ground
    for(const k of ['LF','Ox'])need(+final[k]>0&&+final[k]<result[r+'2'][k],r+' missing consumption '+k)
  }
  result.flight={brakeAgl:+burn.agl,contactUT:+touch.ut,contactSpeed:+touch.v,contactStatus:touch.land,landingUT:land.ut,lastAirSpeed:+air.vel,landedSeconds:ground.ut-land.ut,
    pe:+orbit.pe,ap:+orbit.ap,atTouchdownPe:+above.pe,LF:[+orbit.LF,+ground.LF]}
}
export function checkSnapshot(text,id,parts,role,inventoryEnd){
  const property=k=>text.match(new RegExp('^\\s*'+k+' = (\\S+)','m'))?.[1]
  need(property('pid')===id&&property('sit')===(role==='B'?'ORBITING':'LANDED')&&!text.includes('ModuleParachute'),role+' wrong saved status')
  if(role==='B'){
    const ecc=+property('ECC'),axis=+property('SMA')
    need(ecc>=0&&ecc<1&&axis*(1-ecc)>670000,'unsafe saved orbit')
  }else need(property('landed')==='True','no landed save')
  const items=text.split(/^PART\s*\r?\n\{/m).slice(1)
  const ids=items.map(v=>v.match(/^\s*uid = (\d+)/m)?.[1])
  need(same(ids,parts),role+' saved part IDs differ')
  const saved=new Map()
  for(const [i,v] of items.entries()){
    for(const m of v.matchAll(/\bname = (LiquidFuel|Oxidizer|ElectricCharge)\s+amount = ([^\s]+)/g)){
      const key=ids[i]+'/'+m[1]
      need(!saved.has(key)&&+m[2]>=0&&Number.isFinite(+m[2]),role+' malformed saved quantity')
      saved.set(key,+m[2])
    }
  }
  need(same([...inventoryEnd.keys()],[...saved.keys()]),role+' saved resource slots differ')
  sameStock(inventoryEnd,saved,false,role+' saved propellants')
  const charge=map=>[...map].reduce((s,[key,v])=>key.endsWith('/ElectricCharge')?s+v:s,0)
  return {stage:+property('stg'),lastUT:+property('lastUT'),charge:charge(saved),lastObservedCharge:charge(inventoryEnd)}
}
export function finish(ctx,data){
  const {src,ids,sets,result,host}=ctx
  const live=[src.A,src.B2,src.C2]
  need(same(host.departures.map(x=>x.session),live.map(s=>s.session))&&host.departures.every(x=>x.i>host.end),'missing voluntary exit or wrong session')
  const end=host.states.at(-1)
  need(end.n==='0'&&end.rate==='0'&&end.i>host.departures.at(-1).i&&+end.ut>result.flight.landingUT,'empty universe did not stop')
  need(host.handshakes.length===5&&host.handshakes.filter(x=>x.m[1]===name('A')).length===1,'extra or missing client')
  need((data.host.match(/\[NSP.Fleet\] observed kind=Decouple group=\d+ revision=\d+ parts=17->5\+12/g)??[]).length===1,'missing independent decoupling witness')
  for(const client of live) need(data.host.includes(name(client.role)+' sent Connection end message, reason: Disconnected'),'missing departure '+client.role)
  const [format,stopped,rev]=data.clock().trim().split('|')
  need(format==='NSP1'&&close(stopped,end.ut,1e-6)&&rev===end.r,'clock file did not preserve empty host UT')
  const saved=data.saved()
  const related=Object.entries(saved).filter(([,v])=>/^name = NSP Tandem/m.test(v)||[...v.matchAll(/^\s*uid = (\d+)/gm)].some(m=>sets.stack.includes(m[1])))
  need(same(related.map(([id])=>id),[ids.B,ids.C]),'missing or duplicate vessel on disk')
  result.saved={}
  for(const role of pilots){
    const id=ids[role],session=src[role+'2']
    const last=session.craft.findLast(x=>owner(x,role,id)&&x.at>result.resume.at)
    need(last&&+last.n===count[role]&&last.ut>result.flight.landingUT,role+' last pilot state missing')
    const snapshot=checkSnapshot(saved[id],id,sets[role],role,inventory(last,sets[role]))
    need(Number.isInteger(snapshot.stage)&&snapshot.lastUT>result.flight.landingUT,role+' missing saved stage/UT')
    result.saved[role]={...snapshot,lastObservedUt:last.ut,chargeDifference:snapshot.charge-snapshot.lastObservedCharge}
    if(snapshot.stage!==result[role+'2'].stageFlying)result.stageParity=false
  }
  result.complete=true
  result.chargeParity=pilots.every(role=>close(result.saved[role].charge,result.saved[role].lastObservedCharge,2e-8))
  result.approved=result.stageParity&&result.chargeParity
  result.exitUT=+end.ut
  result.result=result.approved?'complete':'flight and exit confirmed; parity unresolved'
}

export function verify(data,through='final'){
  const phase=phases.indexOf(through)
  const ctx=assemble(data,phase)
  if(phase>=2)lost(ctx,data.host,phase)
  if(phase>=3)recover(ctx,'C')
  if(phase>=4)recover(ctx,'B')
  if(phase>=5)resume(ctx)
  if(phase>=6)flight(ctx)
  if(phase>=7)finish(ctx,data)
  return ctx.result
}
if(process.argv[1]&&pathToFileURL(process.argv[1]).href===import.meta.url) {
  try{
    const [key,path,tag,step,...more]=process.argv.slice(2)
    need(key==='--round'&&path&&(!tag||(tag==='--through'&&phases.includes(step)))&&!more.length,'node check-triple.mjs --round NETWORK [--through '+phases.join('|')+']')
    const report=verify(readRound(path),step)
    console.log(JSON.stringify(report,null,2))
    if(!report.complete)console.log('PARTIAL ONLY: final acceptance pending')
    if(report.complete&&!report.approved){console.error('OUTCOME OBSERVED: stage or final charge parity not established');process.exitCode=2}
  }catch(e){
    console.error('INCOMPLETE OR FAILED: '+e.message)
    process.exitCode=1
  }
}
