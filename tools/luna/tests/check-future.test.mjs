import test from 'node:test';
import assert from 'node:assert/strict';
import { checkFuture } from '../check-future.mjs';

const top='aaaaaaaa-1111-2222-3333-444444444444', base='bbbbbbbb-1111-2222-3333-444444444444';
const id=base.replaceAll('-',''), full=top.replaceAll('-','');
const single='8 LAYOUT UT=8 aaaaaaaa/True/False[1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16,17]';
const pair='120 LAYOUT UT=120 aaaaaaaa/True/False[1,2,3,4,5] ; bbbbbbbb/True/False[6,7,8,9,10,11,12,13,14,15,16,17]';
const rows=n=>Array.from({length:n},(_,i)=>{
  const t=(120+i/10).toFixed(1);
  return t+' NEAR '+t+' aaaaaaaa bbbbbbbb '+i+' up=7.94 geom=7.94 roots=3.27';
});
const sorted=lines=>lines.sort((a,b)=>parseFloat(a)-parseFloat(b)).join('\n');
const hold=' HOLD 122.5 scale=0 incident=7 id='+id+' back=False ships='+full+','+id+' active=False loaded=True n=12';
const frozen='122.5 NEAR 122.5 aaaaaaaa bbbbbbbb 25 up=7.94 geom=7.94 roots=3.27';
const A=sorted(['1 cmd launch',single,'10 cmd go','10.1 PILOT aaaaaaaa ut=10.1 n=17 own=A upd=A',
  pair,'120 UPPER 120 h=25000',...rows(25),'121.4 RX 121.4 bbbbbbbb d=0.15 lead=52.5 vel=350 target=121.25 span=0',
  '122.2 M 122.2 aaaaaaaa FLYING st=1 n=5 A/A spec=False','122.5'+hold,frozen,'123'+hold]);
const B=sorted(['2 cmd join',single,'9 cmd claim','119.8 M 119.8 aaaaaaaa FLYING st=2 n=17 A/A spec=True',
  '119.999 RX 120 bbbbbbbb d=-0.6 lead=222 vel=370 target=120.6 span=0',pair,...rows(20),
  '121 TAKE bbbbbbbb ut=121','121.2 PILOT bbbbbbbb ut=121.2 n=12 own=B upd=B',
  '121.8 M 121.8 bbbbbbbb FLYING st=2 n=12 B/B spec=False','122 CUT MARK 122 id='+id+' n=12']);
const PA='Detected decouple! Part: Part Vessel: '+top+'\nDecouple complete! Part: Part Vessel: '+base+'\nNSP pause #7 UT=122.5';
const PB='Loaded '+top+' and '+base+'\nNSP link hold: waiting for server clock';
const run=(a=A,b=B,pa=PA,pb=PB,requireFuture=false)=>checkFuture(a,b,pa,pb,{requireFuture});
function fails(result,...keys) {
  assert.equal(result.ok,false);
  for(const k of keys) assert.ok(result.errors.includes(k),k+' absent from '+result.errors.join(', '));
}

test('counts a compensated future packet before the first LAYOUT of the booster',()=>{
  const report=run(A,B,PA,PB,true);
  assert.deepEqual(report.errors,[]);
  assert.equal(report.B.rx.initialFuture,1);
  assert.equal(report.B.rx.first.d,-.6);
  assert.equal(report.B.rx.first.lead,222);
});
test('ordinary past RX is a control and cannot demonstrate future correction',()=>{
  const past=B.replace('d=-0.6','d=0.6').replace('target=120.6','target=119.4');
  assert.equal(run(A,past).ok,true);
  fails(run(A,past,PA,PB,true),'futureNotExercised');
});
test('zero lead on a future target is reported separately',()=>{
  fails(run(A,B.replace('lead=222','lead=0')),'B.noLead');
});
test('a token lead or a later future target cannot prove high-latency coverage',()=>{
  fails(run(A,B.replace('lead=222','lead=1')),'B.leadMagnitude');
  assert.equal(run(A,B,PA,PB,.5).ok,true);
  fails(run(A,B,PA,PB,.7),'futureNotExercised');
  const late=B.replace('d=-0.6 lead=222','d=-0.01 lead=3.7').replace('target=120.6','target=120.01')
    .replace('121 TAKE','121 RX 121.1 bbbbbbbb d=-0.6 lead=222 vel=370 target=121.7 span=0\n121 TAKE');
  fails(run(A,late,PA,PB,true),'futureNotExercised');
});
test('a delayed center cannot mask the first root spike',()=>{
  const r=run(A,B.replace('roots=3.27','roots=222.2249'));
  fails(r,'B.initialRoots','B.jump.roots');
  assert.equal(r.B.near.first.up,7.94);
  assert.equal(r.B.near.inverted,0);
});
test('unsigned geometry cannot hide a single inverted frame on either side',()=>{
  const change=s=>s.replace(' 9 up=7.94',' 9 up=-7.94');
  fails(run(change(A),change(B)),'A.inversion','B.inversion');
});
test('jumping geom, mismatched pair, out of order and incomplete traces fail',()=>{
  fails(run(A,B.replace(' 4 up=7.94 geom=7.94',' 4 up=7.94 geom=27.94')),'B.jump.geom');
  fails(run(A,B.replace('aaaaaaaa bbbbbbbb 2','aaaaaaaa aaaaaaaa 2')),'B.nearIds');
  fails(run(A,B.replace('bbbbbbbb 2 up','bbbbbbbb 1 up')),'B.order');
  fails(run(A,B.replace(/^120\.0 NEAR.*\n/m,'')),'B.coverage');
});
test('control and all part identities must survive the handoff',()=>{
  fails(run(A,B.replace('own=B upd=B','own=B upd=A')),'pilots');
  fails(run(A,B.replace('B/B spec=False','B/B spec=True')),'boosterControl');
  fails(run(A,B.replace('9 cmd claim','9 cmd join')),'commands');
  fails(run(A,B.replaceAll('16,17','16,18')),'matchingParts');
  fails(run(A.replace('5 A/A spec=False','5 B/B spec=False')),'upperControl');
});
test('missing upper, drifting pause, missing command and wrong player logs fail',()=>{
  fails(run(A.replace('ships='+full+',','ships=')),'hold');
  fails(run(A.replace('123 HOLD 122.5','123 HOLD 122.6')),'hold');
  fails(run(A,B.replace('CUT MARK','OTHER')),'missingControlOrHold');
  fails(run(A,B,PA,PB.replace(base,top)),'vesselIds');
  fails(run(A,B,PA,PB.replace('hold','missing')),'pauseLog');
});
test('damaged client or host reported even if HOLD looks normal',()=>{
  fails(run(A,B,PA+'\nengine Exploded!!',PB+'\nRemoving vessel 1 from the server: Destroyed'),'A.damage','B.damage');
});
const rewind=A.replaceAll('HOLD 122.5','HOLD 122.2').replace('NEAR 122.5','NEAR 122.2');
const paused=a=>run(a,B,PA.replace('UT=122.5','UT=122.2'));
test('first frozen NEAR can share rounded QPC with HOLD and follow its clock rewind',()=>{
  const report=paused(rewind);
  assert.deepEqual(report.errors,[]);
  assert.equal(report.A.near.count,25);
  assert.equal(report.A.near.last.frame,24);
  assert.equal(report.A.near.clockTransition.deltaUT,-.2);
  assert.equal(report.A.near.clockTransition.secondsAfterHold,0);
  assert.equal(report.B.near.clockTransition,null);
  assert.equal(paused(rewind.replace('122.5 NEAR','122.5001 NEAR')).ok,true);
});
test('every flight UT regression fails, including a frame at the HOLD timestamp before the marker',()=>{
  fails(paused(rewind.replace('122.4 NEAR 122.4','122.5 NEAR 122.2')),'A.order');
  fails(paused(rewind.replace('121.5 NEAR 121.5','121.5 NEAR 121.399999')),'A.order');
  fails(run(A,B.replace('121.5 NEAR 121.5','121.5 NEAR 121.399999')),'B.order');
});
test('first paused frame must exist, match HOLD time and keep its geometry',()=>{
  fails(run(A.replace(frozen,'')),'A.holdFrame');
  fails(run(A.replace('122.5 NEAR 122.5','122.5 NEAR 122.3')),'A.holdFrame');
  fails(run(A.replace(frozen,frozen.replace(' 25 ',' 26 '))),'A.holdFrame');
  for(const field of ['up','geom','roots']) {
    const bad=frozen.replace(field+'=',field+'=2');
    fails(run(A.replace(frozen,bad)),'A.holdJump.'+field);
  }
  fails(run(A.replace(frozen,frozen.replace('up=7.94','up=-1'))),'A.holdInversion');
});
