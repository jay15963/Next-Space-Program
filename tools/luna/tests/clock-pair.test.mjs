import assert from 'node:assert/strict'
import test from 'node:test'
import { compare } from '../clock-pair.mjs'

const row = (t, frame, ut = t, sub = 0, rate = 1, scene = 'FLIGHT') =>
  [t, frame, scene, ut, sub, rate, 1, 0].join(',')
const a = row(1.25, 10, 1.5)
const left = row(1, 4)
const right = row(1.5, 5)
const pair = (first, last) => [first, last].join('\n')

test('mesmo instante monotônico, cenas diferentes e limiar inclusivo', () => {
  const r = compare(row(1.25, 11, 1.5, 0, 1, 'SPACECENTER'), pair(left, right))
  assert.equal(r.pairs, 1)
  assert.equal(r.p95Ms, 250)
  assert.equal(r.over250Ms, 0)
})

test('não interpolar em lacunas, transições, warp ou dados descartados', () => {
  for (const b of [row(1.25, 7, 1.25, 1), pair(left, row(1.71, 5)),
    pair(left, row(1.5, 5, 1.5, 1)), pair(left, row(1.5, 5, 1.5, 0, 1, 'SPACECENTER')),
    pair(left, row(1.5, 3)), [left, row(1.1, 6, 1.1, 0, 5), right].join('\n'),
    [left, 'corrupt', right].join('\n')]) {
    assert.equal(compare(a, b).pairs, 0)
    assert.equal(compare(a, b).maxMs, null)
  }
})

test('janela, contagem e percentis por posto mais próximo', () => {
  const series = fn => Array.from({ length: 20 }, (_, i) => row(i, i, fn(i))).join('\n')
  const base = series(i => i)
  const other = series(i => i + i / 32)
  const r = compare(base, other)
  assert.deepEqual([r.pairs, r.p50Ms, r.p95Ms, r.maxMs, r.over250Ms], [20, 281.25, 562.5, 593.75, 11])
  assert.equal(compare(base, other, 2, 6).pairs, 5)
})
