import { readFileSync } from 'node:fs'
import { pathToFileURL } from 'node:url'

// One unedited host trace. M checks a hard lower bound on separation. FAR,
// when present, also compares KSP's cached CoMD with the geographic position.
export function checkFar(text, requireFrames = false) {
  const failures = new Set()
  const check = (ok, reason) => { if (!ok) failures.add(reason) }
  const metrics = [], frames = []
  const ground = s => s === 'LANDED' || s === 'SPLASHED'
  for (const line of text.split(/\r?\n/)) {
    const m = line.match(/^([\d.]+) (M|FAR) ([\d.]+) (\w+) (\w+) (.*)$/)
    if (!m) continue
    const [, qpc, kind, ut, upper, info, tail] = m
    const fields = Object.fromEntries([...tail.matchAll(/(?:^| )(\w+)=([^ ]+)/g)].map(x => [x[1], x[2]]))
    const row = { qpc: +qpc, ut: +ut, upper, r: +fields.r, fields }
    if (kind === 'FAR') frames.push({ ...row, id: info, frame: +tail.split(' ')[0] })
    else {
      const [id, state, alt, , loaded] = (fields.peer ?? '').split('/')
      metrics.push({ ...row, id, state, alt: +alt, loaded, orbit: info === 'ORBITING' && fields.n === '5' })
    }
  }
  const touch = metrics.find(row => row.orbit && ground(row.state))
  if (!touch) return { ok: false, failures: ['no remote landing seen in M'] }
  const { upper, id, ut } = touch
  check(/^[\da-f]{8}$/i.test(upper) && /^[\da-f]{8}$/i.test(id) && id !== upper, 'invalid IDs')
  const window = row => row.ut >= ut - 1.5 && row.ut <= ut + 3.5
  const rows = metrics.filter(window), detail = frames.filter(window)
  function coverage(list, label) {
    check(list[0]?.ut <= ut - 0.9 && list.at(-1)?.ut >= ut + 2.9, label + ' incomplete coverage')
    for (const [i, row] of list.entries()) {
      check(row.upper === upper && row.id === id, label + ' changed IDs')
      check(Number.isFinite(row.r) && row.r >= 0, label + ' invalid range')
      if (!i) continue
      const prev = list[i - 1]
      check(row.qpc >= prev.qpc && row.ut >= prev.ut && row.ut - prev.ut <= 0.65, label + ' order/gap')
    }
  }
  coverage(rows, 'M')
  check(rows.filter(row => row.ut < ut && row.state === 'FLYING').length >= 3 &&
    rows.filter(row => ground(row.state)).length >= 3, 'missing approach or landing')
  const bad = []
  let maxStep = 0
  for (const [i, row] of rows.entries()) {
    const { h, pe } = row.fields
    check(row.orbit && +h > 70000 && +pe > 70000 && row.loaded === 'False' &&
      Number.isFinite(row.alt) && (ground(row.state) || row.state === 'FLYING'), 'unexpected remote flight state')
    if (row.r + 50 < Math.abs(+h - row.alt)) bad.push(row.ut)
    if (!i) continue
    const prev = rows[i - 1], step = Math.abs(row.r - prev.r)
    maxStep = Math.max(maxStep, step)
    // Specific to this Kerbin LKO and low-speed booster, allow for one frame of jitter.
    check(step <= 3000 * (row.ut - prev.ut + 0.1) + 200, 'range jump')
  }
  check(!bad.length, 'range below altitude difference')
  let far = null
  if (frames.length || requireFrames) {
    coverage(detail, 'FAR')
    check(detail.some(f => f.fields.ground === 'False' && f.ut < ut) &&
      detail.some(f => f.fields.ground === 'True' && f.ut >= ut), 'FAR missing ground transition')
    far = { count: detail.length, maxError: 0, maxRoot: 0, maxRangeError: 0, wrongMode: 0 }
    for (const [i, row] of detail.entries()) {
      const { geo, err, root, local, ground, mode } = row.fields
      check(Number.isInteger(row.frame) && (!i || row.frame === detail[i-1].frame + 1), 'FAR frame gap')
      check([+geo,+err,+root,+local].every(n => Number.isFinite(n) && n >= 0) &&
        (ground === 'True' || ground === 'False'), 'FAR invalid data')
      const delta = Math.abs(row.r - +geo)
      far.maxError = Math.max(far.maxError, +err)
      far.maxRoot = Math.max(far.maxRoot, +root)
      far.maxRangeError = Math.max(far.maxRangeError, delta)
      check(+err <= +local + 150 && delta <= +local + 150, 'FAR geographic divergence')
      if (mode !== (ground === 'True' ? 'IDLE' : 'UPDATE')) far.wrongMode++
    }
    check(!far.wrongMode, 'FAR orbit mode inconsistent with flags')
  }
  return { ok: failures.size === 0, failures: [...failures], upper, id, ut, count: rows.length,
    impossible: bad.length, firstBadUt: bad[0] ?? null, lastBadUt: bad.at(-1) ?? null,
    minR: Math.min(...rows.map(row => row.r)), maxStep: +maxStep.toFixed(3), far }
}

if (process.argv[1] && pathToFileURL(process.argv[1]).href === import.meta.url) {
  const args = process.argv.slice(2), inputs = args.filter(a => a !== '--frames')
  if (inputs.length !== 1) throw Error('usage: node check-far.mjs [--frames] A.log')
  const result = checkFar(readFileSync(inputs[0], 'utf8'), args.includes('--frames'))
  console.log(JSON.stringify(result))
  if (!result.ok) process.exitCode = 1
}
