// Offline comparison against an explicit baseline. Do not infer correctness
// from the last snapshot or hide short transitions in an average.
import { readFileSync } from 'node:fs'
import { pathToFileURL } from 'node:url'

function parseIds(ids) {
  if (!/^\d+(\.\d+)*$/.test(ids)) throw new Error('Expected dot-separated flight IDs')
  return ids.split('.').map(id => {
    const n = Number(id)
    if (n < 1 || n > 4294967295) throw new Error('Invalid flight ID')
    return n
  })
}

export function audit(trace, baseline) {
  const ids = parseIds(baseline)
  const expected = new Set(ids)
  if (ids.length !== expected.size) throw new Error('Duplicate baseline IDs')
  let samples = 0, bad = 0, previous = -1, lastClean = false, episode
  const episodes = []
  for (const line of trace.split(/\r?\n/)) {
    if (line.includes(' ERROR ')) throw new Error('Probe reported an error')
    if (!line.includes(' UT=')) continue
    const [time, ut, ...ships] = line.trim().split(/\s+/)
    const t = Number(time)
    if (!(Number.isFinite(t) && t > previous && Number.isFinite(Number(ut.slice(3))) && ships.length))
      throw new Error('Invalid sample or time order')
    previous = t
    samples++
    const parts = ships.flatMap(s => {
      const fields = s.split(':')
      if (fields.length !== 7) throw new Error('Invalid vessel record')
      return parseIds(fields[6])
    })
    const actual = new Set(parts)
    const missing = ids.filter(id => !actual.has(id)).length
    const extra = parts.filter(id => !expected.has(id)).length
    const duplicates = parts.length - actual.size
    lastClean = missing + extra + duplicates === 0
    if (!lastClean) {
      bad++
      if (!episode) {
        episode = { first: t, nextClean: null, samples: 0, missing: 0, extra: 0, duplicates: 0 }
        episodes.push(episode)
      }
      episode.samples++
      for (const [key, value] of Object.entries({ missing, extra, duplicates }))
        episode[key] = Math.max(episode[key], value)
    } else if (episode) {
      episode.nextClean = t
      episode = undefined
    }
  }
  if (!samples) throw new Error('No topology samples')
  return { samples, bad, lastClean, episodes }
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const [, , file, source, scope] = process.argv
  if (!file || !source || (source === '--scope' && !scope))
    throw new Error('Usage: node check-parts.mjs probe.trace id1.id2.id3 | --scope NSP-Parts.txt')
  // Large groups exceed the Windows command line limit when passed inline.
  const baseline = source === '--scope' ? readFileSync(scope, 'utf8').trim() : source
  const result = audit(readFileSync(file, 'utf8'), baseline)
  console.log(JSON.stringify(result, null, 2))
  if (result.bad) process.exitCode = 1
}
