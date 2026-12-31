import test from 'node:test'
import assert from 'node:assert/strict'
import {routes, schedule, stats} from '../guest-link.mjs'

test('only the first local guest and local server can exchange packets', () => {
  const route = routes()
  const peer = (port,address='127.0.0.1') => route({address,port})
  assert.equal(peer(8800), undefined)
  assert.equal(peer(50001, '192.0.2.1'), undefined)
  assert.equal(peer(18801), undefined)
  assert.deepEqual(peer(50002), {dir:'up', port:8800})
  assert.equal(peer(50001), undefined)
  assert.equal(peer(8800, '192.0.2.1'), undefined)
  assert.deepEqual(peer(8800), {dir:'down', port:50002})
  assert.deepEqual(peer(50002), {dir:'up', port:8800})
})

test('replay and delay distribution by packet ordinal', () => {
  for (const seed of [17311, 90427]) {
    const next = schedule(seed), replay = schedule(seed)
    let count = 0, elapsed = 0
    for (let i = 0; i < 100000; i++) {
      const ms = next()
      assert.equal(ms, replay())
      if (ms === null) continue
      assert(ms >= 30 && ms <= 50)
      count++
      elapsed += ms
    }
    assert(count > 98800 && count < 99200)
    assert(Math.abs(elapsed / count - 40) < .1)
  }
})

test('nearest rank, drops excluded from latency, idle window', () => {
  assert.deepEqual(stats({ms:[],loss:[1]}), {received:1, dropped:1, sent:0,
    meanMs:null, p95Ms:null, maxMs:null})
  const ms = Array.from({length:20}, (_,i) => 50-i)
  assert.deepEqual(stats({ms,loss:[1,2]}), {received:22, dropped:2, sent:20,
    meanMs:40.5, p95Ms:49, maxMs:50})
})
