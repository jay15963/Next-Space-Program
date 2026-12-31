// node check-lateral.mjs A42.log B42-rejoin.log [A44.log B44-rejoin.log]
import assert from 'node:assert/strict'
import {readFileSync} from 'node:fs'
import {pathToFileURL} from 'node:url'

const us=x=>Math.round(+x*1e6),r=x=>+x.toFixed(5)
const fields=line=>Object.fromEntries([...line.matchAll(/ (\w+)=([^ ]+)/g)].map(m=>[m[1],m[2]]))
function read(text) {
  const lines=text.split(/\r?\n/),ready=lines.some(x=>x.endsWith(' LATREADY'))
  assert(!/ LATFAIL | ERROR /.test(text),'Failed instrumentation')
  const start=lines.findLastIndex(x=>x.includes(' HOLD '))
  assert(start>=0,'Missing HOLD')
  const h=fields(lines[start]),base=us(lines[start].split(' ')[2])
  const id=h.id.slice(0,8),upper=h.ships.split(',').find(x=>x!==h.id)?.slice(0,8)
  assert(+h.scale===0 && h.back==='True' && +h.incident>0 && upper && upper!==id,'Bad HOLD')
  const near=new Map(),freeze={},rx=[],tx=[],pairs=new Map()
  for(const line of lines.slice(start)){
    const [,kind,ut,v,b]=line.split(' ',5),t=us(ut)-base
    if(t<0||t>1250000)continue
    if(kind==='NEAR'){
      assert(v===upper && b===id,'Wrong vessel pair')
      const f=fields(line),up=+f.up,side=Math.sqrt(Math.max(0,(+f.r)**2-up**2))
      assert(Number.isFinite(side) && Math.abs(up)<=+f.r+.001,'Malformed NEAR')
      near.set(t,{t,side,up})
    }
    if(v!==id || !kind?.startsWith('LAT'))continue
    const row={...fields(line),t}
    if(kind==='LATFREEZE')freeze[row.phase]=row
    if(kind==='LATRX')rx.push(row)
    if(kind==='LATTX')tx.push(row)
    if(kind==='LATPAIR'){
      assert(!pairs.has(t) && row.upper===upper,'Invalid LATPAIR vessel or duplicate UT')
      pairs.set(t,row)
    }
  }
  return {session:[base,h.incident,h.id,upper],near:[...near.values()],ready,freeze,rx,tx,pairs}
}
function at(rows,t){
  const i=rows.findIndex(row=>row.t>=t),b=rows[i]
  if(b?.t===t)return b
  const a=rows[i-1]
  assert(a&&b&&b.t-a.t<=80000,'Missing bracketing NEAR samples')
  const f=(t-a.t)/(b.t-a.t)
  return {t,up:a.up+f*(b.up-a.up),side:a.side+f*(b.side-a.side),interpolated:true}
}
// Short-arc east/north in the rotating body's own lat/lon coordinates.
// The logged XYZ and XZY alternatives are candidates, not an axis choice.
function diff(a,b,radius){
  if(!a||!b||a==='missing'||b==='missing')return null
  const [x,y,z]=a.split(',').map(Number),[u,v,w]=b.split(',').map(Number)
  if(![x,y,z,u,v,w,+radius].every(Number.isFinite))return null
  const k=(+radius+(w+z)/2)*Math.PI/180
  const east=((v-y+540)%360-180)*Math.cos((u+x)*Math.PI/360)*k,north=(u-x)*k
  return {east:r(east),north:r(north),horizontal:r(Math.hypot(east,north)),alt:r(w-z)}
}
export function analyze(host,guest){
  return report(read(host),read(guest))
}
function report(a,b){
  assert.deepEqual(a.session,b.session,'Mismatched incident or spacecraft')
  assert.equal(a.ready,b.ready,'Incomplete lateral probe')
  const intervals=a.near.slice(1).map((end,i)=>[a.near[i],end])
    .filter(([x,y])=>x.t>=120000 && y.t<=1150000)
  assert(intervals.length && intervals.every(([x,y])=>y.t>x.t&&y.t-x.t<=80000),'Missing or out-of-order measurements')
  const jump=([x,y])=>Math.abs(y.side-x.side)
  const largest=intervals.reduce((x,y)=>jump(x)>jump(y)?x:y)
  function interval(start,end){
    const [x,y,u,v]=[at(a.near,start),at(a.near,end),at(b.near,start),at(b.near,end)]
    return {from:start/1e6,to:end/1e6,interpolated:[x,y,u,v].some(p=>p.interpolated),
      host:[r(x.side),r(y.side)],guest:[r(u.side),r(v.side)],
      extraUp:r((v.up-u.up)-(y.up-x.up)),extraHorizontal:r((v.side-u.side)-(y.side-x.side))}
  }
  const result={probe:a.ready,largestHostChange:interval(largest[0].t,largest[1].t)}
  if(!a.ready)return result
  const i=a.rx.findIndex((row,j)=>j>0&&a.rx[j-1].mode==='held'&&row.mode==='packet')
  assert(i>0,'No observed transition from held to packet')
  const x=a.rx[i-1],y=a.rx[i]
  const {before,after,held}=b.freeze,ref=a.freeze.held,first=b.tx[0]
  assert(before&&after&&held&&ref&&first&&x.calls==='2'&&y.calls==='1','Missing arrival, packet or observed projection')
  const delta=(p,q)=>diff(p,q,x.radius)
  result.switch=interval(x.t,y.t)
  const sent=t=>b.tx.find(row=>Math.abs(row.t-(us(t)-a.session[0]))<=2)
  result.projection={
    times:[x.from,x.to,y.from,y.to].map(t=>(us(t)-a.session[0])/1e6),
    inputToOutput:[delta(x.input,x.projected),delta(y.input,y.projected)],
    projectedChange:delta(x.projected,y.projected),
    firstInputWireError:delta(sent(y.from)?.sent,y.a),secondInputWireError:delta(sent(y.to)?.sent,y.b),
    pairBefore:[a.pairs.get(x.t)?.east,b.pairs.get(x.t)?.east],
    pairAfter:[a.pairs.get(y.t)?.east,b.pairs.get(y.t)?.east]}
  result.arrival={
    angle:[ref.angle,before.angle,after.angle,first.angle].map(Number),
    hostGeoToGuestBefore:delta(ref.geo,before.geo),hostRootToGuestBefore:delta(ref.root,before.root),
    hostRootToGuestAfter:delta(ref.root,after.root),hostCenterToGuestAfter:delta(ref.center,after.center),
    prepareRootChange:delta(before.root,after.root),prepareCenterChange:delta(before.center,after.center),
    orbitXYZToCenter:delta(after.xyzGeo,after.center),orbitXZYToCenter:delta(after.xzyGeo,after.center),
    sentDt:first.t/1e6,afterToFirstPacket:delta(after.root,first.sent),
    firstRootToSent:delta(first.root,first.sent),firstCenterToSent:delta(first.center,first.sent)}
  return result
}

// Compare signed vectors, not changes in their magnitudes. A move from
// -20 m to +20 m leaves the magnitude unchanged. Keep the first loaded
// frame: the remote centre may differ from its root on that frame alone.
const width=80000
function horizontal({near,pairs}){
  const rows=[...pairs.values()].map(p=>{
    const root=diff(p.upperRoot,p.root,p.radius)
    assert(root && +p.radius>0 && Number.isFinite(+p.east) && Number.isFinite(+p.north),'Invalid LATPAIR vector')
    // The probe uses Cross(body.up, upper.up), opposite increasing longitude.
    return {t:p.t,center:[+p.east,+p.north],root:[root.east,-root.north]}
  })
  assert(rows.length && rows[0].t<=160000 && rows.at(-1).t>=1120000,'Incomplete lateral window')
  assert(rows[0].t<=near.find(x=>x.t>0)?.t,'Missing first rendered pair')
  for(let i=1;i<rows.length;i++)
    assert(rows[i].t>rows[i-1].t && rows[i].t-rows[i-1].t<=width,'Gap or reversed LATPAIR')
  return rows
}
function sample(rows,t,key){
  const i=rows.findIndex(x=>x.t>=t),b=rows[i],a=rows[i-1]
  if(b?.t===t)return b[key]
  assert(a && b,'Cannot extrapolate LATPAIR')
  return a[key].map((v,k)=>v+(b[key][k]-v)*(t-a.t)/(b.t-a.t))
}
const dist=(a,b)=>Math.hypot(a[0]-b[0],a[1]-b[1])
function peak(rows,key){
  let best,direct
  for(let i=0;i<rows.length;i++)for(let j=i+1;j<rows.length && rows[j].t-rows[i].t<=width;j++){
    const x=rows[i],y=rows[j],m=dist(x[key],y[key])
    if(!best || m>best.m)best={from:x.t/1e6,to:y.t/1e6,m}
    if(j===i+1 && (!direct || m>direct.m))direct={from:x.t/1e6,to:y.t/1e6,m}
  }
  return {...best,m:r(best.m),direct:{...direct,m:r(direct.m)}}
}
function offsets(a,b,key){
  const lo=Math.max(a[0].t,b[0].t),hi=Math.min(a.at(-1).t,b.at(-1).t)
  const ta=new Set(a.map(p=>p.t)),tb=new Set(b.map(p=>p.t))
  const times=[...new Set([...ta,...tb])].filter(t=>t>=lo && t<=hi).sort((x,y)=>x-y)
  const gaps=times.map(t=>({at:t/1e6,interpolated:!ta.has(t)||!tb.has(t),
    m:r(dist(sample(a,t,key),sample(b,t,key)))}))
  return {host:peak(a,key),guest:peak(b,key),
    gap:gaps.reduce((x,y)=>y.m>x.m?y:x),final:gaps.at(-1)}
}
export function profile(host,guest){
  const x=read(host),y=read(guest),details=report(x,y)
  assert(details.probe,'Both probes required for comparison')
  const a=horizontal(x),b=horizontal(y)
  return {center:offsets(a,b,'center'),root:offsets(a,b,'root'),
    arrival:details.arrival,switch:details.switch,projection:details.projection}
}
// Bound the two views independently. A smaller jump in A cannot offset
// a new jump in B. These limits apply only to the high-altitude split.
export function compare(control,trial){
  const deltaMeters={},failures=[]
  for(const key of ['center','root'])for(const which of ['host','guest','gap','final']){
    const name=key+'.'+which,old=control[key][which].m,m=trial[key][which].m
    deltaMeters[name]=r(m-old)
    const max=Math.min(.35,old+.12)
    if(m>max+.00001)failures.push({name,m,max:r(max)})
  }
  for(const key of ['hostRootToGuestAfter','hostCenterToGuestAfter','orbitXZYToCenter']){
    const m=trial.arrival[key]?.horizontal
    if(!(m<=.2))failures.push({name:'arrival.'+key,m,max:.2})
  }
  const improved=failures.length===0 && deltaMeters['center.host']<0 && deltaMeters['root.host']<0
  return {improved,deltaMeters,failures}
}
if(process.argv[1] && pathToFileURL(process.argv[1]).href===import.meta.url){
  try{
    const args=process.argv.slice(2)
    assert([2,4].includes(args.length),'Use A.log B-rejoin.log [A-trial.log B-trial.log]')
    const logs=args.map(p=>readFileSync(p,'utf8'))
    if(logs.length===2)console.log(JSON.stringify(analyze(...logs),null,2))
    else {
      const control=profile(...logs.slice(0,2)),trial=profile(...logs.slice(2))
      const verdict=compare(control,trial)
      console.log(JSON.stringify({control,trial,verdict},null,2))
      if(!verdict.improved)process.exitCode=1
    }
  }catch(e){console.error(e.message);process.exitCode=2}
}
