// Read-only observation. Keep QPC and log order, including ties within one Unity frame.
import {readFileSync,readdirSync} from 'node:fs'
import {join} from 'node:path'
import {roundFiles} from './round-files.mjs'
import {pathToFileURL} from 'node:url'
const root={A:'KSP-113',B:'KSP-B',C:'KSP-C'}
const hookNames=['FlightDriver.StartAndFocusVessel','ProtoVessel.Load','StageManager.RecalculateVesselStaging',
  'StageManager.ActivateNextStage','EmergencyPanel.PrepareArrival','VesselUpdate.ProcessVesselUpdate',
  'ModuleEngines.Activate','ModuleDecouplerBase.Decouple','StageManager.OnVesselSwitching',
  'StageManager.SetCurrentStage','StageManager.DecrementCurrentStage','StageManager.IncrementCurrentStage',
  'StageManager.DeleteEmptyStages']
const need=(x,s)=>{if(!x)throw Error(s)}
const fields=s=>Object.fromEntries([...s.matchAll(/(?:^|\s)(\w+)=(\S+)/g)].map(x=>[x[1],x[2]]))
export function stageRows(text){
  const hooks=new Map(),invalid=[],rows=[]
  let ready=0,bound=0,at=-1
  for(const line of text.split(/\r?\n/)){
    if(!line.includes(' STOBS'))continue
    const [wall,kind,tag,frame,id]=line.split(' ')
    need(+wall>=at,'stage trace out of order');at=+wall
    const f=fields(line)
    if(kind==='STOBS-EVENT'&&tag==='onStageActivate'&&f.bound==='True'){bound++;continue}
    if(kind==='STOBS-INVALID')invalid.push(line)
    else if(kind==='STOBS-READY')ready++
    else if(kind==='STOBS-HOOK'){
      need(!hooks.has(tag),'duplicate hook '+tag)
      hooks.set(tag,+f.count)
    } else {
      need(kind==='STOBS' && tag && /^frame=\d+$/.test(frame) && /^[0-9a-f]{32}$/.test(id)&&
        [f.st,f.proto].every(x=>x==='-' || /^-?\d+$/.test(x)) && /^-?\d+$/.test(f.n)&&
        [f.packed,f.paused,f.ready].every(x=>['True','False'].includes(x)), 'bad STOBS '+line)
      const motor=f.motor==='-'?null:/^(\d+)\/(-?\d+)\/(True|False)\/(-?\d+(?:\.\d+)?)$/.exec(f.motor)
      need(f.motor==='-'||motor,'malformed motor')
      rows.push({...f,at,frame:+f.frame,id,tag,n:+f.n,st:f.st==='-'?null:+f.st,proto:f.proto==='-'?null:+f.proto,
        invokedPart:f.part,part:motor?.[1],ign:motor?motor[3]==='True':null,force:motor?+motor[4]:null})
    }
  }
  const missing=hookNames.filter(n=>hooks.get(n)!==(n==='ProtoVessel.Load'?2:1))
  return {ok:!missing.length&&bound===1&&ready===1&&!invalid.length,missing,bound,ready,invalid,rows}
}

export function transitions(rows){
  const last=new Map(),stack=new Map(),out=[]
  for(const x of rows){
    if(x.st===null)continue
    // Keep nested pairs on the same vessel and frame. A postfix snapshot
    // shows the result of the whole call, including any nested callbacks.
    const nesting=stack.get(x.id)??[]
    if(nesting[0]?.frame!==x.frame)nesting.length=0
    let end=null
    if(x.tag.endsWith('-out')&&nesting.at(-1)?.tag===x.tag.slice(0,-4)+'-in')end=nesting.at(-1)
    const prior=last.get(x.id)
    const delta=[]
    if(prior){
      if(prior.st!==x.st)delta.push('st '+prior.st+'→'+x.st)
      if(prior.part && prior.part===x.part && prior.ign!==x.ign)delta.push('ign '+prior.ign+'→'+x.ign)
      if(prior.part && prior.part===x.part && prior.motor.split('/')[1]!==x.motor.split('/')[1])
        delta.push('engine index '+prior.motor.split('/')[1]+'→'+x.motor.split('/')[1])
      if(prior.sep!=='-'&&x.sep!=='-'&&prior.sep.split('/')[0]===x.sep.split('/')[0]&&prior.sep!==x.sep)
        delta.push('decoupler '+prior.sep.slice(prior.sep.indexOf('/')+1)+'→'+x.sep.slice(x.sep.indexOf('/')+1))
    }
    if(delta.length){
      const paired=end===prior
      const wire=prior.tag==='wire-in'&&x.st===+prior.incoming&&x.st!==prior.st
      out.push({at:x.at,id:x.id.slice(0,8),frame:x.frame,n:x.n,delta,from:prior.tag,to:x.tag,
        packed:x.packed,paused:x.paused,proto:x.proto,force:x.force,
        within:nesting.map(r=>r.tag.slice(0,-3)),
        evidence:paired?'within '+prior.tag.slice(0,-3):wire?'matches preceding incoming index':'between observations'})
    }
    if(end)nesting.pop()
    if(x.tag.endsWith('-in')&&x.tag!=='wire-in')nesting.push(x)
    stack.set(x.id,nesting)
    last.set(x.id,x)
  }
  return out
}
export function readStageFiles(folder){
  const out={}
  for(const name of readdirSync(folder).filter(s=>/^[ABC]-\d{6}\.client\.json$/.test(s))){
    const m=JSON.parse(readFileSync(join(folder,name),'utf8').replace(/^\uFEFF/,''))
    need(m.Role===name[0]&&Number.isSafeInteger(m.Number)&&m.Number>0&&!out[m.Role],'bad or repeated process')
    const text=readFileSync(roundFiles(folder,m,root[m.Role]).trace,'utf8')
    out[m.Role]=stageRows(text)
  }
  return out
}
const compact=x=>x?[x.at,x.tag,x.frame,x.st,x.proto,x.n,x.packed,x.motor,x.sep]:null
export function stageSummary(probe){
  const {rows,...checks}=probe
  const seen=[...new Set(rows.map(x=>x.id))]
  return {...checks,rows:rows.length,changes:transitions(rows),
    vessels:seen.map(id=>{
      const r=rows.filter(x=>x.id===id)
      return {id:id.slice(0,8),initial:compact(r[0]),firstLive:compact(r.find(x=>x.st!==null&&x.n>0)),
        last:compact(r.at(-1)),events:r.filter(x=>x.tag==='event').map(x=>[x.at,x.activated]),
        stageCalls:r.filter(x=>x.tag==='ActivateNextStage-in').length,
        engineCalls:r.filter(x=>x.tag.includes('.Activate')).map(x=>[x.at,x.invokedPart,x.ign]),
        decoupleCalls:r.filter(x=>x.tag.endsWith('.Decouple')).length,
        incoming:r.filter(x=>x.tag==='wire-in').map(x=>[x.at,x.st,x.incoming]).slice(0,8)}
    })}
}
if(process.argv[1]&&pathToFileURL(process.argv[1]).href===import.meta.url){
  try{
    const [key,path,flag,...more]=process.argv.slice(2)
    need(key==='--round'&&path&&(!flag||flag==='--full')&&!more.length,'node stages.mjs --round ../network [--full]')
    const out=readStageFiles(path)
    need(Object.keys(out).length,'no process metadata yet')
    for(const [k,p] of Object.entries(out)){
      console.log(k,JSON.stringify(stageSummary(p),null,2))
      if(flag)for(const row of p.rows)console.log(k,row.id.slice(0,8),...compact(row),row.activated??row.incoming??row.invokedPart??'')
      if(!p.ok)process.exitCode=1
    }
  }catch(e){console.error(e.message);process.exitCode=1}
}
