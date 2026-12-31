import test from 'node:test'
import assert from 'node:assert/strict'
import {correlate} from '../check-kin.mjs'

function traces(start=false) {
  const out=['0 KIN installed','1 HOLD 135.5 id=bbbbbbbb000000000000000000000000']
  const a=[]
  const pilot=start?'aaaaaaaa':'bbbbbbbb'
  for(let i=1;i<=6;i++){
    const p=i<=3?1:0,ut=(136.44+i*.02).toFixed(6),f=i===4?15:10+i
    const sample=x=>[p,p,p,p,x,x,x,p?0:60,x,60].join(',')
    const counters=i===1?'resume=5 packed=5 kinematic=0 missing=5 servo=0 guarded=0 dynamic=0 dynResume=0':
       (i===2?'resume=1 packed=5 kinematic=5 missing=0 servo=1 guarded=4 dynamic=0 dynResume=0':
        (p?'resume=0 packed=5 kinematic=5 missing=0 servo=0 guarded=5 dynamic=0 dynResume=0':
           'resume=5 packed=0 kinematic=0 missing=0 servo=0 guarded=0 dynamic=5 dynResume=5'))
    out.push('2 RX '+(+ut).toFixed(4)+' aaaaaaaa d=0.28 h=22000')
    out.push('2 KIN '+ut+' '+(start?-i:i)+' '+f+' dt='+(start?-1:ut-135.5).toFixed(6)+
      ' remote=aaaaaaaa pilot='+pilot+' active='+(+start)+' parts=5 calls=5 '+counters+
      ' bad=0 errors=0 pre='+sample(i-1)+' post='+sample(i))
    if(!start && i!==4){
      const x=i+(p?0:1.2)
      out.push('2 KINUPDATE '+ut+' '+i+' '+f+' state='+sample(x))
      out.push('2 NEAR '+ut+' aaaaaaaa bbbbbbbb '+f+' up='+x+' roots='+x)
    }
    a.push('3 NEAR '+ut+' aaaaaaaa bbbbbbbb 50 up='+i+' roots='+i)
  }
  return [out.join('\n'),a.join('\n')]
}
test('Separates missing bodies and robotic parts from the guarded class at launch',()=>{
  const [log]=traces(true),r=correlate(log,'loading\nUnpacking NSP Tandem',true)
  assert.deepEqual([r.counts.calls,r.counts.resume,r.counts.guarded,r.counts.servo,r.counts.missing,r.counts.dynResume],[30,21,9,1,5,15])
  assert.equal(r.warningsBeforeUnpack,0)
  assert.throws(()=>correlate(log.replace('active=1','active=0'),undefined,true))
})
test('Compares exact UT even when the first dynamic frame spans two fixed steps',()=>{
  const [log,a]=traces()
  const w='Setting linear velocity of a kinematic body is not supported.'
  const r=correlate(log,[w,'NSP resume #7',w,w,'Unpacking NSP Tandem',w].join('\n'),false,a)
  assert.deepEqual(r.host,{from:1,to:1.04,steps:2,extraUp:1.2,extraRoots:1.2,integratedRoots:1.2,residualRoots:0})
  assert.equal(r.updates,5)
  assert.equal(r.warningsBeforeUnpack,2)
  assert.equal(r.window[3].postToUpdateUp,null)
  assert.equal(r.window[3].rxAge,.28)
  assert.equal(r.window[4].postToUpdateUp,1.2)
  assert.throws(()=>correlate(log,undefined,false,a.replaceAll('bbbbbbbb','cccccccc')))
})
test('Detects dropped calls, unexpected writes, malformed counters and incomplete probes',()=>{
  const [log]=traces()
  for(const key of ['bad=0','errors=0','active=0','dynResume=5','parts=5','resume=0','guarded=5','missing=5','servo=0']){
    const value=key==='servo=0'?6:1
    assert.throws(()=>correlate(log.replace(key,key.split('=')[0]+'='+value)),key)
  }
  assert.throws(()=>correlate(log+'\n2 KINFAIL missing'))
  assert.throws(()=>correlate(log.split('2 KINUPDATE')[0]))
  assert.throws(()=>correlate(log.replace(' 5 15 dt=',' 6 15 dt=')))
  assert.throws(()=>correlate(log,'No marker'))
})
