// node --test tools/luna/tests/meridian.test.mjs
// Pure arithmetic, no KSP binaries and no running game. The fixture preserves
// LATFREEZE (host held, guest before/after), first guest LATPAIR, final LATTX
// and Split{n}/booster-paused.txt ORBIT.
// An independent check of Phase47, not an invocation of the Unity callbacks.
import assert from 'node:assert/strict'
import test from 'node:test'
import {readFileSync} from 'node:fs'

const flights=JSON.parse(readFileSync(new URL('meridian-measurements.json',import.meta.url)))
const rad=Math.PI/180, radius=600000, mu=3.5316e12 // stock Kerbin, metres and seconds
const {abs,cos,sin,sqrt,atan2,hypot}=Math
const sub=(a,b)=>a.map((x,i)=>x-b[i])
const mag=a=>hypot(...a)
const dot=(a,b)=>a.reduce((sum,x,i)=>sum+x*b[i],0)
const cross=([a,b,c],[x,y,z])=>[b*z-c*y,c*x-a*z,a*y-b*x]
const xzy=([x,y,z])=>[x,z,y]
const az=([x,y])=>atan2(y,x)
const turn=([x,y,z],t)=>[x*cos(t)-y*sin(t),x*sin(t)+y*cos(t),z]
const turnWorld=(q,t)=>xzy(turn(xzy(q),t))
const energy=(p,v)=>dot(v,v)/2-mu/mag(p)
const close=(x,y,eps)=>assert.ok(abs(x-y)<=eps,x+' != '+y+' ± '+eps)
const geo=([lat,lon,h],zero=0)=>{
  const phi=lat*rad,lambda=lon*rad+zero,r=radius+h
  return [r*cos(phi)*cos(lambda),r*sin(phi),r*cos(phi)*sin(lambda)]
}
function angle(now,expected){
  return atan2(now[0]*expected[2]-now[2]*expected[0],now[0]*expected[0]+now[2]*expected[2])
}
// The guest has zero srf_velocity before its first physics step. Recover the
// osculating velocity independently from the recorded Keplerian elements.
// KSP's two floating frames have distinct equatorial zero directions.
function vectors({SMA:a,ECC:e,INC:i,LPE:w,LAN:node,MNA:M},recorded){
  let E=M
  for(let j=0;j<10;j++)E-=(E-e*sin(E)-M)/(1-e*cos(E))
  close(E-e*sin(E),M,1e-13)
  const b=sqrt(1-e*e),speed=sqrt(mu/a)/(1-e*cos(E))
  function orient(x,y){
    const [X,Y]=turn([x,y,0],w*rad)
    return turn([X,Y*cos(i*rad),Y*sin(i*rad)],node*rad)
  }
  const p=orient(a*(cos(E)-e),a*b*sin(E))
  const v=orient(-speed*sin(E),speed*b*cos(E))
  if(!recorded)return {p,v}
  const zero=az(recorded)-az(p)
  close(mag(sub(turn(p,zero),recorded)),0,1e-5)
  return {p:recorded,v:turn(v,zero)}
}
// Translate the numeric guards only. Ownership, packed status, terrain
// clearance, and the actual paused proto-vessel cannot be inferred here.
function allowed(t,d,period,error){
  return d>.5 && d<300 && abs(t)<=.0005 && abs(t)<=3*Math.PI/abs(period) && error<.10
}
function corroborates(shift,residual,difference,range,epochOffset){
  return range>50 && range<2000 && abs(epochOffset)<.05 &&
    difference<15 && abs(residual)<Math.min(.5,.1*shift)
}
for(const f of flights){
  const {n,host,upper,before,after,first,end,orbit}=f
  const omega=(end.angle-before.angle)*rad/(end.ut-before.ut)
  const period=2*Math.PI/omega
  const zero=az(after.orbitXYZ)-after.center[1]*rad
  const anchor=geo(before.geo,zero),now=geo(after.root,zero)
  const t=angle(now,anchor),d=mag(sub(now,anchor))
  const {p,v}=vectors(orbit,after.orbitXYZ)
  const P=turn(p,t),V=turn(v,t)
  test('Split'+n+' meridian sign, world XZ and orbital XY',()=>{
    // Check the longitude convention with two different observed bodies
    // in one frame, not with the rotation being tested.
    close(az(host.orbitXYZ)-az(upper.orbitXYZ),(host.center[1]-upper.center[1])*rad,3e-11)
    close(period,21549.425,0.002)
    assert.ok(abs(orbit.EPH-before.ut)<.002 && mag(sub(geo(before.root,zero),anchor))<.2)
    assert.ok(dot(p,v)>0 && mag(v)<4000)
    assert.ok(mag(sub(xzy(p),now))<100 && mag(sub(geo(after.center,zero),xzy(p)))<.2)
    assert.ok(allowed(t,d,period,mag(sub(turnWorld(now,t),anchor))))
    assert.ok(t<0)
    close(t,(before.angle-host.angle)*rad,3e-9)
    close(d,({42:40.35038,45:137.23287,46:44.23797})[n],.0001)
    const miss=mag(sub(xzy(P),geo(host.center,zero)))
    assert.ok(miss<.002)
    assert.ok(mag(sub(turnWorld(now,-t),anchor))>1.99*d)
    assert.ok(mag(sub(turn(now,t),anchor))>d*.5)
    console.log(n,'theta µrad',+(t*1e6).toFixed(4),'shift m',+d.toFixed(5),
      'centre error mm',+(miss*1000).toFixed(4),'time s',+(-t/omega).toFixed(6))
  })
  test('Split'+n+' velocity, specific energy and angular momentum',()=>{
    const a=vectors(orbit,host.orbitXYZ)
    const [x,y]=a.p
    // Independently observed surface velocity of the host plus body spin.
    close(mag(sub(sub(a.v,[-omega*y,omega*x,0]),xzy(host.surface))),0,.001)
    close(energy(p,v),-mu/(2*orbit.SMA),1e-5)
    close(energy(P,V),energy(p,v),1e-8)
    close(dot(P,V),dot(p,v),1e-6)
    const h=cross(p,v),H=cross(P,V)
    // Magnitude and axial component stay fixed. The vector itself turns.
    close(mag(H),mag(h),1e-6)
    close(H[2],h[2],1e-6)
    close(mag(sub(H,turn(h,t))),0,1e-6)
    assert.ok(mag(sub(H,h))>1)
    assert.ok(abs(mag(cross(P,v))-mag(h))>1e3,'position-only rotation must fail')
    close(mag(sub(turn(P,-t),p)),0,1e-8)
    close(mag(sub(turn(V,-t),v)),0,1e-10)
  })
  test('Split'+n+' independent companion after first loaded frame',()=>{
    // First LATPAIR is later than the missing paused proto. This checks the
    // geometry only, using epochOffset=0 as a hypothetical simultaneous pair.
    const buddy=geo(first.upperRoot),com=geo(first.upperCom),fixed=turnWorld(com,t)
    const delta=sub(fixed,buddy),east=cross([0,1,0],buddy)
    const residual=dot(delta,east)/mag(east)
    const separation=mag(sub(geo(upper.root),geo(host.root)))
    const shift=mag(sub(fixed,com))
    assert.ok(first.ut>before.ut && first.ut-before.ut<.1)
    assert.ok(abs(residual)<.01)
    assert.ok(corroborates(shift,residual,mag(delta),separation,0))
    assert.ok(!corroborates(shift,residual,mag(delta),separation,first.ut-before.ut))
    const wrong=sub(turnWorld(com,-t),buddy)
    assert.ok(!corroborates(shift,dot(wrong,east)/mag(east),mag(wrong),separation,0))
  })
}
test('Reject unrelated data, stale epoch, large radial error and invalid numbers',()=>{
  for(const args of [[0,0,1,200,0],[40,.5,1,200,0],[2,.2,1,200,0],[40,0,15,200,0],
    [40,0,1,50,0],[40,0,1,2000,0],[40,0,1,200,.05],[40,NaN,1,200,0]])
    assert.equal(corroborates(...args),false)
  for(const args of [[0,0,21549,0],[.00049,100,21549,0],[.0001,300,21549,0],
    [.0001,50,21549,.1],[NaN,50,21549,0]])assert.equal(allowed(...args),false)
})

// Split47 has both paused snapshots. Predict the correction using those
// alone, then compare to measurements from both clients.
const flight47=JSON.parse(readFileSync(new URL('meridian-47.json',import.meta.url)))
const add=(a,b)=>a.map((x,i)=>x+b[i])
const scale=(a,k)=>a.map(x=>x*k)
function bodyOffset({rot,CoM}){
  const xyz=rot.slice(0,3),twice=scale(cross(xyz,CoM),2)
  return add(CoM,add(scale(twice,rot[3]),cross(xyz,twice)))
}
function frozen({upper,booster}){
  const anchor=f=>geo([f.lat,f.lon,f.alt])
  const orbit=f=>xzy(vectors(f).p)
  const bodyAngle=rad*(90+360*booster.EPH/21549.4252)
  const com=f=>turnWorld(orbit(f),-bodyAngle)
  const root=anchor(booster),sibling=anchor(upper)
  const restored=sub(com(booster),bodyOffset(booster))
  const theta=angle(restored,root)
  const u=com(upper),corrected=turnWorld(u,theta)
  const error=sub(corrected,sibling),east=cross([0,1,0],sibling)
  return {com,u,theta,offset:mag(sub(restored,root)),range:mag(sub(root,sibling)),
    phase:mag(sub(corrected,u)),residual:dot(error,east)/mag(east),diff:mag(error),
    rootResidual:mag(sub(turnWorld(restored,theta),root)),bodyAngle}
}
test('Split47 both stored epochs support the same meridian',()=>{
  const {upper,booster,host,hostUpper,before,after,log}=flight47
  const f=frozen(flight47)
  assert.equal(upper.EPH,booster.EPH)
  assert.ok(abs(host.ut-upper.EPH)<.000001)
  assert.ok(abs(upper.lastUT-upper.EPH)>.05 && abs(booster.lastUT-booster.EPH)>.05)
  for(const [s,h] of [[upper,hostUpper],[booster,host]]){
    close(mag(sub(turnWorld(xzy(vectors(s).p),-h.angle*rad),geo(h.center))),0,.00001)
  }
  // The period inferred from the three earlier flights is rounded to
  // 0.0001 s, equivalent to ~0.12 mm at this epoch and radius.
  close(f.bodyAngle,before.angle*rad,2e-10)
  close(mag(sub(f.com(booster),geo(before.center))),0,.00015)
  assert.ok(allowed(f.theta,f.offset,21549.4252,f.rootResidual))
  assert.equal(corroborates(f.phase,f.residual,f.diff,f.range,upper.EPH-host.ut),log.applied)
  close(f.offset,log.offset,.00015)
  close(f.theta,log.rad,1e-9)
  for(const k of ['range','phase','residual','diff'])close(f[k],log[k],.0006)
  close(mag(sub(xzy(turn(before.orbitXYZ,f.theta)),xzy(after.orbitXYZ))),0,.001)
  close(mag(sub(geo(after.root),geo(host.root))),log.rootResidual,.00001)
  console.log('47 prediction',JSON.stringify({...f,com:undefined,u:undefined}))
})
test('Split47 first cached centre lags the corrected orbit and the upper root',()=>{
  const {upper,host,after,first,second}=flight47
  const {theta}=frozen(flight47)
  const miss=mag(sub(geo(after.center),geo(after.xzyGeo)))
  const orbitMiss=mag(sub(geo(after.xzyGeo),geo(host.center)))
  assert.ok(miss>43.9 && orbitMiss<.001)
  const estimate=row=>add(geo(row.upperRoot),bodyOffset(upper))
  const firstMiss=mag(sub(estimate(first),geo(first.upperCom)))
  const rotatedMiss=mag(sub(estimate(first),turnWorld(geo(first.upperCom),theta)))
  assert.ok(firstMiss>43 && rotatedMiss<.03)
  assert.ok(mag(sub(estimate(second),geo(second.upperCom)))<.03)
  assert.ok(mag(sub(estimate(second),turnWorld(geo(second.upperCom),theta)))>43)
  console.log('47 centre cache m',{miss,orbitMiss,firstMiss,rotatedMiss})
})
