// node check-step.mjs A37.log B37.log [A40.log B40.log]
// NEAR after the same HOLD. Internally use integer microseconds, never FPS.
import assert from 'node:assert/strict'
import {readFileSync} from 'node:fs'
import {pathToFileURL} from 'node:url'

const lo=160000, mid=800000, hi=1600000, width=80000
const us=x=>Math.round(+x*1e6), secs=x=>x/1e6, round=x=>+x.toFixed(5)
const fields=s=>Object.fromEntries([...s.matchAll(/ (\w+)=([^ ]+)/g)].map(m=>[m[1],m[2]]))
const keys=['up','roots','geom']

function trace(log,guest){
  assert(!/ ERROR | KINFAIL | STEPFAIL |resume blocked/.test(log),'Probe or resume failed')
  const lines=log.split(/\r?\n/)
  const holds=lines.filter(x=>x.includes(' HOLD '))
  assert(holds.length,'Missing HOLD')
  const last=holds.at(-1), h=fields(last), t0=us(last.split(' ')[2])
  const ids=h.ships?.split(',')||[], upper=ids.find(x=>x!==h.id)
  assert(t0>0 && +h.incident>0 && h.back==='True' && ids.length===2 && ids.includes(h.id)
    && ids.every(x=>/^[0-9a-f]{32}$/i.test(x)) && upper && h.id.slice(0,8)!==upper.slice(0,8),'Ambiguous hold')
  for(const s of holds){
    const p=fields(s)
    assert(p.id===h.id && p.incident===h.incident && us(s.split(' ')[2])===t0 && +p.scale===0,'Conflicting hold')
  }
  let start=lines.lastIndexOf(last)
  if(guest){
    // Pilot logs the command before the server acknowledges it. The same
    // frozen incident may therefore emit another HOLD while waiting.
    const commands=lines.filter(x=>/^\d+(?:\.\d+)? cmd resume\s*$/.test(x))
    assert(commands.length===1,'Exactly one guest resume command required')
    const resume=lines.indexOf(commands[0])
    const before=lines.findLastIndex((x,i)=>i<resume && x.includes(' HOLD '))
    assert(before>=0,'Resume before matching HOLD')
    for(const s of lines.slice(before,Math.max(start,resume)+1)){
      if(s.includes(' HOLD ')){
        const p=fields(s), ships=p.ships?.split(',')||[]
        assert(p.back==='True' && ships.length===2 && ids.every(id=>ships.includes(id)),
          'Resume outside the confirmed return')
      }
    }
    start=Math.max(start,resume)
    const moving=lines.findIndex(x=>/ (NEAR|KIN|STEP) \d/.test(x) && us(x.split(' ')[2])>t0)
    assert(moving>start,'Flight resumed before the command or final HOLD')
  }
  const rows=[],steps=[]
  const stepReady=lines.some(x=>x.endsWith(' STEPREADY'))
  let maxGap=0,com=0,repeated=0
  for(const s of lines.slice(start)){
    if(s.includes(' STEP ')){
      const [,,ut,remote]=s.split(' '), f=fields(s),t=us(ut)-t0
      assert(guest && stepReady && remote===upper.slice(0,8) && f.pilot===h.id.slice(0,8) &&
        f.packed==='True' && f.pilotPacked==='True','Unexpected STEP owner or packing')
      assert(t>0 && t<=1500000 && +f.m>=0 && +f.m<=1.500001 &&
        Math.abs(+f.up)<=+f.m+.000002 && (!steps.length || t>steps.at(-1).t),'Invalid STEP time or magnitude')
      steps.push({t,m:+f.m,up:+f.up})
    }
    if(!s.includes(' NEAR '))continue
    const [, , ut, a,b,frame]=s.split(' '),t=us(ut)-t0
    if(t<lo-width)continue
    assert(Number.isSafeInteger(t) && Number.isSafeInteger(+frame) && a===upper.slice(0,8) &&
      b===h.id.slice(0,8),'Invalid time, frame or vessel pair')
    const f=fields(s)
    // A missing rigidbody during initial loading is not a measurable centre.
    if(t<lo && !rows.length && !Number.isFinite(+f.geom))continue
    const row={t,frame:+frame}
    for(const key of [...keys,'a','b','r']){
      row[key]=+f[key]
      assert(Number.isFinite(row[key]) && (key==='up'||row[key]>=0),'Invalid '+key)
    }
    assert(Math.abs(row.up)<=row.r+.001,'Invalid vertical projection')
    com=Math.max(com,row.a,row.b,Math.abs(row.r-row.geom))
    const prev=rows.at(-1)
    if(prev){
      assert(row.frame===prev.frame+1 && t>=prev.t && t-prev.t<=width,'Missing frame or UT gap >80 ms')
      maxGap=Math.max(maxGap,t-prev.t)
      if(t===prev.t){
        assert(keys.every(k=>Math.abs(prev[k]-row[k])<.001),'Pose changed at fixed UT')
        ++repeated;prev.frame=row.frame;continue
      }
    }
    rows.push(row)
    if(t>=hi)break
  }
  assert(rows.length && rows[0].t<=lo && rows.at(-1).t>=hi,'Insufficient UT coverage')
  const peak=steps.reduce((a,b)=>b.m>a.m?b:a,{m:0})
  const step={installed:stepReady,samples:steps.length,peak:peak.m}
  if(steps.length){
    step.from=secs(steps[0].t);step.to=secs(steps.at(-1).t)
    step.peakAt=secs(peak.t);step.upAtPeak=peak.up
    step.maxRise20ms=round(Math.max(...steps.map((s,i)=>{
      const p=steps[i-1]??{t:s.t-20000,m:0}
      return Math.abs(s.m-p.m)*20000/(s.t-p.t)
    })))
  }
  return {id:[t0,h.incident,h.id,upper],rows,gap:secs(maxGap),com,repeated,step}
}

function at(rows,t) {
  const i=rows.findIndex(r=>r.t>=t)
  assert(i>=0 && (rows[i].t===t || i>0),'Extrapolation forbidden')
  if(rows[i].t===t)return rows[i]
  const a=rows[i-1],b=rows[i],p=(t-a.t)/(b.t-a.t)
  return Object.fromEntries(keys.map(k=>[k,a[k]+(b[k]-a[k])*p]))
}

function summarize(points,key,early){
  const segments=[]
  let peakGap=0,variation=0
  const inWindow=t=>early?t<mid:t>=mid
  for(let i=0;i<points.length;i++){
    const x=points[i]
    if(inWindow(x.t)||x.t===mid)peakGap=Math.max(peakGap,Math.abs(x[key]))
    for(let j=i+1;j<points.length && points[j].t-x.t<=width;j++){
      const y=points[j]
      // Assign by midpoint. A jump across +0.80 s cannot fall between windows.
      if(!inWindow((x.t+y.t)/2))continue
      const d=y[key]-x[key]
      if(j===i+1)variation+=Math.abs(d)
      segments.push({from:secs(x.t),to:secs(y.t),delta:d,exact:x.exact&&y.exact})
    }
  }
  segments.sort((x,y)=>Math.abs(y.delta)-Math.abs(x.delta))
  const peak=segments[0]
  const other=segments.find(s=>s.to<=peak.from || s.from>=peak.to)
  // Consecutive common UT observations, without splitting a missed frame
  // into two interpolated edges. Report null if clocks have distinct phases.
  const common=points.filter(x=>x.exact)
  let direct=null
  for(let i=1;i<common.length;i++){
    const x=common[i-1],y=common[i],delta=y[key]-x[key]
    if(y.t-x.t<=width && inWindow((x.t+y.t)/2) && (!direct || Math.abs(delta)>Math.abs(direct.delta)))
      direct={from:secs(x.t),to:secs(y.t),delta}
  }
  const format=s=>({...s,delta:round(s.delta)})
  return {peak:format(peak),direct:direct&&format(direct),other:format(other),gap:round(peakGap),variation:round(variation)}
}

export function measure(host,guest){
  const a=trace(host,false), b=trace(guest,true)
  assert.deepEqual(a.id,b.id,'Different incident or vessels')
  const times=[...new Set([lo,mid,hi,...a.rows.map(x=>x.t),...b.rows.map(x=>x.t)])]
    .filter(t=>t>=lo&&t<=hi).sort((x,y)=>x-y)
  const points=times.map(t=>{
    const x=at(a.rows,t),y=at(b.rows,t)
    const row={t,exact:x.t===t && y.t===t}
    for(const k of keys)row[k]=y[k]-x[k]
    return row
  })
  const window=early=>Object.fromEntries(keys.map(k=>[k,summarize(points,k,early)]))
  return {points:points.length,common:points.filter(x=>x.exact).length,
    maxGapA:a.gap,maxGapB:b.gap,maxCenterError:round(Math.max(a.com,b.com)),step:b.step,
    early:window(true),late:window(false)}
}

// Experiment thresholds, in metres. This checks an improvement in the
// unpacking window. The earlier host discontinuity is reported separately.
export function compare(control,trial){
  const failures=[]
  const limit=(label,x,max)=>{if(Math.abs(x)>max+.00001)failures.push({label,value:x,max:round(max)})}
  assert(control.step.peak===0,'Control already applies a correction')
  if(!trial.step.peak)failures.push({label:'No observed nonzero PackedOffset'})
  else limit('ramp per 20 ms',trial.step.maxRise20ms,.12)
  limit('centre',trial.maxCenterError,.10)
  for(const k of keys){
    const a=control.early[k],b=trial.early[k],c=control.late[k],d=trial.late[k]
    limit('early peak '+k,b.peak.delta,Math.abs(a.peak.delta)+.12)
    limit('early second '+k,b.other.delta,Math.max(.35,Math.abs(a.other.delta)+.15))
    limit('early gap '+k,b.gap,a.gap+.20)
    limit('late peak '+k,d.peak.delta,Math.min(.35,Math.abs(c.peak.delta)*.5))
    limit('late gap '+k,d.gap,Math.min(.75,c.gap+.10))
    // A smooth ramp can distribute part of the late correction earlier.
    // Reject extra oscillation over the whole trace, independent of FPS.
    limit('total variation '+k,b.variation+d.variation,a.variation+c.variation+.15)
  }
  return {improved:failures.length===0,failures}
}

if(process.argv[1] && pathToFileURL(process.argv[1]).href===import.meta.url){
  try{
    const args=process.argv.slice(2)
    assert([2,4].includes(args.length),'Use A37 B37 [A40 B40]')
    const logs=args.map(p=>readFileSync(p,'utf8'))
    const control=measure(...logs)
    const trial=logs.length===4?measure(...logs.slice(2)):undefined
    const verdict=trial && compare(control,trial)
    console.log(JSON.stringify({control,trial,verdict},null,2))
    if(verdict && !verdict.improved)process.exitCode=1
  }catch(e){console.error(e.message);process.exitCode=2}
}
