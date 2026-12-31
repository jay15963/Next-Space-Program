// Exercise the actual evidence in memory. No changes to original logs.
import assert from 'node:assert/strict'
import {readRound,assemble,stageProof,interruption,recovery,release,landing,finish,hostProof,bridge,layouts} from './check-relief.mjs'
const data=readRound(process.argv[2]),ctx=assemble(data,6)
stageProof(ctx)
const collect=()=>interruption(ctx,data.host,6),arm=()=>recovery(ctx),start=()=>release(ctx),fly=()=>landing(ctx),done=()=>finish(ctx,data)
collect();arm();start();fly();done()
const {src:{A,B,C},ids,sets}=ctx
let count=0
function reject(label,object,field,value,run){
  const saved=object[field]
  assert.notEqual(value,saved)
  object[field]=value
  try{assert.throws(run,Error,label);count++;console.log('PASS reject '+label)}
  finally{object[field]=saved}
}
const cut=C.single('CUT MARK')
reject('wrong owner',cut,'owner','B',collect)
reject('wrong radar altitude',cut,'agl','350',collect)
reject('unpowered cut',cut,'thrust','0',collect)
reject('C back',A.hold.at(-1).loss[0],'back','True',collect)
reject('swapped source session',B.hold.at(-1).loss[0],'source',B.session,collect)
reject('mutated paused clock',A.hold[0],'clock','0',collect)
const local=C.periodic.find(x=>x.link==='True'&&x.at>ctx.net.C.cut+2)
reject('isolated C advancing',local,'UT','32',collect)
reject('A takes upper',A.single('QUEUED take'),'id',ids.B,arm)
reject('wrong pilot assigned',A.single('ARMED'),'own','other',arm)
const quiet=A.craft.find(x=>x.at>A.single('ARMED').at&&x.at<ctx.result.resume.at)
reject('fuel drift',quiet,'LF',String(+quiet.LF+.01),arm)
reject('unreconciled source',quiet,'tanks',quiet.tanks.replace(/\/LiquidFuel\/[^,]+/,'/LiquidFuel/0'),arm)
const command=[...A.event('QUEUED resume'),...B.event('QUEUED resume')][0]
reject('stale warning',command,'warning','0',start)
reject('single-frame readiness',command,'frames','1',start)
reject('missing peer proof',B.event('RELIEF PROOF').findLast(x=>x.at<=command.at),'active','False',start)
reject('unconfirmed A authority',A.single('PILOT'),'upd','other',start)
reject('hard impact',A.single('TOUCH'),'v','9.00',fly)
reject('parachute',A.metrics.find(x=>x.at>ctx.result.resume.at&&x.state==='LANDED'),'chute','DEPLOYED',fly)
reject('changed part',sets.C,0,'0',()=>layouts(A,ids,sets,true))
reject('C reconnects',data,'host',data.host+'\nClient NSP_KSPC x handshake successful',()=>hostProof(data.host,ids,6))
reject('C relay restored',data.links.C.at(-1),'stoppedDuringCut',false,()=>bridge(data.links.C,'C',6))
reject('lost save',data,'saved',()=>({}),done)
collect();arm();start();fly();done()
console.log('PASS real capture + '+count+' isolated corruptions')
