import test from 'node:test'
import assert from 'node:assert/strict'
import { checkFlight } from '../check-powered-flight.mjs'

const top = [1,2,3,4,5]
const low = Array.from({length:12}, (_,i) => i+6)
const all = [...top,...low]
const layout = (t,groups) => t+' LAYOUT UT='+t+' '+groups.map(([name,ids]) =>
  name+'/True/False['+ids+']').join(' ; ')
const x='aaaa1111', y='bbbb2222'
const pad = layout(1, [[x,all]])
const split = layout(12, [[x,top],[y,low]])
function at(t,state,parts,lf,ox,extra,watch=false) {
  const isB = parts === low
  const id = isB ? y : x
  const pilot = 'NSP_KSP'+(isB?'B':'113')
  const tanks = parts===all ? '1=180,7='+((lf-180)/2)+',8='+((lf-180)/2)
    : isB ? '7='+(lf/2)+',8='+(lf/2) : '1='+lf
  const common = ' lfParts='+tanks + ' tol=6 fi=True chute= leg='+(isB?'1.0,1.0,1.0,1.0':'')
  return [t,'M',t,id,state,'st=1','n='+parts.length,pilot+'/'+pilot,
    'spec='+(watch?'True':'False'),'crew='+(parts===all?2:1),'LF='+lf,'Ox='+ox,extra,common].join(' ')
}
const start = at(2,'PRELAUNCH',all,900,1100,'h=86 v=0 thrust=0')
const a = [pad,start,at(4,'FLYING',all,810,990,'h=96 v=4 thrust=160'),
  at(11.9,'FLYING',all,315,385,'h=25100 v=370 thrust=0'),
  split,at(12,'FLYING',top,180,220,'h=25200 q=1 v=360 thrust=0'),
  at(60,'FLYING',top,126,154,'h=46000 v=750 thrust=60'),
  at(140,'ORBITING',top,18,22,'pe=80200 ap=87000 thrust=0'),
  at(155,'ORBITING',top,18,22,'pe=80200 ap=87000 thrust=0')].join('\n')
const b = [pad,at(2,'LANDED',all,900,1100,'h=86 v=0 thrust=0',true),split,
  at(16,'FLYING',low,135,165,'v=314 thrust=0'),
  at(117,'FLYING',low,126,154,'v=-270 agl=2500 thrust=80'),
  at(139.8,'FLYING',low,54,66,'v=-1 vel=1 pitch=89 thrust=35'),
  at(140,'LANDED',low,54,66,'v=0 vel=0 pitch=89 thrust=0'),
  ...Array.from({length:17}, (_,i) => at(142 + i*0.5,'LANDED',low,54,66,'v=0 vel=0 pitch=89 thrust=0')),
  at(155,'LANDED',low,54,66,'v=0 vel=0 pitch=89 thrust=0')].join('\n')

const resource = (name,n) => 'name = '+name+'\namount = '+n+'\n'
const ids = group => group.map(id => 'uid = '+id+'\n').join('')
const tank = (lf,ox) => resource('LiquidFuel',lf) + resource('Oxidizer',ox)
const saved = { [x]: 'sit = ORBITING\nSMA = 682000\nECC = 0.001\n'+ids(top)+tank(18,22),
  [y]: 'sit = LANDED\n'+ids(low)+tank(27,33).repeat(2) }

test('duas naves, órbita segura e pouso com motor', () => {
  assert.equal(checkFlight(a,b,saved).handoff, 4)
})
test('rejeitar perdas, duplicações temporárias e redistribuição de combustível', () => {
  assert.throws(() => checkFlight(a,b.replace(split,split.replace('6,7,','6,6,')+'\n'+split),saved))
  assert.throws(() => checkFlight(a,b.replace('7=67.5,8=67.5','7=68,8=67'),saved))
  assert.throws(() => checkFlight(a,b,{...saved,extra:saved[y]}))
  assert.throws(() => checkFlight(a,b,{...saved,[y]:saved[y].replace('uid = 9','uid = 99')}))
})
test('rejeitar queda, motor sem empuxo, proteção contra colisão e órbita baixa', () => {
  assert.throws(() => checkFlight(a,b.replace('vel=1','vel=15'),saved))
  assert.throws(() => checkFlight(a,b.replace('thrust=80','thrust=0'),saved))
  assert.throws(() => checkFlight(a,b.replace(/(thrust=35 .*?)tol=6/, '$1tol=Infinity'),saved))
  assert.throws(() => checkFlight(a,b.replace('145 M 145 bbbb2222 LANDED','145 M 145 bbbb2222 FLYING'),saved))
  assert.throws(() => checkFlight(a,b.replace('pitch=89','pitch=15'),saved))
  assert.throws(() => checkFlight(a,b.replace('chute= ','chute=DEPLOYED '),saved))
  assert.throws(() => checkFlight(a.replace('pe=80200','pe=57000'),b,saved))
  assert.throws(() => checkFlight(a,b,{...saved,[x]:saved[x].replace('682000','658000')}))
})
