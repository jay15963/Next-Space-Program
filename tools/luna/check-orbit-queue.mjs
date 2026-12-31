// Companion to check-registration. A successful flight alone does not show
// that the client saw a queued position while initializing the split vessel.
import {pathToFileURL} from 'node:url'
import {auditRegistration,readRegistration} from './check-registration.mjs'
import {need,one,ordered,fields} from './flight-evidence.mjs'

function micros(s){
  const n=Number(s?.replace('.',''))
  need(/^\d+\.\d{6}$/.test(s)&&Number.isSafeInteger(n)&&n>0,'bad orbital timestamp')
  return n
}
const number=x=>/^[+-]?(?:\d+\.?\d*|\.\d+)(?:e[+-]?\d+)?$/i.test(x)&&Number.isFinite(+x)
const skipped={ok:false,status:'inconclusive',reason:'no seed queued=True on C'}

// Registration binds C's TAKE and the spent split to B's child and part.
// Compare only UT between logs. Player log line order resolves same-tick
// events, including whether the position came before the menu correction.
export function inspectOrbitQueue(trace,player){
  try{
    const lines=player.split(/\r?\n/)
    const rows=[]
    for(const [i,line] of lines.entries()){
      need(!/NSP stop soi\b|recalculated orbit for .*:\s*Moho\b/i.test(line),'unexpected SOI on C')
      if(!line.includes('[NSP] split-orbit'))continue
      const m=/\[NSP\] split-orbit vessel=([0-9a-f]{32}) ut=(\S+) (.*)$/.exec(line.trim())
      need(m,'malformed orbital marker')
      const [,id,ut,detail]=m,kind=detail.split(' ')[0]
      need(['begin','seed','physical','applied'].includes(kind)||detail==='lost context','invalid orbital state at line '+(i+1))
      const f=fields(detail)
      need((detail.match(/=/g)??[]).length===Object.keys(f).length,'duplicate or missing orbital field')
      rows.push({i,id,t:micros(ut),kind,f})
    }
    if(!rows.length)return skipped
    const take=one(trace.split(/\r?\n/).filter(s=>/^\d+(?:\.\d+)? TAKE /.test(s)),'C takeover')
    const [,short,ut,child]=/ TAKE ([a-f0-9]{8}) ut=(\d+\.\d{3}) id=([a-f0-9]{32})$/.exec(take)??[]
    need(child?.startsWith(short)&&rows.every((r,i)=>r.id===child&&(!i||r.t>=rows[i-1].t)),'wrong vessel or regressing orbital UT')
    const taken=micros(ut+'000')
    const all=kind=>rows.filter(r=>r.kind===kind)
    const start=one(all('begin'),'begin'),{root,center,lost}=start.f
    const split=micros(start.f.split)
    need(start===rows[0]&&center==='True'&&lost==='False'&&split<=start.t&&/^[1-9]\d*$/.test(root),'invalid initial orbit context')
    const edge=lines.findIndex(l=>l.endsWith('NSP spent split part='+root+' count=17->5+12'))
    const menu=lines.findIndex(l=>l.endsWith('NSP spent applied part='+root))
    const focus=lines.findIndex((l,i)=>i>edge&&l.includes('Switching To Vessel'))
    need(edge>=0&&edge<start.i,'split root mismatch')
    const seeds=all('seed'),physics=all('physical')
    for(const r of [...seeds,...physics]){
      const f=r.f,seed=r.kind==='seed'
      need(['True','False'].includes(f.queued),'invalid queue indicator')
      const keys=seed?['r','speed']:['pos','vel','vD','sma']
      need(keys.every(k=>number(f[k])&&+f[k]>0),'invalid '+r.kind+' state')
      if(!seed)need(f.center==='True'&&f.kinematic==='False'&&f.body==='1'&&number(f.ecc)&&+f.ecc>=0&&+f.ecc<1,
        'invalid physical Kerbin orbit')
    }
    const applied=one(all('applied'),'applied position')
    const source=micros(applied.f.source)
    need(source+1>=split,'stale position')
    need(applied.t<=taken+500,'position after takeover')
    ordered([start.i,applied.i,menu,focus],'position must precede menu and takeover')
    need([...seeds,...physics].every(r=>r.i<applied.i),'late initialization')
    const losses=all('lost')
    need(losses.length<=1&&losses.every(r=>r.i>applied.i),'context lost before position or repeatedly')
    const queued=seeds.filter(r=>r.f.queued==='True')
    if(!queued.length)return skipped
    const seed=one(queued,'queued seed'),phys=one(physics.filter(r=>r.f.queued==='True'),'queued physics')
    need(applied.f.queuedFirst==='True','missing queue confirmation')
    ordered([start.i,seed.i,phys.i,applied.i],'position must follow queued seed and physical state')
    return {ok:true,status:'passed',queued:true,body:+phys.f.body,seedToAppliedMs:(applied.t-seed.t)/1000,
      sourceOffsetMs:(source-split)/1000,appliedBeforeTakeMs:(taken-applied.t)/1000,lostAfterApplied:!!losses.length,
      lines:{seed:seed.i+1,physical:phys.i+1,applied:applied.i+1,menu:menu+1,focus:focus+1}}
  }catch(e){return {ok:false,status:'failed',reason:e.message}}
}

export function auditOrbitQueue(data){
  // Includes all three Player logs for non-finite orbital vectors and Moho progress.
  const registration=auditRegistration(data)
  const queue=inspectOrbitQueue(data.C,data.logs.C)
  return {ok:registration.ok&&queue.ok,status:registration.ok?queue.status:'failed',registration,queue}
}

if(process.argv[1]&&pathToFileURL(process.argv[1]).href===import.meta.url){
  try{
    const [flag,folder,...extra]=process.argv.slice(2)
    need(flag==='--round'&&folder&&!extra.length,'node check-orbit-queue.mjs --round <network folder>')
    const report=auditOrbitQueue(readRegistration(folder))
    console.log(JSON.stringify(report,null,2))
    process.exitCode=report.ok?0:report.status==='inconclusive'?2:1
  }catch(e){console.error(e.message);process.exitCode=1}
}
