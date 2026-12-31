// T12. Validate a cut during powered descent on the stock tandem fixture.
// Trace timestamps are QPC seconds on ONE machine. Game time (UT) can stop.
import { readFileSync, readdirSync } from 'node:fs'
import { join } from 'node:path'
import { pathToFileURL } from 'node:url'

const near = (x,y,tol=.00002) => Math.abs(x-y) <= tol
const same = (a,b) => [...a].sort().join() === [...b].sort().join()
const sum = vals => vals.reduce((a,b) => a + +b,0)
const last = rows => rows.at(-1) ?? {}
const first = rows => rows[0] ?? {}
const span = rows => last(rows).at - first(rows).at
const pairs = detail => Object.fromEntries([...detail.matchAll(/(?:^| )(\w+)=([^ ]+)/g)].map(m => [m[1],m[2]]))
const boss = 'NSP_KSP113', guest = 'NSP_KSPB'
const pilot = (r,id) => r.id === id && +r.n === 12 && r.own === guest && r.upd === guest
const owner = (r,name) => r.spec === 'False' && r.raw?.includes(' '+name+'/'+name+' spec=False ')
const prop = (r,s) => near(r.LF,s.LF) && near(r.Ox,s.Ox)
const fuelMap = r => Object.fromEntries((r.lfParts??'').split(',').map(pair=>pair.split('=')))
const ids = text => [...text.matchAll(/^\s*uid = (\d+)/gm)].map(m => m[1])

function trace(text, need, label) {
  const rows = []
  need(!/ ERROR |resume blocked|arm blocked/.test(text),label+' probe error')
  for (const line of text.split(/\r?\n/)) {
    const hit = line.match(/^([\d.]+) (CUT MARK|UPPER|ORBIT CUT|BRAKE|PILOT|ARMED|HOLD|CHECK|cmd resume|M|LAYOUT|CONTACT|UT=)(?= |$|\d)(.*)$/)
    if (!hit) continue
    const [,time,kind,raw] = hit
    const [value, next, state] = raw.trim().split(' ',3)
    const row = {...pairs(raw),at:+time,kind,raw,next,state}
    row.ut = +(row.ut ?? row.UT ?? value)
    if (kind === 'PILOT') row.id = value
    if (kind === 'M') row.id = next
    need(!rows.length || +time >= last(rows).at,label+' trace out of order')
    rows.push(row)
  }
  return (kind,fn=()=>true) => rows.filter(r => r.kind === kind && fn(r))
}

function snapshot(text='') {
  const val = key => text.match(new RegExp('^\\s*'+key+' = (\\S+)','m'))?.[1]
  const tanks = {}
  for (const block of text.split(/^\s*PART\s*$/m)) {
    const uid = block.match(/^\s*uid = (\d+)/m)?.[1]
    const amount = key => +block.match(new RegExp('name = '+key+'\\s+amount = (\\S+)'))?.[1]
    if (uid && Number.isFinite(amount('LiquidFuel'))) tanks[uid] = [amount('LiquidFuel'),amount('Oxidizer')]
  }
  return {id:val('pid') ?? '',state:val('sit'),stage:+val('stg'),parts:ids(text),tanks,
    LF:sum(Object.values(tanks).map(x=>x[0])),Ox:sum(Object.values(tanks).map(x=>x[1])),
    alt:+val('alt'),epoch:+val('EPH'),pe:+val('SMA')*(1-val('ECC'))-600000}
}

function server(host,id,need) {
  const lines = host.replace(/([0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12})/gi,
    guid=>guid.replaceAll('-','')).split(/\r?\n/)
  let pos = -1
  function expect(re,label) {
    const index = lines.findIndex((s,i) => i > pos && re.test(s))
    need(index >= 0,'server: '+label)
    if (index < 0) return ''
    pos = index
    return lines[index]
  }
  const lock = action => new RegExp('NSP_KSPB '+action+' lock Control - '+id+' - NSP_KSPB')
  expect(lock('acquired'),'first lock')
  const emergency = expect(/ emergency \d+ vessel=True ut=/,'emergency')
  const begin = pos, ut = +pairs(emergency).ut, incident = emergency.match(/emergency (\d+)/)?.[1]
  const frozen = lines.slice(0,begin)
  const index = frozen.findLastIndex(l => /fuel freeze transfer=/.test(l))
  const fuel = pairs(frozen[index] ?? '')
  need(fuel.transfer === incident && Number.isSafeInteger(+fuel.seq) && +fuel.seq > 0 &&
    +fuel.tanks === 6 && +fuel.ut <= ut,'server: last booster sample')
  const landing = frozen.slice(index+1).filter(l=>/landing freeze transfer=/.test(l)).map(pairs)
  const state = last(landing)
  need(landing.length===1 && state.transfer===incident && state.seq===fuel.seq &&
    Number.isFinite(+state.alt) && +state.agl>0 && +state.throttle>0 && +state.throttle<=1 &&
    +state.ox>0 && near(state.ox,fuel.LF*11/9,.0001),'server: missing or inconsistent landing freeze')
  expect(/ n=2 ut=\S+ rate=0 /,'pause')
  expect(/NSP_KSPB .*Connection timed out/,'timeout')
  expect(lock('released'),'release')
  expect(/ n=2 ut=\S+ rate=0 /,'rejoin')
  expect(lock('acquired'),'reclaim')
  const resume = pairs(expect(/resumed incident=/,'resume'))
  const frames = lines.slice(begin,pos).filter(s => / n=\d+ ut=\S+ rate=/.test(s)).map(pairs)
  need(frames.some(f=>f.n==='1') && frames.every(f=>+f.ut===ut && +f.rate===0),'server: clock during pause')
  need(resume.incident === incident && +resume.ut === ut &&
    +pairs(expect(/ n=2 ut=\S+ rate=1 /,'normal speed')).ut === ut,'server: resume incident or UT')
  return {incident,ut,seq:+fuel.seq,sampleUT:+fuel.ut,LF:+fuel.LF,Ox:+state.ox,
    alt:+state.alt,agl:+state.agl,throttle:+state.throttle}
}

// Stock Swivel: 215 kN upper bound, Isp >= 250 s near sea level, 5 kg/unit,
// LF volume fraction 9/20. One physics tick plus print rounding at each edge.
export function plausibleBurn(from,to) {
  const dt = to.ut-from.ut, lf = from.LF-to.LF, ox = from.Ox-to.Ox
  return dt >= -.001 && lf >= -.00002 && lf <= 8*(dt+.041) &&
    +to.LF > 0 && +to.Ox > 0 && near(ox,lf*11/9,.00004)
}

// The pose has speed but no coordinates. Measure pairwise ground distance
// over the observed coast and handoff, not absolute error from the pose.
// Old 3-decimal coordinates have ~10 m resolution and cannot show small drift.
function coastDrift(coast,pilot,pose) {
  const point = r => {
    if (!/^-?\d+\.\d{8},-?\d+\.\d{8}$/.test(r.pos)) return null
    const [lat,lon] = r.pos.split(',').map(Number)
    if (Math.abs(lat)>90 || Math.abs(lon)>360) return null
    return [lat*Math.PI/180,lon*Math.PI/180]
  }
  function distance([a,b],[c,d]) {
    const hav = Math.sin((a-c)/2)**2 + Math.cos(a)*Math.cos(c)*Math.sin((b-d)/2)**2
    return 2*600000*Math.asin(Math.sqrt(Math.min(1,hav)))
  }
  const points = coast.map(point), end = point(pilot)
  const speed = coast.map(r=>Math.abs(r.vel-pose.speed)).filter(Number.isFinite)
  const valid = [...points,end].filter(Boolean)
  let maxHorizontalM = null
  for (let i=1;i<valid.length;i++) for (let j=0;j<i;j++)
    maxHorizontalM = Math.max(maxHorizontalM??0,distance(valid[i],valid[j]))
  return {maxSpeedDeltaMps:speed.length?Math.max(...speed):null,speedSamples:speed.length,
    maxHorizontalM,coastPositions:points.filter(Boolean).length,pilotPosition:!!end,
    firstToPilotM:points[0] && end ? distance(points[0],end) : null}
}

// Start the clock at the authoritative paused UT. PILOT occurs only once
// unpacked, so starting there would omit all packed descent. M is sampled,
// not continuous. Bound unpack height with adjacent readings when necessary.
function auditRestart({back,flights,ut,resume,after,pre,source,pose,short,control,disk}) {
  const failures = []
  const need = (test,label) => { if (!test) failures.push(label) }
  const firstM = first(flights)
  const layouts = back('LAYOUT',r=>r.ut>=ut-.001 && r.raw.includes(short+'/True/'))
  const unpack = first(layouts.filter(r=>r.raw.includes(short+'/True/False[')))
  const statuses = back('UT=',r=>r.at>resume && r.next==='FLIGHT' && r.id===short)
  // The probe captures UT once, then writes M and UT= sequentially.
  // An I/O stall between them changes wall time, never the sampled UT.
  // Require a unique matching record before the next metrics sample.
  const status = r => {
    const next = flights[flights.indexOf(r)+1]?.at ?? Infinity
    const rows = statuses.filter(s=>s.at>=r.at && s.at<next && near(s.ut,r.ut,.00055))
    return rows.length===1 ? rows[0] : {}
  }
  const initial = status(firstM)
  const powered = first(flights.filter(r=>+r.thrust>0))
  const through = flights.filter(r=>!powered.at || r.at<=powered.at)
  const coast = through.filter(r=>+r.thrust===0)
  const free = first(flights.filter(r=>r.ut>=unpack.ut))
  const force = status(powered)
  const before = last([{ut,h:pose.alt},...flights.filter(r=>r.ut<=unpack.ut)])
  const bracket = Number.isFinite(unpack.ut) && near(free.ut,before.ut,.65) && before.ut<=unpack.ut
  const fraction = free.ut===before.ut ? 0 : (unpack.ut-before.ut)/(free.ut-before.ut)
  const loss = r => pose.alt-r.h
  const describe = r => ({ut:r.ut,elapsedUT:r.ut-ut,wallSeconds:r.at-resume,
    altitudeLoss:loss(r),agl:+r.agl,deltaLF:r.LF-source.LF,deltaOx:r.Ox-source.Ox,
    throttle:+status(r).t,force:+status(r).force,stage:+r.st})
  const throttle = near(control.throttle,pose.throttle,.00001) && +control.throttle>0 &&
    +control.throttle<=1 && through.filter(r=>r.at<after.at).every(r=>near(status(r).t,pose.throttle,.00006))
  need(throttle,'landing throttle did not match the confirmed pose')
  need(bracket && near(unpack.ut,after.ut,.65),'missing unpack or adjacent height data')
  need(firstM.ut>=ut-.001 && firstM.ut-ut<=.65 && through.length &&
    through.every(r=>{
      const s = status(r)
      return owner(r,guest) && r.state==='FLYING' && r.id===short && +r.n===12 &&
        r.st===s.stage && near(r.LF,s.fuel) && near(r.t,s.t,.0051) && near(r.thrust,s.force,.0051)
    }),'missing, late or inconsistent engine telemetry')
  need(+force.force>0 && +force.live>0 && force.ign==='True' && +force.t>0 &&
    +powered.LF<+source.LF && +powered.Ox<+source.Ox,'first powered sample lacks confirmed force or burn')
  need(+free.thrust>0 && +status(free).force>0,'first unpacked sample had no confirmed force')
  // Unlike strict-start, allow KSP's normal startup latency, but only if
  // the stage retains its state until live physics and thrust are back.
  const handoffLoss = loss(after)
  const holdFailures = [...failures]
  if (after.ign!=='True' || !(Math.abs(handoffLoss)<5))
    holdFailures.push('PILOT missing ignition/height or displaced by at least 5 m')
  if (!(after.ut>=ut && after.ut-ut<=1.5 && powered.ut-after.ut<=.4 && powered.ut>=after.ut-.001))
    holdFailures.push('handoff or powered sample outside allowed time')
  if (!coast.length || !coast.every(r=>r.phys==='False' && Math.abs(loss(r))<5 && prop(r,source)))
    holdFailures.push('missing packed coast or changed height/propellant before handoff')
  if (powered.phys!=='True') holdFailures.push('first powered sample lacks live physics confirmation')
  const drift = coastDrift(coast,after,pose)
  if (!drift.pilotPosition || drift.coastPositions!==coast.length || drift.maxHorizontalM===null ||
      drift.maxHorizontalM>=5) holdFailures.push('missing precise position or horizontal drift >= 5 m')
  if (drift.speedSamples!==coast.length || drift.maxSpeedDeltaMps===null || drift.maxSpeedDeltaMps>=.5)
    holdFailures.push('missing surface speed or speed delta >= 0.5 m/s')
  const held = holdFailures.length===0
  need(!coast.some(r=>r.ut>ut+.001),'UT advanced without thrust before first powered sample')
  return {ok:failures.length===0,failures,held,holdFailures,handoffLoss,throttleRestored:throttle,
    drift,
    poseThrottle:pose.throttle,controlThrottle:+control.throttle,initialThrottle:+initial.t,
    // The vessel's currentStage can be renumbered on load. It is not an activation event.
    stage:{before:+pre.st,disk:disk.stage,initial:+firstM.st,powered:+powered.st,final:+last(flights).st},
    first:describe(firstM),zeroSamples:coast.length,lastZero:coast.length?describe(last(coast)):null,
    unpack:{ut:unpack.ut,elapsedUT:unpack.ut-ut,wallSeconds:unpack.at-resume,
      sampledLosses:bracket?[loss(before),loss(free)]:null,
      estimatedAltitudeLoss:!Number.isFinite(handoffLoss) && bracket?
        loss(before)+fraction*(loss(free)-loss(before)):null},
    pilotElapsedUT:after.ut-ut,firstUnpackedForce:+status(free).force,
    firstThrust:{...describe(powered),afterUnpackUT:powered.ut-unpack.ut,
      afterPilotUT:powered.ut-after.ut,confirmedForceUT:force.ut}}
}

export function inspectBrakingReturn({host,link,traceA,oldB,newB,playerA,playerOldB,playerNewB,paused,saved},
  {strictStart=false,holdPhase=false}={}) {
  const failures = new Set()
  const need = (test,label) => { if (!test) failures.add(label) }
  const one = (rows,label) => { need(rows.length === 1,'expected one '+label); return first(rows) }
  const a = trace(traceA,need,'A'), old = trace(oldB,need,'B'), back = trace(newB,need,'B2')
  const events = link.trim().split(/\r?\n/).filter(Boolean).map(s=>JSON.parse(s))
  const event = name => one(events.filter(e=>e.event===name),name)
  const ready = event('ready'), cut = event('outage-end'), start = event('outage-start').start
  const rebound = event('guest-rebound').at, end = event('final')
  need(ready.disconnect && ready.start < start && cut.start === start && cut.end-start > 20 &&
    cut.droppedUp > 0 && cut.droppedDown > 0 && rebound >= cut.end &&
    end.disconnect?.rebound && !end.stoppedDuringCut && end.end > rebound,'invalid long cut or rebound')
  const split = one(a('UPPER'),'separation'), orbit = one(a('ORBIT CUT'),'orbit cut')
  const mark = one(old('CUT MARK'),'cut marker'), brake = one(old('BRAKE'),'brake')
  const before = one(old('PILOT',r=>r.n==='12'),'original pilot')
  const armed = one(back('ARMED'),'arming'), resume = one(back('cmd resume'),'resume').at
  const after = one(back('PILOT',r=>r.n==='12'),'returned pilot')
  const hold = a('HOLD'), returned = back('HOLD'), id = mark.id ?? '', short = id.slice(0,8)
  const upper = (first(hold).ships ?? '').split(',').find(x=>x!==id) ?? '', top = upper.slice(0,8)
  need([id,upper].every(x=>/^[0-9a-f]{32}$/.test(x)) && top!==short,'invalid or overlapping vessel IDs')
  const clock = server(host,id,need), {incident,ut} = clock
  const m = old('M',r=>r.at>=before.at && r.at<=mark.at)
  const pre = last(m), topBefore = last(a('M',r=>r.at<=mark.at))
  const orbiting = r => r.id===top && +r.n===5 && r.state==='ORBITING' && +r.pe>70000 &&
    +r.ap>=+r.pe && +r.thrust===0 && owner(r,boss)
  need(orbit.at < mark.at && orbiting(topBefore) && mark.at-topBefore.at < 1,'A not yet in orbit at cut')
  need(split.at < before.at && pilot(before,short) && before.at < brake.at && brake.at < pre.at &&
    near(mark.at,start,.2) && mark.at-pre.at<.6 && +mark.n===12 && +mark.v<0 && +mark.thrust>0 &&
    +mark.agl>=250 && +mark.agl<=750 &&
    pre.state==='FLYING' && pre.id===short && +pre.n===12 && owner(pre,guest) &&
    +pre.agl>=250 && +pre.agl<=800 && +pre.thrust>0 && +pre.v<0 && plausibleBurn(pre,mark),
    'cut outside powered descent or missing immediately preceding burn')
  need(rebound < armed.at && armed.at < resume && resume < after.at && pilot(armed,id) &&
    armed.ut===ut && pilot(after,short),'takeover not confirmed before resume')

  const freeze = (rows,seconds,key,label) => {
    const f = first(rows)
    const gap = rows.reduce((max,r,i)=>i ? Math.max(max,r.at-rows[i-1].at) : 0,0)
    need(span(rows)>=seconds && rows.length>=seconds*2 && gap<=2 && +f.fuel>0 &&
      Number.isFinite(+f.force) && rows.every(r=> +r.scale===0 && r.id===key &&
      r.ut===f.ut && r.fuel===f.fuel && r.force===f.force),
      label+' freeze, fuel, force or coverage')
    return {seconds:span(rows),maxGap:gap,ut:f.ut,LF:+f.fuel,force:+f.force}
  }
  const isolated = old('UT=',r=>r.at>=start && r.next==='FLIGHT')
  const local = isolated.slice(isolated.findIndex(r=>+r.scale===0))
  need(first(local).at-start<=2 && last(local).at<cut.end,'old B local freeze timing')
  const stall = freeze(local,4,short,'isolated B')
  const stopped = a('UT=',r=>r.at>=first(hold).at && r.at<resume && r.next==='FLIGHT')
  const pause = freeze(stopped,20,top,'A')
  need(first(hold).at>start && first(hold).at<cut.end && first(hold).back==='False' &&
    first(stopped).at-first(hold).at<1 && resume-last(stopped).at<1 && near(pause.ut,ut,.0001) &&
    stopped.every(r=>r.paused==='True') && pause.force===0 && near(pause.LF,topBefore.LF),'A pause boundaries')
  // Disk is a fallback for part IDs. Match both resource balances to the
  // authoritative fuel and landing freeze records, not the older disk state.
  const disk = snapshot(paused)
  const logRows = (player,token) => player.split(/\r?\n/).filter(x=>x.includes(token)).map(pairs)
  const acquired = last(logRows(playerNewB,'NSP fuel ').filter(r=>r.acquired==='True' && r.vessel===id))
  need(acquired.matched==='True' && acquired.transfer===incident && +acquired.seq===clock.seq &&
    +acquired.ut===clock.sampleUT && +acquired.tanks===6 && near(acquired.LF,clock.LF),
    'B2 did not acquire the last server fuel sample')
  const source = {ut:clock.sampleUT,LF:clock.LF,Ox:+last(returned).Ox}
  need(near(source.Ox,clock.Ox,.000001),'B2 oxidizer differs from server landing freeze')
  need(disk.id===id && disk.state==='FLYING' && disk.parts.length===12 &&
    Object.keys(disk.tanks).length===2 && near(source.Ox,source.LF*11/9,.0001) &&
    near(clock.sampleUT,mark.ut,2) && plausibleBurn(source,mark),'server vs pre-cut propellant or identity')
  const reference = m.filter(r=>r.ut>=brake.ut).sort((x,y)=>Math.abs(x.ut-source.ut)-Math.abs(y.ut-source.ut))[0] ?? {}
  need(near(reference.ut,source.ut,.5) && (reference.ut>source.ut ?
    plausibleBurn(source,reference) : plausibleBurn(reference,source)),'last server sample not on burn trajectory')
  const views = {}
  for (const [label,rows,reader] of [['A',hold,a],['B2',returned,back]]) {
    const loaded = rows.filter(r=>r.loaded==='True' && r.n==='12')
    const confirmed = last(rows.filter(r=>r.at>=rebound && r.at<resume && r.back==='True'))
    need(rows.every(r=>r.id===id && r.incident===incident && +r.scale===0 && r.ut===ut) &&
      same((confirmed.ships??'').split(','),[id,upper]),label+' frozen IDs, UT or presence')
    if (label==='B2') need(confirmed.own===guest+'/'+guest && confirmed.n==='12' &&
      confirmed.loaded==='True' && prop(confirmed,source),'no returned owner with server propellant')
    const check = last(reader('CHECK',r=>r.at<resume))
    need(check.id===id && check.ut===ut && near(check.at,confirmed.at,.25),label+' missing frozen orbit')
    const poses = logRows(label==='A'?playerA:playerNewB,'NSP landing pose ').filter(p=>p.id===id)
    const pose = last(poses)
    need(+pose.seq===clock.seq && +pose.sample===clock.sampleUT &&
      near(pose.alt,clock.alt,.001) && near(pose.agl,clock.agl,.001) && near(pose.throttle,clock.throttle,.000006),
      label+' pose does not match the server landing freeze')
    need(+pose.seq>0 && near(pose.ut,ut,.001) && +pose.sample<=mark.ut+.001 &&
      near(pose.sample,mark.ut,2) && near(pose.orbit,check.orbit,1) && +pose.agl>0 &&
      +pose.throttle>0 && (label==='A' || (pose.loaded==='True' && near(pose.alt,check.alt,1))),
      label+' missing or divergent landing pose')
    views[label] = {loaded:loaded.length,alt:+check.alt,orbit:+check.orbit,epoch:+check.EPH,
      deltaAlt:+check.alt-disk.alt,LF:+last(loaded).LF,Ox:+last(loaded).Ox,
      seq:+pose.seq,sample:+pose.sample,agl:+pose.agl,speed:+pose.speed,throttle:+pose.throttle}
  }
  need(near(views.A.orbit,views.B2.orbit,1) && views.A.seq===views.B2.seq &&
    views.A.sample===views.B2.sample,'frozen orbital phase or altitude')
  const flights = back('M',r=>r.at>resume), restored = first(flights)
  const control = last(logRows(playerNewB,'NSP landing control ').filter(r=>r.id===id))
  const restart = auditRestart({back,flights,ut,resume,after,pre,source,pose:views.B2,short,control,disk})
  const ground = first(flights.filter(r=>r.state==='LANDED'))
  const air = last(flights.filter(r=>r.at<ground.at && r.state==='FLYING'))
  const contact = one(back('CONTACT'),'touchdown'), finalB = last(flights), finalA = last(a('M'))
  for (const row of [pre,restored]) {
    const tanks = fuelMap(row)
    need(same(Object.keys(tanks),Object.keys(disk.tanks)) && near(sum(Object.values(tanks)),row.LF) &&
      Object.keys(disk.tanks).every(uid=>near(fuelMap(pre)[uid]-tanks[uid],(pre.LF-row.LF)/2,.00005)),
      'booster tank swap or asymmetric burn')
  }
  need(restored.ut-ut<1.5 && plausibleBurn({...source,ut},restored) &&
    flights.some(r=>r.at>=after.at && r.at<contact.at && +r.thrust>0 && +r.v<0 && owner(r,guest)),
    'missing restored burn or excessive initial fuel delta')
  need(flights.every((r,i)=>r.id===short && +r.n===12 && !r.chute &&
    (!i || (r.ut>=flights[i-1].ut && r.ut-flights[i-1].ut<=.65 && plausibleBurn(flights[i-1],r)))),
    'B2 identity, chute, gaps or impossible propellant change')
  need(after.at < contact.at && +contact.n===12 && Math.abs(contact.vert)<3 && +air.vel<3 &&
    +air.thrust>0 && +air.pitch>85 && air.leg==='1.0,1.0,1.0,1.0' && ground.ut-air.ut<.5 &&
    finalB.ut-ground.ut>=10 && flights.filter(r=>r.ut>=ground.ut+2).every(r=>r.state==='LANDED' &&
      +r.pitch>85 && +r.vel<.1 && +r.thrust===0 && owner(r,guest)) && +finalB.LF<+source.LF,
    'powered landing or stable 10 s hold missing')
  need(orbiting(finalA) && prop(finalA,topBefore) && a('M',r=>near(r.ut,ground.ut,.6) && orbiting(r)).length,
    'unstable upper orbit or fuel')

  const stack = first(a('LAYOUT')).raw?.match(/\[([\d,]+)\]/)?.[1].split(',') ?? []
  const upperParts = stack.filter(x=>!disk.parts.includes(x))
  need(stack.length===17 && new Set(stack).size===17 && upperParts.length===5,'invalid original 17 parts')
  for (const [label,reader,player] of [['A',a,playerA],['B',old,playerOldB],['B2',back,playerNewB]]) {
    const layouts = reader('LAYOUT').map(r=>[...r.raw.matchAll(/(\w+)\/\w+\/\w+\[([\d,]*)\]/g)])
    const splitView = rows => rows.length===2 && rows.some(x=>x[1]===top && same(x[2].split(','),upperParts)) &&
      rows.some(x=>x[1]===short && same(x[2].split(','),disk.parts))
    const from = layouts.findIndex(splitView)
    need(from>=0 && layouts.slice(from).every(splitView),label+' changed 5+12 part IDs')
    const stackSwitch = player.indexOf('Switching To Vessel NSP Tandem Lab --')
    const probeSwitch = player.indexOf('Switching To Vessel NSP Tandem Lab Probe')
    need((label==='B2' ? stackSwitch<0 : stackSwitch>=0) && (label==='A' ? probeSwitch<0 : probeSwitch>stackSwitch) &&
      [id,upper].every(guid=>player.replaceAll('-','').includes(guid)),label+' wrong Player.log')
    need(!/Exploded!!|blast awesomeness|vessel [^\r\n]* crashed/i.test(player),label+' explosion')
  }
  const vessels = Object.entries(saved).filter(([,text])=>/^name = NSP Tandem Lab/m.test(text) ||
    ids(text).some(x=>stack.includes(x)))
  need(vessels.length===2,'extra or missing persisted ships')
  for (const [key,parts,row] of [[id,disk.parts,finalB],[upper,upperParts,finalA]]) {
    const vessel = snapshot(vessels.find(([name])=>name.replaceAll('-','')===key+'.txt')?.[1])
    const tanks = fuelMap(row)
    need(vessel.id===key && same(parts,vessel.parts) && vessel.state===row.state && prop(row,vessel) &&
      (key===id ? same(Object.keys(vessel.tanks),Object.keys(disk.tanks)) : vessel.pe>70000) &&
      same(Object.keys(tanks),Object.keys(vessel.tanks)) && Object.entries(vessel.tanks).every(([uid,[lf,ox]])=>
        near(lf,tanks[uid]) && near(ox,lf*11/9,.0001)), 'persisted parts, orbit or tanks '+key.slice(0,8))
  }
  const missionOK = !failures.size
  if (strictStart) for (const reason of restart.failures) failures.add('--strict-start: '+reason)
  if (holdPhase) for (const reason of restart.holdFailures) failures.add('--hold-phase: '+reason)
  return {ok:!failures.size,missionOK,failures:[...failures],id,upper,restart,
    cut:{ut:mark.ut,agl:+mark.agl,v:+mark.v,thrust:+mark.thrust,LF:+mark.LF,seconds:cut.end-start,
      droppedUp:cut.droppedUp,droppedDown:cut.droppedDown},clock,stall,pause,views,
    snapshot:{alt:disk.alt,epoch:disk.epoch,LF:disk.LF,Ox:disk.Ox,deltaToServer:source.LF-disk.LF},
    confirmed:{LF:source.LF,Ox:source.Ox,deltaToCut:mark.LF-source.LF},
    restored:{ut:restored.ut,h:+restored.h,v:+restored.v,LF:+restored.LF,deltaLF:restored.LF-source.LF},
    landing:{speed:+air.vel,seconds:finalB.ut-ground.ut,LF:+finalB.LF,periapsis:+finalA.pe}}
}

if (process.argv[1] && import.meta.url===pathToFileURL(process.argv[1]).href) {
  const raw = process.argv.slice(2), describe = raw.includes('--describe'), strict = raw.includes('--strict-start')
  const requireHold = raw.includes('--hold-phase')
  const args = raw.filter(x=>x!=='--describe' && x!=='--strict-start' && x!=='--hold-phase')
  if (args.length!==7) throw Error('Usage: node check-braking-return.mjs [--describe] [--strict-start] [--hold-phase] round A B B2 playerA playerB playerB2')
  const [round,...paths] = args, dir = join(round,'LMPServer','Universe','Vessels')
  const missing = [], read = path => {
    try { return readFileSync(path,'utf8') }
    catch (e) { if (!describe || e.code!=='ENOENT') throw e; missing.push('missing '+path); return '' }
  }
  const [traceA,oldB,newB,playerA,playerOldB,playerNewB] = paths.map(read)
  const result = inspectBrakingReturn({traceA,oldB,newB,playerA,playerOldB,playerNewB,
    host:read(join(round,'host-out.log')),link:read(join(round,'link.jsonl')),paused:read(join(round,'booster-paused.txt')),
    saved:Object.fromEntries(readdirSync(dir).filter(f=>f.endsWith('.txt')).map(f=>[f,read(join(dir,f))]))},
    {strictStart:strict,holdPhase:requireHold})
  if (missing.length) { result.failures.push(...missing); result.ok=result.missionOK=false }
  console.log(JSON.stringify(describe || strict || requireHold || result.ok ? result : result.failures,null,2))
  if (!result.ok) process.exitCode=1
}
