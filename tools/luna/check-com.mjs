// T11/T12. Logs de Pilot.cs. Distâncias em metros e relógio do jogo em segundos.
// node check-com.mjs [--strict] [A.log] B-volta.log
import assert from 'node:assert/strict'
import {readFileSync} from 'node:fs'
import {pathToFileURL} from 'node:url'

const lo = 800000, hi = 1250000, maxGap = 100000 // microssegundos
const us = value => Math.round(Number(value) * 1e6)
const round = value => +value.toFixed(6)
const fields = ['r','up','geom','roots','a','b','before']
const values = text => Object.fromEntries([...text.matchAll(/(?:^| )(\w+)=([^ ]+)/g)].map(m=>[m[1],m[2]]))

function trace(text, guest) {
  assert(!/ ERROR |resume blocked/.test(text), 'Falha na instrumentação')
  const holds = [...text.matchAll(/^([\d.]+) HOLD ([\d.]+) (.+)$/gm)]
  const cmd = [...text.matchAll(/^([\d.]+) cmd resume\s*$/gm)]
  if (guest) assert.equal(cmd.length, 1, 'Esperava um comando de retomada de B')
  assert(holds.length, 'Falta HOLD')
  const [, , ut, details] = holds.at(-1)
  const {id, incident, ships, scale, back} = values(details)
  const t0 = us(ut)
  assert(Number.isSafeInteger(t0) && t0 > 0 && Number(incident) > 0 && +scale === 0 &&
    back === 'True', 'Pausa incompleta')
  const ids = ships?.split(',') ?? []
  const upper = ids.find(x => x !== id)
  assert(ids.length === 2 && ids.includes(id) && upper && ids.every(x => /^[a-f0-9]{32}$/i.test(x)) &&
    id.slice(0,8) !== upper.slice(0,8), 'Identificação ambígua das duas naves')
  for (const [, , tick, line] of holds) {
    const h = values(line)
    assert(us(tick) === t0 && h.id === id && h.incident === incident && +h.scale === 0, 'HOLD inconsistente')
  }
  // A UT pode retroceder quando o servidor entra em pausa. Não reutilizar o voo anterior.
  const start = Math.max(holds.at(-1).index, guest ? cmd[0].index : 0)
  const rows = []
  let left, right
  for (const line of text.slice(start).split(/\r?\n/)) {
    if (!line.includes(' NEAR ')) continue
    const [time, , tick, top, base, frame] = line.trim().split(/\s+/)
    const t = us(tick)-t0
    assert(Number.isSafeInteger(t) && Number.isFinite(+time), 'Tempo inválido')
    if (t > hi) { right = {t,frame:+frame}; break }
    if (t < lo) { assert(!rows.length, 'UT retrocedeu'); left = {t,frame:+frame}; continue }
    assert(top === upper.slice(0,8) && base === id.slice(0,8), 'Par de naves incorreto')
    const row = {t, frame:+frame, time:+time}
    assert(Number.isSafeInteger(row.frame) && row.frame >= 0, 'Quadro inválido')
    const f = values(line)
    for (const k of fields) {
      const n = Number(f[k])
      assert(Number.isFinite(n) && (k === 'up' || n >= 0), 'Métrica inválida ' + k)
      row[k] = n
    }
    assert(Math.abs(row.up) <= row.r + .001, 'Projeção vertical inválida')
    const prev = rows.at(-1)
    if (prev) {
      assert(row.frame === prev.frame+1 && row.time >= prev.time, 'Quadro ausente ou fora de ordem')
      assert(t >= prev.t && t-prev.t <= maxGap, 'Lacuna ou inversão de UT')
    }
    rows.push(row)
  }
  const first = rows[0], last = rows.at(-1)
  assert(rows.length && (first.t === lo || (left && first.t-left.t <= maxGap && first.frame === left.frame+1)) &&
    (last.t === hi || (right && right.t-last.t <= maxGap && right.frame === last.frame+1)),
    'Cobertura incompleta de 0,80 a 1,25 s')
  return {t0, incident, upper, id, rows}
}

function peak(list, score) {
  return list.reduce((x,y) => Math.abs(score(y)) > Math.abs(score(x)) ? y : x)
}
function delta(x,y) {
  return Object.fromEntries(['r','geom','roots','up'].map(k => [k,round(y[k]-x[k])]))
}
// O centro de massa e as raízes podem ter uma distância estática diferente.
// Comparar deslocamentos no mesmo intervalo, preservando quadros de UT repetida.
function local(rows) {
  const steps = rows.slice(1).map((y,i) => {
    const x = rows[i], d = delta(x,y)
    return {frame:y.frame, from:x.t/1e6, to:y.t/1e6, dt:(y.t-x.t)/1e6, ...d,
      reportedMinusPhysical:round(d.r-d.geom), physicalMinusRoots:round(d.geom-d.roots),
      a:[x.a,y.a], b:[x.b,y.b]}
  })
  function worst(k) {
    const x = peak(rows, v => v[k])
    return {m:x[k], seconds:x.t/1e6, frame:x.frame}
  }
  return {frames:rows.length, uniqueUT:new Set(rows.map(x=>x.t)).size,
    window:[rows[0].t/1e6,rows.at(-1).t/1e6], upper:worst('a'), booster:worst('b'),
    peakDistanceError:round(Math.max(...rows.map(x => Math.abs(x.r-x.geom)))),
    worstMismatch:peak(steps,x => x.reportedMinusPhysical),
    worstRootDifference:peak(steps,x => x.physicalMinusRoots),
    largestVertical:peak(steps,x => x.up)}
}

// Comparação auxiliar entre clientes. Use as mesmas UTs de B, nunca o FPS ou o
// instante de chegada do pacote. Não extrapole fora da cobertura do host.
function compare(a,b) {
  const timeline = [...new Map(a.map(r=>[r.t,r])).values()]
  let i = 0, interpolated = 0
  function at(t) {
    while (i+1 < timeline.length && timeline[i+1].t <= t) i++
    const x = timeline[i], y = timeline[i+1]
    if (x.t === t) return x
    assert(y && x.t < t && t < y.t, 'Sem cobertura do host')
    interpolated++
    return Object.fromEntries(['r','geom','roots','up'].map(k=>[k,x[k]+(y[k]-x[k])*(t-x.t)/(y.t-x.t)]))
  }
  const common = b.filter(r=>r.t >= timeline[0].t && r.t <= timeline.at(-1).t)
  assert(common.length >= 2 && common.at(-1).t-common[0].t >= hi-lo-2*maxGap, 'Sobreposição insuficiente')
  const host = common.map(r=>at(r.t))
  const motions = common.slice(1).map((y,i) => {
    const x = common[i], da = delta(host[i],host[i+1]), db = delta(x,y)
    return {frame:y.frame, from:x.t/1e6, to:y.t/1e6, A:da, B:db, BminusA:delta(da,db)}
  })
  return {frames:common.length, interpolated, worstReported:peak(motions,x=>x.BminusA.r),
    worstPhysical:peak(motions,x=>x.BminusA.geom)}
}

export function checkCom(...logs) {
  assert(logs.length === 1 || logs.length === 2, 'Use [A.log] B-volta.log')
  const b = trace(logs.at(-1),true)
  const result = {pauseUt:b.t0/1e6, incident:b.incident, B:local(b.rows)}
  if (logs.length === 2) {
    const a = trace(logs[0],false)
    for (const key of ['t0','incident','id','upper']) assert.equal(a[key],b[key],'Sessões incompatíveis: '+key)
    result.A = local(a.rows)
    result.comparison = compare(a.rows,b.rows)
  }
  return result
}

// Critério local de laboratório opcional, sem limitar velocidade ou FPS.
export function strict(result, metres = .25) {
  const b = result.B
  assert(Math.max(b.upper.m,b.booster.m,b.peakDistanceError,Math.abs(b.worstMismatch.reportedMinusPhysical))
    <= metres, 'Centro de massa de B fora da tolerância de ' + metres + ' m')
}

if (process.argv[1] && pathToFileURL(process.argv[1]).href === import.meta.url) {
  const args = process.argv.slice(2)
  const enforce = args[0] === '--strict'
  if (enforce) args.shift()
  try {
    const result = checkCom(...args.map(path => readFileSync(path,'utf8')))
    console.log(JSON.stringify(result,null,2))
    if (enforce) strict(result)
  } catch (e) { console.error(e.message); process.exitCode = 1 }
}
