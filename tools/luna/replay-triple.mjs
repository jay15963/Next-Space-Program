// Real round mutations run only when a local round is supplied explicitly.
import assert from 'node:assert/strict'
import {readRound,verify} from './check-triple.mjs'
const data=readRound(process.argv[2])
for(const client of Object.values(data.clients)) {
  const log=client.log(),trace=client.text()
  client.log=()=>log; client.text=()=>trace
}
const saved=data.saved(),clock=data.clock()
data.saved=()=>saved; data.clock=()=>clock
const actual=verify(data)
assert(actual.complete&&actual.phase==='final')
let tests=0
function reject(reason,fn){
  const copy={...data,clients:{...data.clients},links:structuredClone(data.links)}
  fn(copy)
  assert.throws(()=>verify(copy),e=>{console.log(reason,'REJECTED',e.message);return true})
  tests++
}
function edit(label,client,kind,from,to){
  reject(label,d=>{
    const original=d.clients[client][kind](),altered=original.replace(from,to)
    assert.notEqual(original,altered,label)
    d.clients[client]={...d.clients[client],[kind]:()=>altered}
  })
}
reject('missing return',d=>delete d.clients.C2)
reject('incomplete bridge',d=>d.links.C.pop())
reject('no disconnect mode',d=>d.links.B[0].disconnect=false)
reject('two identical bridges',d=>d.links.C=d.links.B)
reject('saved ship missing',d=>d.saved=()=>Object.fromEntries(Object.entries(saved).filter(([k])=>k!==actual.B2.id)))
reject('duplicate ship on disk',d=>d.saved=()=>({...saved,['9'.repeat(32)]:saved[actual.B2.id]}))
reject('empty clock advanced',d=>d.clock=()=>clock.replace(/^NSP1\|[^|]+/,'NSP1|999'))
reject('failed departure',d=>d.host=d.host.replace('voluntary departure','omitted departure'))
reject('obsolete resume',d=>d.host=d.host.replace('resumed incident='+actual.freeze.incidents[1],'resumed incident='+actual.freeze.incidents[0]))
edit('stale warning','A','text',/QUEUED resume incident=\d+ warning=\d+/,'QUEUED resume incident=9 warning=1')
edit('insufficient barrier','A','text',/(QUEUED resume .* frames=)\d+/,'$1'+'0')
edit('wrong source session','C2','text',/who=B source=\d+/,'who=B source=101')
edit('changed recovered UT','B2','text',/ARMED [\d.]+/,'ARMED 153.000001')
edit('wrong control lock','C2','text',/(ARMED .* own=)NSP_KSPC/,'$1NSP_KSPB')
edit('missing arm','C2','text',' ARMED ',' OMITTED ')
edit('different flight IDs','B2','text',/(LAYOUT UT=[^\n]*?\[)\d+/,'$199999999999')
edit('false resource application','B2','log','NSP fuel matched=True','NSP fuel matched=False')
edit('missing proof of orbit','B2','text',/ ORBITING /g,' FLYING ')
edit('fake landing','C2','text',/ LANDED /g,' FLYING ')
edit('parachute','C2','text',/ chute= /g,' chute=DEPLOYED ')
console.log('PASS',tests,'independent negative controls')
