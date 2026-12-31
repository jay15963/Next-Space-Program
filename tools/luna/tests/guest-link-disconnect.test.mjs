import test from 'node:test'
import assert from 'node:assert/strict'
import {outage, routes} from '../guest-link.mjs'

const local = port => ({address:'127.0.0.1', port})

test('manual cut cancels queues once, stays down until restore and retires old guest', () => {
  const events = [], cancelled = []
  const route = routes(row => events.push(row))
  const cut = outage(row => events.push(row), route.retire)
  const old = local(50001), fresh = local(50002), host = local(8800)
  assert.deepEqual(route(old), {dir:'up',port:8800})
  assert.deepEqual(route(host), {dir:'down',port:50001})
  cut.restore(4)
  assert.equal(cut.active(4), false)
  for (const peer of [old, host, host]) {
    const {dir} = route(peer)
    cut.watch(dir, at => cancelled.push([at,dir]))
  }
  cut.trigger(5)
  cut.trigger(6)
  assert.equal(cut.drop(route(host).dir, 6.2), true)
  assert.equal(cut.drop(route(old).dir, 300), true)
  assert.equal(route(fresh), undefined)
  assert.equal(cut.active(400), true)
  assert.equal(cut.summary().end, undefined)
  cut.restore(401)
  assert.equal(cut.active(401), false)
  assert.deepEqual(cancelled, [[5,'up'],[5,'down'],[5,'down']])
  assert.deepEqual(cut.summary(), {start:5,end:401,droppedUp:2,droppedDown:3})
  assert.equal(route(old), undefined)
  assert.equal(route(host), undefined)
  assert.equal(route(local(18801)), undefined)
  assert.equal(route({address:'192.0.2.1',port:50003}), undefined)
  assert.deepEqual(route(fresh), {dir:'up',port:8800})
  assert.equal(cut.drop('up',402), false)
  assert.equal(route(old), undefined)
  assert.equal(route(local(50003)), undefined)
  cut.restore(403)
  assert.deepEqual(route(host), {dir:'down',port:50002})
  assert.deepEqual(route.summary(), {rebound:true,rejectedOld:2})
  assert.deepEqual(events.map(e => e.event), ['outage-start','outage-end','old-guest-rejected','guest-rebound'])
})

test('restore requires an original guest and cannot retire a replacement', () => {
  const route = routes()
  assert.throws(route.retire, /connected guest/)
  route(local(56123))
  route.retire()
  route(local(56124))
  assert.throws(route.retire, /connected guest/)
  assert.deepEqual(route(local(8800)), {dir:'down',port:56124})
})

test('the short profile ignores restore and remains exactly 1.2 seconds', () => {
  const cut = outage(() => {})
  cut.trigger(8)
  cut.restore(8.1)
  assert.equal(cut.drop('up',9.1), true)
  assert.equal(cut.active(9.2), false)
})
