import test from 'node:test'
import assert from 'node:assert/strict'
import {routes, repeatedOutages} from '../guest-link.mjs'

// Simulate signal-file presence and ephemeral local peers without any sockets.
function rig() {
  const events=[], files=new Set(), log=e=>events.push(e)
  const route=routes(log,true), cut=repeatedOutages(log,route)
  const peer=port=>route({address:'127.0.0.1',port})
  const signal=(at,suffix)=>{
    if (suffix) files.add('guest-link.'+suffix)
    return cut.poll(at,path=>files.has(path))
  }
  return {events,cut,route,peer,signal}
}

test('two manual outages have independent counters and no queue survives a handoff',()=>{
  const {events,cut,peer,signal,route}=rig()
  const cancelled=[]
  const first=52101
  assert.deepEqual(peer(first),{dir:'up',port:8800})
  for (let cycle=1;cycle<=3;cycle++) {
    const start=cycle*100, suffix=cycle===1?'':'2'
    const sent=()=>assert.fail('flushed a packet already sent')
    cut.watch('down',sent)
    cut.release(sent)
    for (const dir of ['up','down']) cut.watch(dir,t=>cancelled.push([cycle,t,dir]))
    assert(!signal(start-1))
    if (cycle<3) {
      assert(!signal(start,'cut'+suffix))
      assert(!signal(start+1))
      assert(cut.active(start+5))
      for (let n=0;n<cycle;n++) assert(cut.drop(peer(first+cycle-1).dir,start+20))
      assert(cut.drop(peer(8800).dir,start+30))
      assert(!signal(start+40,'restore'+suffix))
    } else {
      assert(signal(start,'rejoin'))
      assert(signal(start+1))
    }
    assert(!cut.active(start+41))
    assert.equal(peer(8800),undefined)
    for (let i=0;i<cycle;i++) assert.equal(peer(first+i),undefined)
    assert.deepEqual(peer(first+cycle),{dir:'up',port:8800})
    for (let i=0;i<cycle;i++) assert.equal(peer(first+i),undefined)
    assert.deepEqual(peer(8800),{dir:'down',port:first+cycle})
    assert(!cut.drop('up',start+42))
  }
  assert.deepEqual(route.summary(),{rebound:true,rejectedOld:12})
  assert.deepEqual(cancelled,[1,2,3].flatMap(i=>[[i,i*100,'up'],[i,i*100,'down']]))
  assert.deepEqual(events.filter(e=>e.event!=='old-guest-rejected').map(e=>[e.event,e.cycle]),[
    ['outage-start',1],['outage-end',1],['guest-rebound',1],
    ['outage-start',2],['outage-end',2],['guest-rebound',2],
    ['guest-rejoin',3],['guest-rebound',3]
  ])
  assert.deepEqual(cut.final(),{repeat:true,outages:[
    {cycle:1,start:100,end:140,droppedUp:2,droppedDown:2},
    {cycle:2,start:200,end:240,droppedUp:3,droppedDown:2}
  ],rejoin:{cycle:3,at:300,droppedUp:1,droppedDown:1}})
})

test('rejects out-of-order requests, empty slots and early replacements',()=>{
  assert.throws(()=>rig().signal(1,'restore'),/Expected guest-link.cut/)
  assert.throws(()=>rig().signal(1,'rejoin'),/Expected guest-link.cut/)
  assert.throws(()=>rig().signal(1,'cut'),/without an active guest/)
  const {peer,signal}=rig()
  peer(53101)
  signal(1,'cut')
  assert.equal(peer(53102),undefined)
  signal(4,'restore')
  assert.throws(()=>signal(5,'cut2'),/without an active guest/)
})
