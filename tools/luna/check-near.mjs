// node check-near.mjs B.log C2.log
// Only compares PAIR telemetry from the same return. No wall-clock alignment,
// interpolation, time shifting or movement thresholds. Positions in metres.
import { readFileSync } from 'node:fs'
import { pathToFileURL } from 'node:url'
import assert from 'node:assert/strict'

const tick=20_000_000, rad=Math.PI/180
const guid=/^[0-9a-f]{32}$/i, positive=/^[1-9]\d*$/
const round=x=>+x.toFixed(7)
function ns(s){
  assert(/^\d+\.\d{9}$/.test(s),'Expected UT with nine decimal places')
  return BigInt(s.replace('.',''))
}
function num(s){
  assert(/^-?\d+(\.\d+)?$/.test(s) && Number.isFinite(+s),'Non-finite or missing telemetry')
  return +s
}
function bit(s){
  assert(s==='True'||s==='False','Expected a boolean')
  return s==='True'
}
function vector(s){
  if(s==='NA')return null
  const p=s.split(',').map(num)
  assert(p.length===3 && Math.abs(p[0])<=90 && Math.abs(p[1])<=360,'Malformed surface coordinate')
  return p
}
// QPC stamps are comparable only within this single-machine lab. They order
// the two witnesses; all position comparisons below use only game UT.
const waits=new Set(('clock roster missing-sample unexpected-landing no-delivery identity '+
  'pilot-not-ready barrier waiting-for-arm flight-not-loaded locks upper-proof coast-proof').split(' '))
export function auditResume(bText,cText){
  const errors=new Set(),bad=s=>errors.add(s)
  const summary={B:{count:0,reasons:{}},C:{count:0,reasons:{}}}
  function read(text,role){
    const list=[]
    let last=-1,moving=false,armed=false
    for(const line of text.split(/\r?\n/)){
      const event=/^(\d+(?:\.\d+)?) (NEAR RESUME BLOCKED|RELIEF PROOF|PAIR START|PAIR CANCEL|PAIR ERROR|cmd resume|QUEUED resume|BLOCK|HOLD|CLOCK|PAIR (?:MISS|\d+\.\d+))(?: |$)/.exec(line)
      if(!event){
        if(/\b(?:NEAR RESUME BLOCKED|RELIEF PROOF|QUEUED resume|cmd resume)\b/.test(line))
          bad(role+' malformed resume evidence')
        continue
      }
      const wall=+event[1],kind=event[2]
      if(kind==='CLOCK' && (!armed||moving))continue
      if(/^PAIR (?:MISS|\d)/.test(kind)){
        if(moving)continue
        moving=true
      }
      if(kind==='PAIR START')armed=true
      if(wall<last)bad(role+' out-of-order evidence')
      last=wall
      const f=Object.create(null)
      for(const [,name,value] of line.matchAll(/ (\w+)=([^ ]*)/g)){
        if(name in f)bad(role+' duplicate evidence field')
        f[name]=value
      }
      if(kind==='NEAR RESUME BLOCKED'){
        const detail=summary[role],reason=waits.has(f.reason)?f.reason:'unknown'
        detail.count++;detail.reasons[reason]=(detail.reasons[reason]??0)+1
        if(reason==='unknown')bad(role+' unknown wait reason')
      }
      if(kind==='BLOCK')bad(role+' explicit refusal: '+line.slice(event[0].length))
      if(kind==='PAIR ERROR')bad(role+' PAIR probe failed')
      list.push({kind,wall,f,line,index:list.length})
    }
    return list
  }
  const B=read(bText,'B'),C=read(cText,'C')
  const queued=B.filter(e=>e.kind==='QUEUED resume'),cmd=B.filter(e=>e.kind==='cmd resume')
  if(queued.length!==1||cmd.length!==1||C.some(e=>e.kind==='QUEUED resume'||e.kind==='cmd resume'))
    bad('Expected exactly one command and one queued resume from B')
  const q=queued[0]
  function witness(events,role){
    const start=events.findLast(e=>e.kind==='PAIR START')
    if(!start){bad(role+' missing PAIR START');return}
    const expected=start.f
    const same=f=>f.incident===expected.incident && f.warning===expected.warning
    // A timed-out guest may leave the roster before either proof is offered.
    // Only a leading, continuously frozen 2 -> 1 transition on the host can
    // supersede that initial warning. All subsequent checks use the new one.
    function initialWarning(){
      if(role!=='B'||events[0]?.kind!=='HOLD'||same(events[0].f))return 0
      const prior=events[0].f
      if(!guid.test(prior.focus)||prior.focus===expected.booster||
         !positive.test(prior.warning)||!positive.test(prior.rev)||
         (BigInt(prior.warning)+1n).toString()!==expected.warning)return 0
      let serial=0n
      for(const {kind,f,line,index} of events){
        if(kind!=='HOLD'||f.role!==role||f.incident!==expected.incident||f.session!==expected.session||
           f.readyFrames!=='0'||f.scale!=='0.000'||f.rate!=='0'||f.link!=='False'||f.fresh!=='True'||
           f.scene!=='FLIGHT'||f.focus!==prior.focus||f.total!=='1'||f.clock!==prior.clock||
           line.split(' ')[2]!==f.clock||!/^\d+\.\d{6}$/.test(f.clock)||
           !(Math.abs(+f.clock-expected.base)<=.00000051)||!positive.test(f.serial))return 0
        const stamp=BigInt(f.serial)
        if(same(f))return f.n==='1'&&stamp>serial&&
          f.rev===(BigInt(prior.rev)+1n).toString()?index:0
        if(f.n!=='2'||f.rev!==prior.rev||f.warning!==prior.warning||stamp<serial)return 0
        serial=stamp
      }
      return 0
    }
    const initial=initialWarning()
    if(initial)summary[role].supersededHolds=initial
    let active=false,paired=false,released=false
    for(const e of events){
      const {kind,f}=e
      const before=q && (role==='B'?e.index<q.index:e.wall<q.wall)
      // B can order its own rows with identical timestamps. Across processes
      // a rounded QPC tie cannot prove whether a change preceded the click.
      if(role==='C' && e.wall===q?.wall && kind!=='HOLD')bad(role+' ambiguous evidence at queued resume')
      if(kind==='PAIR CANCEL'){
        if(!before)bad(role+' late cancellation')
        active=paired=false
        continue
      }
      if(kind==='PAIR START'){
        if(!before||f.role!==role||f.incident!==expected.incident||f.session!==expected.session||
          f.base!==expected.base||f.booster!==expected.booster)bad(role+' changed or late start')
        paired=e===start;active=false
      }
      if(kind==='NEAR RESUME BLOCKED'||kind==='HOLD'){
        if((!same(f)&&e.index>=initial)||f.role!==role||f.session!==expected.session)bad(role+' wait or hold changed context')
        if(released)bad(role+' pause after release')
        if(kind==='NEAR RESUME BLOCKED'){
          if(!before)bad(role+' blocked at or after queued resume')
          active=paired=false
        }
      }
      if(kind==='RELIEF PROOF'){
        if(f.role!==role || !['True','False'].includes(f.active))bad(role+' ambiguous proof')
        const reset=f.active==='False' && f.incident==='0' && f.warning==='0'
        if(!same(f)&&!reset)bad(role+' changed witness context')
        if(before){
          if(reset)bad(role+' released before queued resume')
          active=paired && f.active==='True' && same(f)
        }else if(reset)released=true
        else if(released)bad(role+' proof after release')
      }
      if(kind==='CLOCK'||/^PAIR (?:MISS|\d)/.test(kind)){
        if(before)bad(role+' motion before queued resume')
        if(kind==='CLOCK' && (f.incident!=='0'||f.warning!=='0'||f.session!==expected.session||
          f.role!==role))bad(role+' release changed context')
        released=true
      }
    }
    if(!paired||!active)bad(role+' missing current proof at queued resume')
    return expected
  }
  const b=witness(B,'B'),c=witness(C,'C')
  if(b && c && (b.session===c.session ||
    !['base','booster','incident','warning'].every(k=>b[k]===c[k])))bad('Mismatch between the two interrupted flights')
  if(q && b){
    const f=q.f
    if(f.role!=='B'||f.both!=='True'||!positive.test(f.frames)||+f.frames<2||
        f.incident!==b.incident||f.warning!==b.warning)bad('Invalid queued confirmation')
    if(!cmd[0]||cmd[0].index>=q.index||
        cmd[0].line.trim().split(/\s+/).slice(1).join(' ')!=='cmd resume '+b.incident+' '+b.warning)
      bad('Mismatched explicit resume command')
  }
  return {valid:!errors.size,waits:summary,errors:[...errors]}
}
// Body-fixed chord. The haversine avoids cancellation for short baselines
// and handles the longitude wrap. up is the projection on the pilot radial.
export function delta(p,q,R){
  const x=p[0]*rad,y=q[0]*rad,a=R+p[2],b=R+q[2]
  assert(a>0 && b>0,'Impossible centre radius')
  const h=Math.min(1,Math.sin((y-x)/2)**2+Math.cos(x)*Math.cos(y)*Math.sin((q[1]-p[1])*rad/2)**2)
  const alt=q[2]-p[2]
  return {alt,up:alt-2*b*h,side:2*b*Math.sqrt(h*(1-h)),distance:Math.sqrt(alt*alt+4*a*b*h)}
}
function parse(log,role,issue,count){
  const data={pre:new Map(),post:new Map()}
  const latest={pre:0,post:0}
  let start,end,last=-1,miss=0
  for(const line of log.split(/\r?\n/)){
    if(!line.includes(' PAIR '))continue
    const [wall,,kind,...tokens]=line.trim().split(/\s+/)
    assert(num(wall)>=last,'Out-of-order wall stamp');last=+wall
    const fields=Object.create(null)
    for(const t of tokens){
      if(!t.includes('='))continue
      const i=t.indexOf('='),name=t.slice(0,i)
      assert(!(name in fields),'Duplicate field')
      fields[name]=t.slice(i+1)
    }
    const f=fields
    if(kind==='CANCEL'){
      assert(start && !end && !data.pre.size && !data.post.size && !miss &&
        tokens.join(' ')==='stale proof','Late or unexpected cancellation')
      start=null
      continue
    }
    assert(kind!=='ERROR','PAIR probe failed')
    if(kind==='START'){
      assert(!start && f.role===role && guid.test(f.booster) &&
        positive.test(f.session) && positive.test(f.incident) && positive.test(f.warning),'Invalid PAIR START')
      start={...f,base:ns(f.base)}
      continue
    }
    assert(start && !end,'PAIR outside its declared interval')
    if(kind==='END'){ end=f;continue }
    if(kind==='MISS'){
      miss++
      const age=Number(ns(tokens[0])-start.base)
      if(age<=tick*count+1000)issue(role+' explicit MISS',f.k)
      continue
    }
    assert(f.role===role && (f.phase==='pre'||f.phase==='post') &&
      positive.test(f.k) && positive.test(f.frame) && guid.test(f.id) && ['5','12'].includes(f.n),
      'Unexpected PAIR kind, role or identity')
    const k=+f.k, at=Number(ns(kind)-start.base), frame=+f.frame
    assert(Number.isSafeInteger(k)&&Number.isSafeInteger(at)&&Number.isSafeInteger(frame),'Invalid time or index')
    const stream=data[f.phase], key=+f.n
    if(!stream.has(k)){
      if(k!==latest[f.phase]+1)issue(role+' '+f.phase+' index gap',k)
      latest[f.phase]=k
      stream.set(k,{at,frame,k,valid:true})
    }
    const row=stream.get(k)
    if(row[key] || row.at!==at || row.frame!==frame || k!==latest[f.phase]){
      row.valid=false;issue(role+' duplicate or inconsistent pair',k)
    }
    const active=bit(f.active),loaded=bit(f.loaded),packed=bit(f.packed)
    const point={id:f.id,root:f.root,active,loaded,packed,body:f.body,R:num(f.R),
      h:num(f.h),agl:num(f.agl),v:num(f.v),com:vector(f.com),pos:vector(f.pos),phys:vector(f.phys)}
    if(!row[key])row[key]=point
    if(num(f.dt)!==.02 || active!==(key===(role==='B'?5:12)) ||
       (key===12)!==(f.id===start.booster) || f.body!=='Kerbin' || point.R<=0){
      row.valid=false;issue(role+' wrong identity, step or body',k)
    }
  }
  assert(start,'Missing PAIR START')
  if(!end)issue(role+' missing END',0)
  else {
    const elapsed=Number(ns(end.ut)-start.base)
    if(+end.post!==data.post.size || +end.k!==data.pre.size || end.k!==end.post ||
      +end.miss!==miss || elapsed<tick*count-1000 || elapsed!==data.post.get(+end.k)?.at)issue(role+' END mismatch',0)
  }
  for(const phase of ['pre','post']){
    let prev
    const stream=data[phase]
    for(const row of stream.values()){
      if(!row[5]||!row[12]){
        row.valid=false;issue(role+' '+phase+' missing vessel',row.k)
      }
      if(prev && (row.at<=prev.at || row.frame<prev.frame)){
        row.valid=false
        if(row.at===prev.at)prev.valid=false
        issue(role+' '+phase+' repeated or backwards',row.k)
      }
      prev=row
    }
  }
  return {start,...data}
}
function index(view,role,issue,count){
  const map=new Map()
  let offset
  for(const row of view.post.values()){
    const i=Math.round(row.at/tick)
    if(i>count)continue
    if(offset===undefined)offset=row.k-i
    if(!(offset===0||offset===1)||i<0||i+offset!==row.k||Math.abs(row.at-i*tick)>1000){
      issue(role+' off-cadence post',row.k);row.valid=false
    }
    if(!i)continue
    if(map.has(i)){issue(role+' duplicate UT',row.k);map.set(i,null);continue}
    map.set(i,row)
  }
  return map
}
function timing(rows,count){
  let prev,min=Infinity,max=-Infinity,drift=0,sameFrame=0
  for(const row of rows.values()){
    if(row.at>tick*count+1000)continue
    if(prev){
      const dt=row.at-prev.at
      min=Math.min(min,dt);max=Math.max(max,dt)
      if(row.frame===prev.frame)sameFrame++
    }
    drift=Math.max(drift,Math.abs(row.at-Math.round(row.at/tick)*tick))
    prev=row
  }
  return {minStepNs:Number.isFinite(min)?min:null,maxStepNs:Number.isFinite(max)?max:null,
    maxGridErrorNs:drift,sameRenderFrame:sameFrame}
}
function peak(rows,pick){
  let best
  const values=[]
  for(const row of rows){
    const v=pick(row)
    if(v===null || v===undefined)continue
    assert(Number.isFinite(v),'Invalid measurement')
    const magnitude=Math.abs(v)
    values.push(magnitude)
    if(!best || magnitude>best.max)best={max:magnitude,signed:v,t:row.at/1e9}
  }
  if(!best)return null
  values.sort((x,y)=>x-y)
  return {n:values.length,max:round(best.max),signed:round(best.signed),at:best.t,
    median:round((values[Math.floor((values.length-1)/2)]+values[Math.floor(values.length/2)])/2),
    p95:round(values[Math.ceil(.95*values.length)-1])}
}
function usable(r){
  return r?.valid && [r[5],r[12]].every(p=>p?.loaded && p.pos && p.com && positive.test(p.root))
}
function screen(view,pilot,n){
  const q=view[n],p=pilot[n]
  const com=delta(p.com,q.com,p.R),pos=delta(p.pos,q.pos,p.R)
  return {alt:q.h-p.h,com,pos,physical:p.phys&&q.phys?delta(p.phys,q.phys,p.R):null,
    pilot:p.h,remote:q.h,packed:p.packed||q.packed}
}
function summary(rows,role){
  const chosen=rows.map(row=>({at:row.at,i:row.i,...row[role]}))
  const altitude=peak(chosen,s=>s.alt)
  const atMax=chosen.findIndex(s=>s.at/1e9===altitude?.at)
  const p=chosen[atMax],prev=chosen[atMax-1],next=chosen[atMax+1]
  const bySecond=Array.from({length:15},(_,s)=>peak(chosen.filter(r=>r.i>50*s && r.i<=50*(s+1)),r=>r.alt)?.max??null)
  return {altitude,bySecond,
    atPeak:p?{remote:round(p.remote),pilot:round(p.pilot),packed:p.packed,
      comAltitude:round(p.com.alt),rootAltitude:round(p.pos.alt),physicalAltitude:p.physical?round(p.physical.alt):null}:null,
    packedAltitude:peak(chosen.filter(s=>s.packed),s=>s.alt),
    dynamicAltitude:peak(chosen.filter(s=>!s.packed),s=>s.alt),
    com3d:peak(chosen,s=>s.com.distance),comAltitude:peak(chosen,s=>s.com.alt),
    lateral:peak(chosen,s=>s.com.side),root3d:peak(chosen,s=>s.pos.distance),
    physical3d:peak(chosen,s=>s.physical?.distance),
    // Neighbouring pilot motion at the same-UT error peak. This never
    // replaces the error with one from a better-fitting delayed timeline.
    movementAtPeak:p?{previous:prev?.i===p.i-1?round(p.pilot-prev.pilot):null,
      next:next?.i===p.i+1?round(next.pilot-p.pilot):null}:null}
}
// Relative vertical motion in the first complete 20 ms steps after +1 s.
// Keep the two representations separate. Never bridge an unloaded tick or
// substitute stored centres for physical ones on a packed vessel.
function transition(rows,field){
  const moves=[]
  for(let j=1;j<rows.length;j++){
    const r=rows[j],prev=rows[j-1]
    if(r.i<51 || r.i>62 || prev.i!==r.i-1)continue
    const B=r.gap.B[field]-prev.gap.B[field],C=r.gap.C[field]-prev.gap.C[field]
    moves.push({i:r.i,at:r.at,from:prev.at/1e9,to:r.at/1e9,B:round(B),C:round(C),difference:round(C-B)})
  }
  return {complete:moves.length===12,steps:moves.length,
    release:moves.find(m=>m.i===53)??null,
    guest:peak(moves,m=>m.C),disagreement:peak(moves,m=>m.difference)}
}
export function measure(bText,cText,count=750){
  assert(count===750 || count===800,'Use a 15 or 16 second audit')
  const resume=auditResume(bText,cText)
  if(!resume.valid) return {resume,coverage:{complete:false,expected:count,post:0,pre:0}}
  const issues=Object.create(null)
  const issue=(why,k)=>{
    const ref=issues[why]??={count:0,first:k}
    ref.count++
  }
  const b=parse(bText,'B',issue,count),c=parse(cText,'C',issue,count)
  assert(b.start.session!==c.start.session &&
    ['base','booster','incident','warning'].every(k=>b.start[k]===c.start[k]),'Mismatch between the two interrupted flights')
  const bi=index(b,'B',issue,count),ci=index(c,'C',issue,count), rows=[],preRows=[],steps=[]
  let identity=null
  for(let i=1;i<=count;i++){
    const x=bi.get(i),y=ci.get(i)
    if(!usable(x)||!usable(y)){issue('incomplete post',i);continue}
    if(x.at!==y.at){issue('different post UT',i);continue}
    const signature=r=>[r[5].id,r[12].id,r[5].root,r[12].root,r[5].R,r[12].R].join('/')
    identity??=signature(x)
    if(signature(x)!==identity || signature(y)!==identity || x[5].R!==x[12].R || x[5].root===x[12].root){
      issue('changed identity or radius',i);continue
    }
    if([x,y].some(r=>[r[5],r[12]].some(p=>!p.packed&&!p.phys)))issue('missing dynamic centre',i)
    const xb=b.pre.get(x.k),yc=c.pre.get(y.k)
    if(usable(xb)&&usable(yc)&&signature(xb)===identity&&signature(yc)===identity&&xb.at===yc.at){
      const dt=x.at-xb.at
      if(dt<0 || (dt!==0 && Math.abs(dt-tick)>1000))issue('invalid pre-post interval',i)
      else {
        const pre={at:xb.at,B:xb[12].h-yc[12].h,C:yc[5].h-xb[5].h}
        preRows.push(pre)
        steps.push({at:x.at,dt,B:(x[12].h-y[12].h)-pre.B,C:(y[5].h-x[5].h)-pre.C})
      }
    } else issue('incomplete or unmatched pre',i)
    const dist=r=>delta(r[5].com,r[12].com,r[5].R).distance
    const gap=r=>({centres:r[5].com[2]-r[12].com[2],roots:r[5].pos[2]-r[12].pos[2]})
    rows.push({at:x.at,i,B:screen(x,y,12),C:screen(y,x,5),separation:dist(x)-dist(y),gap:{B:gap(x),C:gap(y)}})
  }
  return {resume,coverage:{complete:rows.length===count && !Object.keys(issues).length,expected:count,
      post:rows.length,pre:preRows.length,first:rows[0]?.at/1e9||null,last:rows.at(-1)?.at/1e9||null,issues},
    timing:{B:timing(b.post,count),C:timing(c.post,count)},
    transition:{centres:transition(rows,'centres'),roots:transition(rows,'roots')},
    post:{B:summary(rows,'B'),C:summary(rows,'C'),separationDifference:peak(rows,r=>r.separation)},
    pre:{B:peak(preRows,r=>r.B),C:peak(preRows,r=>r.C)},
    phaseChange:{equalUt:steps.filter(s=>!s.dt).length,oneTick:steps.filter(s=>s.dt>0).length,
      B:peak(steps,r=>r.B),C:peak(steps,r=>r.C)}}
}
if(process.argv[1] && pathToFileURL(process.argv[1]).href===import.meta.url){
  try{
    assert(process.argv.length===4,'Use node check-near.mjs B.log C2.log')
    const result=measure(...process.argv.slice(2).map(f=>readFileSync(f,'utf8')))
    console.log(JSON.stringify(result,null,2))
    if(!result.coverage.complete)process.exitCode=1
  } catch(error){ console.error('Invalid PAIR trace:',error.message);process.exitCode=1 }
}
