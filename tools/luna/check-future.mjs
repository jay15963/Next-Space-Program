import { readFileSync } from 'node:fs';
import { pathToFileURL } from 'node:url';

const signals = ['up','geom','roots'];
const round = value => Number(value.toFixed(5));
const fields = s => Object.fromEntries([...s.matchAll(/(?:^| )(\w+)=([^ ]+)/g)].map(m => [m[1],m[2]]));
const parse = raw => raw.split(/\r?\n/).flatMap((line,index) => {
  const m = /^(\d+(?:\.\d+)?) (cmd|PILOT|UPPER|TAKE|CUT MARK|HOLD|M|LAYOUT|NEAR|RX) (.+)$/.exec(line);
  if (!m) return [];
  const [,clock,tag,s] = m, words = s.split(' '), f = fields(s);
  return [{index, q:+clock, tag, s, words, f, ut:+(f.ut ?? f.UT ?? words[0])}];
});
const event = (rows,tag) => rows.find(r => r.tag === tag);
const partKey = parts => parts.slice().sort().join(',');
const layout = row => [...row.s.matchAll(/\b([0-9a-f]{8})\/(?:True|False)\/(?:True|False)\[([\d,]*)\]/g)]
  .map(m => ({id:m[1],parts:m[2] ? m[2].split(',') : []}));
const short = id => id?.slice(0,8);
const guid = id => id?.replaceAll('-', '').toLowerCase();
const named = (rows,tag) => rows.filter(r => r.tag === tag);
const within = (lo,hi) => r => lo <= r.q && r.q <= hi;

function positions(rows, label, start, end, upper, lower, check) {
  // QPC is rounded to 0.1 ms. A frozen NEAR can share its timestamp with HOLD.
  const all = named(rows,'NEAR');
  const near = all.filter(r => r.index < end.index);
  const point = ({q,ut,words,f}) => ({q,ut,frame:+words[3],up:+f.up,geom:+f.geom,roots:+f.roots});
  const valid = p => Object.values(p).every(Number.isFinite) && p.geom >= 0 && p.roots >= 0;
  const samePair = r => r.words[1]===upper && r.words[2]===lower;
  const pts = near.map(point);
  const first = pts[0], last = pts.at(-1);
  if (!first) throw Error(label + '.missingNear');
  const order = pts.every((p,i) => valid(p) && p.q<=end.q &&
    (!i || (p.q > pts[i-1].q && p.frame > pts[i-1].frame && p.ut >= pts[i-1].ut && p.ut-pts[i-1].ut <= .101)));
  check(order,label+'.order');
  check(near.every(samePair),label+'.nearIds');
  check(Math.abs(first.ut-start.ut)<.055 && Math.abs(first.q-start.q)<.12 &&
    last.ut-first.ut >= 1 && end.q-last.q < .35,label+'.coverage');
  // Probe readings can still report the old center for one frame. Check both roots immediately.
  check(Math.abs(first.roots-3.272) <= 1,label+'.initialRoots');
  check(Math.abs(first.up-7.942) <= 1 && Math.abs(first.geom-7.942) <= 1,label+'.initialCenter');
  const early = pts.filter(p => p.ut-first.ut <= 1);
  const earlyRange = {}, maxStep = {};
  for (const s of signals) {
    const values = early.map(p => p[s]);
    earlyRange[s] = [Math.min(...values),Math.max(...values)];
    let jump = 0;
    for (let i=1;i<pts.length;i++) jump = Math.max(jump,Math.abs(pts[i][s]-pts[i-1][s]));
    maxStep[s] = round(jump);
    check(earlyRange[s][1]-earlyRange[s][0] <= 2,label+'.initialRange.'+s);
    check(jump <= 15,label+'.jump.'+s);
  }
  const inverted = pts.filter(p => p.up <= 0);
  check(!inverted.length,label+'.inversion');
  let clockTransition=null;
  if (end.tag==='HOLD') {
    const row=all[near.length];
    check(row && samePair(row) && row.q>=end.q && row.q-end.q<=.1 && +end.f.scale===0 &&
      row.ut===end.ut && +row.words[3]===last.frame+1 && valid(point(row)),label+'.holdFrame');
    if (row) {
      const next=point(row), delta={};
      for (const s of signals) {
        delta[s]=round(next[s]-last[s]);
        check(Math.abs(delta[s])<=15,label+'.holdJump.'+s);
      }
      check(next.up>0,label+'.holdInversion');
      clockTransition={fromUT:last.ut,toUT:next.ut,deltaUT:+(next.ut-last.ut).toFixed(6),
        secondsAfterHold:round(next.q-end.q),frame:next.frame,delta};
    }
  }
  return {count:pts.length,first,last,earlyRange,maxStep,clockTransition,inverted:inverted.length,
    firstInversion:inverted[0] ?? null,minUp:pts.reduce((v,p) => Math.min(v,p.up),Infinity)};
}

function projection(rows,label,lower,split,end,check) {
  // First RX may precede LAYOUT and NEAR. Keep it even if it is the only future sample.
  const list = named(rows,'RX').filter(r => r.words[1]===lower && r.index < end.index)
    .map(({q,ut,f}) => ({q,ut,d:+f.d,lead:+f.lead,speed:+f.vel,target:+f.target,span:+f.span}));
  check(list.length > 0 && list.every((p,i) => Object.values(p).every(Number.isFinite) &&
    p.lead>=0 && p.speed>=0 && p.span>=0 && (!i || p.q>list[i-1].q) &&
    Math.abs(p.ut-p.d-p.target)<=p.span+.002),label+'.rx');
  const future = list.filter(p => p.d < 0);
  const early = future.filter(p => p.ut >= split.ut-.055 && p.ut <= split.ut+1);
  const material = future.filter(p => p.d < -.02 && -p.d*p.speed > 5);
  const missing = material.filter(p => p.lead < .001);
  const tooFar = material.filter(p => p.lead >= .001 && Math.abs(p.lead/(-p.d*p.speed)-1) > .5);
  const firstSecond = early.filter(p => p.d < -.02 && -p.d*p.speed > 5);
  check(!missing.length,label+'.noLead');
  check(!tooFar.length,label+'.leadMagnitude');
  return {count:list.length,first:list[0]??null,future:future.length,initialFuture:early.length,
    initialAdvance:firstSecond.reduce((v,p)=>Math.max(v,-p.d),0),outOfRange:tooFar.length,
    minD:list.reduce((v,p)=>Math.min(v,p.d),Infinity),missing:missing.length,firstMissing:missing[0]??null};
}

export function checkFuture(a,b,pa,pb,{requireFuture=false}={}) {
  const errors = [], check = (ok,name) => { if (!ok) errors.push(name); };
  const report = {errors};
  try {
    const A=parse(a), B=parse(b);
    const launch=event(A,'cmd'), go=named(A,'cmd')[1], join=event(B,'cmd'), claim=named(B,'cmd')[1];
    const host=event(A,'PILOT'), guest=event(B,'PILOT'), split=event(A,'UPPER'), take=event(B,'TAKE');
    const cut=event(B,'CUT MARK'), hold=event(A,'HOLD');
    if ([launch,go,join,claim,host,guest,split,take,cut,hold].some(r=>!r)) throw Error('missingControlOrHold');
    const upperFull=guid(pa.match(/Detected decouple!.*?Vessel:\s*([a-f0-9-]{36})/i)?.[1]);
    const lowerFull=guid(pa.match(/Decouple complete!.*?Vessel:\s*([a-f0-9-]{36})/i)?.[1]);
    const upper=host.words[0], lower=take.words[0], owner=host.f.own, pilot=guest.f.own;
    check(/^[a-f0-9]{8}$/.test(upper) && /^[a-f0-9]{8}$/.test(lower) && upper!==lower &&
      upper===short(upperFull) && lower===short(lowerFull) && lowerFull===cut.f.id &&
      pb.replaceAll('-','').includes(upperFull) && pb.replaceAll('-','').includes(lowerFull),'vesselIds');
    check([launch.s,join.s,claim.s,go.s].join('/')==='launch/join/claim/go' &&
      [launch,join,claim,go,host,split,take,guest,cut,hold].every((r,i,rs)=>!i || r.q>rs[i-1].q) &&
      host.ut<split.ut && take.ut<=guest.ut && guest.ut<cut.ut && cut.ut<hold.ut,'commands');
    check(host.f.n==='17' && guest.f.n==='12' && guest.words[0]===lower &&
      owner && pilot && owner!==pilot && owner===host.f.upd && pilot===guest.f.upd && cut.f.n==='12','pilots');
    const control = (row,id,n,who,spec) => row && row.words[1]===id && row.words[2]==='FLYING' &&
      +row.f.n===n && row.words[5]===who+'/'+who && row.f.spec===spec;
    const before=named(B,'M').filter(r=>r.q<take.q && r.f.n==='17').at(-1);
    const flying=named(A,'M').filter(within(split.q,hold.q));
    const after=named(B,'M').filter(within(guest.q,cut.q));
    check(before && control(before,upper,17,owner,'True') && before.q>claim.q,'spectator');
    check(flying.length && flying.every(r=>control(r,upper,5,owner,'False')) && hold.q-flying.at(-1).q<.65,'upperControl');
    check(after.length && after.every(r=>control(r,lower,12,pilot,'False')) && cut.q-after.at(-1).q<.65,'boosterControl');

    const parts = {}, starts = {};
    for (const [label,rows,end] of [['A',A,hold],['B',B,cut]]) {
      const layouts=named(rows,'LAYOUT').filter(r=>r.q<end.q);
      const at=layouts.findIndex(r=>layout(r).some(v=>v.id===lower));
      if(at<1) throw Error(label+'.missingLayout');
      starts[label]=layouts[at];
      const initial=layout(layouts[at-1]), pair=layout(layouts[at]);
      const top=pair.find(v=>v.id===upper)?.parts ?? [], base=pair.find(v=>v.id===lower)?.parts ?? [];
      const both=top.concat(base);
      check(initial.length===1 && initial[0].id===upper && initial[0].parts.length===17 &&
        partKey(initial[0].parts)===partKey(both) && top.length===5 && base.length===12 &&
        new Set(both).size===17 && both.every(n=>Number(n)>0),label+'.parts');
      parts[label]=[partKey(top),partKey(base)].join('/');
      check(layouts.slice(at).every(r=>layout(r).length===2 && layout(r).every(v=>
        (v.id===upper && partKey(v.parts)===partKey(top)) || (v.id===lower && partKey(v.parts)===partKey(base)))),label+'.retained');
      report[label]={near:positions(rows,label,starts[label],end,upper,lower,check),
        rx:projection(rows,label,lower,starts[label],end,check)};
    }
    check(parts.A===parts.B,'matchingParts');
    check(Math.abs(starts.A.ut-split.ut)<.055 && starts.B.q<take.q && starts.B.ut<take.ut,'splitOrder');
    if(requireFuture) check(report.B.rx.initialAdvance >= (requireFuture === true ? .02 : requireFuture),'futureNotExercised');
    const hs=named(A,'HOLD').filter(r=>r.f.incident===hold.f.incident);
    const ships=[upperFull,lowerFull].sort().join(',');
    check(+hold.f.incident>0 && hold.f.back==='False' && hs.length>=2 && hs.at(-1).q-hold.q>=.4 &&
      hs.every(r=>r.ut===hold.ut && +r.f.scale===0 && r.f.n==='12' && r.f.id===lowerFull &&
        r.f.active==='False' && r.f.loaded==='True' && r.f.ships?.split(',').sort().join(',')===ships),'hold');
    check(pa.includes('NSP pause #'+hold.f.incident+' UT='+hold.words[0]) &&
      pb.includes('NSP link hold: waiting for server clock'),'pauseLog');
    for(const [label,raw] of [['A',pa],['B',pb]]) {
      const explosions=(raw.match(/\bExploded!!/gi)??[]).length;
      const destroyed=(raw.match(/Removing vessel [^\r\n]*from the server:\s*Destroyed/gi)??[]).length;
      report[label].damage={explosions,destroyed};
      check(!explosions && !destroyed,label+'.damage');
    }
    report.control={takeUT:take.ut,pilotUT:guest.ut,cutUT:cut.ut,holdUT:hold.ut,holdSamples:hs.length};
  } catch(e) { errors.push(e.message); }
  return {ok:errors.length===0,...report};
}

if (process.argv[1] && import.meta.url===pathToFileURL(process.argv[1]).href) {
  const args=process.argv.slice(2);
  let requireFuture=false;
  if(args[0]==='--require-future') { args.shift(); requireFuture=true; }
  else if(args[0]?.startsWith('--require-future=')) requireFuture=Number(args.shift().slice('--require-future='.length));
  if(args.length!==4 || (typeof requireFuture==='number' && !(requireFuture>=.02 && requireFuture<=1.5))) {
    console.error('node check-future.mjs [--require-future[=seconds]] A.log B.log A-player.log B-player.log');
    process.exitCode=2;
  } else {
    try {
      const result=checkFuture(...args.map(path=>readFileSync(path,'utf8')),{requireFuture});
      console.log(JSON.stringify(result,null,2));
      if(!result.ok) process.exitCode=1;
    } catch { console.error('Falha ao ler arquivos de entrada.'); process.exitCode=2; }
  }
}
