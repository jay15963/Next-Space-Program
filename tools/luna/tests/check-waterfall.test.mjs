import test from 'node:test'
import assert from 'node:assert/strict'
import {checkWaterfall} from '../check-waterfall.mjs'

function fixture(cut = 43.5) {
  const a = ['0 cmd go','25 MECO 25','39 UPPER 39','43 CLIMB 43','70 CLIMB CUT 70','72 INSERT 72']
  const b = ['42.9 PILOT booster ut=43 n=12 own=NSP_KSPB', '100 BRAKE 100', '110 CONTACT 110']
  const events = ['outage-start','outage-end'].map(event =>
    JSON.stringify({event,start:cut,end:cut+1.2,droppedUp:15,droppedDown:17}))
  function row(t, module, mine, on, remote) {
    const owner = mine ? 'NSP_KSPB' : 'NSP_KSP113'
    const power = !remote && on ? 10 : 0
    const forced = remote && on ? 'True' : 'False'
    const n = on ? 1 : 0
    return `${t} WATER ${t} vessel part=${module} module=${module} owner=${owner} power=${power} value=${n} forced=${forced} enabled=1 bright=${n} peak=${n}`
  }
  for (let i=0; i<550; i++) {
    const t = i/5
    const mine = t >= 43
    const lost = t > cut+.5 && t < cut+1.4
    const burn = (t >= 43 && t < 70) || t >= 72
    a.push(row(t,'swivelFX',false,t<25,false),row(t,'terrierFX',false,burn,false))
    b.push(row(t,'swivelFX',mine,t<25 || t>100,!mine),row(t,'terrierFX',false,burn && !lost,true))
  }
  return [a.join('\n'), b.join('\n'), events.join('\n')]
}

test('outage at handoff and outage just after staging', () => {
  assert(checkWaterfall(...fixture()).relitBy < 1)
  assert(checkWaterfall(...fixture(39.1)).cutAfterPilot < 0)
})

test('reject duplicate thrust, lost plumes, stuck display and a one-way cut', () => {
  const [a,b,link] = fixture()
  assert.throws(() => checkWaterfall(a, b.replaceAll('swivelFX owner=NSP_KSP113 power=0 value=1', 'swivelFX owner=NSP_KSP113 power=5 value=1'), link), /duplicate thrust/)
  assert.throws(() => checkWaterfall(a, b.replaceAll('bright=1','bright=0'), link), /recovery/)
  assert.throws(() => checkWaterfall(a, b.replaceAll('forced=False','forced=True'), link), /handoff/)
  assert.throws(() => checkWaterfall(a, b, link.replaceAll('"droppedDown":17','"droppedDown":0')), /bidirectional/)
})
