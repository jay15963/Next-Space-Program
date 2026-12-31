import test from 'node:test'
import assert from 'node:assert/strict'
import {outage} from '../guest-link.mjs'

test('one 1200 ms cut closes both directions and then recovers', () => {
  const reports = []
  const cut = outage(event => reports.push(event))
  assert.equal(cut.drop('up', 19.99), false)
  cut.trigger(20)
  assert.equal(cut.drop('up', 20), true)
  cut.trigger(21)
  assert.equal(cut.drop('down', 21.1999), true)
  assert.equal(cut.drop('down', 21.2), false)
  cut.trigger(25)
  assert.equal(cut.drop('up', 25), false)
  assert.deepEqual(reports.map(x => x.event), ['outage-start','outage-end'])
  assert.deepEqual(cut.summary(), {start:20,end:21.2,droppedUp:1,droppedDown:1})
})

test('cancel pending traffic exactly once without touching sent traffic', () => {
  const cancelled = []
  const cut = outage(() => {})
  const done = () => assert.fail('packet already sent')
  cut.watch('up', done)
  cut.release(done)
  for (const dir of ['up','down','down']) cut.watch(dir, now => cancelled.push([dir,now]))
  cut.trigger(34)
  assert.equal(cut.drop('up', 35), true)
  assert.equal(cut.active(36), false)
  cut.trigger(37)
  assert.deepEqual(cancelled, [['up',34],['down',34],['down',34]])
  assert.deepEqual(cut.summary(), {start:34,end:35.2,droppedUp:2,droppedDown:2})
})
