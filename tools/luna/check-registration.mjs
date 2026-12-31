// Offline proof of the controlled roster replay, from prelaunch until rescue.
// Use round-owned files and the original ordering of each log. QPC, UTC and
// game time are different clocks. Only compare times within the same domain.
import {lstatSync,readdirSync} from 'node:fs'
import {join} from 'node:path'
import {pathToFileURL} from 'node:url'
import {auditSpent} from './spent-audit.mjs'
import {roundFiles} from './round-files.mjs'
import {need,one,positive,ordered,trace,readText} from './flight-evidence.mjs'

const lines=s=>s.split(/\r?\n/)
const words=s=>s.trim().split(/\s+/)
const id32=s=>positive(s)&&Number(s)<=4294967295
const idOf=s=>s?.toLowerCase().replaceAll('-','')
const roles={A:'KSP-113',B:'KSP-B',C:'KSP-C'}

export function readRegistration(folder){
  const tr=join(folder,'traces'),all=readdirSync(folder).filter(s=>/^[ABC]-\d{6}\.client\.json$/.test(s))
  const data={logs:{},host:readText(join(folder,'host-out.log'))},pids=new Set(),hashes=new Set()
  for(const [r,root] of Object.entries(roles)){
    const name=one(all.filter(s=>s[0]===r),r+' launch record')
    const m=JSON.parse(readText(join(folder,name)))
    need(m.Role===r&&m.ReplayRegistration===(r==='C')&&name===r+'-'+m.Tag+'.client.json','wrong registration role')
    need([m.ClientSHA256,m.ProbeSHA256].every(x=>/^[a-f\d]{64}$/i.test(x)),'missing build stamp')
    const files=roundFiles(folder,m,root)
    hashes.add((m.ClientSHA256+m.ProbeSHA256).toUpperCase())
    pids.add(m.Number)
    data[r]=readText(files.trace)
    data.logs[r]=readText(files.log)
    if(r==='C')data.meta=m
  }
  need(pids.size===3&&hashes.size===1,'mixed processes or builds')
  const pid=data.meta.Number
  const marker=lstatSync(join(tr,'sync-C-'+pid+'.once'))
  need(marker.isFile()&&marker.size===0,'missing C opt-in')
  data.sync=readText(join(tr,'C-'+pid+'-VesselSyncLog.txt'))
  return data
}

export function checkRequest(text,spent){
  const c=trace(text,'C'),rows=c.rows
  const [before,sent,...extra]=c.event('REGISTRATION')
  const frame=before?.frame
  need(positive(frame)&&!extra.length,'expected one request on C')
  const label=' known=False port=18802 role=C frame='+frame+' id='+spent.parent+' n=17 scene=SPACECENTER state=PRELAUNCH'
  need(before?.body==='REGISTRATION before count=0'+label&&sent?.body==='REGISTRATION sent count=1'+label,
       'request outside intended prelaunch')
  const event=tag=>rows.filter(x=>x.kind==='STOBS'&&x.value===tag&&words(x.body)[3]===spent.parent)
  // The two nested overloads of ProtoVessel.Load have the same frame.
  const open=event('load-in')[0],close=event('load-out')[0],focus=one(event('focus'),'flight focus')
  const flight=event('load-in').find(x=>rows.indexOf(x)>rows.indexOf(focus))
  const entry=c.single('JOIN'),cut=c.single('CUT MARK')
  need(open?.frame===frame&&close?.frame===frame&&flight&&entry.id===spent.parent,'mismatched vessel or frame')
  ordered([open,before,sent,close,c.single('cmd join'),entry,focus,flight,cut].map(x=>rows.indexOf(x)),'invalid request or scene order')
  need(cut.session===c.session&&c.clock.some(x=>x.scene==='SPACECENTER'&&x.at<=before.at)&&
       c.clock.some(x=>x.scene==='FLIGHT'&&x.at>flight.at&&x.at<cut.at),'C session discontinuity')
  return {calls:1,frame:+frame,requestToJoinSeconds:entry.at-sent.at}
}

export function checkSwap(sync,meta,spent){
  const list=lines(sync)
  const h=one(list.filter(l=>l.startsWith('# session_start_utc=')),'session header')
  const header=/^# session_start_utc=(\S+) ksp_pid=(\d+)$/.exec(h)
  need(header&&header[2]===String(meta.Number)&&positive(String(meta.Number))&&
    typeof meta.StartTicks==='string'&&/^\d{18}$/.test(meta.StartTicks),'C sync log identity')
  const start=Date.parse(header[1])
  need(start>=Number(BigInt(meta.StartTicks)/10000n-62135596800000n),'sync log predates process')
  const rows=list.filter(s=>s&&!s.startsWith('#')).map((s,i)=>{
    const [utc,kind,scene,id,name,n,state,note]=s.split(' | ')
    return {i,ms:Date.parse(utc),kind,scene,id:idOf(id),name,n,state,note:note??''}
  })
  const p=rows.filter(x=>x.id===spent.parent&&x.scene==='SPACECENTER')
  const [first,replay]=p.filter(x=>x.kind==='ARRIVED')
  const load=one(p.filter(x=>x.kind==='LOADED'),'initial roster load')
  const swap=one(p.filter(x=>x.kind==='SWAPPED'),'applied roster replay')
  need(p.length===4&&first&&replay&&first.i<load.i&&first.i<replay.i&&load.i<swap.i&&replay.i<swap.i,
       'expected initial load and second arrival before swap')
  need(p.every((x,i)=>x.ms>=(i?p[i-1].ms:start))&&[load,swap].every(x=>x.n==='17'&&x.state==='PRELAUNCH'&&x.name==='NSP Tandem Lab'),
       'wrong roster time or spacecraft')
  need(/\bforceReload=True senderReason=Flight ready$/.test(first.note)&&
       /\bgameTime=0\.00 forceReload=False$/.test(replay.note),'wrong replay reason or stamp')
  for(const [id,reason] of [[spent.parent,'Part decoupled'],[spent.child,'Part decoupled (new vessel)']]){
    need(rows.some(x=>x.id===id&&x.scene==='FLIGHT'&&x.kind==='ARRIVED'&&x.i>swap.i&&x.ms>=swap.ms&&
      x.note.endsWith(' forceReload=False senderReason='+reason)),'missing linked in-flight snapshot')
  }
  return {initialToReplayMs:replay.ms-first.ms,replayToSwapMs:swap.ms-replay.ms}
}

export function checkOrigin(log,spent){
  const rows=lines(log)
  const markers=rows.flatMap((s,i)=>s.includes('NSP spent origin ')?[{i,line:s.split('NSP spent origin ')[1].trim()}]:[])
  const [periodic,capture,swap,loaded,linked]=markers
  need(markers.length===5&&periodic.line==='periodic'&&capture.line==='captured n=17'&&
    swap.line==='swap n=17 changed=17'&&/^loaded n=17 stale=(True|False)$/.test(loaded.line),
    'incomplete origin chain or unexpected extra origin')
  const link=/^linked n=17 part=(\d+) wire=(\d+) local=(\d+)$/.exec(linked.line)
  need(link&&link[1]===spent.part&&link.slice(1).every(id32)&&
    linked.i<rows.findIndex(l=>l.includes('NSP spent split ')),'wrong or late decoupler link')
  // Require all KSP remaps within this particular capture. Cloning the
  // booster during the later split can produce another 12 similar lines.
  const remaps=rows.slice(capture.i+1,swap.i).filter(s=>s.includes('ProtoPartSnapShot persistentId changed'))
  need(remaps.length===17,'missing or extra preflight remap')
  const ids=new Map(),local=new Set(),vessels=new Set()
  for(const line of remaps){
    const m=/\[FlightGlobals\]: ProtoPartSnapShot persistentId changed from (\d+) to (\d+)\. Vessel persistentId (\d+)$/.exec(line.trim())
    need(m&&m.slice(1).every(id32),'invalid remap')
    ids.set(m[1],m[2]);local.add(m[2]);vessels.add(m[3])
  }
  need(ids.size===17&&local.size===17&&vessels.size===1&&![...local].some(x=>ids.has(x)),'duplicate, mixed or aliased remaps')
  need(ids.get(link[2])===link[3],'wire ID not linked to its own remap')
  return {remapped:17,staleAtLoad:loaded.line.endsWith('True'),linked:true}
}

// A Kerbin-only flight must not advance Moho's progress nodes. Scope
// non-finite checks to orbital vectors: unrelated DiscoveryInfo values
// can legitimately be reported as Infinity by Luna's sanitizer.
export function orbitFailures(logs){
  const issues=[]
  for(const role of Object.keys(roles))for(const [i,line] of lines(logs[role]).entries()){
    for(const [,vector,coords] of line.matchAll(/\b(rPos|rVel)\s*[:=]\s*[\[(]([^\])\r\n]*)[\])]/gi)){
      if(/\b(?:NaN|Inf(?:inity)?)\b/i.test(coords))issues.push({role,line:i+1,reason:'nonfinite-'+vector})
    }
    if(/\[Progress Node (?:Reached|Complete(?:d)?)\]\s*:\s*Moho\b/i.test(line))
      issues.push({role,line:i+1,reason:'unexpected-Moho-progress'})
  }
  return issues
}

export function auditRegistration(data){
  const spent=auditSpent(data)
  const orbit=orbitFailures(data.logs)
  const failures=[...spent.failures,...spent.missing,...orbit.map(x=>x.role+'.'+x.reason+'@'+x.line)]
  if(!spent.ok||spent.diagnostic!=='applied'||spent.partition?.join(',')!=='17,5,12')failures.push('spent')
  if(data.meta?.Role!=='C'||data.meta.ReplayRegistration!==true||
    [data.A,data.B].some(s=>/\sREGISTRATION\s/.test(s)))failures.push('unexpected registration role')
  if(!/\bSending NSP_KSPC [1-9]\d* vessels\b/.test(data.host))failures.push('no server roster reply')
  const attempt=fn=>{
    try{return fn()}catch(e){failures.push(e.message);return null}
  }
  const request=attempt(()=>checkRequest(data.C,spent))
  const swap=attempt(()=>checkSwap(data.sync,data.meta,spent))
  const origin=attempt(()=>checkOrigin(data.logs.C,spent))
  return {ok:failures.length===0,request,swap,origin,receipts:spent.receipts,diagnostic:spent.diagnostic,failures}
}

export function checkRegistration(data){
  const result=auditRegistration(data)
  need(result.ok,result.failures.join(','))
  return result
}

if(process.argv[1]&&pathToFileURL(process.argv[1]).href===import.meta.url){
  try{
    const [flag,folder,...extra]=process.argv.slice(2)
    need(flag==='--round'&&folder&&!extra.length,'node check-registration.mjs --round <network folder>')
    const report=auditRegistration(readRegistration(folder))
    console.log(JSON.stringify(report,null,2))
    if(!report.ok)process.exitCode=1
  }catch(e){console.error(e.message);process.exitCode=1}
}
