// T11 Waterfall probe and UDP relay share a monotonic clock on one PC.
import assert from 'node:assert/strict'
import {readFileSync} from 'node:fs'
import {pathToFileURL} from 'node:url'

function event(text, re) {
  const match = text.match(re)
  assert(match, 'Missing ' + re)
  return Number(match[1])
}

function samples(text) {
  return text.split(/\r?\n/).filter(s => s.includes(' WATER ')).map(s => {
    const [time,,ut,ship,...fields] = s.split(' ')
    return {t:Number(time),ut:Number(ut),ship,...Object.fromEntries(fields.map(f => f.split('=')))}
  })
}

export function checkWaterfall(host, guest, link) {
  const cuts = link.trim().split(/\r?\n/).map(s => JSON.parse(s)).filter(x => x.event.startsWith('outage-'))
  assert.equal(cuts.length, 2, 'Expected exactly one outage')
  const [start, end] = cuts
  assert(start?.event === 'outage-start' && end?.event === 'outage-end' &&
    start.start === end.start && Math.abs(end.end - start.start - 1.2) < .001 &&
    end.droppedUp > 0 && end.droppedDown > 0, 'Missing bidirectional outage')
  const go = event(host,/^([\d.]+) cmd go/m)
  const meco = event(host,/^([\d.]+) MECO /m)
  const split = event(host,/^([\d.]+) UPPER /m)
  const pilot = event(guest,/^([\d.]+) PILOT .* n=12 /m)
  const burn = event(host,/^([\d.]+) CLIMB [\d.]/m)
  const stop = event(host,/^([\d.]+) CLIMB CUT /m)
  const insert = event(host,/^([\d.]+) INSERT /m)
  const brake = event(guest,/^([\d.]+) BRAKE /m)
  const contact = event(guest,/^([\d.]+) CONTACT /m)
  assert(start.start >= split && start.start < pilot + 1, 'Unexpected outage time')
  const a = samples(host), b = samples(guest)
  const lit = x => +x.bright > 0 && +x.peak > .001 && +x.enabled > 0 && +x.value > 0
  const dark = x => +x.bright === 0 && x.forced === 'False'
  const visual = x => lit(x) && x.forced === 'True' && +x.power === 0
  const local = x => lit(x) && x.forced === 'False' && +x.power > 0
  const owned = (rows, id, from, to, owner='NSP_KSP113') => rows.filter(x =>
    x.module === id && x.owner === owner && x.t >= from && x.t <= to)
  const failures = []
  function verify(rows, test, n, label) {
    assert(rows.length >= n, 'Sparse samples for ' + label)
    const bad = rows.filter(x => !test(x))
    if (bad.length) failures.push(label + ' ' + bad.length + '/' + rows.length + ' unexpected, first ' + bad[0].t)
    return rows.length
  }
  const report = {cutAfterSplit:start.start-split, cutAfterPilot:start.start-pilot,
    dropped:end.droppedUp+end.droppedDown}
  // Optional probe: the guest dropped six consecutive positive FX samples.
  // Report coverage beyond the old timeout separately: the probe normally
  // samples every ~190 ms, so a short window may have only a screenshot.
  if (guest.includes(' SWIVEL SIGNAL ')) {
    const marks = [...guest.matchAll(/^([\d.]+) SWIVEL SIGNAL seq=(\d+) dropped=(True|False)/gm)]
    assert(marks.length === 8 && marks.every((m,i) =>
      +m[2] === +marks[0][2]+i && (m[3] === 'True') === (i>0 && i<7) &&
      (!i || +m[1] >= +marks[i-1][1])), 'Invalid Swivel signal gap')
    const from = +marks[0][1], to = +marks[7][1]
    assert(go < from && from+.55 < to && to < meco, 'Swivel gap did not cross old timeout')
    report.swivelGap = to - from
    const frames = owned(b,'swivelFX',from,to).filter(x=>x.t<to)
    verify(frames, visual, 2, 'Swivel continuity')
    report.swivelAfter550ms = frames.filter(x=>x.t>from+.55).length
  }
  for (const [id,from,to] of [['swivelFX',go,meco],['terrierFX',burn,stop]]) {
    const src = owned(a,id,from+.8,to-.5)
    const obs = owned(b,id,from+.8,to-.5)
    const online = obs.filter(x => x.t < start.start || x.t > end.end+.9)
    assert(src[0]?.part && obs.every(x => x.part === src[0].part && x.ship === src[0].ship), 'Wrong replica')
    verify(src, local, 100, id+' source')
    verify(obs, x => +x.power === 0, 100, id+' duplicate thrust')
    report[id] = verify(online, visual, 100, id+' replica')
  }
  verify(owned(b,'swivelFX',meco+1,split-.5),dark,10,'coast')
  verify(owned(b,'terrierFX',stop+.8,insert-.1),dark,2,'shutdown')
  verify(owned(b,'terrierFX',insert+.9,insert+4),visual,5,'restart')
  verify(owned(b,'swivelFX',pilot+.5,contact,'NSP_KSPB'),x=>x.forced==='False',50,'handoff')
  verify(owned(b,'swivelFX',brake+.8,brake+5,'NSP_KSPB'),local,5,'powered landing')
  if (start.start > burn && end.end < stop) {
    verify(owned(b,'terrierFX',start.start+.8,end.end),dark,1,'stale signal')
    const first = owned(b,'terrierFX',end.end,stop).find(visual)
    assert(first && first.t - end.end < 1, 'No prompt recovery')
    report.relitBy = first.t - end.end
  }
  if (failures.length) throw new Error(failures.join(', ') + ' ' + JSON.stringify(report))
  return report
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const paths = process.argv.slice(2)
  assert(paths.length === 3, 'Usage: node check-waterfall.mjs A.log B.log link.jsonl')
  console.log(checkWaterfall(...paths.map(p => readFileSync(p,'utf8'))))
}
