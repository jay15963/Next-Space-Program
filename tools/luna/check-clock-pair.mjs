// Offline v3 traces from two processes sharing the same QPC on one PC.
// The second token of CLOCK is local UT. clock= is a delivered host sample.
import {readFileSync} from 'node:fs'
import {pathToFileURL} from 'node:url'

const tick=.02, min=.85, max=1.20, gap=1, eps=1e-7
const need=(ok,s)=>{if(!ok)throw Error(s)}
const q=x=>Number(x.toFixed(4)),ms=x=>Math.round(x*10000)/10
const fields=line=>Object.fromEntries([...line.matchAll(/(?:^|\s)(\w+)=([^\s]+)/g)].map(m=>[m[1],m[2]]))
const guid=s=>/^[a-f0-9]{32}$/.test(s)
const positive=x=>/^[1-9]\d*$/.test(x)
function lower(rows,t){
  let a=0,b=rows.length
  while(a<b){const m=(a+b)>>>1;if(rows[m].at<t)a=m+1;else b=m}
  return a
}
function closest(rows,t){
  const j=lower(rows,t)
  return !j?rows[0]:!rows[j]||t-rows[j-1].at<=rows[j].at-t?rows[j-1]:rows[j]
}
function read(text,role,stop=Infinity){
  const all=[],keys=[],go=[],hits=[],drift=[]
  let prev=null,periodic=null
  for(const line of text.split(/\r?\n/)){
    const m=/^(\d+(?:\.\d+)?) (CLOCK|HOLD|GO|SEP-HIT|STKEY|DRIFT|UT=[0-9.]+) (.*)$/.exec(line)
    if(!m)continue
    const at=+m[1],kind=m[2],payload=m[3]
    if(at>stop+2)break
    if(kind.startsWith('UT=')){periodic={ut:+kind.slice(3),paused:payload.includes('paused=True')};continue}
    if(kind==='GO'){go.push({...fields(payload),at});continue}
    if(kind==='SEP-HIT'){
      const e=fields(payload)
      if(e.edge==='in'){
        hits.push({...e,at})
        if(role==='B')stop=Math.min(stop,at)
      }
      continue
    }
    if(kind==='STKEY'||kind==='DRIFT'){
      const e=fields(payload)
      if(kind==='DRIFT'){drift.push(at);continue}
      if(e.role===role&&Number.isFinite(+e.ut))keys.push({...e,key:payload.split(' ',1)[0],at,ut:+e.ut})
      continue
    }
    const e=fields(payload),ut=+payload.split(' ',1)[0]
    need(Number.isFinite(ut)&&e.role===role&&(!prev||at>=prev.at),role+' malformed or unordered clock at '+at)
    const hold=kind==='HOLD'||e.link==='True'||+e.scale===0||periodic?.ut===ut&&periodic.paused
    prev={at,ut,hold,kind,role,focus:e.focus,session:e.session,serial:e.serial,rate:+e.rate,scale:+e.scale,
      n:+e.n,scene:e.scene,link:e.link,incident:e.incident}
    all.push(prev);periodic=null
  }
  return {all,go,hits,keys,drift,role}
}
function estimate(d){
  const underOneTick=Math.abs(d)<tick-eps
  return {deltaMs:underOneTick?0:Math.sign(d)*Math.round(Math.abs(d)/tick)*20,underOneTick}
}
function summarize(points){
  const bySize=[...points].sort((a,b)=>Math.abs(a.d)-Math.abs(b.d))
  const peak=bySize.at(-1)
  if(!peak)return {pairs:0,peak:null}
  return {pairs:points.length,p95AbsMs:estimate(Math.abs(bySize[Math.ceil(points.length*.95)-1].d)).deltaMs,
    peak:{...estimate(peak.d),...peak.detail}}
}
function track(input,go,hit){
  const {all,role}=input,start=go.at,end=hit.at
  const l=lower(all,start),r=lower(all,end)
  const rows=all.slice(Math.max(0,l-(all[l]?.at===start?0:1)),r+1)
  need(rows.length>=2,role+' insufficient CLOCK samples')
  const session=rows[0].session
  const samples=rows.filter(x=>x.at>=start&&x.at<=end)
  const jumps=[],gaps=[],holds=[],stalls=[],slow=[],bad=[],intervals=[]
  let longest=0,largest=null
  for(let i=0;i<rows.length;i++){
    const x=rows[i],a=rows[i-1]
    need(positive(x.session)&&session===x.session&&positive(x.serial)&&
      (!a||BigInt(a.serial)<=BigInt(x.serial)),role+' session or order changed at '+x.at)
    x.valid=!x.hold&&x.scene==='FLIGHT'&&x.role===role&&x.focus===go.id&&x.n===2&&x.rate===1&&
      x.link==='False'&&x.incident==='0'&&x.scale>0&&x.scale<=max+.001
    if(x.hold)holds.push({at:x.at,kind:x.kind,link:x.link,scale:x.scale})
    else if(!x.valid)bad.push(x.at)
    if(!a)continue
    const dt=x.at-a.at,du=x.ut-a.ut
    need(dt>0,role+' ambiguous simultaneous CLOCK entries')
    const upper=dt*max+tick+.00013
    const info={from:a.at,to:x.at,wallMs:ms(dt),utMs:ms(du),nominalMaxMs:Math.ceil(upper*1000)}
    longest=Math.max(longest,dt)
    if(dt>gap+eps)gaps.push(info)
    if(!largest||du>largest.utMs/1000+eps)largest=info
    // Sparse wall-time snapshots do not prove a clock correction. Flag an
    // excursion, then check the wider interval for ordinary frame catch-up.
    let usable=x.valid&&a.valid&&dt<=gap+eps
    if(usable&&Math.abs(du)<eps)stalls.push(info)
    if(usable&&du+tick+.00013<min*dt)slow.push(info)
    if(du<0||du>upper+eps){
      const left=rows[i-2],right=rows[i+1]
      const bounded=!!(left&&right&&a.at-left.at<=gap&&right.at-x.at<=gap&&
        !left.hold&&!right.hold&&right.ut-left.ut<=max*(right.at-left.at)+tick+.00013)
      jumps.push({...info,reverse:du<0,adjacentEnvelopeFits:bounded})
      usable=false
    }
    intervals.push(usable)
  }
  function at(t){
    const i=lower(rows,t),a=rows[i-1],b=rows[i]
    if(b?.at===t)return b.valid?{ut:b.ut,spanMs:0}:null
    if(!a||!b||!intervals[i-1])return null
    const dt=b.at-a.at
    return {ut:a.ut+(b.ut-a.ut)*(t-a.at)/dt,spanMs:ms(dt)}
  }
  return {rows,samples,session,at,report:{session,samples:samples.length,maxGapMs:ms(longest),
    gaps,holds,invalid:bad,stationary:stalls,slowIntervals:slow.length,largestObservedStep:largest,
    outsideNominalEnvelope:jumps,driftGuard:input.drift.filter(x=>start<=x&&x<=end).length}}
}
function evidence(e){return e?{qpc:e.at,ut:e.ut,key:e.key}:null}
export function audit(bText,cText){
  const b=read(bText,'B')
  need(b.go.length===1&&b.hits.length===1,'expected a single GO and SEP-HIT edge=in on B')
  const go=b.go[0],hit=b.hits[0]
  need(guid(go.id)&&go.id===hit.id&&hit.at>go.at,'mismatched GO and separation')
  const c=read(cText,'C',hit.at)
  const B=track(b,go,hit),C=track(c,go,hit)
  need(B.session!==C.session,'mixed sessions')
  const ticks=[...new Set([go.at,hit.at,...B.samples.map(x=>x.at),...C.samples.map(x=>x.at)])].sort((a,b)=>a-b)
  const point=t=>{
    const a=B.at(t),b=C.at(t)
    return a&&b?{d:b.ut-a.ut,detail:{qpc:q(t),spanBms:a.spanMs,spanCms:b.spanMs}}:null
  }
  const knots=[],missing=[]
  for(let i=0;i<ticks.length;i++){
    const t=ticks[i],prev=ticks[i-1],x=point(t)
    if(x)knots.push(x)
    if(i&&!point((prev+t)/2)){
      if(missing.at(-1)?.to===prev)missing.at(-1).to=t
      else missing.push({from:prev,to:t})
    }
  }
  // Linear interpolation reaches the largest absolute discrepancy on a knot
  // of either clock, not necessarily at a sample from B alone.
  const pairs=new Map()
  for(const [first,other] of [[B,C],[C,B]]){
    for(const x of first.samples){
      const y=closest(other.samples,x.at)
      if(!x.valid||!y?.valid||Math.abs(y.at-x.at)>.1+eps)continue
      const a=first===B?x:y,c=first===B?y:x
      const low=Math.min(a.at,c.at),high=Math.max(a.at,c.at)
      if(missing.some(z=>z.from<high&&z.to>low))continue
      pairs.set(a.at+'/'+c.at,{d:c.ut-a.ut,detail:{qpcB:a.at,qpcC:c.at,qpcSkewMs:ms(c.at-a.at)}})
    }
  }
  function incident(t){
    const p=point(t),a=closest(B.rows,t),b=closest(C.rows,t)
    const nearest=a?.valid&&b?.valid&&Math.max(Math.abs(a.at-t),Math.abs(b.at-t))<=.5+eps&&p?
      {B:evidence(a),C:evidence(b),qpcSkewMs:ms(b.at-a.at),rawUT:estimate(b.ut-a.ut)}:null
    return {qpc:t,nearest,interpolated:p?{...estimate(p.d),...p.detail}:null}
  }
  const simultaneous=[...pairs.values()].filter(x=>Math.abs(x.detail.qpcSkewMs)<=20)
  const activation=b.keys.find(x=>x.session===B.session&&x.key==='activate'&&x.frame===hit.frame&&
    x.id===go.id&&x.at<=hit.at&&hit.at-x.at<=tick)
  const reply=closest(c.keys.filter(x=>x.session===C.session&&x.id===go.id),hit.at)
  const corroboration=activation&&reply&&Math.max(Math.abs(reply.at-hit.at),Math.abs(reply.at-activation.at))<=tick?
    {B:evidence(activation),C:evidence(reply),qpcSkewMs:ms(reply.at-activation.at),...estimate(reply.ut-activation.ut)}:null
  const duration=hit.at-go.at,uncovered=missing.reduce((sum,z)=>sum+z.to-z.from,0)
  const start=incident(go.at),separation=incident(hit.at)
  const complete=missing.length===0&&!!start.interpolated&&!!separation.interpolated&&knots.length>1
  return {coverageComplete:complete,policy:{sign:'C - B',resolutionMs:20,maxClockGapMs:1000,scope:'B GO to B SEP-HIT edge=in',
      interpretation:'Local UT delta rounded to 20 ms. Raw nearest samples include wall-time skew. Coverage alone is not proof of synchronization.'},
    id:go.id,durationMs:ms(duration),B:B.report,C:C.report,missing,uncoveredMs:ms(uncovered),
    nearestWithin20ms:summarize(simultaneous),nearestWithin100ms:summarize([...pairs.values()]),
    interpolated:summarize(knots),start,separation,stageKeyCrosscheck:corroboration}
}
if(process.argv[1]&&import.meta.url===pathToFileURL(process.argv[1]).href){
  try{
    need(process.argv.length===4,'usage: node check-clock-pair.mjs <T-B.log> <T-C.log>')
    const result=audit(...process.argv.slice(2).map(p=>readFileSync(p,'utf8')))
    console.log(JSON.stringify(result,null,2))
    if(!result.coverageComplete)process.exitCode=1
  }catch(e){console.error(e.message);process.exitCode=2}
}
