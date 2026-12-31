// T12. Same guest, two transport losses during one emergency. All QPCs on one PC.
// The single-cut validator is reused unchanged for A, B and the final pilot B3.
import {readFileSync, readdirSync} from 'node:fs'
import {join} from 'node:path'
import {pathToFileURL} from 'node:url'
import {inspectBrakingReturn} from './check-braking-return.mjs'

const near = (x,y,tol=1e-8) => Math.abs(x-y)<=tol
const lines = text => text.split(/\r?\n/).filter(Boolean)
const pairs = line => Object.fromEntries([...line.matchAll(/(?:^| )(\w+)=([^ ]+)/g)].map(m=>[m[1],m[2]]))
const same = (a,b) => [...a].sort().join() === [...b].sort().join()
const log = (text,token) => lines(text).filter(l=>l.includes(token)).map(pairs)
const last = a => a.at(-1) ?? {}
const collapse = a => a.filter((x,i)=>i===0 || x!==a[i-1])
const owner = 'NSP_KSPB/NSP_KSPB'
function parse(text,need,label) {
  const rows = []
  need(!/ ERROR |resume blocked|arm blocked|FLEET MISSING/.test(text),label+' probe error')
  for(const l of lines(text)) {
    const hit = l.match(/^([\d.]+) (cmd \w+|HOLD|CHECK|M|FLEET|TANKS|UT=)(?= |$|\d)(.*)$/)
    if(!hit) continue
    const [,at,kind,raw] = hit
    const [ut,next,state] = raw.trim().split(' ',3)
    need(!rows.length || +at>=last(rows).at,label+' trace order')
    rows.push({...pairs(raw),at:+at,kind,raw,ut:+ut,next,state})
  }
  return (kind,fn=()=>true) => rows.filter(r=>r.kind===kind && fn(r))
}

function network(events,need) {
  const order = ['ready','outage-start1','outage-end1','guest-rebound1','outage-start2',
    'outage-end2','guest-rebound2','guest-rejoin3','guest-rebound3','final']
  const filtered = events.filter(e=>e.event!=='second' && e.event!=='old-guest-rejected')
  need(filtered.map(e=>e.event+(e.cycle??'')).join()===order.join(),'network: missing, extra or misordered events')
  const get = (name,cycle) => events.find(e=>e.event===name && e.cycle===cycle) ?? {}
  const ready=get('ready'), final=get('final'), rejoin=get('guest-rejoin',3)
  const outages = [], rebounds = [1,2,3].map(i=>get('guest-rebound',i).at)
  need(ready.disconnect===true && ready.repeat===true && final.outages?.length===2 &&
    final.stoppedDuringCut===false && final.disconnect?.rebound===true,'network: incomplete repeat run')
  for(const cycle of [1,2]) {
    const begin=get('outage-start',cycle), end=get('outage-end',cycle), totals=final.outages?.[cycle-1]
    need(begin.start===end.start && end.end-end.start>20 && end.droppedUp>0 && end.droppedDown>0 &&
      Number.isFinite(end.start) && Number.isFinite(end.end) &&
      (cycle===1?ready.start:rebounds[0])<end.start && rebounds[cycle-1]>=end.end &&
      ['cycle','start','end','droppedUp','droppedDown'].every(k=>totals?.[k]===end[k]),'network: cut '+cycle)
    outages.push(end)
  }
  need(final.repeat===true && ['cycle','at','droppedUp','droppedDown'].every(k=>rejoin[k]===final.rejoin?.[k]) &&
    rebounds[1]<rejoin.at && rejoin.at<=rebounds[2] && rebounds[2]<final.end &&
    rebounds.every(Number.isFinite),'network: missing B4 rejoin')
  // Only use these original records for the single-cut projection. Audit all records above.
  const link = [ready,get('outage-start',1),outages[0],get('guest-rebound',2),final].map(e=>JSON.stringify(e)).join('\n')
  return {link,outages,rebounds,rejoinAt:rejoin.at,end:final.end}
}

function server(host,{clock,id},need) {
  const rows=lines(host.replace(/[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}/gi,s=>s.replaceAll('-','')))
  const where = re => rows.flatMap((l,i)=>re.test(l)?[i]:[])
  const visits=where(/Client NSP_KSPB \(.+\) handshake successful/)
  const losses=where(/NSP_KSPB sent Connection end message, reason: Connection timed out/)
  const start=where(/ emergency \d+ vessel=/), resume=where(/ resumed incident=/)
  const repeat=where(/repeat disconnect during incident=/)
  const leave=where(/NSP_KSPB sent Connection end message, reason: Disconnected/)
  need(visits.length===4 && new Set(visits.map(i=>rows[i].split('(')[1].split(')')[0])).size===1 &&
    losses.length===2 && visits[0]<start[0] && start[0]<losses[0] && losses[0]<visits[1] &&
    visits[1]<losses[1] && losses[1]<visits[2] && visits[2]<resume[0] &&
    resume[0]<leave[0] && leave[0]<visits[3],'server: guest identity or visit order')
  need(start.length===1 && resume.length===1 && repeat.length===1 &&
    repeat[0]>visits[1] && repeat[0]<visits[2] &&
    rows[repeat[0]].includes('incident='+clock.incident+', preserving checkpoint') &&
    where(/ (?:fuel|landing) freeze transfer=[1-9]/).length===2 &&
    !rows.slice(start[0],resume[0]).some(l=>/ freeze transfer=/.test(l)),'server: replaced checkpoint')
  const frames=(i,j)=>rows.slice(i,j).filter(l=>/ n=\d+ ut=\S+ rate=/.test(l)).map(pairs)
  const members=collapse(frames(start[0],resume[0]).map(f=>+f.n))
  need(members.join()==='2,1,2,1,2','server: paused player counts')
  for(const kind of ['Control','Update']) {
    const lock = action => where(new RegExp('NSP_KSPB '+action+' lock '+kind+' - '+id+' - NSP_KSPB'))
    const got=lock('acquired'), lost=lock('released')
    need(got.length===3 && lost.length===3 && got.every((i,k)=>visits[k]<i &&
      i<[start[0],repeat[0],resume[0]][k] && i<lost[k] && lost[k]<visits[k+1]) &&
      lost[0]>start[0] && lost[1]>repeat[0] && lost[2]>resume[0],'server: '+kind+' lock lifecycle')
  }
  const closing=frames(resume[0],visits[3]+1)
  const voluntary=rows.slice(resume[0],leave[0]).some(l=>l.includes(' voluntary departure session='))
  need(voluntary && collapse(closing.map(f=>+f.n)).join()==='2,1,2' &&
    closing.every((f,i)=>+f.rate===1 && (!i || +f.ut>=+closing[i-1].ut)),'server: voluntary departure or B4 clock')
  return {handshakes:visits.length,timeouts:losses.length,members,voluntary}
}

function guestLog(player,base,label,need) {
  const logText=player.replaceAll('-','')
  const membership=log(player,'NSP clock r=')
  const handshake=player.match(/\[LMP\]: Handshake successful/g)??[]
  const after=label==='B4'
  need(handshake.length===1 && [base.id,base.upper].every(id=>logText.includes('Loading proto vessel '+id+' ')) &&
    membership.length>0 && (after ? +membership[0].rate===1 && +membership[0].UT>base.clock.ut :
      +membership[0].rate===0 && near(membership[0].UT,base.clock.ut,.000051)),label+' login evidence')
}

function visit(label,reader,player,base,begin,end,need) {
  const {id,upper,clock}=base, {incident,seq,ut,sampleUT,LF,Ox,alt}=clock
  guestLog(player,base,label,need)
  const holds=reader('HOLD'), owned=holds.filter(r=>r.at<end && r.own===owner && r.back==='True')
  const first=owned[0]??{}, final=last(owned)
  const stillHere=holds.filter(r=>r.at>=first.at && (label==='B2' || r.at<end) && r.loaded==='True')
  const check=last(reader('CHECK',r=>r.at<end))
  const samples=log(player,'NSP fuel matched=').filter(s=>+s.transfer>0)
  const sample=last(samples.filter(s=>s.acquired==='True'))
  const poses=log(player,'NSP landing pose '), EC=+sample.EC
  const visits=[...player.matchAll(/NSP pause #(\d+) UT=([\d.]+)/g)]
  need(visits.length>0 && visits.every(([,i,t])=>i===incident && +t===ut) &&
    player.includes('NSP takeover confirmed'),label+' pause or takeover')
  need(!/Exploded!!|blast awesomeness|vessel [^\r\n]* crashed/i.test(player),label+': local explosion')
  need(samples.every(s=>s.matched==='True' && s.transfer===incident && s.vessel===id &&
    +s.seq===seq && +s.ut===sampleUT && +s.tanks===6 && near(s.LF,LF) && near(s.EC,EC)) &&
    EC>0 && Number.isFinite(EC), label+' acquired sample (seq, UT, LF, EC)')
  need(poses.some(p=>p.loaded==='True') && poses.every(p=>p.id===id && +p.seq===seq &&
    +p.sample===sampleUT && +p.ut===ut && near(p.alt,alt,.001) && near(p.agl,clock.agl,.001) &&
    near(p.throttle,clock.throttle,.000006)), label+' frozen pose')
  need(holds.length>0 && holds.every(r=>r.id===id && r.ut===ut && r.incident===incident &&
    +r.scale===0 && r.at>begin) && final.at>=end-2 && owned.length>=2 &&
    owned.every(r=>r.loaded==='True') && stillHere.every(r=>+r.n===12 && same((r.ships??'').split(','),[id,upper]) &&
      near(r.LF,LF,5.1e-7) && near(r.Ox,Ox,5.1e-7) && near(r.ec,EC,5.1e-10) && near(r.h,alt,.01)),
    label+' paused owner, ship list, altitude or balances')
  const stopped=reader('UT=',r=>r.at>=first.at && r.at<end)
  need(stopped.length>0 && stopped.every(r=>r.next==='FLIGHT' && r.paused==='True' &&
    +r.scale===0 && near(r.ut,ut,.000051)) && check.id===id && check.ut===ut &&
    near(check.at,final.at,.25) && near(check.orbit,base.views.A.orbit,1),label+' paused flight or orbit')
  return {samples:samples.length,seq:+sample.seq,EC,LF:+sample.LF,Ox:+final.Ox,owned:owned.length,
    first:first.at,last:final.at,orbit:+check.orbit}
}

const keys=['LiquidFuel','Oxidizer','ElectricCharge']
const sum = (obj,key) => Object.entries(obj).reduce((s,[k,x])=>k.endsWith('/'+key)?s + +x:s,0)
function disk(text) {
  const parts=[], tanks={}
  for(const part of text.split(/^\s*PART\s*$/m).slice(1)) {
    const uid=part.match(/^\s*uid = (\d+)/m)?.[1]
    if(!uid) continue
    parts.push(uid)
    for(const [,r,v] of part.matchAll(/^\s*name = (LiquidFuel|Oxidizer|ElectricCharge)\s+amount = (\S+)/gm))
      tanks[uid+'/'+r]=+v
  }
  return {parts,tanks}
}

function fleet(reader,player,base,saved,a,b3,net,need) {
  guestLog(player,base,'B4',need)
  const rows=reader('FLEET'), readings=reader('TANKS')
  const clocks=reader('UT=',r=>r.at>net.rebounds[2] && r.next==='SPACECENTER' && +r.scale>0 && +r.rate===1 && r.paused==='False')
  need(clocks.length>=2 && last(clocks).ut>clocks[0].ut && !reader('HOLD').length &&
    !/NSP pause #|NSP takeover confirmed|NSP landing (?:pose|control)|NSP fuel .*transfer=[1-9]|Exploded!!|vessel [^\r\n]* crashed/i.test(player) &&
    clocks.every((r,i)=>!i || r.ut>=clocks[i-1].ut),'B4: no active KSC or emergency replay')
  need(rows.length===2 && readings.length===2 && rows[0].ut===rows[1].ut &&
    rows[0].ut>base.clock.ut && rows[0].at>net.rebounds[2] && last(rows).at<net.end &&
    same(rows.map(r=>r.id),[base.id,base.upper]),'B4: fleet cardinality, identities or time')
  const report={}
  for(const [label,id,state,n,client] of [['booster',base.id,'LANDED',12,b3],['upper',base.upper,'ORBITING',5,a]]) {
    const row=rows.find(r=>r.id===id)??{}, reading=readings.find(r=>r.id===id)??{}
    const {parts,tanks}=disk(Object.entries(saved).find(([name])=>name.replaceAll('-','')===id+'.txt')?.[1]??'')
    const live=last(client('M')), entries=(reading.raw??'').trim().split(' ').at(-1).split(';').map(s=>s.split('='))
    const seen=Object.fromEntries(entries)
    need(row.sit===state && +row.n===n && parts.length===n && same((row.ids??'').split(','),parts) &&
      (n===12 || (+row.pe>70000 && +row.ap>=+row.pe)) && live.next===id.slice(0,8) && live.state===state,
      'B4 '+label+': part list, situation or orbit')
    need(reading.ut===row.ut && reading.at>=row.at && reading.at-row.at<1 &&
      entries.length===Object.keys(seen).length && same(Object.keys(seen),Object.keys(tanks)) &&
      entries.every(([key,v])=>Number.isFinite(+v) && +v>=0 &&
        ((label==='upper' && key.endsWith('/ElectricCharge')) || near(v,tanks[key],5.1e-10))) &&
      keys.every((key,i)=>near(sum(seen,key),row[['LF','Ox','ec'][i]])) &&
      near(row.LF,live.LF,5.1e-6) && near(row.Ox,live.Ox,5.1e-6),
      'B4 '+label+': tank or fuel mismatch')
    report[label]={parts:parts.length,LF:+row.LF,Ox:+row.Ox,EC:+row.ec,
      deltaECToDisk:row.ec-sum(tanks,'ElectricCharge'),state:row.sit,pe:+row.pe}
  }
  return report
}

// The old process must stay frozen after the timeout, even if neither the
// emergency panel nor an LMP subspace exists anymore. This is a local check;
// a successful later landing on another process cannot make up for failure.
export function inspectDetachedGuest({trace,player,start,end,pausedUT}) {
  const failures=new Set(), need=(ok,label)=>{if(!ok)failures.add(label)}
  const read=parse(trace,need,'guest'), duringPause=pausedUT!==undefined
  const flight=read('UT=',r=>r.at>=start && r.next==='FLIGHT')
  const firstIndex=duringPause?0:flight.findIndex(r=>+r.scale===0)
  const held=firstIndex<0?[]:flight.slice(firstIndex), expected=pausedUT??held[0]?.ut
  const detached=held.filter(r=>+r.sub<0)
  const detachedSeconds=detached.length>1?last(detached).at-detached[0].at:0
  const moving=held.filter(r=>+r.scale!==0 || !near(r.ut,expected,.000051))
  const broke=player.match(/Exploded!!/g)??[]
  const maxGap=held.reduce((m,r,i)=>i?Math.max(m,r.at-held[i-1].at):m,0)
  need(player.includes('Disconnected, reason: Connection timed out') && detachedSeconds>=4 &&
    detached.length>=8 && held[0]?.at-start<=2 && last(held).at<end && maxGap<=2 &&
    held.slice(held.indexOf(detached[0])).every(r=>+r.sub<0),'missing disconnected observation window')
  need(!moving.length && (!duringPause || held.every(r=>r.paused==='True' || +r.sub<0)),
    'no freeze or unauthorized resume')
  need(!broke.length && !/blast awesomeness|vessel [^\r\n]* crashed/i.test(player),'local explosion')
  return {ok:!failures.size,failures:[...failures],detachedSeconds,localFrames:held.length,
    detachedFrames:detached.length,firstLocalAdvance:moving[0]?.at??null,
    firstAdvanceDetached:moving[0]?+moving[0].sub<0:null,explosions:broke.length,
    initialUT:expected,finalUT:last(held).ut,finalParts:+last(read('M')).n||null}
}

export function inspectRepeatReturn(input,{strictStart=false,holdPhase=true,shadow=false}={}) {
  const {host,link,traceA,traceB,traceB2,traceB3,traceB4,playerA,playerB,playerB2,playerB3,playerB4,paused,saved}=input
  const failures=new Set(), need=(ok,label)=>{if(!ok)failures.add(label)}
  // One launch and no other groups in this sandbox. Compare the read-only
  // event stream independently of the disk and returning KSC client below.
  if(shadow){
    const seen=lines(host).filter(l=>l.startsWith('[NSP.Fleet]'))
    need(seen.length===3 && seen[0]==='[NSP.Fleet] memory observer ready' &&
      seen[1]==='[NSP.Fleet] intent kind=Decouple observed=1' &&
      seen[2]==='[NSP.Fleet] observed kind=Decouple group=1 revision=1 parts=17->5+12',
      'observer: missing, disabled or non-unique split')
  }
  const net=network(lines(link).map(l=>JSON.parse(l)),need)
  const base=inspectBrakingReturn({host,link:net.link,traceA,oldB:traceB,newB:traceB3,
    playerA,playerOldB:playerB,playerNewB:playerB3,paused,saved},{strictStart,holdPhase})
  const a=parse(traceA,need,'A'), b2=parse(traceB2,need,'B2'), b3=parse(traceB3,need,'B3'), b4=parse(traceB4,need,'B4')
  const resume=b3('cmd resume')[0]?.at, cut=net.outages[1]
  const control=server(host,base,need), holds=a('HOLD',r=>r.at<resume)
  const flags=collapse(holds.map(r=>r.back))
  need(flags.join()==='False,True,False,True' && holds.every((r,i)=>!i || r.at-holds[i-1].at<2) &&
    holds.some(r=>r.at>net.rebounds[0] && r.at<cut.start && r.back==='True' && r.own===owner) &&
    holds.some(r=>r.at>cut.start && r.at<cut.end && r.back==='False') &&
    holds.some(r=>r.at>net.rebounds[1] && r.back==='True' && r.own===owner),'A: guest presence, ownership or coverage')
  const first=visit('B2',b2,playerB2,base,net.rebounds[0],cut.start,need)
  const second=visit('B3',b3,playerB3,base,net.rebounds[1],resume,need)
  need(near(first.EC,second.EC) && near(first.LF,second.LF) && near(first.Ox,second.Ox),
    'B2 vs B3 acquired different balances')
  const firstCut=inspectDetachedGuest({trace:traceB,player:playerB,...net.outages[0]})
  const afterCut=inspectDetachedGuest({trace:traceB2,player:playerB2,...cut,pausedUT:base.clock.ut})
  for(const f of firstCut.failures) failures.add('B: '+f)
  for(const f of afterCut.failures) failures.add('B2: '+f)
  need(!/ cmd resume| PILOT | CONTACT /.test(traceB2) && !/NSP resume #|NSP landing control /.test(playerB2) &&
    last(b2('HOLD')).at>cut.start && last(b2('HOLD')).at<cut.end,'B2: no freeze or unauthorized resume')
  need(last(b3('M')).at<net.rejoinAt && last(b3('M')).at>resume,'B3: flight after voluntary departure')
  const returned=fleet(b4,playerB4,base,saved,a,b3,net,need)
  const repeatOK=!failures.size
  for(const f of base.failures) failures.add('A/B/B3: '+f.replaceAll('B2','B3'))
  return {ok:!failures.size,repeatOK,failures:[...failures],control,flags,outages:net.outages,first,second,firstCut,afterCut,
    returned,baseWithB3AsB2:base}
}

export function readRound(round,paths) {
  const read=p=>readFileSync(p,'utf8')
  const names=['traceA','traceB','traceB2','traceB3','traceB4','playerA','playerB','playerB2','playerB3','playerB4']
  const dir=join(round,'LMPServer','Universe','Vessels')
  return {...Object.fromEntries(paths.map((p,i)=>[names[i],read(p)])),
    host:read(join(round,'host-out.log')),link:read(join(round,'link.jsonl')),paused:read(join(round,'booster-paused.txt')),
    saved:Object.fromEntries(readdirSync(dir).filter(f=>f.endsWith('.txt')).map(f=>[f,read(join(dir,f))]))}
}
if(process.argv[1] && import.meta.url===pathToFileURL(process.argv[1]).href) {
  const args=process.argv.slice(2)
  const [round,...paths]=args.filter(s=>!['--strict-start','--hold-phase','--describe','--shadow'].includes(s))
  if(paths.length!==10) throw Error('Usage: node check-repeat-return.mjs [--describe] [--strict-start] [--hold-phase] [--shadow] round A B B2 B3 B4 playerA playerB playerB2 playerB3 playerB4')
  const result=inspectRepeatReturn(readRound(round,paths),{strictStart:args.includes('--strict-start'),shadow:args.includes('--shadow')})
  console.log(JSON.stringify(result.ok || args.includes('--describe') ? result : result.failures,null,2))
  if(!result.ok) process.exitCode=1
}
