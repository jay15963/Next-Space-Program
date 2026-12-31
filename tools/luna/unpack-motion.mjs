// C2 descent only. UPSYNC marks Unity's post-physics callback. Position and
// resource changes are synchronous there. KSP's vessel properties describe the
// preceding step until Update (or the next FixedUpdate) has refreshed them.
// Never shift the sample time, thrust, propellant or battery readings.
function check(ok,why){if(!ok)throw Error('UPSYNC: '+why)}
const natural=x=>typeof x==='string'&&/^[1-9]\d*$/.test(x)
const finite=x=>typeof x==='string'&&/^-?\d+(?:\.\d+)?$/.test(x)&&Number.isFinite(+x)
const equal=(a,b,fields)=>fields.every(key=>a[key]!==undefined&&a[key]===b[key])
const near=(a,b,tolerance)=>Math.abs(a-b)<=tolerance
const cache=['h','v','speed','pos']
const live=['id','own','upd','spec','packed','loaded','stage','n','thrust','t','LF','Ox','ec','tanks']
const fixed=['root','rb','phys']
const tick=.02

function craft(r,base,k){
  check(r?.kind==='CRAFT'&&r.id===base.id&&r.own==='NSP_KSPC'&&r.upd===r.own&&r.n==='12'&&
    r.spec==='False'&&r.loaded==='True'&&r.packed==='False'&&r.stage===base.stage&&natural(r.stage),
    'wrong booster, stage or pilot at '+k)
  check(finite(r.value)&&r.ut===+r.value&&near(r.ut,base.ut+k*tick,2e-6)&&
    ['h','v','speed','agl','thrust','t','LF','Ox','ec'].every(x=>finite(r[x]))&&
    typeof r.pos==='string'&&r.pos.split(',').length===2&&r.pos.split(',').every(finite)&&
    +r.h>0&&+r.agl>0&&+r.speed>0&&+r.v<0&&+r.t>0&&+r.t<=1&&+r.LF>0&&+r.Ox>0&&+r.ec>=0&&
    (k===0?+r.thrust===0:+r.thrust>1),'invalid flight state at '+k)
  const tanks=new Map(),expected={LiquidFuel:0,Oxidizer:0,ElectricCharge:0}
  for(const item of (r.tanks??'').split(',')){
    const [id,name,value,...extra]=item.split('/'),key=id+'/'+name
    check(!extra.length&&natural(id)&&Object.hasOwn(expected,name)&&finite(value)&&+value>=0&&
      !tanks.has(key),'invalid tank at '+k)
    tanks.set(key,+value)
    expected[name]+=+value
  }
  for(const [name,total] of Object.entries(expected)){
    const field={LiquidFuel:'LF',Oxidizer:'Ox',ElectricCharge:'ec'}[name]
    check([...tanks.keys()].filter(key=>key.endsWith('/'+name)).length===2&&near(total,r[field],5e-9),
      'tank inventory at '+k)
  }
  return tanks
}

function renderProof(row,post){
  check(equal(row,post.c,live),'render changed live controls or resources at '+post.k)
  check(near(row.h,post.s.root,5.2e-6),'render did not publish physical altitude at '+post.k)
}

export function unpackMotion(C2,previous,thrust,transfer){
  const rows=C2?.rows
  check(C2?.role==='C'&&Array.isArray(rows)&&natural(C2.session)&&natural(transfer),'trace identity')
  const selected=rows.filter(r=>r.kind==='UPSYNC')
  const begin=selected[0],end=selected.at(-1)
  check(begin?.value==='begin'&&end?.value==='end'&&selected.slice(1,-1).every(r=>
    r.value==='sample'||r.value==='conflict'),'missing, duplicate or reordered window')
  check(begin.session===C2.session&&begin.transfer===transfer&&/^[a-f0-9]{32}$/.test(begin.id)&&
    begin.id===previous?.id&&finite(begin.ut)&&+begin.ut===previous.ut&&
    end.start===begin.ut&&end.posts==='15'&&finite(end.ut)&&near(+end.ut-previous.ut,.3,2e-6),
    'foreign start or incomplete 300 ms window')
  const i0=rows.indexOf(begin),i1=rows.indexOf(end)
  const steps=[]
  check(rows[i0+1]?.kind==='CRAFT'&&rows[i0+1].at-begin.at<.1,'unbound start')
  let last,conflicts=0,pending=null,note=null
  for(let i=i0+1;i<i1;i++){
    const s=rows[i]
    check(Number.isFinite(s.at)&&s.at>=rows[i-1].at&&s.at-rows[i-1].at<.65,'probe timing')
    if(s.kind==='CRAFT'){
      check(!pending,'orphan CRAFT')
      pending=s
      continue
    }
    if(s.kind==='UPSYNC'&&s.value==='conflict'){
      check(pending===rows[i-1]&&!note&&last?.post&&s.post==='False','orphan conflict')
      note=s
      continue
    }
    if(s.kind!=='UPSYNC'){
      check(!pending&&!note&&s.kind!=='HOLD'&&s.kind!=='BLOCK','interrupted window')
      if(s.kind==='CLOCK')check(s.session===C2.session&&s.rate==='1'&&s.focus===begin.id&&
        s.scene==='FLIGHT'&&s.link==='False'&&s.incident==='0','clock or focus changed')
      continue
    }
    const post=s.post==='True',k=+s.k,c=pending
    check((post||s.post==='False')&&s.duplicate==='False'&&Number.isInteger(k)&&k>=0&&
      k<=15&&String(k)===s.k&&natural(s.frame)&&s.dt==='0.020000'&&
      (post?k===steps.length&&k>=1:k===Math.max(0,steps.length-1)),'missing or out-of-order step')
    check(c&&rows[i-(note?2:1)]===c&&s.ut===c.value&&s.h===c.h&&s.at-c.at<.1,
      'CRAFT association at '+k)
    check(['root','rb','com','phys'].every(x=>finite(s[x]))&&near(s.root,s.rb,1.1e-7),
      'missing or divergent rigidbody at '+k)
    if(last)check(+s.frame>=+last.s.frame&&(last.post||+s.frame>+last.s.frame),'frame order')
    const tanks=craft(c,previous,k)
    if(post){
      const prior=steps[k-1]
      check(!last?.post||s.frame===last.s.frame,'missing render between frames')
      check(!note&&prior&&near(c.ut-prior.c.ut,tick,2e-6)&&near(c.h,prior.s.root,5.2e-6),
        'post did not expose previous altitude at '+k)
      check(+c.LF<+prior.c.LF&&+c.Ox<+prior.c.Ox&&[...tanks].every(([key,value])=>
        prior.tanks.has(key)&&(key.endsWith('/ElectricCharge')||value<=prior.tanks.get(key)+2e-8)),
        'fuel or tank identity at '+k)
      if(k===1)check(c===thrust&&last.c===previous,'foreign or nonadjacent unpack/thrust objects')
      steps.push({k,s,c,tanks,renders:[]})
    }else{
      if(last?.post){
        check(note&&note.ut===s.ut&&note.frame===s.frame&&s.frame===last.s.frame,'unbound cache update')
        conflicts++
      }else check(!note,'spurious conflict')
      if(!steps.length)steps.push({k,s,c,tanks,renders:[]})
      const step=steps[k]
      check(equal(s,step.s,fixed)&&near(s.com,s.phys,2e-6),'render moved physical position at '+k)
      renderProof(c,step)
      if(step.renders.length)check(equal(c,step.renders[0],[...cache,'agl']),'render changed at identical UT')
      step.renders.push(c)
    }
    last={post,c,s}
    pending=note=null
  }
  check(!pending&&!note&&steps.length===16&&last?.post&&last.s===rows[i1-1]&&last.s.ut===end.ut&&
    end.at>=last.s.at&&end.at-last.s.at<.1,'missing end or final step')
  // The final post terminates the observer. A normal, same-UT rendered
  // CRAFT is required as the last witness. Never extrapolate this velocity.
  const final=steps[15]
  let index=i1+1,clock=null
  for(;index<rows.length;index++){
    const r=rows[index]
    check(r.kind!=='HOLD'&&r.kind!=='BLOCK'&&r.at-end.at<.65,'interrupted end')
    if(r.kind==='CLOCK')clock=r
    if(r.kind==='CRAFT')break
  }
  const render=rows[index]
  check(clock&&clock.session===C2.session&&clock.focus===begin.id&&clock.value===end.ut&&
    clock.rate==='1'&&clock.scene==='FLIGHT'&&clock.link==='False'&&clock.incident==='0'&&
    render?.value===end.ut&&render.at>=clock.at&&clock.at>=end.at,'missing final same-UT render')
  craft(render,previous,15)
  renderProof(render,final)
  final.renders.push(render)
  let motionError,maxMotionError=0
  for(const step of steps){
    const {k,s,c,renders}=step
    const published=k===15?render:steps[k+1].c
    // The first radar sample can refresh its terrain reference on unpack.
    // Absolute altitude and the two velocity fields must agree even there.
    for(const row of renders)check(equal(row,published,cache)&&(!k||row.agl===published.agl),
      'cache witness mismatch at '+k)
    if(!k)continue
    // Source precision: root F7, velocity F5, UT F6. Compare as integers
    // at 1e-11 m so exactly 2 mm never rounds down to an accepted step.
    const delta=Math.round(+s.root*1e7)-Math.round(+steps[k-1].s.root*1e7)
    const us=Math.round(c.ut*1e6)-Math.round(steps[k-1].c.ut*1e6)
    const residual=Math.abs(delta*10000-Math.round(+published.v*1e5)*us)
    check(delta<0&&Number.isSafeInteger(residual)&&residual<2e8,'powered vertical displacement at '+k)
    const error=residual/1e11
    if(k===1)motionError=error
    maxMotionError=Math.max(maxMotionError,error)
  }
  return {motionError,maxMotionError,posts:15,startUT:previous.ut,endUT:final.c.ut,
    firstDisplacement:steps[1].s.root-steps[0].s.root,firstVelocity:+steps[2].c.v,firstThrustUT:thrust.ut,
    renderedSteps:steps.slice(1).filter(s=>s.renders.length).length,reconciledConflicts:conflicts}
}
