// V3 equivalent of check-replica.mjs::movement, with separate attribution to
// each measured centre. Never resample an Update or infer an absent frame.
import assert from 'node:assert/strict'
import {readFileSync} from 'node:fs'
import {pathToFileURL} from 'node:url'
import {auditResume,delta} from './check-near.mjs'

const first=1e6,stop=1250000,limit=100000
const valid=/^[1-9]\d*$/,guid=/^[0-9a-f]{32}$/
const num=s=>{assert(/^-?\d+(?:\.\d+)?$/.test(s)&&Number.isFinite(+s),'Missing numeric telemetry');return +s}
const us=s=>Math.round(num(s)*1e6),sec=t=>t/1e6,r=x=>+x.toFixed(6)
const bit=s=>{assert(['True','False'].includes(s),'Missing boolean');return s==='True'}
const vec=s=>{const a=s.split(',').map(num);assert(a.length===3,'Missing vector');return a}
const safe=s=>s==='ready'||s==='no-precalc'
function fields(line){
  const f=Object.create(null)
  for(const [,k,v] of line.matchAll(/ (\w+)=([^ ]*)/g)){
    assert(!(k in f),'Duplicate '+k);f[k]=v
  }
  return f
}
function one(x,why){assert.equal(x.length,1,why);return x[0]}
function parse(text,role,queued){
  const starts=[],samples=[],miss=[],armed=[],rejoin=[],post=new Map(),io=[],go=[]
  let previous=-1,lat=null,upper=null,base=null,end=null,tag=null
  for(const line of text.split(/\r?\n/)){
    const m=/^(\d+(?:\.\d+)?) (PAIR|LATPAIR|NEAR|RENDER|ARMED|REJOIN|GO|PROBEIO|ERROR) (.*)$/.exec(line)
    if(!m)continue
    const wall=+m[1],kind=m[2],body=m[3],v=body.split(' ',1)[0]
    assert(wall>=previous&&kind!=='ERROR','Trace order or probe error '+role)
    previous=wall
    if(kind==='NEAR'&&!body.includes('resumed=True'))continue
    if(kind==='PAIR'&&v!=='START'&&v!=='END'&&v!=='CANCEL'&&v!=='MISS'){
      if(!body.includes('phase=post'))continue
      assert(tag&&!end&&wall>=queued,'PAIR outside release')
      const t=us(v)-base
      if(t>stop+limit*2)continue
      const f=fields(line)
      assert(f.role===role&&valid.test(f.k)&&valid.test(f.frame)&&guid.test(f.id)&&
        ['5','12'].includes(f.n)&&f.body==='Kerbin'&&+f.dt===.02,'Invalid physics anchor')
      const top=f.n==='5'
      if(top)upper??=f.id
      assert(f.id===(top?upper:tag.booster)&&bit(f.active)===(top===(role==='B'))&&
        f.own===(top?'NSP_KSPB':'NSP_KSPC')&&f.upd===f.own,'Wrong physics authority')
      const row=post.get(f.k)??{t,frame:+f.frame}
      assert(row.t===t&&row.frame===+f.frame&&!row[f.n],'Ambiguous post')
      row[f.n]=f; post.set(f.k,row)
      continue
    }
    const f=fields(line)
    if(kind==='GO'){go.push(f.id);continue}
    if(kind==='ARMED'){armed.push({...f,wall});continue}
    if(kind==='REJOIN'){rejoin.push(f);continue}
    if(kind==='PROBEIO'){io.push(f);continue}
    if(kind==='PAIR'){
      if(v==='START'){
        assert(!tag&&f.role===role&&guid.test(f.booster)&&positiveSession(f)&&wall<=queued,'Invalid PAIR START')
        starts.push(f);tag=f;base=us(f.base)
      }else if(v==='CANCEL'){
        assert(tag&&!samples.length&&!post.size&&!end,'Late cancellation');tag=null
      }else if(v==='END'){assert(tag&&!end,'Unexpected end');end=f}
      else if(v==='MISS')miss.push({t:us(body.split(' ')[1])-base,frame:+f.frame,source:'PAIR'})
      continue
    }
    if(kind==='RENDER'){miss.push({t:us(f.ut)-base,frame:+f.frame,source:'RENDER'});continue}
    assert(tag&&!end&&wall>=queued,'Read before resume')
    const t=us(v)-base
    if(t>stop+limit)continue
    assert(t>=0,'Reversed resume UT')
    const anchor=post.get(f.k)
    assert(anchor?.['5']&&anchor?.['12']&&Math.abs(anchor.t-t)<=1&&
      Math.abs(anchor.t-Math.round(anchor.t/20000)*20000)<=1,'Missing same UT physics witness')
    if(kind==='LATPAIR'){
      assert(!lat&&body.split(' ')[1]===tag.booster.slice(0,8)&&f.upper===upper.slice(0,8)&&
        f.upperId===upper&&f.boosterId===tag.booster&&f.now===v,'Invalid LATPAIR identity')
      const R=num(f.radius),a=vec(f.upperCom),b=vec(f.center)
      assert(R===+anchor['5'].R&&R===+anchor['12'].R&&R>0,'Different body')
      const center=delta(a,b,R),roots=delta(vec(f.upperRoot),vec(f.root),R)
      lat={t,k:f.k,frame:+f.frame,center,roots,east:num(f.east),north:num(f.north),wall,
        packedA:bit(f.upperPacked),packedB:bit(f.packed)}
      continue
    }
    const [,a,b,frame]=body.split(' ',4)
    assert(valid.test(frame)&&+frame>=anchor.frame&&a===upper.slice(0,8)&&b===tag.booster.slice(0,8)&&a!==b,
      'NEAR vessel order or frame')
    assert(valid.test(f.upperRoot)&&valid.test(f.boosterRoot)&&['5','12'].every(n=>
      anchor[n].root==='0'||anchor[n].root===(n==='5'?f.upperRoot:f.boosterRoot)),'Wrong root')
    const location={t,frame:+frame,k:+f.k,wall,up:num(f.up),r:num(f.r),roots:num(f.roots),
      rootUp:num(f.rootUp),rbUp:f.rbUp==='NaN'?null:num(f.rbUp),physUp:f.physUp==='NaN'?null:num(f.physUp),
      getterA:f.getterA,getterB:f.getterB,packedA:bit(f.packedA),packedB:bit(f.packedB)}
    assert([f.getterA,f.getterB].every(g=>safe(g)||g==='would-write'||g==='unknown'),'Unknown getter branch')
    assert(location.up>0&&location.r+.001>=location.up&&Math.abs(location.rootUp)<=location.roots+.001&&
      Math.abs(num(f.axis)-1)<.001&&num(f.before)===location.r,'Invalid vertical projection')
    if(location.physUp!=null)assert(Math.abs(location.physUp)<=num(f.geom)+.001,'Invalid physical centre')
    if(samples.at(-1)?.t!==t){
      assert(lat&&lat.t===t&&lat.frame===+frame&&lat.k===f.k&&lat.wall===wall&&
        lat.packedA===location.packedA&&lat.packedB===location.packedB,'Missing LATPAIR for first Update of UT')
      assert(Math.abs(lat.center.distance-location.r)<.001&&Math.abs(lat.roots.distance-location.roots)<.001&&
        Math.abs(Math.hypot(lat.east,lat.north,location.up)-location.r)<.002,'Inconsistent LATPAIR geometry')
      location.lat=lat;lat=null
    }else assert(!lat,'Duplicate LATPAIR at same UT')
    samples.push(location)
  }
  assert(!lat&&tag&&upper&&samples.length&&upper!==tag.booster,'Missing rendered samples')
  if(role==='B')assert.equal(one(go,'GO'),upper,'Wrong launch')
  else{
    const a=one(armed,'ARMED'),j=one(rejoin,'REJOIN')
    assert(a.wall<queued&&a.session===tag.session&&a.id===tag.booster&&j.id===a.id&&a.source===j.source&&
      valid.test(a.source)&&a.source!==a.session&&a.incident===tag.incident&&a.warning===tag.warning&&
      a.own==='NSP_KSPC'&&a.upd===a.own&&a.n==='12'&&a.landing==='False','Wrong C2 arm')
  }
  assert(io.length<=1&&(!io.length||io[0].role===role&&io[0].dropped==='0'),'Dropped telemetry or wrong I/O summary')
  return {role,tag,upper,samples,miss,complete:!!end&&io.length===1,io:io[0]??null}
}
function positiveSession(f){return [f.session,f.incident,f.warning].every(v=>valid.test(v))}
const measures=['up','rootUp','rbUp','physUp']
function displacement(a,b){
  return Object.fromEntries(measures.map(key=>[key,a[key]==null||b[key]==null?null:r(b[key]-a[key])]))
}
const equivalent=x=>safe(x.getterA)&&safe(x.getterB)
function local(view){
  const gaps=[],main=[],tail=[],repeated=[],rows=view.samples,nonEquivalent=rows.filter(x=>x.t<=stop&&!equivalent(x))
  let maxGap=0
  for(let i=1;i<rows.length;i++){
    const x=rows[i-1],y=rows[i],dt=y.t-x.t
    if(x.t>=stop)break
    maxGap=Math.max(maxGap,dt)
    if(dt<0||dt>limit||y.frame!==x.frame+1){
      gaps.push({from:sec(x.t),to:sec(y.t),frames:[x.frame,y.frame],seconds:sec(dt),wallSeconds:r(y.wall-x.wall)})
      continue
    }
    if(y.t<=0||y.t>stop)continue
    const move=displacement(x,y)
    const step={frame:y.frame,seconds:sec(y.t),dt:sec(dt),wallSeconds:r(y.wall-x.wall),from:x.up,to:y.up,delta:move.up,
      ...move,getterEquivalent:equivalent(x)&&equivalent(y),packed:[x.packedA,x.packedB,y.packedA,y.packedB]}
    if(!dt)repeated.push(step)
    ;(y.t<=first?main:tail).push(step)
  }
  const largest=steps=>steps.reduce((a,b)=>!a||Math.abs(b.delta)>Math.abs(a.delta)?b:a,null)
  const last=rows.filter(x=>x.t<=stop).at(-1)
  const firstAfter=rows.find(x=>x.t>=stop)
  const misses=view.miss.filter(x=>x.t<=stop)
  const full=rows[0].t<=limit&&main.length>=10&&main.at(-1).seconds>=.9&&tail.length>0&&
    !!firstAfter&&!gaps.length&&!misses.length
  const tally=branch=>rows.filter(x=>x.t<=stop&&[x.getterA,x.getterB].includes(branch)).length
  return {frameCoverage:full,start:sec(rows[0].t),end:last?sec(last.t):null,
    elapsed:last?sec(last.t-rows[0].t):null,wallSeconds:last?r(last.wall-rows[0].wall):null,
    bracketEnd:firstAfter?sec(firstAfter.t):null,maxGap:sec(maxGap),gaps,misses,
    getter:{wouldWrite:tally('would-write'),unknown:tally('unknown'),
      firstUnsafe:nonEquivalent.length?sec(nonEquivalent[0].t):null},
    steps:main.length,tailSteps:tail.length,repeated:repeated.length,repeatedPeak:largest(repeated),
    largest:largest(main),followUpTo1250ms:largest(tail),finalized:view.complete,
    comparable:!!(full&&view.complete&&!nonEquivalent.length),io:view.io}
}
function direct(view){
  const rows=view.samples
  const left=rows.filter(x=>x.t===1040000),right=rows.filter(x=>x.t===1060000)
  if(!left.length||!right.length)return {unavailable:'missing exact time'}
  const x=left.at(-1),y=right[0]
  if(y.frame!==x.frame+1||y.k!==x.k+1||view.miss.some(m=>m.t>=x.t&&m.t<=y.t))
    return {unavailable:'missing consecutive updates'}
  if([...left,...right].some(s=>Math.abs(s.up-rows.find(t=>t.t===s.t).up)>=.001))
    return {unavailable:'different centres at repeated UT'}
  const a=left[0].lat,b=right[0].lat
  return {frames:[x.frame,y.frame],from:x.up,to:y.up,getterEquivalent:[...left,...right].every(equivalent),
    wallSeconds:r(y.wall-x.wall),east:r(b.east-a.east),north:r(b.north-a.north),
    delta:displacement(x,y)}
}
export function checkUpdate(bLog,cLog){
  const proof=auditResume(bLog,cLog)
  assert(proof.valid,proof.errors.join(' / '))
  const queued=+one([...bLog.matchAll(/^([\d.]+) QUEUED resume /gm)],'single resume')[1]
  const b=parse(bLog,'B',queued),c=parse(cLog,'C',queued)
  assert(b.upper===c.upper&&b.tag.base===c.tag.base&&b.tag.booster===c.tag.booster,'Different vehicles or UT')
  const B=local(b),C2=local(c),x=direct(b),y=direct(c)
  const signed=x.unavailable||y.unavailable?null:displacement(x.delta,y.delta)
  return {base:b.tag.base,upper:b.upper,booster:b.tag.booster,incident:b.tag.incident,
    comparable:B.comparable&&C2.comparable,B,C2,
    direct:{from:1.04,to:1.06,B:x,C2:y,C2minusB:signed,
      getterEquivalent:signed?x.getterEquivalent&&y.getterEquivalent:null}}
}
if(process.argv[1]&&pathToFileURL(process.argv[1]).href===import.meta.url){
  try{
    assert(process.argv.length===4,'Use node check-update.mjs B.log C2.log')
    const out=checkUpdate(...process.argv.slice(2).map(p=>readFileSync(p,'utf8')))
    console.log(JSON.stringify(out,null,2))
    if(!out.comparable)process.exitCode=1
  }catch(e){console.error(e.message);process.exitCode=2}
}
