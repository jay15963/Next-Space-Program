// node check-phase.mjs B.log C2.log [next-B.log next-C2.log]
// Independent of Update. Post-physics, at exactly the same UT on both clients.
// Discrepancy is replica minus pilot. Nothing is time-shifted or corrected.
import assert from 'node:assert/strict'
import {readFileSync} from 'node:fs'
import {pathToFileURL} from 'node:url'
import {measure,delta,auditResume} from './check-near.mjs'

const first=53,last=750,tick=20_000_000,round=x=>+x.toFixed(6)
const ns=x=>BigInt(x.replace('.',''))
const keys=['upperRoot','upperPhys','boosterRoot','boosterPhys']
const fields=s=>Object.fromEntries(Array.from(s.matchAll(/ (\w+)=([^ ]*)/g),m=>[m[1],m[2]]))
function one(text,token){
  const matches=text.split(/\r?\n/).filter(line=>line.includes(' '+token+' '))
  assert.equal(matches.length,1,'Expected one '+token)
  return fields(matches[0])
}
function post(text,role,last){
  let tag
  const rows=new Map(),early=new Map()
  for(const line of text.split(/\r?\n/)){
    if(!line.includes(' PAIR '))continue
    if(line.includes(' PAIR START ')){tag=fields(line);continue}
    if(!line.includes(' phase=post '))continue
    const ut=line.split(' ',3)[2],at=Number(ns(ut)-ns(tag.base)),i=Math.round(at/tick)
    if(i>=1 && i<=first){
      const f=fields(line)
      if(f.n==='12' && f.loaded==='True' && f.pos && f.pos!=='NA' &&
          f.own==='NSP_KSPC' && f.upd===f.own && f.id===tag.booster && at===tick*i){
        assert(!early.has(i),'Repeated early booster')
        early.set(i,{pos:f.pos.split(',').map(Number),R:+f.R})
      }
    }
    if(i<first||i>last)continue
    const f=fields(line), n=+f.n,who=n===5?'NSP_KSPB':'NSP_KSPC'
    assert(f.own===who&&f.upd===who,role+' lost authority at step '+i+' n='+n)
    assert(f.loaded==='True' && /^[1-9]\d*$/.test(f.root) && [f.pos,f.com].every(v=>v&&v!=='NA') &&
      (f.packed==='True'||f.phys!=='NA'),'Incomplete dynamic point')
    const row=rows.get(i)??{at,i}
    assert(!row[n]&&row.at===at,'Inconsistent post pair')
    const vec=s=>s==='NA'?null:s.split(',').map(Number)
    row[n]={id:f.id,packed:f.packed==='True',R:+f.R,pos:vec(f.pos),phys:vec(f.phys)}
    rows.set(i,row)
  }
  assert.equal(rows.size,last-first+1,'Incomplete post window')
  return {tag,rows,early}
}
export function series(b,c,last=750){
  // Reuse cadence, coverage, resume proof, role, geometry, identity and time
  // checks. The dedicated post reader additionally verifies both lock owners.
  const check=measure(b,c,last)
  assert(check.resume.valid,JSON.stringify(check.resume.errors))
  // The full coverage stays visible, independently of this narrower
  // interval. A replica can still be unloaded before the start of that window.
  const issues=check.coverage.issues
  assert(Object.keys(issues).every(k=>k==='incomplete post')&&
    check.coverage.post+(issues['incomplete post']?.count??0)===last,JSON.stringify(check.coverage))
  const B=post(b,'B',last),C=post(c,'C',last)
  const go=one(b,'GO'),rejoin=one(c,'REJOIN'),armed=one(c,'ARMED')
  assert(go.id===B.rows.get(first)[5].id&&go.id!==B.tag.booster,'Launch identity')
  assert(rejoin.id===C.tag.booster&&armed.id===rejoin.id&&armed.session===C.tag.session&&
    armed.source===rejoin.source&&/^[1-9]\d*$/.test(rejoin.source)&&
    new Set([rejoin.source,B.tag.session,C.tag.session]).size===3&&
    armed.incident===C.tag.incident&&armed.warning===C.tag.warning&&armed.n==='12'&&
    armed.own==='NSP_KSPC'&&armed.upd===armed.own,'Rejoin identity')
  const rows=[]
  for(let i=first;i<=last;i++){
    const x=B.rows.get(i),y=C.rows.get(i)
    assert(x.at===y.at,'Different absolute UT')
    if([x[5],x[12],y[5],y[12]].some(p=>p.packed))continue
    const r={i,t:x.at/1e9}
    for(const [k,f] of [['Root','pos'],['Phys','phys']]){
      r['upper'+k]=delta(x[5][f],y[5][f],x[5].R)
      r['booster'+k]=delta(y[12][f],x[12][f],y[12].R)
      // Relative *observed* motion of the owners, using only adjacent
      // fully dynamic steps. This accounts for both pilots' acceleration.
      const gap=r['gap'+k]=x[5][f][2]-y[12][f][2]
      const prev=rows.at(-1)
      if(prev?.i===i-1)r['opening'+k]=gap-prev['gap'+k]
    }
    rows.push(r)
  }
  assert(rows.length,'No four-way dynamic overlap')
  return {base:B.tag.base,rows,wholeFlight:check.coverage,arrival:approach(B.early,C.early)}
}
function pearson(rows,X,Y){
  if(rows.length<3)return null
  const mx=rows.reduce((s,p)=>s+X(p),0)/rows.length,my=rows.reduce((s,p)=>s+Y(p),0)/rows.length
  let xy=0,xx=0,yy=0
  for(const r of rows){
    const x=X(r)-mx,y=Y(r)-my
    xx+=x*x;yy+=y*y;xy+=x*y
  }
  return xx<1e-14||yy<1e-14?null:round(xy/Math.sqrt(xx*yy))
}
function metric(rows,pick){
  if(!rows.length)return null
  const a=rows.map(r=>({v:pick(r),t:r.t})).sort((a,b)=>Math.abs(a.v)-Math.abs(b.v))
  const top=a.at(-1)
  return {max:round(Math.abs(top.v)),at:top.t,signed:round(top.v),p95:round(Math.abs(a[Math.ceil(.95*a.length)-1].v))}
}
function runs(rows){
  const groups=[]
  for(const r of rows){
    if(groups.at(-1)?.at(-1)?.i!==r.i-1)groups.push([])
    groups.at(-1).push(r)
  }
  return groups
}
function correlated(segment,key){
  const u=r=>r['upper'+key].alt,b=r=>-r['booster'+key].alt,o=r=>r['opening'+key]
  const steps=segment.slice(1)
  return {anti:pearson(segment,u,b),upperOpening:pearson(steps,u,o),minusBoosterOpening:pearson(steps,b,o),
    upperMinusOpening:metric(steps,r=>u(r)-o(r)),boosterPlusOpening:metric(steps,r=>o(r)-b(r))}
}
// Inspect the packed-to-dynamic transition separately. Do not hide a
// sideways jump in the host merely because both screens agree afterwards.
function approach(b,c){
  const samples=[],steps=[],missing=[]
  for(let i=1;i<=first;i++){
    const x=b.get(i),y=c.get(i),t=i/50
    if(!x||!y){missing.push(i);continue}
    assert.equal(x.R,y.R,'Different radii on arrival')
    samples.push({t,side:delta(y.pos,x.pos,x.R).side})
    if(b.has(i-1)&&c.has(i-1))steps.push({t,
      host:delta(b.get(i-1).pos,x.pos,x.R).side,
      guest:delta(c.get(i-1).pos,y.pos,y.R).side})
  }
  return {samples:samples.length,adjacent:steps.length,missing,complete:!missing.length,
    lateral:samples.length?metric(samples,r=>r.side):null,
    hostStep:steps.length?metric(steps,r=>r.host):null,
    guestStep:steps.length?metric(steps,r=>r.guest):null}
}
function summarize({base,rows,wholeFlight,arrival}){
  const r0=rows[0],r1=rows.at(-1)
  const bodies=Object.fromEntries(keys.map(k=>[k,{
    first:round(r0[k].alt),last:round(r1[k].alt),altitude:metric(rows,r=>r[k].alt),
    chord:metric(rows,r=>r[k].distance),side:metric(rows,r=>r[k].side)
  }]))
  const segments=runs(rows).map(g=>({first:g[0].t,last:g.at(-1).t,n:g.length,
    roots:correlated(g,'Root'),physics:correlated(g,'Phys')}))
  return {base,wholeFlight,arrival,expected:last-first+1,dynamic:rows.length,complete:rows.length===last-first+1,
    bodies,segments}
}
// Keep the original whole-log verdict separate. A second incident can
// legitimately follow the 800th physics tick and still fail the original
// single-resume audit. Never truncate at a chosen time or at a refusal.
export function firstRelease(b,c){
  const fullLogResume=auditResume(b,c)
  const throughEnd=text=>{
    const lines=text.split(/\r?\n/)
    const ends=lines.flatMap((s,i)=>s.includes(' PAIR END ')?[i]:[])
    assert.equal(ends.length,1,'Expected one explicit end of paired observation')
    const end=ends[0]
    const more=lines.slice(end+1).filter(s=>s.includes(' PAIR '))
    if(more.length){
      // Only the host can attest the completed window in the double-cut lab.
      // This acknowledgment is metadata. Reject any other later PAIR event.
      assert(more.length===1 && /^\d+\.\d+ PAIR ACK role=B session=[1-9]\d* serial=[1-9]\d* ut=\d+\.\d{6} elapsed=\d+\.\d{6} upper=[a-f0-9]{32} booster=[a-f0-9]{32}$/.test(more[0]),'PAIR activity after END')
      const f=fields(more[0]),start=fields(lines.slice(0,end).findLast(s=>s.includes(' PAIR START ')))
      assert(start.role==='B' && f.session===start.session && f.upper===one(text,'GO').id &&
        f.booster===start.booster && +f.elapsed>=16 && +f.elapsed<=17.2 &&
        Math.abs(+f.ut-start.base-f.elapsed)<=.000002 &&
        +more[0].split(' ')[0]>=+lines[end].split(' ')[0],'Mismatched PAIR acknowledgment')
    }
    return lines.slice(0,end+1).join('\n')
  }
  const s=series(throughEnd(b),throughEnd(c),800)
  const tail=s.rows.filter(r=>r.i>=710)
  const metrics=Object.fromEntries(keys.map(key=>[key,{
    radial:metric(tail,r=>r[key].alt),chord:metric(tail,r=>r[key].distance),
    lateral:metric(tail,r=>r[key].side)
  }]))
  return {fullLogResume,initialCoverage:s.wholeFlight,arrival:s.arrival,
    late:{from:14.2,to:16,expected:91,samples:tail.length,complete:tail.length===91,
      times:runs(tail).map(group=>[group[0].t,group.at(-1).t]),metrics}}
}
export function compare(...pairs){
  assert([1,2].includes(pairs.length),'Expected one or two flights')
  const sets=pairs.map(pair=>series(...pair))
  const out={flight:summarize(sets[0])}
  if(sets.length===1)return out
  out.next=summarize(sets[1])
  const [a,b]=sets.map(s=>new Map(s.rows.map(r=>[r.i,r])))
  const overlap=sets[0].rows.filter(r=>b.has(r.i))
  assert(overlap.length,'No comparable dynamic steps')
  // Flights have independent UT origins. Compare corresponding fixed ticks,
  // retaining only steps with both replicas and both pilots already dynamic.
  out.common={n:overlap.length,windows:runs(overlap).map(g=>[g[0].i/50,g.at(-1).i/50])}
  for(const k of keys){
    const m=(table,field)=>metric(overlap,r=>table.get(r.i)[k][field])
    const change=field=>{
      const old=m(a,field),now=m(b,field)
      return {old,now,deltaMax:round(now.max-old.max),deltaP95:round(now.p95-old.p95)}
    }
    out.common[k]={altitude:change('alt'),chord:change('distance')}
  }
  return out
}
if(process.argv[1]&&pathToFileURL(process.argv[1]).href===import.meta.url){
  try{
    const extended=process.argv[2]==='--through-16'
    const files=process.argv.slice(extended?3:2)
    if(extended)assert.equal(files.length,2,'Use --through-16 B.log C2.log')
    assert([2,4].includes(files.length),'Use node check-phase.mjs B.log C2.log [next-B.log next-C2.log]')
    const t=files.map(f=>readFileSync(f,'utf8'))
    const result=extended?firstRelease(...t):compare(t.slice(0,2),...(t.length===4?[t.slice(2)]:[]))
    console.log(JSON.stringify(result,null,2))
    if(extended ? !result.late.complete||!result.fullLogResume.valid||!result.initialCoverage.complete :
      !result.flight.complete||result.next?.complete===false)process.exitCode=1
  }catch(e){console.error('Invalid physics evidence:',e.message);process.exitCode=1}
}
