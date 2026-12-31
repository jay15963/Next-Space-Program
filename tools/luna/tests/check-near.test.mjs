import {strict as assert} from 'node:assert'
import {delta,measure,auditResume} from '../check-near.mjs'

const upper='a'.repeat(32), lower='b'.repeat(32)
const base=135123456789
const ut=t=>Math.trunc(t/1e9)+'.'+String(t%1e9).padStart(9,'0')
const instant=i=>ut(base+Math.round(i*19999999.552965164))
function ready(role){
  const session=role==='B'?'9007199254740992':'9007199254740993'
  const context='incident=7 warning=11 session='+session
  return [
    '1.2000 HOLD 135.123457 role='+role+' '+context,
    '4.2100 NEAR RESUME BLOCKED role='+role+' reason=pilot-not-ready '+context,
    ...(role==='C'?['7.2100 NEAR RESUME BLOCKED role=C reason=waiting-for-arm '+context]:[]),
    (role==='B'?'6.1000':'8.1000')+' PAIR START base='+ut(base)+' '+context+' role='+role+' booster='+lower,
    (role==='B'?'6.1100':'8.1100')+' RELIEF PROOF role='+role+' active=True incident=7 warning=11',
    ...(role==='B'?['9.6000 cmd resume 7 11','9.6300 QUEUED resume incident=7 warning=11 frames=3 role=B both=True']:[]),
    '9.6900 HOLD 135.123457 role='+role+' '+context,
    '9.7500 CLOCK 135.123457 role='+role+' incident=0 warning=0 session='+session,
    '9.7600 RELIEF PROOF role='+role+' active=False incident=0 warning=0'
  ].join('\n')
}
function sample(role,startAtZero=false){
  const lines=[ready(role)]
  let k=0
  for(let i=startAtZero?0:1;i<=801;i++){
    k++
    const frame=Math.floor(k/(role==='B'?2:3))+112,wall=(10+k/50).toFixed(4)
    for(const phase of ['pre','post']){
      const j=phase==='pre'?i-1:i
      for(const n of [5,12]){
        const own=n===5?'B':'C',active=own===role,id=n===5?upper:lower
        let h=20000+(n===5?80:0)+j*7,lon=179.99999
        if(!active && phase==='post'){
          if(role==='B' && i===53)h-=7
          if(role==='C' && i===750)h+=6.94
          if(role==='C' && i===405)lon=-179.99999
        }
        const coord='5,'+lon+','+h,packed=i<52
        lines.push(wall+' PAIR '+instant(j)+' k='+k+' frame='+frame+' phase='+phase+
          ' dt=0.020000 role='+role+' id='+id+' n='+n+' root='+n+' own='+own+' upd='+own+
          ' loaded=True packed='+(packed?'True':'False')+' active='+(active?'True':'False')+
          ' body=Kerbin R=600000.000 h='+h+' agl='+h+' v=350 com='+coord+' pos='+coord+' phys='+(packed?'NA':coord))
      }
    }
  }
  lines.push('27.0000 PAIR END ut='+instant(801)+' k='+k+' post='+k+' miss=0')
  return lines.join('\n')
}
const b=sample('B'),c=sample('C',true)
const started=c.split('\n').find(s=>s.includes(' PAIR START '))
const stale=started.replace('8.1000','7.8000').replace('warning=11','warning=10')+'\n7.9000 PAIR CANCEL stale proof\n'
const ok=measure(b,c.replace(started,stale+started))
assert.deepEqual({...ok.coverage.issues},{})
assert.equal(ok.resume.waits.B.count,1)
assert.deepEqual(ok.resume.waits.C.reasons,{'pilot-not-ready':1,'waiting-for-arm':1})
assert.equal(ok.coverage.complete,true)
assert.equal(ok.coverage.post,750)
assert.equal(ok.coverage.pre,750)
assert.equal(ok.transition.centres.complete,true)
assert.equal(ok.transition.centres.release.B,7)
assert.equal(ok.transition.centres.release.C,0)
assert.equal(ok.transition.centres.release.difference,-7)
assert.equal(ok.transition.roots.disagreement.max,7)
assert.equal(ok.transition.roots.steps,12)
assert.equal(ok.post.B.altitude.max,7)
assert.equal(ok.post.B.altitude.signed,-7)
assert.equal(ok.post.B.altitude.at,(Number(instant(53).replace('.',''))-base)/1e9)
assert.equal(ok.post.B.movementAtPeak.previous,7)
assert.equal(ok.post.B.packedAltitude.max,0)
assert.equal(ok.post.C.altitude.max,6.94)
assert.equal(ok.post.C.bySecond[14],6.94)
assert.equal(ok.pre.B.max,0)
assert.equal(ok.phaseChange.oneTick,750)
assert.equal(ok.phaseChange.B.signed,-7)
assert.equal(ok.post.B.atPeak.physicalAltitude,-7)
assert.ok(ok.post.C.lateral.max>.2 && ok.post.C.lateral.max<.25)
assert.ok(ok.timing.B.sameRenderFrame>0)
assert.ok(ok.timing.B.maxGridErrorNs<500)
assert.ok(Math.abs(delta([0,180,0],[0,-180,8],600000).distance-8)<1e-8)

const findLine=(log,slot,n=5)=>log.split('\n').find(line=>line.includes(' k='+slot+' ')&&line.includes(' phase=post ')&&line.includes(' n='+n+' '))
const bad=(x,y=c)=>assert.equal(measure(x,y).coverage.complete,false)
const line=findLine(b,53)
bad(b.replace(line,line+'\n'+line))
bad(b.replace(line,''))
const missingTransition=measure(b.replace(line,''),c)
assert.equal(missingTransition.transition.roots.release,null)
assert.equal(missingTransition.transition.centres.steps,10)
assert.equal(missingTransition.transition.centres.complete,false)
const cachedOnly=measure(b.replace(line,line.replace(/com=\S+/, 'com=5,179.99999,20454')),c)
assert.equal(cachedOnly.transition.roots.release.B,7)
assert.equal(cachedOnly.transition.centres.release.B,10)
bad(b.replace(line,'11.0600 PAIR MISS '+instant(53)+' k=53 frame=138 phase=post role=B count=1'))
bad(b.replace(line,line.replace('root=5 ','root=42 ')))
bad(b.replace(/27\.0000 PAIR END.*$/,''))
bad(b.replace(line,line.replace(/phys=.*$/,'phys=NA')))
bad(b.replace('PAIR END ut='+instant(801),'PAIR END ut='+instant(800)))
// A single elapsed nanosecond does not qualify as the same UT.
const off=ut(Number(instant(53).replace('.',''))+1)
const shifted=b.split('\n').map(s=>s.includes(' k=53 ')&&s.includes(' phase=post ')?s.replace(instant(53),off):s).join('\n')
const partial=measure(shifted,c)
assert.equal(partial.coverage.complete,false)
assert.equal(partial.coverage.post,749)
assert.equal(partial.coverage.issues['different post UT'].count,1)
// Removing the same slot in both logs may never count as complete coverage.
const gap=log=>log.split('\n').filter(s=>!s.includes(' PAIR '+instant(312)+' ')).join('\n')
bad(gap(b),gap(c))
bad(b.replaceAll(' PAIR '+instant(311)+' ',' PAIR '+instant(310)+' '))
bad(b,c.replace('incident=7','incident=99'))
bad(b,c.replace('9007199254740993','9007199254740992'))
assert.throws(()=>measure(b.replace(line,line.replace(' h=',' h=NaN')) ,c))
bad(b.replace(line,'11.0600 PAIR CANCEL stale proof'))
bad('10.0000 PAIR ERROR k=1 post=0 reason=timeout')
const B=ready('B'),C=ready('C')
const refuse=(x,y=C)=>assert.equal(auditResume(x,y).valid,false)
const filter=(s,key)=>s.split('\n').filter(l=>!l.includes(key)).join('\n')
const previous='0.8000 HOLD 135.123457 role=B incident=7 warning=10 session=9007199254740992'+
  ' scene=FLIGHT scale=0.000 link=False fresh=True focus='+upper+
  ' clock=135.123457 rate=0 n=2 serial=70 rev=7 total=1 readyFrames=0'
const revised=previous.replace('0.8000','1.2000').replace('warning=10','warning=11')
  .replace('n=2 ','n=1 ').replace('serial=70 rev=7','serial=71 rev=8')
const confirmed=B.replace(B.split('\n')[0],revised)
const outage=previous+'\n'+confirmed
assert.ok(auditResume(outage,C).valid)
assert.equal(auditResume(outage,C).waits.B.supersededHolds,1)
for(const [from,to] of [['rev=8','rev=9'],['n=1 ','n=2 '],['warning=10','warning=9'],
  ['readyFrames=0','readyFrames=1'],['incident=7','incident=6'],['role=B','role=C'],
  ['clock=135','clock=136'],['scale=0.000','scale=1.000'],['serial=71','serial=70'],
  ['session=9007199254740992','session=9007199254740993'],[upper,lower],
  ['resume 7 11','resume 7 10'],['fresh=True','fresh=False']]){
  refuse(outage.replace(from,to))
}
refuse(previous+'\n1.1000 RELIEF PROOF role=B active=True incident=7 warning=10\n'+confirmed)
refuse(B.replace('9.6000 cmd',previous.replace('0.8000','9.5000')+'\n9.6000 cmd'))
assert.ok(auditResume(B,C).valid)
assert.ok(auditResume(filter(B,'BLOCKED'),filter(C,'BLOCKED')).valid)
refuse(filter(B,'active=True'))
refuse(B,filter(C,'active=True'))
refuse(filter(B,'PAIR START'))
refuse(B,filter(C,'PAIR START'))
refuse(B.replace('both=True','both=False'))
refuse(B.replace('frames=3','frames=1'))
refuse(B.replace('resume 7 11','resume 8 11'))
refuse(filter(B,'QUEUED resume'))
refuse(filter(B,'cmd resume'))
refuse(B.replace('9.6300','9.6100 RELIEF PROOF role=B active=False incident=7 warning=11\n9.6300'))
refuse(B,C.replace('9.6900','9.6299 RELIEF PROOF role=C active=False incident=7 warning=11\n9.6900'))
refuse(B,C.replace('9.6900','9.6300 RELIEF PROOF role=C active=False incident=0 warning=0\n9.6900'))
refuse(B,C.replace('9.6900','9.6300 RELIEF PROOF role=C active=False incident=7 warning=11\n9.6900'))
refuse(B,C.replace('incident=0 warning=0 session=', 'incident=1 warning=0 session='))
refuse(B,C.replace('4.2100 NEAR RESUME','bad-stamp NEAR RESUME'))
refuse(B,C.replace('9.6900','9.6200 PAIR 135.143456789 k=1 frame=2 phase=pre\n9.6900'))
refuse(B,C.replace('9.6900','9.6100 BLOCK previous owner\n9.6900'))
refuse(B,C.replace('pilot-not-ready incident=7','pilot-not-ready incident=8'))
refuse(B,C.replace('pilot-not-ready incident=7 warning=11','pilot-not-ready incident=7 warning=12'))
refuse(B,C.replace('waiting-for-arm','unknown-failure'))
refuse(B,C.replace('9.6900','9.6100 NEAR RESUME BLOCKED role=C reason=locks incident=7 warning=11 session=9007199254740993\n9.6900'))
const late=auditResume(B,C+'\n10.1000 NEAR RESUME BLOCKED role=C reason=barrier incident=7 warning=11 session=9007199254740993')
assert.ok(!late.valid && late.waits.C.count===3 && late.waits.C.reasons.barrier===1)
assert.ok(auditResume(B,C.replace('9.6900','9.0000 RELIEF PROOF role=C active=False incident=7 warning=11\n9.1000 RELIEF PROOF role=C active=True incident=7 warning=11\n9.6900')).valid)
console.log('PASS: initial waits, current proof on both stations, revocations, explicit command, refusals, identity and release')
console.log('PASS: 750 post/pre, signed peaks, frame reuse, exact ns, gaps, collisions, wrong IDs, dateline, finite values')
