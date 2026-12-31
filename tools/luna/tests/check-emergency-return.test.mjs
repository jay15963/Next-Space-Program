import test from 'node:test'
import assert from 'node:assert/strict'
import {checkReturn, compareAltitude} from '../check-emergency-return.mjs'

test('align heights by UT and reject interpolation across missing pilot data', () => {
  const view = [1.1,1.3,1.5].map(value => ({value,peer:'other/FLYING/90/-1/True'}))
  const pilot = [1,1.2,1.4,2.1].map(value => ({value,next:'other',h:value*100}))
  const x = compareAltitude(view,pilot,0)
  assert.equal(x.pairs,2)
  assert(Math.abs(x.median-30)<1e-5 && Math.abs(x.max-40)<1e-5 && Math.abs(x.flat-.4)<1e-5)
  assert.equal(compareAltitude(view,[],0),null)
})

const id = 'abcde012'.repeat(4), pilot = 'PILOT abcde012 ut=20 n=12 own=NSP_KSPB upd=NSP_KSPB'
const fuel = 'LF=140 Ox=160'
const hold = 'HOLD 22 scale=0 incident=8 id='+id
const orbit = 'CHECK 22 id='+id+' alt=27006 root=27006 orbit=27000 CoM=27000 vel=355'
const flight = 'M 20 abcde012 FLYING st=1 n=12 NSP_KSPB/NSP_KSPB spec=False thrust=0 '+fuel+' lfParts=10=60,20=80'
const samples = (start, count, row) => Array.from({length:count}, (_,i) => (start+i)+' '+row)
const lock = action => 'NSP_KSPB '+action+' lock Control - '+id+' - NSP_KSPB'
function fixture() {
  const host = [lock('acquired'), 'emergency 8 vessel=True ut=22', 'r=8 n=2 ut=22 rate=0 stop=NaN',
    'NSP_KSPB sent Connection end message, reason: Connection timed out',
    'r=9 n=1 ut=22 rate=0 stop=NaN', lock('released'), 'r=10 n=2 ut=22 rate=0 stop=NaN',
    lock('acquired'), 'resumed incident=8 ut=22', 'r=11 n=2 ut=22 rate=1 stop=NaN']
  const link = [{event:'ready',disconnect:true},{event:'outage-start',start:12},
    {event:'outage-end',start:12,end:52,droppedUp:2,droppedDown:4},{event:'guest-rebound',at:60}]
  const a = ['8 UPPER 16 h=25000','14 '+hold+' back=False',
    ...samples(14,50,'UT=22 FLIGHT id=12345678 force=59 fuel=176 power=1013 scale=0 paused=True'),
    '63 '+orbit,'63 '+hold+' back=True']
  const old = ['11 '+pilot,'11.1 '+flight,'12 CUT MARK 21 id='+id+' n=12 '+fuel,
    ...samples(13,6,'UT=21.5 FLIGHT id=abcde012 fuel=140 scale=0')]
  const back = ['61 '+hold+' back=True n=12 own=NSP_KSPB/NSP_KSPB '+fuel,
    '62 ARMED 22 id='+id+' n=12 own=NSP_KSPB upd=NSP_KSPB','63 '+orbit,'63.5 cmd resume','64 '+pilot,'64.2 '+flight]
  const player = ['Switching To Vessel NSP Tandem Lab --', id, 'Switching To Vessel NSP Tandem Lab Probe']
  return [host, link.map(e => JSON.stringify(e)), a, old, back, player].map(lines => lines.join('\n'))
}

test('two independent guest sessions with one frozen booster', () => {
  const result = checkReturn(...fixture())
  assert.equal(result.isolatedSeconds,5)
  assert.equal(result.cutSeconds,40)
})
test('ignore pre-pause overshoot even when UT overlaps the return', () => {
  const args = fixture()
  const view = ' M 22.2 12345678 FLYING peer=abcde012/FLYING/100/0/True'
  args[2] = args[2].replace('14 HOLD','13.5'+view+'\n14 HOLD') + '\n64.3'+view
  args[4] = args[4].replace('M 20','M 22.1')+' h=100\n64.4 M 22.3 abcde012 FLYING h=100'
  const result = checkReturn(...args)
  assert.equal(result.seenByHost.pairs,1)
  assert.equal(result.seenByHost.max,0)
})

test('a transport stall requires uninterrupted Unity frames and unchanged geometry', () => {
  const args = fixture()
  const line = t => t+' UT=21.5 FLIGHT id=abcde012 fuel=140 scale=0'
  const log = [line(13),'13.99 NEAR 21.5 12345678 abcde012 33 r=32 roots=28',line(14),
    line(16),'16.01 NEAR 21.5 12345678 abcde012 34 r=32 roots=28',line(17),line(18)].join('\n')
  args[3] = args[3].split('13 UT=')[0]+log
  assert.equal(checkReturn(...args).stalls.length,1)
  const original = args[3]
  for (const [from,to] of [['34 r=32','35 r=32'],['34 r=32','34 r=33'],
    ['16.01 NEAR 21.5','16.01 NEAR 21.6'],['13.99 NEAR','13.99 missing']]) {
    args[3] = original.replace(from,to)
    assert.throws(() => checkReturn(...args),{name:'AssertionError'})
  }
})
test('reject false positives even if the host continued successfully', () => {
  for (const [index,from,to] of [
    [0,'released','lost'], [0,'Connection timed out','quit'], [0,'n=1 ut=22','n=1 ut=26'],
    [1,'"end":52','"end":26'], [2,'fuel=176','fuel=175'], [2,'force=59','force=0'],
    [3,'13 UT=21.5','13 UT=22.0'], [3,/scale=0/g,'scale=1'], [3,'CUT MARK','missing'],
    [2,'power=1013','power=1014'], [3,'fuel=140','fuel=145'],
    [3,'15 UT=21.5 FLIGHT id=abcde012 fuel=140 scale=0','15 UT=21.5 FLIGHT id=abcde012 fuel=140 scale=1'],
    [3,/\n17 UT=[\s\S]+$/,''],
    [4,'orbit=27000 CoM=27000','orbit=-88664 CoM=-88664'], [4,'vel=355','vel=1638'],
    [4,'back=True','back=False'], [4,'62 ARMED','65 ARMED'], [4,'LF=140','LF=130'],
    [4,'10=60,20=80','10=70,20=70'], [5,'Probe','Probe\nfuelTank.long Exploded!!'],
    [5,'Switching To Vessel NSP Tandem Lab --','']
  ]) {
    const args = fixture()
    args[index] = args[index].replace(from,to)
    assert.throws(() => checkReturn(...args), {name:'AssertionError'}, String(from))
  }
})

// Real traces print UT= at lower precision than the per-frame NEAR stream.
// Simulate one missed periodic sample but retain every rendered frame.
function pausedHost() {
  const args = fixture()
  const upper = '12345678'.repeat(4)
  const ships = ' ships='+upper+','+id
  const lines = args[2].split('\n').filter(r => !r.startsWith('16 UT='))
    .map(r => r.includes(' HOLD ') ? r+ships : r)
  for (let i=0; i<=495; i++) {
    const t = i === 495 ? 63.49 : 14+i/10
    lines.push(t+' NEAR 22.000000 12345678 abcde012 '+(100+i)+' r=32 roots=28 geom=31 up=-8')
  }
  args[2] = lines.sort((a,b) => parseFloat(a)-parseFloat(b)).join('\n')
  return args
}

test('distinguish periodic-only evidence from a full NEAR proof for a stalled host', () => {
  const ordinary = checkReturn(...fixture())
  assert.deepEqual(ordinary.hostCoverage,{kind:'ut-only',stalls:[]})
  const result = checkReturn(...pausedHost())
  const proof = result.hostCoverage
  assert.equal(proof.kind,'ut+near')
  assert.equal(proof.frames,496)
  assert.equal(proof.firstFrame,100)
  assert.equal(proof.lastFrame,595)
  assert.deepEqual(proof.stalls,[{seconds:2,firstFrame:110,lastFrame:130}])
  assert.equal(result.hostReads,49)
  assert.deepEqual(result.stalls,[])
})

test('host NEAR proof cannot hide holes, moved bodies or a clock or identity change', () => {
  const original = pausedHost()
  const upper = '12345678'.repeat(4)
  for (const [from,to] of [
    [/\n[^\n]* NEAR .+/g,''], // no alternate stream
    [/\n16 NEAR .+/,''], [/\n25 NEAR .+/,''], // hole in and outside the long interval
    [/\n14 NEAR .+/,''], [/\n63\.49 NEAR .+/,''], // coverage of both boundaries
    [/\n15 NEAR .+/,''], [/\n17 NEAR .+/,''], // local gap anchors
    [' 120 r=32',' 121 r=32'], [' 120 r=32',' 119 r=32'], [' 120 r=32',' 120.1 r=32'],
    [' 120 r=32',' 120 r=33'], [' 120 r=32 roots=28',' 120 r=32 roots=29'],
    ['geom=31','geom=30'], ['up=-8','up=8'], [/roots=28/g,'roots=Infinity'], [/r=32/g,'r=0'],
    ['16 NEAR 22.000000','16 NEAR 22.000001'], [/NEAR 22.000000/g,'NEAR 22.000001'],
    ['NEAR 22.000000 12345678','NEAR 22.000000 12345677'],
    ['abcde012 120','abcdef12 120'], [/12345678 abcde012/g,'abcde012 12345678'],
    [/12345678 abcde012/g,'12345678 87654321'], [/12345678 abcde012/g,'88888888 abcde012'],
    ['ships='+upper,'ships='+id], ['ships='+upper,'ships='+'12345678'.repeat(3)+'87654321'],
    [/ships=\S+/g,''], [/\bid=12345678\b/g,'id=abcde012'],
    ['fuel=176','fuel=175'], ['force=59','force=57'], ['power=1013','power=1012'],
    ['paused=True','paused=False'], ['scale=0 paused','scale=1 paused'], ['UT=22','UT=23']
  ]) {
    const args = original.slice()
    args[2] = original[2].replace(from,to)
    assert.notEqual(args[2],original[2],String(from))
    assert.throws(() => checkReturn(...args),{name:'AssertionError'},String(from)+' -> '+to)
  }
})
