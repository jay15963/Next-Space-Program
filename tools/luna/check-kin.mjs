// node check-kin.mjs [--start] B.log [KSP-B-player.log [A.log]]
// Each root vector points from the pilot to the replica. Units are metres, m/s and UT seconds.
import assert from 'node:assert/strict'
import {readFileSync} from 'node:fs'
import {pathToFileURL} from 'node:url'

const attrs = line=>Object.fromEntries(Array.from(line.matchAll(/ (\w+)=([^ ]+)/g),m=>[m[1],m[2]]))
const round = x=>+x.toFixed(5)
function state(s) {
  if (s==='missing') return null
  const v = s.split(',').map(Number)
  assert(v.length===10 && v.every(Number.isFinite) && v.slice(0,4).every(x=>x===0||x===1),'Bad KIN sample')
  const [packed,pilotPacked,kin,pilotKin,roots,vertical,rbVertical,rbSpeed,centerVertical,surfaceSpeed]=v
  return {packed,pilotPacked,kin,pilotKin,roots,vertical,rbVertical,rbSpeed,centerVertical,surfaceSpeed}
}
function audit(log,start){
  const keys='calls resume packed kinematic missing servo guarded bad dynamic dynResume errors'.split(' ')
  const totals=Object.fromEntries(keys.map(k=>[k,0]))
  let first,last,steps=0,remote
  for(const line of log.split(/\r?\n/)){
    const [,kind,t,seq] = line.split(' ',4)
    if(kind!=='KIN' || !Number.isFinite(+t) || (+seq<0)!==start)continue
    const f=attrs(line)
    assert(f.remote && f.pilot && +f.active===+start && (f.remote===f.pilot)===start,'Wrong active vessel')
    assert(+seq===(start?-1:1)*(steps+1) && (!remote || f.remote===remote),'Sample gap or different vessel')
    assert(+f.calls>0 && +f.parts===+f.calls,'Refresh coverage')
    for(const k of keys){
      const value=+f[k]
      assert(Number.isSafeInteger(value) && value>=0,'Invalid counter '+k)
      totals[k]+=value
    }
    assert(+f.dynamic + +f.kinematic + +f.missing === +f.calls && +f.servo<=+f.calls &&
           (+f.packed===0 || +f.packed===+f.calls),'Body totals')
    assert(+f.guarded<=Math.min(+f.packed,+f.kinematic) && +f.guarded>=Math.max(0,+f.packed + +f.kinematic - f.calls - f.servo),'Invalid guard coverage')
    assert(+f.bad===0 && +f.errors===0 && +f.resume===f.calls-f.guarded && +f.dynamic===+f.dynResume,
      'Refresh/ResumeVelocity mismatch at '+t+': '+line)
    first??=+t; last=+t; remote=f.remote; ++steps
  }
  assert(steps && totals.guarded>0 && totals.dynamic>0,'No complete protected/dynamic pair')
  return {steps,active:start,remote,first,last,...totals}
}
// Compare only matching UT and vessel pairs. A dropped render frame between
// two physics steps is not a missing physics sample. Keep both time scales.
function compareHost(host,window,remote,pilot){
  const map=new Map()
  for(const line of host.split(/\r?\n/)){
    const [,kind,t,a,b]=line.split(' ',5)
    if(kind==='NEAR' && a===remote && b===pilot)map.set(+t,attrs(line))
  }
  const seen=window.filter(x=>x.rootsUpdate!=null && x.nearRoots!=null && x.nearUp!=null && map.has(x.ut))
  const left=seen.filter(x=>x.packed===1).at(-1), right=seen.find(x=>x.packed===0)
  assert(left && right && right.ut>left.ut,'No common UT bracketing unpack')
  const a=map.get(left.ut),b=map.get(right.ut)
  const extraRoots=right.nearRoots-left.nearRoots-(b.roots-a.roots)
  const integrated=right.rootsUpdate-right.rootsAfter
  assert([+a.up,+b.up,extraRoots,integrated].every(Number.isFinite),'Invalid host measurements')
  return {from:left.dt,to:right.dt,steps:right.seq-left.seq,
    extraUp:round(right.nearUp-left.nearUp-(b.up-a.up)),extraRoots:round(extraRoots),
    integratedRoots:round(integrated),residualRoots:round(extraRoots-integrated)}
}
export function correlate(log,player,start=false,host) {
  assert(log.includes(' KIN installed') && !/ KINFAIL | ERROR /.test(log),'Probe unavailable or failed')
  const counts=audit(log,start)
  let warnings
  if (player!==undefined) {
    const id=start?0:player.lastIndexOf('NSP resume #')
    assert(id>=0,'Missing player resume marker')
    const lines=player.slice(id).split(/\r?\n/)
    const stop=lines.findIndex(s=>s.includes('Unpacking NSP Tandem'))
    assert(stop>0,'Missing player unpack marker')
    warnings=lines.slice(0,stop).filter(s=>s.includes('Setting linear velocity of a kinematic body')).length
  }
  if(start)return {counts,warningsBeforeUnpack:warnings}
  const ticks = [], updates = new Map(), near = new Map(), rx = new Map()
  let hold
  for (const line of log.split(/\r?\n/)) {
    const [,kind,t,seq,frame] = line.split(' ',5)
    if ((kind==='KINUPDATE' || kind==='KIN') && +seq<0) continue
    if (kind==='HOLD') hold={ut:+t,booster:attrs(line).id.slice(0,8)}
    if (!hold || !Number.isFinite(+t) || +t<hold.ut || +t>hold.ut+1.351) continue
    if (kind==='NEAR' && seq===counts.remote && frame===hold.booster) near.set(round(+t),attrs(line))
    if (kind==='RX') rx.set(seq+'@'+(+t).toFixed(4),attrs(line))
    if (kind==='KINUPDATE') {
      assert(!updates.has(+seq),'Duplicate KINUPDATE')
      updates.set(+seq,{ut:+t,frame:+frame,state:state(attrs(line).state)})
    }
    if (kind!=='KIN') continue
    const f=attrs(line), pre=state(f.pre), post=state(f.post)
    const [calls,packed,kinematic,missing]=['calls','packed','kinematic','missing'].map(k=>+f[k])
    assert([calls,packed,kinematic,missing,+seq,+frame].every(x=>Number.isInteger(x)&&x>=0))
    assert(kinematic+missing<=calls && (packed===calls || packed===0),'Inconsistent Part counts')
    assert(f.pilot===hold.booster && f.remote!==f.pilot,'Expected returning guest B')
    assert(Math.abs(+t-hold.ut-f.dt)<.000003 && (!ticks.length || +seq>ticks.at(-1).seq),'KIN order/UT')
    ticks.push({ut:+t,dt:+f.dt,seq:+seq,frame:+frame,remote:f.remote,pre,post,calls,packed,kinematic,missing})
  }
  const n=ticks.findIndex((t,i)=>i>0 && ticks[i-1].pre?.packed===1 && t.pre?.packed===0)
  assert(n>0 && ticks[n+1],'Incomplete unpack transition')
  assert(ticks[n].seq===ticks[n-1].seq+1,'Gap at unpack')
  const sum=(k,list=ticks)=>list.reduce((s,t)=>s+t[k],0)
  assert(ticks.length===counts.steps,'Missing correlation with HOLD')
  const window = ticks.slice(Math.max(0,n-3),n+4).map(t=>{
    const u=updates.get(t.seq), g=near.get(round(t.ut)), x=rx.get(t.remote+'@'+t.ut.toFixed(4))
    if (u) assert(Math.abs(u.ut-t.ut)<.000002,'Mismatched Update UT')
    return {ut:t.ut,dt:t.dt,seq:t.seq,frame:t.frame,calls:t.calls,kinematic:t.kinematic,packed:t.pre?.packed,
      rxH:x && +x.h, rxAge:x && +x.d, rootsBefore:t.pre?.roots,rootsAfter:t.post?.roots,
      rootsUpdate:u?.state?.roots, nearRoots:g && +g.roots, nearUp:g && +g.up,
      rbSpeed:t.post?.rbSpeed, surfaceSpeed:t.post?.surfaceSpeed,
      postToUpdateUp:u?.state && t.post ? round(u.state.vertical-t.post.vertical) : null,
      rbMinusTransformUp:t.post && round(t.post.rbVertical-t.post.vertical)}
  })
  assert(window.some(x=>x.packed===1 && x.rootsUpdate!=null) &&
         window.some(x=>x.packed===0 && x.rootsUpdate!=null),'No bracketing Update samples')
  const packed=ticks.filter(t=>t.packed>0)
  return {counts,steps:ticks.length,updates:updates.size, calls:sum('calls'), packedCalls:sum('packed'),
    packedKinematic:sum('kinematic',packed),missingRb:sum('missing'),unpackAt:ticks[n].dt,
    warningsBeforeUnpack:warnings,host:host===undefined?undefined:compareHost(host,window,counts.remote,hold.booster),window}
}
if(process.argv[1] && pathToFileURL(process.argv[1]).href===import.meta.url){
  try {
    const files=process.argv.slice(2)
    const start=files[0]==='--start'
    if(start)files.shift()
    assert(files.length>=1 && files.length<=(start?2:3),'Use [--start] B.log [KSP-B-player.log [A.log]]')
    const [log,player,host]=files.map(f=>readFileSync(f,'utf8'))
    const result=correlate(log,player,start,host)
    console.log(JSON.stringify(result,null,2))
    if(result.warningsBeforeUnpack)process.exitCode=1
  } catch(e){console.error(e.message);process.exitCode=1}
}
