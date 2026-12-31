// Offline reader for Window147. B pilots the upper stage, C2 the booster.
// The two simulations can render at different rates. Compare positions only
// at equal game times, in the rotating body frame recorded by the probe.
// This measures observed positions. Align also has a fallback path, so
// neither its return flag nor the data here prove receipt of a PairNotice.
import assert from 'node:assert/strict'
import {readFileSync} from 'node:fs'
import {pathToFileURL} from 'node:url'

export const header='seq,at,ut,epoch,dt,scale,k,step,frame,phase,role,session,incident,serial,ship,id,body,vref,flight,root,rb,reference,n,active,loaded,packed,kin,anchor,control,update,h,vz,hp,hc,hr,px,py,pz,cx,cy,cz,rx,ry,rz,tx,ty,tz,vx,vy,vzBody,bx,by,bz,aligned,now,from,to,alpha,fromId,toId,fromBody,toBody,fromSub,toSub,fromLat,fromLon,fromAlt,toLat,toLon,toAlt,fromVx,fromVy,fromVz,toVx,toVy,toVz,inX,inY,inZ,outX,outY,outZ,errors'
const fields=header.split(','),ships=['upper','booster'],roles={upper:'B',booster:'C'}
const step=.02,last=150,maxSpan=5,epsilon=1e-6
const guid=/^[a-f0-9]{32}$/,numeric=/^-?\d+(?:\.\d+)?(?:[Ee][+-]?\d+)?$/
const natural=s=>/^[1-9]\d{0,18}$/.test(s)&&BigInt(s)<=9223372036854775807n
const sub=(a,b)=>a.map((x,i)=>x-b[i]),norm=a=>Math.hypot(...a)
const round=x=>+x.toFixed(7),str=a=>a.map(round)
const same=(a,b,names,why)=>{for(const n of names)assert.equal(a[n],b[n],why+' '+n)}
const inWindow=s=>s.k>=0&&s.k<=last
function readRow(line,role,i){
  const cols=line.split(',')
  assert.equal(cols.length,fields.length,'Malformed CSV row '+i)
  const x=Object.fromEntries(fields.map((key,n)=>[key,cols[n]]))
  function number(key){
    assert(numeric.test(x[key])&&Number.isFinite(+x[key]),'Bad '+key+' at row '+i)
    return +x[key]
  }
  const integer=key=>{const n=number(key);assert(Number.isSafeInteger(n),'Non-integer '+key);return n}
  for(const k of ['seq','step','frame','k','errors'])x[k]=integer(k)
  for(const k of ['at','ut','epoch','dt','scale'])x[k]=number(k)
  assert(x.role===role&&[x.session,x.serial,x.incident].every(natural),'Invalid witness')
  assert(!x.errors&&x.seq>0&&x.at>0&&x.epoch>0&&x.frame>0&&x.step>=0&&x.k>=0&&
    Math.abs(x.dt-step)<epsilon&&Math.abs((x.ut-x.epoch)-x.k*step)<epsilon,'Timing or probe fault at row '+i)
  if(x.phase==='end')return x
  assert(ships.includes(x.ship)&&guid.test(x.id)&&!/^0+$/.test(x.id),'Missing vessel')
  for(const k of ['body','vref','flight','root','rb','reference','n','active','loaded','packed','kin','anchor'])x[k]=integer(k)
  assert(x.body>=0&&x.vref&&x.n===(x.ship==='upper'?5:12)&&
    x.active===+(roles[x.ship]===role),'Unexpected vessel or focus')
  assert(x.control==='NSP_KSP'+roles[x.ship]&&x.update===x.control,'Wrong control or update lock')
  assert([0,1].includes(x.loaded)&&[0,1].includes(x.packed)&&[-1,0,1].includes(x.kin),'Invalid physics flag')
  const vec=(k,z=k+'z')=>[number(k+'x'),number(k+'y'),number(z)]
  x.c=vec('c');x.v=vec('v','vzBody')
  for(const k of ['h','vz','hc'])x[k]=number(k)
  const plausible=(v,h)=>assert(Math.abs(norm(v)-h-600000)<.02,'Inconsistent Kerbin radius or vector')
  plausible(x.c,x.hc)
  x.dynamic=!!(x.loaded&&!x.packed&&x.kin===0)
  if(x.loaded){
    assert(x.flight>0&&x.flight<=4294967295&&x.root,'Missing root identity')
    x.t=vec('t')
    if(x.rb){
      x.r=vec('r');x.hr=number('hr');plausible(x.r,x.hr)
      if(x.hp!=='NaN'||x.dynamic){
        x.p=vec('p');x.b=vec('b');x.hp=number('hp');plausible(x.p,x.hp)
      }
    }
  }
  assert(!x.dynamic||x.p,'Missing dynamic centre')
  assert(!x.active||x.dynamic,'Inactive pilot physics')
  if(x.phase==='rx'){
    x.aligned=integer('aligned')
    assert([0,1].includes(x.aligned)&&x.fromId===x.id&&x.toId===x.id&&
      integer('fromBody')===x.body&&integer('toBody')===x.body,'Wrong position packet')
    x.from=number('from');x.to=number('to');x.now=number('now');x.alpha=number('alpha')
    x.input=['inX','inY','inZ'].map(number)
  }
  if(x.phase==='rx'||x.phase==='write')x.output=['outX','outY','outZ'].map(number)
  return x
}
const stamps=['frame','step','ut','k','at','serial','phase','scale']
function pair(x,y){
  assert(y&&x.ship!==y.ship,'Missing other vessel')
  same(x,y,stamps,'Unequal stamps within vessel pair')
  const {frame,step,ut,k,at,phase}=x
  return {frame,step,ut,k,at,phase,[x.ship]:x,[y.ship]:y}
}
function read(text,role,issue){
  const [head,...lines]=text.replace(/^\uFEFF/,'').replace(/\r?\n$/,'').split(/\r?\n/)
  assert.equal(head,header,'Unexpected Z header')
  assert(lines.length>=8&&lines.length<=4608,'Invalid window length')
  const rows=lines.map((s,i)=>readRow(s,role,i+2))
  const [u,b,du,db]=rows,end=rows.at(-1),a=pair(u,b)
  assert.equal(end.phase,'end','Unsealed journal')
  assert(u.ship==='upper'&&du.ship==='upper'&&db.ship==='booster'&&a.phase==='hold'&&
    Math.abs(u.seq-b.seq)===1&&a.ut===u.epoch&&a.step===0&&a.k===0,'Invalid pause slots')
  const dynamic={upper:du,booster:db}
  for(const ship of ships){
    const d=dynamic[ship],x=a[ship]
    assert(d.phase==='dynamic'&&d.dynamic&&d.hp>0&&d.frame<=x.frame&&d.at<=x.at&&
      d.seq<=x.seq&&d.ut===u.epoch&&!d.step&&BigInt(d.serial)<=BigInt(x.serial),'Invalid last dynamic slot')
    if(x.dynamic)assert.deepEqual({...d,phase:'hold'},x,'Stale dynamic slot')
    else assert(d.frame<x.frame&&d.seq<Math.min(u.seq,b.seq),'Ambiguous paused sample')
  }
  assert.notEqual(du.seq,db.seq)
  const local={upper:du,booster:db},changes=[],refs=[]
  for(const x of rows){
    same(x,u,['session','incident','epoch'],'Different journal')
    if(x.phase==='end')continue
    assert(x.body===u.body,'Body changed')
    same(x,local[x.ship],['id'],'Vessel changed')
    if(x.loaded)assert(x.flight===local[x.ship].flight,'Root flight ID changed')
    if(x.loaded&&['root','vref','rb'].some(k=>x[k]!==local[x.ship][k]))changes.push(x.k)
    if(x.anchor!==local[x.ship].anchor||x.reference!==local[x.ship].reference)refs.push(x.k)
    assert(['dynamic','hold'].includes(x.phase)?x.scale===0:x.scale>0,'Pause scale mismatch')
  }
  assert(du.flight!==db.flight&&du.id!==db.id&&du.vref!==db.vref,'Duplicated vessel or piece')
  const who=role==='B'?'B':'C2'
  if(changes.length)issue(who+' Unity instance changed',changes[0])
  const pre=[],post=[],updates=[],events=[]
  let held=u.seq>b.seq?u:b,release=null,preLag=null
  for(const x of rows.slice(4)){
    assert(x.seq===held.seq+1&&x.at>=held.at&&x.frame>=held.frame&&x.ut>=held.ut&&
      BigInt(x.serial)>=BigInt(held.serial),'Lost or reversed trace rows in '+who)
    held=x
  }
  for(let i=4;i<rows.length-1;i++){
    const x=rows[i]
    if(['rx','write'].includes(x.phase)){events.push(x);continue}
    const m=pair(x,rows[++i])
    switch(m.phase){
      case 'pre':
        assert(pre.length===post.length&&m.step===pre.length+1,'Unpaired pre')
        pre.push(m)
        break
      case 'post': {
        assert(pre.length===post.length+1&&m.step===pre.length&&m.frame===pre.at(-1).frame&&
          [0,1].includes(m.k-pre.at(-1).k),'Unpaired post')
        if(post.length)assert.equal(m.k,post.at(-1).k+1,'Fixed step gap')
        else assert(m.k===0||m.k===1,'Late first physics step')
        // Unity may run this observer before the UT advance. Pin the
        // initial ordering and require the exact previous/current UT on
        // every step, even if both clients skipped the same pre sample.
        const start=pre.at(-1)
        preLag??=m.k-start.k
        const target=preLag===0?m:(post.at(-1)??a)
        assert(start.k===m.k-preLag&&start.k===target.k&&start.ut===target.ut&&
          (pre.length===1||start.k===pre.at(-2).k+1),'Pre phase, cadence or UT changed')
        post.push(m)
        break
      }
      case 'release':
        assert(!release&&pre.length===post.length,'Duplicate or mid-step release')
        release=m
        break
      case 'update':
        assert(release&&pre.length===post.length&&m.step===post.length,'Update not after physics')
        assert(m.ut===(post.at(-1)?.ut??a.ut),'Update not at last post UT')
        if(!updates.length)same(m,release,['frame','ut','step'],'Release and first Update disagree')
        else assert(m.frame>updates.at(-1).frame,'Duplicate Update frame')
        updates.push(m)
        break
      default:assert.fail('Unknown Z phase')
    }
  }
  assert(release&&updates.length&&pre.length===post.length&&end.step===post.length,'Missing release or post')
  same(end,updates.at(-1),['frame','step','ut','k'],'Truncated end')
  assert(end.k>=last&&(!updates.at(-2)||updates.at(-2).k<last),'Wrong window endpoint')
  for(const s of ships){
    const r=release[s],x=updates[0][s]
    assert(r.dynamic&&x.dynamic,'Inactive release or first Update')
    for(const field of ['p','c','r'])assert.deepEqual(r[field],x[field],'Release changed before first Update')
  }
  return {role,who,session:u.session,epoch:u.epoch,incident:u.incident,hold:a,dynamic,pre,post,
    release,updates,events,refs:refs.length,changes:changes.length,end}
}

// Error sign is always replica minus owner. Do not substitute cached CoMD
// for a missing physical centre or a transform for the root rigidbody.
function offset(pilot,remote){
  const dist=key=>pilot[key]&&remote[key]?norm(sub(remote[key],pilot[key])):null
  return {p:dist('p'),alt:remote.p&&pilot.p?remote.hp-pilot.hp:null,c:dist('c'),r:dist('r'),t:dist('t'),
    v:dist('v'),b:dist('b'),dynamic:pilot.dynamic&&remote.dynamic}
}
function both(b,c){
  assert(b.ut===c.ut,'Unequal UT')
  return {k:b.k,ut:b.ut,frameB:b.frame,frameC2:c.frame,
    upper:offset(b.upper,c.upper),booster:offset(c.booster,b.booster)}
}
function peak(rows,key,details=()=>({})){
  const values=[]
  let best=null
  for(const x of rows){
    const value=key(x)
    if(value==null)continue
    assert(Number.isFinite(value),'Invalid metric')
    values.push(Math.abs(value))
    if(!best||Math.abs(value)>best.max)best={max:Math.abs(value),value,x}
  }
  if(!best)return null
  values.sort((a,b)=>a-b)
  return {n:values.length,max:round(best.max),signed:round(best.value),at:round(best.x.k*step),ut:best.x.ut,
    p95:round(values[Math.ceil(.95*values.length)-1]),...details(best.x)}
}
const frames=x=>({frameB:x.frameB,frameC2:x.frameC2})
function stats(rows){
  const out={pairs:rows.length}
  for(const s of ships){
    const p=(k,all=rows)=>peak(all,x=>x[s][k])
    out[s]={physical:peak(rows,x=>x[s].p,x=>({...frames(x),dynamic:x[s].dynamic,
      altitude:round(x[s].alt),cached:round(x[s].c),root:round(x[s].r)})),
      physicalDynamic:p('p',rows.filter(x=>x[s].dynamic)),altitude:p('alt'),cached:p('c'),
      root:p('r'),transform:p('t'),surfaceVelocity:p('v'),rigidVelocity:p('b')}
  }
  return out
}
function paused(b,c){
  const result={}
  for(const ship of ships){
    const [owner,other]=ship==='upper'?[b,c]:[c,b]
    function snapshot(view){
      const x=view.hold[ship],d=view.dynamic[ship]
      return {dynamic:x.dynamic,position:x.p?str(x.p):null,altitude:x.hp==null?null:round(x.hp),cached:str(x.c),
        lastDynamic:{frame:d.frame,serial:d.serial,ageWall:round(x.at-d.at),position:str(d.p)}}
    }
    result[ship]={pilot:snapshot(owner),replica:snapshot(other),error:offset(owner.hold[ship],other.hold[ship]),
      lastDynamicError:offset(owner.dynamic[ship],other.dynamic[ship])}
  }
  return result
}
const gap=(x,type)=>type==='p'?x.upper.hp-x.booster.hp:x.upper.hc-x.booster.hc
const distance=x=>norm(sub(x.upper.p,x.booster.p))
function move(x,y){
  if(!x?.upper.p||!x.booster.p||!y?.upper.p||!y.booster.p)return null
  const d={gap:gap(y,'p')-gap(x,'p'),cached:gap(y,'c')-gap(x,'c'),distance:distance(y)-distance(x)}
  for(const s of ships)d[s]=sub(y[s].p,x[s].p)
  return d
}
function residual(observed,reference){
  return {gap:observed.gap-reference.gap,cached:observed.cached-reference.cached,
    distance:observed.distance-reference.distance,upper:norm(sub(observed.upper,reference.upper)),
    booster:norm(sub(observed.booster,reference.booster))}
}
function refPair(view,lookup){
  const v=lookup.get(view.ut)
  return v?{upper:v.b.upper,booster:v.c.booster}:null
}
function moveDetail(x){
  return {from:round(x.x.k*step),ticks:x.y.k-x.x.k,steps:x.y.step-x.x.step,
    frames:[x.x.frame,x.y.frame],wall:round(x.y.at-x.x.at),observedGapChange:round(x.raw.gap),
    ownerPostGapChange:round(x.ref.gap),excess:round(x.diff.gap)}
}
function updateStats(entries){
  if(!entries.length)return {count:0}
  const p=key=>peak(entries,x=>x.diff[key],moveDetail)
  return {count:entries.length,gapChange:peak(entries,x=>x.raw.gap,moveDetail),excess:p('gap'),
    cachedExcess:p('cached'),distanceExcess:p('distance'),upperExcess:p('upper'),boosterExcess:p('booster')}
}
// Compare each display interval against the two pilots' simultaneous
// post-physics endpoints, preserving intervals with no advance and those
// with multiple steps. This residual includes the phase of the Update.
function movement(view,lookup,issue){
  const entries=[],frames=view.updates,holes=[],spans={}
  const againstPost=[],localPrePost=[]
  for(const x of frames.filter(inWindow)){
    const reference=refPair(x,lookup)
    if(!reference){issue(view.who+' missing alignment',x.k);continue}
    if(!x.upper.dynamic||!x.booster.dynamic)issue(view.who+' inactive Update',x.k)
    againstPost.push({k:x.k,frame:x.frame,ut:x.ut,
      upper:offset(reference.upper,x.upper),booster:offset(reference.booster,x.booster)})
  }
  for(let j=0;j<view.post.length;j++){
    const x=view.pre[j],y=view.post[j]
    if(y.k<=0||y.k>last)continue
    const d=move(x,y)
    if(d)localPrePost.push({k:y.k,ut:y.ut,frame:y.frame,...d})
  }
  function local(s){
    const frame=x=>({frame:x.frame})
    return {physicalVsPilotPost:peak(againstPost,x=>x[s].p,frame),
      cachedVsPilotPost:peak(againstPost,x=>x[s].c,frame),
      physicalPreToPost:peak(localPrePost,x=>norm(x[s]),frame)}
  }
  const first=frames[0],lastRow=frames.at(-1)
  let maxTickGap=0,maxWall=0,brackets=0
  if(first.k>maxSpan)issue(view.who+' late first Update',first.k)
  for(let i=1;i<frames.length;i++){
    const x=frames[i-1],y=frames[i],dt=y.k-x.k
    maxTickGap=Math.max(maxTickGap,dt)
    maxWall=Math.max(maxWall,y.at-x.at)
    if(y.frame!==x.frame+1||dt>maxSpan){
      holes.push({from:x.k,to:y.k,frames:[x.frame,y.frame]})
      issue(view.who+' frame or UT gap',y.k)
      continue
    }
    if(!inWindow(y)){brackets++;continue}
    const raw=move(x,y)
    const ref=move(refPair(x,lookup),refPair(y,lookup))
    if(!raw||!ref){
      issue(view.who+' missing Update anchor',y.k)
      continue
    }
    spans[dt]=(spans[dt]??0)+1
    entries.push({k:y.k,ut:y.ut,x,y,raw,ref,diff:residual(raw,ref)})
  }
  const eq=y=>y.y.k===y.x.k
  const release=move(view.hold,first)
  const expected=move(refPair(view.hold,lookup),refPair(first,lookup))
  return {entries,report:{frames:frames.length,firstK:first.k,endK:lastRow.k,brackets,holes,
    maxUtGap:round(maxTickGap*step),maxWallGap:round(maxWall),spans,
    upper:local('upper'),booster:local('booster'),
    holdToFirst:release&&expected?{frames:[view.hold.frame,first.frame],ticks:first.k,
      observedGapChange:round(release.gap),ownerPostGapChange:round(expected.gap),
      excess:residual(release,expected)}:null,
    all:updateStats(entries),repeated:updateStats(entries.filter(eq)),
    single:updateStats(entries.filter(x=>x.y.k-x.x.k===1)),
    multiple:updateStats(entries.filter(x=>x.y.k-x.x.k>1))}}
}
// With repeated samples at a UT there is no privileged frame. Use all
// equal-time pairs for peaks, never choose a best-fitting frame.
function coincident(b,c,key,action){
  const matches=new Map()
  for(const x of c){
    const t=key(x)
    if(!matches.has(t))matches.set(t,[])
    matches.get(t).push(x)
  }
  const out=[]
  for(const x of b)for(const y of matches.get(key(x))??[]){
    assert(out.length<100000,'Excessive repeated Update pairs')
    out.push(action(x,y))
  }
  return out
}
function direct(b,c){
  const sameInterval=coincident(b,c,x=>x.x.ut+'/'+x.y.ut,(a,d)=>({
    ...a,other:d,diff:residual(d.raw,a.raw)
  }))
  const detail=x=>({framesB:[x.x.frame,x.y.frame],framesC2:[x.other.x.frame,x.other.y.frame],
    from:round(x.x.k*step),ticks:x.y.k-x.x.k,B:round(x.raw.gap),C2:round(x.other.raw.gap)})
  const p=(key,a=sameInterval)=>peak(a,x=>x.diff[key],detail)
  return {pairs:sameInterval.length,advancing:sameInterval.filter(x=>x.x.k<x.y.k).length,
    gapC2minusB:p('gap'),cachedC2minusB:p('cached'),distanceC2minusB:p('distance'),
    upperVector:p('upper'),boosterVector:p('booster'),
    repeated:p('gap',sameInterval.filter(x=>x.x.k===x.y.k)),
    oneTick:p('gap',sameInterval.filter(x=>x.x.k+1===x.y.k)),
    multiTick:p('gap',sameInterval.filter(x=>x.x.k+1<x.y.k))}
}
function metadata(v){
  const rx=v.events.filter(x=>x.phase==='rx'),w=v.events.filter(x=>x.phase==='write')
  const first=x=>x?{k:x.k,step:x.step,ut:x.ut,ship:x.ship,frame:x.frame,
    aligned:x.aligned,age:x.phase==='rx'?round(x.ut-x.to):null}:null
  return {session:v.session,releaseK:v.release.k,releaseFrame:v.release.frame,holdFrame:v.hold.frame,
    steps:v.post.length,instanceChanges:v.changes,referenceChanges:v.refs,rx:rx.length,writes:w.length,
    firstRx:first(rx[0]),firstWrite:first(w[0]),aligned:rx.filter(x=>x.aligned).length,
    positioningDelta:peak(rx,x=>norm(sub(x.output,x.input)),x=>({ship:x.ship,aligned:x.aligned,frame:x.frame}))}
}
function inspect(bText,cText){
  const issues=Object.create(null)
  function issue(why,k){(issues[why]??={count:0,firstK:k}).count++}
  const b=read(bText,'B',issue),c=read(cText,'C',issue)
  assert(b.session!==c.session,'Duplicate session')
  same(b,c,['epoch','incident'],'Different pause')
  for(const s of ships)same(b.dynamic[s],c.dynamic[s],['body','id','flight'],'Wrong '+s)
  const lookup=new Map([[b.epoch,{b:b.hold,c:c.hold}]])
  function phase(name){
    // A pre hook can run on the preceding UT. Match by the actual post
    // target step first, then insist the pre hooks themselves agree on UT.
    const forTarget=view=>new Map(view.post.map((x,i)=>[x.k,view[name][i]]))
    const a=forTarget(b),d=forTarget(c),pairs=[]
    for(let k=1;k<=last;k++){
      const x=a.get(k),y=d.get(k)
      if(!x||!y||x.ut!==y.ut){issue(name+' unmatched UT',k);continue}
      const row=both(x,y)
      for(const s of ships)if(!row[s].dynamic)issue(name+' '+s+' not dynamic',x.k)
      pairs.push(row)
      if(name==='post')lookup.set(x.ut,{b:x,c:y})
    }
    if(new Set(pairs.map(x=>x.k)).size!==last||pairs.length!==last)
      issue(name+' incomplete fixed timeline',pairs.length)
    return stats(pairs)
  }
  const pre=phase('pre'),post=phase('post')
  const B=movement(b,lookup,issue),C2=movement(c,lookup,issue)
  const sameFrames=coincident(b.updates.filter(inWindow),c.updates.filter(inWindow),x=>x.ut,both)
  const updatePairs=stats(sameFrames)
  updatePairs.distinctTimes=new Set(sameFrames.map(x=>x.ut)).size
  const comparison=direct(B.entries,C2.entries)
  if(!comparison.advancing)issue('no exact advancing Update intervals',0)
  const hold=paused(b,c)
  for(const s of ships)if(!hold[s].error.dynamic)issue('no dynamic hold '+s,0)
  const summary={complete:!Object.keys(issues).length,issues,epoch:b.epoch,incident:b.incident,
    B:metadata(b),C2:metadata(c),hold,pre,post,updates:{B:B.report,C2:C2.report,
      sameUT:updatePairs,sameInterval:comparison}}
  return {summary,b,c,lookup}
}
export function measureZ(bText,cText){return inspect(bText,cText).summary}

// This stricter method requires a complete per-step intervention witness.
// Nearest-rank percentiles use unrounded absolute values. Multiple renders
// at one UT count once, using the largest observed error at that UT.
const limits={
  success:{max:1,p95:.25,relativeP95:.10},
  partial:{max:2,p95:1,relativeP95:.25},
  minimumRelativeTravel:1,minimumRelativeSteps:120
}
const verdicts=['success','partial','failure']
const worst=(...a)=>verdicts[Math.max(...a.map(x=>verdicts.indexOf(x)))]
function metrics(rows,metric){
  assert(rows.length,'Empty evidence series')
  const values=rows.map(row=>{
    const value=metric(row)
    assert(Number.isFinite(value),'Non-finite evidence series')
    return {row,value}
  })
  const first=values[0].value
  values.sort((a,b)=>Math.abs(a.value)-Math.abs(b.value))
  const {row,value}=values.at(-1)
  return {n:values.length,first,p95:Math.abs(values[Math.ceil(.95*values.length)-1].value),
    max:Math.abs(value),signedPeak:value,k:row.k,ut:row.ut,frame:row.frame}
}
function worstPerUt(rows){
  const map=new Map()
  for(const x of rows){
    if(!map.has(x.ut)||map.get(x.ut).error<x.error)map.set(x.ut,x)
  }
  return [...map.values()]
}
function assess(series,relative){
  for(const tier of ['success','partial']){
    const threshold=limits[tier]
    if(series.every(s=>s.max<=threshold.max&&s.p95<=threshold.p95)&&
        (!relative||relative.p95<=threshold.relativeP95))return tier
  }
  return 'failure'
}
function limitJump(value){
  return value<=limits.success.max?'success':value<=limits.partial.max?'partial':'failure'
}
const dot=(a,b)=>a.reduce((sum,n,i)=>sum+n*b[i],0)
// Window147 captures every endpoint before Luna mutates the stream in place.
// Check the evidence available in this CSV only. No altitude-above-terrain
// or packet delivery receipt is present here.
function endpoint(rx,prefix,id){
  const keys=['Lat','Lon','Alt','Vx','Vy','Vz']
  const v=keys.map(s=>{
    const raw=rx[prefix+s]
    assert(numeric.test(raw)&&Number.isFinite(+raw),id+' missing position or velocity')
    return +raw
  })
  assert(Math.abs(v[0])<=90&&Math.abs(v[1])<=360&&v[2]>0&&norm(v.slice(3))<1500,
    id+' inconsistent position or velocity')
  return v
}
function checkPackets(rx,previous,seen,id){
  assert(rx.fromSub==='0'&&rx.toSub==='0'&&rx.alpha>=0&&rx.alpha<=1&&
    Math.abs(rx.now-rx.ut)<=epsilon&&rx.from>=rx.epoch-epsilon&&rx.from<=rx.to&&
    rx.to<=rx.now+epsilon&&rx.now-rx.from<=.6+epsilon,id+' invalid sample pair')
  const dt=rx.to-rx.from
  const held=rx.to<=rx.epoch+epsilon
  assert((held||dt>=.005&&dt<=.5)&&(!previous||rx.to>=previous.to&&rx.from>=previous.from),
    id+' reversed or stale sample')
  for(const key of ['from','to']){
    const values=endpoint(rx,key,id)
    if(seen.has(rx[key]))assert.deepEqual(values,seen.get(rx[key]),id+' changed sample at same UT')
    else seen.set(rx[key],values)
  }
}
function checkChain(view){
  const {who,updates,post,hold,dynamic}=view
  for(const s of ships){
    const d=dynamic[s]
    assert(d.reference&&d.anchor>0&&d.anchor<=4294967295,who+' missing part reference')
  }
  for(const k of ['root','rb','anchor','reference'])
    assert(dynamic.upper[k]!==dynamic.booster[k],who+' same local part for both vessels')
  // All WaitForFixedUpdate callbacks in a batch must precede the Update
  // of the same frame. Comparing k or UT alone can silently shift a batch.
  let expected=hold.frame+1,done=0
  for(const u of updates){
    assert.equal(u.frame,expected++,who+' lost release or Update frame')
    while(done<u.step){
      const end=post[done++]
      assert(end&&end.frame===u.frame,who+' fixed step belongs to another Update')
    }
  }
  assert.equal(done,post.length,who+' missing final Update')
}
function assessView(view,other,lookup){
  const {pre,post,events,who}=view
  const ship=who==='B'?'booster':'upper',own=who==='B'?'upper':'booster'
  assert(!view.changes&&!view.refs,who+' unstable local identity')
  assert.equal(events.length,post.length*2,who+' missing or duplicate rx/write')
  assert.equal(post[0].k,1,who+' unexpected initial physics step')
  checkChain(view)
  const pairs=[],seen=new Map()
  for(let i=0;i<post.length;i++){
    const start=pre[i],stop=post[i],rx=events[2*i],w=events[2*i+1]
    const id=who+' step '+(i+1)
    assert(start.step===i+1&&stop.step===i+1&&stop.k===i+1&&rx.phase==='rx'&&w.phase==='write',
      id+' intervention order')
    assert(Math.max(start.upper.seq,start.booster.seq)+1===rx.seq&&w.seq===rx.seq+1&&
      w.seq+1===Math.min(stop.upper.seq,stop.booster.seq),id+' intervention outside fixed step')
    same(start[ship],stop[ship],['step','frame','serial','scale'],id+' mixed pre/post')
    for(const x of [rx,w]){
      same(x,stop[ship],['ut','k','step','frame','ship','id','flight','serial','scale'],id+' intervention identity')
      // The clock meters wall time even at 1x. The actual UT grid and
      // fixedDeltaTime are checked independently in readRow and read.
      assert(x.dynamic&&!x.active&&x.scale>0,id+' inactive intervention')
    }
    checkPackets(rx,events[2*i-2],seen,id)
    assert(norm(sub(rx.output,w.output))<=1e-6,id+' different requested target')
    const rootResidual=norm(sub(w.r,w.output))
    assert(rootResidual<=.002,id+' target missed by root')
    if(stop.k>last)continue
    const owner=refPair(stop,lookup),previous=i?refPair(post[i-1],lookup):refPair(view.hold,lookup)
    assert(owner&&previous,id+' unmatched pilot UT')
    const target=owner[ship].p
    const writeError=sub(w.p,target),postError=sub(stop[ship].p,target)
    const effect=sub(stop[ship].p,w.p)
    const relative=sub(sub(target,previous[ship].p),sub(owner[own].p,previous[own].p))
    const projected=sub(w.b,start[own].b).map(n=>n*step)
    const travel=norm(relative)
    pairs.push({
      k:stop.k,ut:stop.ut,frame:stop.frame,aligned:rx.aligned,age:rx.ut-rx.to,
      rootResidual,write:norm(writeError),after:norm(postError),integrated:norm(effect),
      velocityResidual:norm(sub(effect,projected)),relativeTravel:travel,
      // Projection in fractions of this step's actual relative displacement.
      // Zero indicates agreement. Positive values indicate a lead.
      relativeTicks:travel>=limits.minimumRelativeTravel?dot(postError,relative)/(travel*travel):null,
      storedCenter:norm(sub(stop[ship].c,owner[ship].c)),
      signedAltitude:stop[ship].hp-owner[ship].hp
    })
  }
  assert.equal(pairs.length,last,who+' incomplete 3s physical window')
  const aligned=pairs.filter(x=>x.aligned===1).length
  const observable=pairs.filter(x=>x.relativeTicks!==null)
  assert(observable.length>=limits.minimumRelativeSteps,who+' insufficient relative-motion excitation')
  const series=key=>metrics(pairs,x=>x[key])
  const postError=series('after'),writeError=series('write')
  const relativeError=metrics(observable,x=>x.relativeTicks)
  const rendered=[],sameTime=[],frozen=[],local=[],visible=[],frozenVisible=[]
  const ownerFrames=new Map()
  for(const x of [other.hold,...other.updates.filter(inWindow)]){
    if(!ownerFrames.has(x.ut))ownerFrames.set(x.ut,[])
    ownerFrames.get(x.ut).push(x)
  }
  let previous=null
  for(const x of [view.hold,...view.updates]){
    if(x.k>last)break
    const ref=refPair(x,lookup)
    assert(ref&&x[ship].dynamic,who+' missing rendered endpoint')
    const offset=sub(x[ship].p,ref[ship].p)
    const localOffset=sub(x[own].p,ref[own].p)
    const sample={ut:x.ut,k:x.k,frame:x.frame,error:norm(offset),offset,localOffset}
    if(previous&&previous.ut===x.ut)sameTime.push({...sample,jump:norm(sub(offset,previous.offset)),
      localJump:norm(sub(localOffset,previous.localOffset))})
    // A pilot can move during a zero-advance release frame. Compare the
    // actual owner images as well as the fixed reference, even at k=0.
    for(const pilot of ownerFrames.get(x.ut)??[]){
      const group=x.k?visible:frozenVisible
      group.push({...sample,error:norm(sub(x[ship].p,pilot[ship].p))})
    }
    if(!x.k)frozen.push(sample)
    else{
      rendered.push(sample)
      local.push({...sample,error:norm(localOffset)})
    }
    previous=sample
  }
  assert(rendered.length>0,who+' no rendered advancing frame')
  const unique=worstPerUt(rendered)
  const updateError=metrics(unique,x=>x.error)
  const localUpdateError=metrics(worstPerUt(local),x=>x.error)
  const visibleError=metrics(worstPerUt(visible),x=>x.error)
  const firstJump=norm(sub(rendered[0].offset,frozen.at(-1).offset))
  const localFirstJump=norm(sub(rendered[0].localOffset,frozen.at(-1).localOffset))
  const holdError=metrics(frozen,x=>x.error)
  const localHoldError=metrics(frozen,x=>norm(x.localOffset))
  const visibleHoldError=metrics(frozenVisible,x=>x.error)
  const repeat=sameTime.length?metrics(sameTime,x=>x.jump):null
  const localRepeat=sameTime.length?metrics(sameTime,x=>x.localJump):null
  const stepVerdict=aligned===last?assess([postError,updateError,visibleError,localUpdateError],relativeError):'failure'
  const transitionVerdict=limitJump(Math.max(holdError.max,firstJump,repeat?.max??0,
    localHoldError.max,visibleHoldError.max,localFirstJump,localRepeat?.max??0))
  const scales=post.map(x=>x[ship].scale)
  return {ship,stepVerdict,transitionVerdict,steps:pairs.length,aligned,
    wallScale:[Math.min(...scales),Math.max(...scales)],
    holdError,firstJump,firstFrameK:rendered[0].k,sameTimeJump:repeat,
    localHoldError,visibleHoldError,localFirstJump,localSameTimeJump:localRepeat,
    postError,updateError,visibleError,localUpdateError,relativeError,writeError,writeToPost:series('integrated'),
    rootToRequest:series('rootResidual'),cachedPostError:series('storedCenter'),
    velocityResidual:series('velocityResidual'),first:pairs[0],atWorstPost:pairs[postError.k-1]}
}
export function verifyZ(bText,cText){
  const {summary,b,c,lookup}=inspect(bText,cText)
  assert(summary.complete,'Incomplete coverage: '+JSON.stringify(summary.issues))
  const booster=assessView(b,c,lookup),upper=assessView(c,b,lookup)
  const stepVerdict=worst(booster.stepVerdict,upper.stepVerdict)
  const transitionVerdict=worst(booster.transitionVerdict,upper.transitionVerdict)
  return {complete:true,overall:worst(stepVerdict,transitionVerdict),stepVerdict,transitionVerdict,
    incident:b.incident,epoch:b.epoch,limits,booster,upper,
    coverage:{B:summary.updates.B.spans,C2:summary.updates.C2.spans,
      advancing:summary.updates.sameInterval.advancing,distinctTimes:summary.updates.sameUT.distinctTimes}}
}
if(process.argv[1]&&pathToFileURL(process.argv[1]).href===import.meta.url){
  try{
    assert.equal(process.argv.length,4,'node check-release.mjs Z-B.csv Z-C2.csv')
    const result=verifyZ(...process.argv.slice(2).map(p=>readFileSync(p,'utf8')))
    console.log(JSON.stringify(result,null,2))
    if(result.overall!=='success')process.exitCode=1
  }catch(e){
    // Do not include user-specific paths or raw field contents in output.
    const reason=e.code==='ERR_ASSERTION'?e.message:'Unable to read or validate release data'
    console.error(JSON.stringify({complete:false,overall:'inconclusive',reason}));process.exitCode=2
  }
}
