// Read-only, one observed two-way split followed by a C -> A rescue.
// Pass text in {A,B,C}, optionally logs:{C:playerLog}. Never infer state from missing flags.
const bool = x => x==='True'||x==='False'
const guid = x => /^[\da-f]{32}$/.test(x)&&!/^0+$/.test(x)
const sample=r=>r?{at:r.at,frame:+r.frame,spent:r.spent,active:r.active,checked:r.checked,
  staged:r.staged,stagingEnabled:r.stagingEnabled,ready:r.ready,packed:r.packed}:null
const positive = x => /^[1-9]\d*$/.test(x)&&Number.isSafeInteger(+x)
const session = x => /^[1-9]\d{0,18}$/.test(x)&&BigInt(x)<=9223372036854775807n
const key = body => body.split(/\s+/).slice(0,2).join(' ')
const single = (arr,name,miss,fail) => {
  if(!arr.length) miss(name)
  if(arr.length>1) fail(name+'.duplicate')
  return arr[0]
}
function parse(text,role,miss,fail) {
  const records=[]
  let last=-1,index=0
  for(const line of text.split(/\r?\n/)){
    if(!/\s(?:STOBS\S*|SEP-\S+|TAKE|UPPER|STAGING|PILOT|CUT MARK|QUEUED take|ARMED|RELIEF PROOF|CONTACT|TOUCH)(?:\s|$)/.test(line))continue
    const [time,...rest]=line.trim().split(/\s+/),body=rest.join(' ')
    const [kind,tag,,vessel]=rest
    if(!/^\d+(?:\.\d+)?$/.test(time)||!Number.isFinite(+time)||+time<last)fail(role+'.time')
    last=+time
    const f=Object.create(null)
    for(const [,k,v] of body.matchAll(/(?:^|\s)(\w+)=(\S+)/g)){
      if(k in f)fail(role+'.duplicate-field.'+k)
      f[k]=v
    }
    if(kind==='STOBS'){
      if(f.id!=null||f.spent!=null||f.uid!=null)fail(role+'.conflicting-fields')
      if(!guid(vessel)||!positive(f.frame)||!/^[-]?\d+$/.test(f.n)||
        ![f.ready,f.packed,f.paused].every(bool))fail(role+'.bad-STOBS')
      f.id=vessel
      if(f.sep!=='-'){
        const sep=/^([1-9]\d*)\/(-?\d+)\/(True|False)$/.exec(f.sep)
        if(!sep)fail(role+'.bad-sep')
        else {f.uid=sep[1];f.inverse=+sep[2];f.spent=sep[3]}
      }
    }
    records.push({...f,kind,tag,key:key(body),at:+time,i:index++})
  }
  const rows=records.filter(x=>x.kind==='STOBS')
  const all=k=>records.filter(x=>x.kind===k||x.key===k)
  const one=k=>single(all(k),role+'.'+k,miss,fail)
  const check=one('SEP-CHECK'),ready=one('STOBS-READY'),bound=one('STOBS-EVENT')
  if(all('STOBS-INVALID').length)fail(role+'.instrumentation-error')
  const hooks=['ModuleDecouple.OnDecouple','ModuleDecouplerBase.Decouple','StageManager.ActivateNextStage']
  for(const hook of hooks){
    const h=single(all('STOBS-HOOK').filter(x=>x.tag===hook),role+'.hook.'+hook,miss,fail)
    if(h&&(h.count!=='1'||h.i>=check?.i))fail(role+'.hook-count-or-order')
  }
  if(bound&&(bound.bound!=='True'||bound.tag!=='onStageActivate'||bound.i>=ready?.i))fail(role+'.stage-observer')
  if(check&&(check.hook!==hooks[0]||check.intervalMs!=='500'||check.ok!=='True'||check.i>=ready?.i))
    fail(role+'.hook-check')
  const hits=all('SEP-HIT')
  if([...hits,...rows].some(r=>r.i<=ready?.i))fail(role+'.observation-before-ready')
  if(role!=='B'&&(hits.length||rows.some(r=>['ModuleDecouplerBase.Decouple','event','ActivateNextStage-in','ActivateNextStage-out'].includes(r.tag)||
    r.tag.startsWith('ModuleDecouple.OnDecouple'))))fail(role+'.replayed-action')
  return {rows,hits,all,one,check,ready}
}
export function auditSpent({A='',B='',C='',logs={},returning=false,requireDisabled=false}={}) {
  const failures=new Set(),missing=new Set(),fail=x=>failures.add(x),miss=x=>missing.add(x)
  const out={coverage:{},diagnostic:'not-supplied'}
  const done=()=>({...out,ok:!missing.size&&!failures.size,complete:!missing.size,
    status:failures.size?'failed':missing.size?'incomplete':'passed',
    failures:[...failures],missing:[...missing]})
  const trace=(s,r)=>parse(typeof s==='string'?s:(s?.trace??''),r,miss,fail)
  const a=trace(A,'A'),b=trace(B,'B'),c=trace(C,'C')
  out.hits={A:a.hits.length,B:b.hits.length,C:c.hits.length}
  const one=(items,name)=>single(items,name,miss,fail)
  const input=one(b.hits.filter(x=>x.edge==='in'),'B.in'),output=one(b.hits.filter(x=>x.edge==='out'),'B.out')
  if(b.hits.some(x=>!['in','out'].includes(x.edge)))fail('B.edge')
  if(!input||!output||![a,b,c].every(x=>x.check&&x.ready))return done()
  const parent=input.id,child=output.id,part=input.part
  out.part=part;out.parent=parent;out.child=child
  out.signals={B:{before:sample(input),after:sample(output)}}
  if(!guid(parent)||!guid(child)||parent===child||!positive(part)||+part>4294967295||output.part!==part||
    !positive(input.frame)||output.frame!==input.frame){fail('B.identity');return done()}
  function state(r,spent,label) {
    if(!r)return
    if(![r.spent,r.active,r.checked,r.staged,r.stagingEnabled].every(bool)||r.checked!=='True')miss(label+'.unchecked')
    if(r.spent!==(spent?'True':'False')||r.active!==(spent?'False':'True'))fail(label+'.spent-or-menu')
    if(r.staged!=='True')fail(label+'.staged')
    if(r.kind==='STOBS'&&r.uid!==part)fail(label+'.wrong-part')
  }
  state(input,false,'B.in');state(output,true,'B.out')
  const inRow=one(b.rows.filter(x=>x.tag==='ModuleDecouple.OnDecouple-in'),'B.in-row')
  const outRow=one(b.rows.filter(x=>x.tag==='ModuleDecouple.OnDecouple-out'),'B.out-row')
  const same=tag=>one(b.rows.filter(x=>x.frame===input.frame&&x.tag===tag),'B.'+tag)
  const start=same('ActivateNextStage-in'),stage=same('event'),end=same('ActivateNextStage-out')
  const staging=b.one('STAGING'),upper=b.one('UPPER')
  for(const [hit,row,spent] of [[input,inRow,false],[output,outRow,true]]){
    if(!row)continue
    state(row,spent,'B.callback')
    if(row.id!==hit.id||row.frame!==hit.frame||row.part!==part||row.stagingEnabled!==hit.stagingEnabled)
      fail('B.callback-identity')
  }
  const ordered=(xs,label)=>{
    if(xs.every(Boolean)&&xs.some((x,i)=>i>0&&x.i<=xs[i-1].i))fail(label+'.order')
  }
  ordered([staging,start,stage,input,inRow,output,outRow,end,upper],'B')
  if(!inRow||!outRow||!end)return done()
  const total=+inRow.n,n=+outRow.n
  out.partition=[total,+end.n,n]
  if(![inRow.n,outRow.n,end.n].every(positive)||total!==n+(+end.n)||end.id!==parent||
    end.sep!=='-'||start?.id!==parent||stage?.id!==parent||start?.n!==inRow.n||stage?.n!==inRow.n||
    !positive(stage?.activated))fail('B.partition')
  state(start,false,'B.stage');state(stage,false,'B.event')
  const direct=b.rows.filter(r=>r.tag==='ModuleDecouplerBase.Decouple')
  if(direct.length>1||direct.some(r=>r.id!==parent||r.frame!==input.frame||r.part!==part||r.i>=input.i))
    fail('B.extra-action')
  if(b.rows.some(r=>r.id===child&&['event','ActivateNextStage-in','ModuleDecouplerBase.Decouple'].includes(r.tag)))fail('B.repeated-action')
  const take=c.one('TAKE'),pilot=c.one('PILOT'),cut=c.one('CUT MARK')
  const queued=a.one('QUEUED take'),arm=a.one('ARMED'),proof=a.all('RELIEF PROOF').find(r=>r.active==='True')
  const flown=a.one('PILOT'),contact=a.one('CONTACT'),touch=a.one('TOUCH')
  if(!proof)miss('A.proof')
  if(![take,pilot,cut,queued,arm,proof,flown,contact,touch].every(Boolean))return done()
  if(take.id!==child||cut.id!==child||cut.owner!=='C'||queued.id!==child||arm.id!==child||
    [cut,arm,pilot,flown,contact].some(r=>+r.n!==n)||pilot.tag!==child.slice(0,8)||flown.tag!==child.slice(0,8)||
    arm.landing!=='True'||proof.role!==(returning?'C':'A')||arm.incident!==proof.incident||arm.warning!==proof.warning)fail('handoff.identity')
  if([pilot,arm,flown].some(r=>!r.own||r.own==='-'||r.own!==r.upd)||arm.own!==flown.own||(returning?pilot.own!==arm.own:pilot.own===arm.own)||
    !positive(arm.incident)||!positive(arm.warning))fail('handoff.authority')
  if(!(input.at<=output.at&&output.at<take.at&&take.at<cut.at&&cut.at<queued.at))fail('handoff.wall-order')
  if(returning&&(!session(arm.session)||!session(cut.session)||arm.session===cut.session||
    arm.source!==cut.session||arm.pose!=='True'||!session(arm.seq)))fail('handoff.return-session')
  ordered([take,pilot,cut],'C');ordered([queued,arm,proof,flown,contact,touch],'A')
  const pre=c.rows.findLast(x=>x.tag==='tick'&&x.id===parent&&+x.n===total&&x.i<take.i&&x.ready==='True'&&x.packed==='False')
  const budget=3*(+c.check.intervalMs)/1000
  if(!pre||Math.abs(pre.at-input.at)>budget)miss('C.pre-split')
  const upperC=c.rows.find(r=>r.tag==='tick'&&r.id===parent&&r.n===end.n&&r.sep==='-'&&r.i<take.i)
  if(!upperC||!pre||upperC.i<=pre.i)miss('C.remnant')
  state(pre,false,'C.pre-split')
  const visible=r=>r.kind==='STOBS'&&r.id===child&&+r.n===n
  const first=c.rows.find(visible)
  if(!first||first.tag!=='SetCurrentStage-in'||first.i>=take.i||first.at<=output.at)miss('C.focus-edge')
  if(first)state(first,true,'C.focus')
  const cRows=c.rows.filter(x=>first&&x.i>=first.i&&x.i<=cut.i&&x.id===child)
  const aRows=a.rows.filter(x=>x.id===child&&+x.n>0)
  const aTick=aRows.find(x=>x.tag==='tick'&&x.packed==='True'&&x.paused==='True'&&x.active==='False'&&x.checked==='True')
  const aFlying=aRows.find(x=>x.tag==='tick'&&x.ready==='True'&&x.packed==='False'&&x.paused==='False')
  if(!aTick||aTick.i<queued.i||aTick.i>=arm.i)miss('A.paused-load')
  if(!aFlying||aFlying.i<=proof.i||aFlying.i>=contact.i)miss('A.ready-flight')
  out.signals.C={before:sample(pre),focus:sample(first),atCut:sample(cRows.findLast(x=>x.tag==='tick'))}
  out.signals.A={firstLoaded:sample(aRows[0]),paused:sample(aTick),flight:sample(aFlying)}
  const aProof=aRows.filter(r=>r.i>=Math.min(arm.i,aTick?.i??arm.i)||r.ready==='True'||r.packed==='False')
  for(const [name,rows] of [['C',cRows],['A',aProof]]){
    for(const x of rows){
      if(!visible(x))fail(name+'.parts')
      state(x,true,name)
    }
  }
  if(requireDisabled){
    out.staging={}
    // The second visit to the same seat is a separate observation. A transient
    // packed prefab is not evidence of an active staging path on the new pilot.
    for(const [key,observed] of [['C',cRows], [returning?'C2':'A',aProof]]){
      const enabled=observed.find(x=>x.stagingEnabled!=='False')
      out.staging[key]={count:observed.length,disabled:observed.length>0&&!enabled,firstViolation:sample(enabled)}
      if(!observed.length)miss(key+'.no-staging-samples')
      else if(enabled)fail(key+'.staging-enabled')
    }
  }
  // The first packed load in KSP can precede ModuleDecouple.OnStart.
  // Once active=False appears in A it must stay false, including after touchdown.
  const lastTouch=aRows.find(x=>x.tag==='tick'&&x.i>touch.i&&x.packed==='False'&&x.ready==='True')
  if(!lastTouch)miss('A.post-touch')
  function coverage(role,who,from,to) {
    const rows=who.rows.filter(x=>x.tag==='tick'&&x.i>=from.i&&x.i<=to.i)
    if(!rows.length)return miss(role+'.no-coverage')
    if(rows.some(r=>!visible(r)))fail(role+'.focus-changed')
    const points=[from.at,...rows.map(r=>r.at),to.at]
    const gap=points.slice(1).reduce((max,t,i)=>Math.max(max,t-points[i]),0)
    const budget=3*(+who.check.intervalMs)/1000
    out.coverage[role]={samples:rows.length,seconds:to.at-from.at,maxGap:gap,
      stagingEnabled:[...new Set(rows.map(x=>x.stagingEnabled))]}
    if(!(to.at>from.at&&gap<=budget))miss(role+'.coverage-gap')
    return rows
  }
  const cTicks=coverage('C',c,take,cut)??[]
  if(!cTicks.some(r=>r.i<pilot.i&&r.ready==='True'&&r.packed==='False')||
      !cTicks.some(r=>r.i>=pilot.i&&r.ready==='True'&&r.packed==='False'))miss('C.ready')
  if(lastTouch){
    const aTicks=coverage('A',a,arm,lastTouch)??[]
    if(!aTicks.some(r=>r.i>proof.i&&r.paused==='True'&&r.packed==='True'))miss('A.paused-proof')
  }
  for(const who of ['A','B'])if(logs?.[who]!=null&&String(logs[who]).includes('NSP spent applied '))
    fail(who+'.unexpected-application')
  if(logs?.C!=null){
    const evidence=String(logs.C).split(/\r?\n/).filter(s=>s.includes('NSP spent ')).map(s=>s.split('NSP spent ')[1].trim())
    // Control65 validates packet identity and stamp order before it traces
    // "accepted". The two GUID queues may drain in either order. Only the
    // accepted markers are observable here, not the original packet stamps.
    const split='split part='+part+' count='+total+'->'+end.n+'+'+n
    const apply='applied part='+part
    const seen={child:0,parent:0}
    const wire=[]
    let began=false,applied=false,rejected=false,invalid=false
    function bad(reason){invalid=true;fail('C.trace.'+reason)}
    for(const marker of evidence){
      if(/^reject\b/.test(marker)){
        rejected=true
        bad('rejected-or-repeated')
      }else if(/^split\b/.test(marker)){
        if(marker!==split)bad('split-mismatch')
        else if(began)bad('duplicate-split')
        else began=true
        if(applied)bad('order')
      }else if(requireDisabled&&/^wire\b/.test(marker)){
        if(!began||applied||wire.length!==seen.child)bad('wire-order')
        if(!/^wire staging=(?:True|False)$/.test(marker))bad('wire-state')
        else wire.push(marker.split('=')[1])
      }else if(/^accepted\b/.test(marker)){
        if(!began||applied)bad('order')
        if(marker==='accepted child'){
          if(requireDisabled&&wire.length!==seen.child+1)bad('wire-before-child')
          seen.child++
        }
        else if(marker==='accepted parent')seen.parent++
        else bad('receipt')
      }else if(/^applied\b/.test(marker)){
        if(applied)bad('rejected-or-repeated')
        if(marker!==apply)bad('application-mismatch')
        if(!began||!seen.child||!seen.parent)bad('order')
        applied=true
      }
    }
    if(!rejected){
      if(!began)miss('C.trace.split')
      if(!seen.child)miss('C.trace.accepted-child')
      if(!seen.parent)miss('C.trace.accepted-parent')
      if(!applied)miss('C.trace.applied')
    }
    if(requireDisabled){
      if(!wire.length)miss('C.trace.wire')
      if(wire.length!==seen.child)bad('wire-order')
      out.wire=wire
    }
    out.receipts=seen
    out.diagnostic=rejected?'rejected':applied&&!invalid?'applied':'unproven'
  }
  if(requireDisabled&&logs?.C==null)miss('C.trace.log')
  return done()
}
