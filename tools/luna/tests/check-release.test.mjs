import test from 'node:test'
import assert from 'node:assert/strict'
import {measureZ,verifyZ,header} from '../check-release.mjs'

const fields=header.split(',')
function csv(rows){return [header,...rows.map(x=>fields.map(k=>x[k]??'NaN').join(','))].join('\r\n')+'\r\n'}
function fake(role,{late=0,skip=3,repeated=1,end=150}={}){
  const guest=role==='C'
  const session=guest?'9007199254740993':'9007199254740992'
  let frame=guest?50:100,seq=40
  const list=[]
  function record(phase,ship,k){
    const upper=ship==='upper',pilot=upper?'B':'C',active=pilot===role
    const ut=100+.02*k,serial=100+k
    const flight=upper?64:108,root=flight+(guest?100:0)
    const id=(upper?'a':'b').repeat(32)
    const control='NSP_KSP'+pilot
    const h=upper?40000+k*12:33000+k*2
    const error=active?0:(upper?3:-1)
    return {seq:++seq,at:seq/500+10,ut,epoch:100,dt:.02,scale:phase==='hold'?0:1,k,step:k,
      frame,phase,role,session,incident:9,serial,ship,id,body:1,vref:-root,flight,root,rb:root+1000,
      reference:root,n:upper?5:12,active:+active,loaded:1,packed:0,kin:0,anchor:flight,control,update:control,
      h,vz:upper?600:100,hp:h+error,hc:h+2*error,hr:h+error+1,px:600000+h+error,py:0,pz:0,
      cx:600000+h+2*error,cy:0,cz:0,rx:600000+h+error+1,ry:0,rz:0,tx:600000+h,ty:0,tz:0,
      vx:0,vy:0,vzBody:0,bx:0,by:0,bz:0,aligned:0,errors:0}
  }
  function pair(phase,k){
    const a=record(phase,'upper',k),b=record(phase,'booster',k);b.at=a.at
    if(guest&&phase==='update'&&k===12){a.hp+=2;a.px+=2}
    list.push(a,b)
  }
  pair('hold',0)
  list.push(...list.map(x=>({...x,phase:'dynamic'})))
  frame++
  for(let k=0;k<=end;k++){
    if(k){
      pair('pre',k)
      if(k===7){
        const ship=guest?'upper':'booster',x=record('rx',ship,k)
        list.push({...x,fromId:x.id,toId:x.id,fromBody:1,toBody:1,from:x.ut-.1,to:x.ut-.04,now:x.ut,
          alpha:1,inX:1,inY:2,inZ:3,outX:4,outY:6,outZ:3,aligned:1})
        list.push({...record('write',ship,k),outX:4,outY:6,outZ:3})
      }
      pair('post',k)
    }
    if(k<late||k===skip)continue
    if(k===late)pair('release',k)
    pair('update',k)
    frame++
    if(k===repeated){
      pair('update',k);frame++
    }
  }
  const final=record('end','upper',end);final.frame--
  list.push(final)
  return list
}
const b=csv(fake('B'))
function change(fn,opts){
  const rows=fake('C',opts)
  fn(rows)
  return measureZ(b,csv(rows))
}
test('same UT, distinct session IDs above 2^53, physical, cache, repeated and batched frames',()=>{
  const r=change(()=>{})
  assert.equal(r.complete,true)
  assert.notEqual(r.B.session,r.C2.session)
  assert.equal(r.pre.pairs,150)
  assert.equal(r.post.pairs,150)
  assert.equal(r.hold.upper.error.alt,3)
  assert.equal(r.hold.booster.error.alt,-1)
  assert.equal(r.post.upper.physical.max,3)
  assert.equal(r.post.upper.cached.max,6)
  assert.equal(r.post.booster.physical.max,1)
  assert.equal(r.updates.sameUT.upper.physical.max,5)
  assert.equal(r.updates.C2.repeated.count,1)
  assert.equal(r.updates.C2.multiple.count,1)
  assert.equal(r.updates.C2.multiple.gapChange.max,20)
  assert.equal(r.updates.C2.multiple.excess.max,0)
  assert.equal(r.updates.C2.single.excess.max,2)
  assert.equal(r.updates.sameInterval.gapC2minusB.max,2)
  assert.equal(r.C2.positioningDelta.max,5)
  assert.equal(r.C2.aligned,1)
})
test('different frame rates, multiple fixed steps before release, no guessed frame',()=>{
  const r=change(()=>{},{late:2,skip:12,repeated:8})
  assert(r.complete)
  assert.equal(r.C2.releaseK,2)
  assert.equal(r.updates.C2.holdToFirst.observedGapChange,20)
  assert.equal(r.updates.C2.holdToFirst.excess.gap,0)
  assert.equal(r.updates.sameInterval.gapC2minusB.max,0)
  assert.equal(r.updates.sameUT.upper.physical.max,3)
})
test('measure Update against owner post even without a matching display frame',()=>{
  const r=measureZ(csv(fake('B',{skip:12})),csv(fake('C')))
  assert.equal(r.updates.sameUT.upper.physical.max,3)
  assert.equal(r.updates.C2.upper.physicalVsPilotPost.max,5)
  assert.equal(r.updates.C2.upper.physicalVsPilotPost.at,.24)
  assert.equal(r.updates.C2.upper.cachedVsPilotPost.max,6)
  assert.equal(r.updates.C2.booster.physicalVsPilotPost.max,0)
})
test('pre at preceding UT remains paired with its actual post step',()=>{
  function previous(role){
    const rows=fake(role)
    for(const x of rows)if(x.phase==='pre'){x.k--;x.ut=100+x.k*.02}
    return csv(rows)
  }
  const r=measureZ(previous('B'),previous('C'))
  assert(r.complete)
  assert.equal(r.pre.pairs,150)
})
test('transverse shift is visible without altitude change',()=>{
  const r=change(rows=>{
    const x=rows.find(o=>o.k===55&&o.phase==='post'&&o.ship==='upper')
    x.py=4
    x.hp=Math.hypot(x.px,x.py)-600000
  })
  assert(r.complete)
  assert.equal(r.post.upper.physical.max,5)
  assert.equal(r.post.upper.physical.at,1.1)
})
test('dropped frame and long Update interval produce coverage errors, no bridge',()=>{
  const r=change(rows=>{
    for(const x of rows)if(x.k>6)x.frame++
    const filtered=rows.filter(x=>x.phase!=='update'||x.k<11||x.k>15)
    for(const x of filtered)if(x.k>11)x.frame-=Math.min(5,x.k-11)
    filtered.slice(4).forEach((x,i)=>x.seq=i+43)
    rows.splice(0,rows.length,...filtered)
  })
  assert(!r.complete)
  assert.equal(r.updates.C2.holes.length,2)
  assert.equal(r.updates.C2.maxUtGap,.12)
  assert.equal(r.updates.C2.spans[6],undefined)
})
test('equal rounded steps but mismatched UT are not paired',()=>{
  const r=change(rows=>{for(const x of rows)if(x.k===50)x.ut+=.0000001})
  assert(!r.complete)
  assert.equal(r.post.pairs,149)
  assert.equal(r.pre.pairs,149)
})
test('non-dynamic copy does not borrow its earlier centre',()=>{
  const r=change(rows=>{
    rows[0].packed=1;rows[0].kin=1
    rows[2].frame--;rows[2].seq-=2;rows[2].at-=.2
  })
  assert(!r.complete)
  assert.equal(r.hold.upper.error.dynamic,false)
  assert.equal(r.hold.upper.lastDynamicError.dynamic,true)
})
test('replacement of Unity root instance is flagged separately from flight ID',()=>{
  const r=change(rows=>{rows.find(x=>x.k===5).root++})
  assert(!r.complete)
  assert.equal(r.C2.instanceChanges,1)
})
const reject={
  'role swap':r=>r[2].role='B',
  'wrong session':r=>r[14].session='9007199254740992',
  'duplicated session':r=>r.forEach(x=>x.session='9007199254740992'),
  'different incident':r=>r.forEach(x=>x.incident=11),
  'hold alias mismatch':r=>r[2].h++,
  'body mismatch':r=>r[42].body=6,
  'missing update lock':r=>r[14].update='-',
  'lost ownership':r=>r[1].control='NSP_KSPB',
  'root reassigned':r=>r[25].flight++,
  'wrong vessel':r=>r[20].id='a1'.repeat(16),
  'reversed QPC':r=>r[10].at-=1,
  'scale changed':r=>r[0].scale=1,
  'position changed in release callback':r=>{r[4].px++;r[4].hp++},
  'wrong UT':r=>r[22].ut+=.02,
  'lost row':r=>r.splice(20,1),
  'duplicate sequence':r=>r[20].seq--,
  'mismatched reference packet':r=>r.find(x=>x.phase==='rx').fromId='f'.repeat(32),
  'unsealed':r=>r.pop(),
  'fault':r=>r.at(-1).errors++,
  'NaN centre':r=>r[20].px=NaN,
  'incompatible magnitude':r=>r[20].px++,
  'wrong post phase':r=>r.find(x=>x.phase==='post').phase='update',
  'stopped at 2.98':r=>r.splice(-7,6),
  'missing release':r=>r[4].phase='update',
  'unknown journal':r=>r[19].phase='custom'
}
for(const [name,fn] of Object.entries(reject))test('reject '+name,()=>assert.throws(()=>change(fn)))

// Artificial metered playback. Upper and booster travel 12 and 2 m per
// fixed tick respectively, so the commanded displacement of the local
// replica is -10 m before integration in C2 and +10 m in B.
function calibrated(role,{at=()=>.05,frozen=0,extra=0}={}){
  const rows=fake(role).filter(x=>!['rx','write'].includes(x.phase))
  const output=[]
  const sign=role==='B'?-1:1
  for(const x of rows){
    const offset=x.active?0:x.k?sign*at(x.k):frozen
    x.hp=x.h+offset
    x.px=x.hp+600000
    x.rx=x.px+1;x.hr=x.hp+1
    x.cx=x.h+600000;x.hc=x.h
    if(x.phase!=='hold'&&x.phase!=='dynamic')x.scale=1.05
  }
  for(const x of rows){
    if(x.phase==='post'&&x.ship==='upper'){
      const copy=role==='C'?x:rows.find(r=>r.phase==='post'&&r.ship==='booster'&&r.k===x.k)
      const target=copy.rx-sign*10
      const left=Math.max(0,copy.k-2),right=copy.k-1
      const alt=k=>role==='C'?40000+12*k:33000+2*k,speed=role==='C'?600:100
      const packet={...copy,phase:'rx',aligned:1,fromId:copy.id,toId:copy.id,fromBody:1,toBody:1,
        fromSub:0,toSub:0,alpha:.25,now:copy.ut,from:100+.02*left,to:100+.02*right,
        fromLat:0,fromLon:0,fromAlt:alt(left),toLat:0,toLon:0,toAlt:alt(right),
        fromVx:speed,fromVy:0,fromVz:0,toVx:speed,toVy:0,toVz:0,
        inX:target+1,inY:0,inZ:0,outX:target,outY:0,outZ:0}
      const w={...copy,phase:'write',outX:target,outY:0,outZ:0,rx:target,hr:target-600000,
        px:target-1,hp:target-600001,bx:sign*500}
      output.push(packet,w)
    }
    if(extra&&x.k===1&&x.phase==='update'&&!x.active&&x.frame===rows.find(r=>r.k===1&&r.phase==='update').frame+1){
      x.px+=extra;x.hp+=extra
    }
    output.push(x)
  }
  return renumber(output)
}
function renumber(rows){
  rows.slice(4).forEach((x,i)=>x.seq=43+i)
  return rows
}
const good=csv(calibrated('B'))
function verify(options={},modify=()=>{}){
  const rows=calibrated('C',options)
  modify(rows)
  return verifyZ(good,csv(rows))
}
test('3D accepts full chains, repeated frames and a multiple-step frame',()=>{
  const result=verify()
  assert.equal(result.overall,'success')
  assert.equal(result.upper.steps,150)
  assert.equal(result.booster.aligned,150)
  assert.equal(result.upper.writeToPost.max,10)
  assert(result.upper.writeError.max>9.9)
  assert(result.upper.postError.max<.051)
  assert(result.upper.velocityResidual.max<1e-7)
  assert.equal(result.coverage.B[2],1)
  assert.equal(result.coverage.C2[0],1)
})
test('3D distinguishes residual step from stale hold even if post passes',()=>{
  const result=verify({frozen:-709})
  assert.equal(result.stepVerdict,'success')
  assert.equal(result.transitionVerdict,'failure')
  assert.equal(result.overall,'failure')
  assert.equal(result.upper.holdError.max,709)
  assert(result.upper.firstJump>709)
})
test('3D rejects a complete relative tick even with a perfect write',()=>{
  const r=verify({at:()=>10})
  assert.equal(r.stepVerdict,'failure')
  assert.equal(r.upper.writeError.max,0)
  assert.equal(r.upper.postError.p95,10)
  assert.equal(r.upper.relativeError.p95,1)
})
test('3D enforces the exact rank of P95 and catches the peak separately',()=>{
  const good=verify({at:k=>k<=7?.75:.25})
  assert.equal(good.upper.postError.p95,.25)
  assert.equal(good.overall,'success')
  const partial=verify({at:k=>k<=8?.75:.25})
  assert.equal(partial.upper.postError.p95,.75)
  assert.equal(partial.overall,'partial')
  assert.equal(verify({at:k=>k===80?1.01:.1}).stepVerdict,'partial')
  assert.equal(verify({at:k=>k===80?2.01:.1}).stepVerdict,'failure')
})
test('3D inclusive limits on first advance, peak and P95',()=>{
  assert.equal(verify({at:k=>k===1?1:0}).overall,'success')
  assert.equal(verify({at:k=>k===1?2:1}).overall,'partial')
  assert.equal(verify({at:k=>k===1?2.00001:1}).overall,'failure')
  assert.equal(verify({at:()=>1.00001}).stepVerdict,'failure')
})
test('3D held error and release jump have independent inclusive limits',()=>{
  assert.equal(verify({frozen:1}).transitionVerdict,'success')
  assert.equal(verify({frozen:2}).transitionVerdict,'partial')
  assert.equal(verify({frozen:-2}).transitionVerdict,'failure')
})
test('3D visible owner teleport cannot hide behind a good replica post',()=>{
  const r=verify({},rows=>{
    const x=rows.find(x=>x.phase==='update'&&x.active&&x.k===120)
    x.hp+=3;x.px+=3
  })
  assert.equal(r.stepVerdict,'failure')
  assert.equal(r.upper.localUpdateError.max,3)
  assert.equal(r.booster.visibleError.max>3,true)
  assert.equal(r.booster.postError.max<.1,true)
})
test('a temporary pilot displacement during zero-advance release fails the transition',()=>{
  const r=verify({},rows=>{
    for(const x of rows)if(x.k===0&&x.active&&['release','update'].includes(x.phase)){
      x.hp+=3
      x.px+=3
    }
  })
  assert.equal(r.stepVerdict,'success')
  assert.equal(r.transitionVerdict,'failure')
  assert.equal(r.overall,'failure')
  assert.equal(r.upper.localHoldError.max,3)
  assert.equal(r.upper.localFirstJump,3)
  assert.equal(r.booster.visibleHoldError.max,3)
})
test('opposite sub-metre shifts can separate the two displays at zero advance',()=>{
  const result=verifyZ(...['B','C'].map(role=>{
    const rows=calibrated(role)
    for(const x of rows)if(x.ship==='booster'&&x.k===0&&['release','update'].includes(x.phase)){
      const shift=role==='B'?.75:-.75
      x.hp+=shift;x.px+=shift
    }
    return csv(rows)
  }))
  assert.equal(result.booster.visibleHoldError.max,1.5)
  assert.equal(result.transitionVerdict,'partial')
  assert.equal(result.stepVerdict,'success')
})
test('paired pre at preceding UT and a skipped clock serial do not shift the fixed step',()=>{
  const r=verifyZ(...['B','C'].map(role=>{
    const rows=calibrated(role)
    for(const x of rows){
      if(x.phase==='pre'){x.k--;x.ut=100+.02*x.k}
      if(!['dynamic','hold'].includes(x.phase))x.serial+=2
    }
    return csv(rows)
  }))
  assert.equal(r.overall,'success')
  assert.equal(r.upper.first.k,1)
})
for(const [name,prev,perturb] of [
  ['both clients skip pre k=75',k=>k<=75,0],
  ['both clients repeat pre k=75',k=>k>75,0],
  ['same k with a different current UT',()=>false,-1e-7],
  ['same k with a different preceding UT',()=>true,1e-7]
])test('reject '+name,()=>{
  const inputs=['B','C'].map(role=>{
    const rows=calibrated(role)
    for(const x of rows)if(x.phase==='pre'){
      if(prev(x.step))x.k--
      x.ut=100+.02*x.k+(x.step===75?perturb:0)
    }
    return csv(rows)
  })
  assert.throws(()=>verifyZ(...inputs),/Pre phase, cadence or UT changed/)
})
for(const flag of ['packed','kin'])test('reject remote '+flag+' on release alone despite identical centres',()=>{
  assert.throws(()=>verify({},rows=>{
    rows.find(x=>x.phase==='release'&&!x.active)[flag]=1
  }),/Inactive release or first Update/)
})
test('3D scalar cadence must remain physical even with wall-clock metering',()=>{
  assert.throws(()=>verify({},rows=>{rows.find(x=>x.phase==='post').dt=.019}))
  assert.equal(verify().upper.wallScale[0],1.05)
})
test('3D rejects an unobservable handoff without enough relative motion',()=>{
  assert.throws(()=>verify({},rows=>{
    for(const x of rows)if(x.ship==='booster'&&x.phase==='post'){
      x.hp+=10*x.k;x.px+=10*x.k
    }
  }),/relative-motion/)
})
test('3D catches a transient error confined to a repeated UT',()=>{
  const r=verify({extra:3})
  assert.equal(r.upper.updateError.n,149)
  assert.equal(r.upper.postError.max<.051,true)
  assert.equal(r.upper.updateError.max>3,true)
  assert.equal(r.stepVerdict,'failure')
  assert.equal(r.transitionVerdict,'failure')
})
test('3D transverse motion alone can fail even with near-zero altitude error',()=>{
  const r=verify({},rows=>{
    const x=rows.find(x=>x.ship==='upper'&&x.k===45&&x.phase==='post')
    x.py=4;x.hp=Math.hypot(x.px,x.py)-600000
  })
  assert.equal(r.stepVerdict,'failure')
  assert.equal(r.upper.postError.max>4,true)
  assert.equal(Math.abs(r.upper.atWorstPost.signedAltitude)<.051,true)
})
test('3D unaligned intervention is measured as failure',()=>{
  const r=verify({},rows=>{rows.find(x=>x.phase==='rx').aligned=0})
  assert.equal(r.upper.aligned,149)
  assert.equal(r.stepVerdict,'failure')
})
const invalid={
  'missing reference':a=>{for(const x of a)x.reference=0},
  'missing anchor':a=>{for(const x of a)x.anchor=0},
  'shared rigid body':a=>{for(const x of a)x.rb=1},
  'same wrong subspace on both samples':(a,i)=>a[i].fromSub=a[i].toSub=4,
  'bad now stamp':(a,i)=>a[i].now+=.02,
  'future endpoint':(a,i)=>a[i].to+=.04,
  'sample before pause':a=>a.find(x=>x.phase==='rx').from-=.02,
  'reversed stream':(a,i)=>a[i].to=a[i].from-=.04,
  'changed velocity on repeated UT':(a,i)=>a[i].fromVx++,
  'changed frozen coordinate':a=>a.find(x=>x.phase==='rx').toLon+=1,
  'non-finite source velocity':(a,i)=>a[i].fromVy=NaN,
  'missing destination latitude':(a,i)=>delete a[i].toLat,
  'out of range longitude':(a,i)=>a[i].toLon=999,
  'pre serial one behind':(a,i)=>{a[i-1].serial--;a[i-2].serial--},
  'pre inconsistent scale':(a,i)=>{a[i-1].scale=a[i-2].scale=.95},
  'step moved onto the previous display frame':(a,i)=>{
    for(const x of a.slice(i-2,i+4))x.frame--
  },
  'lost release frame':a=>{for(const x of a.slice(4))x.frame++},
  'missing write':(a,i)=>{a.splice(i+1,1);renumber(a)},
  'duplicate rx':(a,i)=>{a.splice(i,0,{...a[i]});renumber(a)},
  'rx and write reversed':(a,i)=>{[a[i],a[i+1]]=[a[i+1],a[i]];renumber(a)},
  'wrong intervention frame':(a,i)=>a[i].frame++,
  'target differs from requested':(a,i)=>a[i].outY++,
  'different subspace':(a,i)=>a[i].fromSub++,
  'nonfinite time':(a,i)=>a[i].to=NaN,
  'inverted sample pair':(a,i)=>a[i].from=a[i].to+.1,
  'write missed root':(a,i)=>{a[i+1].rx+=.003;a[i+1].hr+=.003},
  'local reference change':(a,i)=>a[i].reference++,
  'mixed serial within step':(a,i)=>a[i].serial++,
  'wrong step number':(a,i)=>a[i].step++,
  'missing render frame':a=>{for(const x of a)if(x.k>=10)x.frame++},
  'mismatched stepping times':a=>{for(const x of a)if(x.k===28)x.ut+=1e-7}
}
for(const [name,fn] of Object.entries(invalid))test('3D inconclusive on '+name,()=>{
  assert.throws(()=>verify({},rows=>fn(rows,rows.findIndex(x=>x.phase==='rx'&&x.k===50))))
})
