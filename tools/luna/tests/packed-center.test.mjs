// node --test tools/luna/tests/packed-center.test.mjs
// Independent arithmetic model. No Unity, traces or file access required.
import assert from 'node:assert/strict'
import test from 'node:test'

// Reduced Split47/48 measurements in metres. Each row contains seconds
// since resume, then local east/north/up components of (rotated cache -
// candidate centre). Rotation is the pilot's frozen world XZ phase.
// For the first visible frame the candidate is root + rotated saved CoM.
// 48 had already rewritten that cache before LATPAIR: reconstruct the
// input by propagating the paused upper orbit 80 ms. 47 logged it directly.
// Later candidates use the offset at the first coherent physical centroid.
// Its fit to NEAR's independent 3-D error is within 0.1 mm in magnitude.
const first47 = [.08, -.000327, .000001, -.029069]
const first48 = [.08, -.000302, .000006, -.029071]
const stale48 = [
  [.12,-.001130,0,-.06350], [.14,-.001590,0,-.06988],
  [.16,-.002214,0,-.09665], [.18,-.002914,0,-.12696],
  [.20,-.003713,0,-.16085], [.22,-.004600,0,-.19829],
  [.24,-.005553,.000011,-.23933], [.26,-.006615,0,-.28393],
  [.28,-.007732,0,-.33207], [.30,-.008948,.000011,-.38378],
  [.32,-.010251,0,-.43909], [.34,-.011642,.000011,-.49794],
  [.36,-.013077,.000011,-.56034], [.38,-.014610,0,-.62633],
  [.40,-.016265,.000011,-.69592], [.44,-.019759,0,-.84570],
  [.46,-.021633,.000011,-.92595], [.48,-.023616,.000011,-1.01050]
]
const clean47 = [.12,-43.93228,-.000003,-.001537]
const clean48 = [.50,-38.952732,-.000002,-.001208]

const magnitude = v => Math.hypot(...v)
const dot = (v,w) => v.reduce((s,x,i) => s+x*w[i],0)
// Also replay in a tilted frame so radial cannot accidentally mean Y.
const local = [[1,0,0],[0,1,0],[0,0,1]]
const tilted = [[.8,.6,0],[-36/65,48/65,5/13],[3/13,-4/13,12/13]]
const good = Object.freeze({
  clockRunning1x:true, flight:true, sameSession:true, samePause:true,
  samePilot:true, sameWitness:true, sameBody:true, inRange:true,
  bothPacked:true, loadedFlying:true, kinematic:true, geometryValid:true,
  localPilotControls:true, localPilotUpdates:true, remoteControls:true,
  matchingRemoteUpdates:true, stale:true
})

// State is scoped to a single corroborated pause, pilot and witness.
// Context is supplied afresh on every call, including after verification.
function replay(frame=local) {
  let verified=false
  return ([t,e,n,u],ctx) => {
    if (!Object.keys(good).every(k => ctx?.[k]===true) || !(t>=0 && t<=1.10)) return false
    const error = [0,1,2].map(i => e*frame[0][i]+n*frame[1][i]+u*frame[2][i])
    if (!verified) {
      verified = t<=.25 && magnitude(error)<.3
      return verified
    }
    const up = frame[2]
    const radial = dot(error,up)
    const tangent = error.map((x,i)=>x-radial*up[i])
    return magnitude(tangent)<.3 && Math.abs(radial)<.3+Math.min(6,10*t*t)
  }
}

test('47: fix the first stale report and reject a second rotation of the coherent centre',()=>{
  const allow=replay(tilted)
  assert.ok(allow(first47,good))
  assert.equal(allow(clean47,good),false)
})

test('48: retain the witness, recompute every candidate, stop on convergence',()=>{
  for (const frame of [local,tilted]) {
    const allow=replay(frame)
    assert.ok(allow(first48,good))
    for (const row of stale48) assert.ok(allow(row,good),'missed t='+row[0])
    assert.equal(allow(clean48,good),false)
    // RestorePeerCenter can run before physicsMass is available. Check
    // the alternate saved offset (18.07 mm difference) at both extremes.
    const proto=replay(frame)
    assert.ok(proto(first48,good))
    assert.ok(proto([.12,-.001229,-.000001,-.081567],good))
    assert.ok(proto([.48,-.023715,.000010,-1.028567],good))
    assert.equal(proto(clean48,good),false)
  }
  assert.equal(stale48.length,18)
  assert.equal(stale48.filter(([,e,n,u])=>Math.hypot(e,n,u)>=.3).length,10)
  assert.ok(Math.max(...stale48.map(([,e,n])=>Math.hypot(e,n)))<.02362)
  assert.equal(Math.max(...stale48.map(r=>Math.abs(r[3]))),1.01050)
})

test('confirmation requires the early 3-D norm, never just two component tests',()=>{
  const allow=replay()
  for (const row of [[-.001,0,0,0],[.250001,0,0,0],[.2,.22,0,.22],[.1,0,.3,0],
                     [.2,0,0,.3],stale48.at(-1)]) assert.equal(allow(row,good),false)
  assert.ok(allow([.25,.1,.1,.25],good))
  assert.ok(allow(stale48.at(-1),good))
})

test('no context bit may be lost, either before confirmation or on a later frame',()=>{
  for (const key of Object.keys(good)) {
    const allow=replay(), invalid={...good,[key]:false}
    assert.equal(allow(first48,invalid),false,key)
    assert.equal(allow(stale48.at(-1),good),false,key)
    assert.ok(allow(first48,good))
    assert.equal(allow(stale48.at(-1),invalid),false,key)
  }
  const allow=replay()
  assert.ok(allow(first48,good))
  assert.equal(allow(stale48.at(-1)),false)
})

test('strict tangential norm, symmetric radial envelope and inclusive expiry',()=>{
  const allow=replay()
  assert.ok(allow(first48,good))
  for (const s of [-1,1]) {
    assert.equal(allow([.5,.22,.22,0],good),false)
    assert.equal(allow([.5,0,.3*s,0],good),false)
    assert.equal(allow([.5,0,0,2.8*s],good),false)
    assert.ok(allow([.5,0,.299,2.799*s],good))
    assert.equal(allow([1.1,0,0,6.3*s],good),false)
    assert.ok(allow([1.1,0,0,6.299*s],good))
  }
  assert.equal(allow([1.100001,0,0,0],good),false)
})

test('reject nonfinite input, reversed phase and context-free restarts',()=>{
  for (const n of [NaN,Infinity,-Infinity]) for(let i=0;i<4;i++){
    const allow=replay(), row=first48.slice()
    row[i]=n
    assert.equal(allow(row,good),false)
    assert.ok(allow(first48,good))
    assert.equal(allow(row,good),false)
  }
  assert.equal(replay()([.08,77.886,0,-.03],good),false)
  assert.equal(replay()(stale48.at(-1),good),false)
})
