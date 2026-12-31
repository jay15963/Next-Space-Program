import { test } from 'node:test'
import assert from 'node:assert/strict'
import { checkFar } from '../check-far.mjs'

function trace(frames = false) {
  const rows = []
  for (let j = -7; j <= 17; j++) {
    const ut = 100 + j / 5, range = 180000 + 400 * j
    const ground = j >= 0, state = ground ? 'LANDED' : 'FLYING'
    const ids = ut + ' 852a0c15 ', peer = '554b0ce1'
    if (frames) rows.push(ut + ' FAR ' + ids + peer + ' ' + (200+j) + ' state=' + state +
      ' ground=' + (ground ? 'True mode=IDLE' : 'False mode=UPDATE') + ' r=' + range +
      ' geo=' + (range+2) + ' err=3 root=0.3 local=1')
    rows.push(ut + ' M ' + ids + 'ORBITING st=1 n=5 h=83328 pe=78409 r=' + range +
      ' peer=' + peer + '/' + state + '/76/-598435/False/host/host/0')
  }
  return rows.join('\n')
}
test('M distinguishes impossible range from implausible jump', () => {
  const raw = trace()
  assert.equal(checkFar(raw).ok, true)
  const bad = checkFar(raw.replace('r=180000', 'r=40.4'))
  assert.equal(bad.ok, false)
  assert.equal(bad.impossible, 1)
  assert.equal(bad.firstBadUt, 100)
  assert.deepEqual(checkFar(raw.replace('r=180000', 'r=160000')).failures, ['range jump'])
})
test('coverage and stable identities are required', () => {
  const raw = trace()
  for (const bad of [raw.slice(0,raw.indexOf('101 M')), raw.replace('100 M','99 M'),
    raw.replace('554b0ce1','abcdefef'), raw.replace('852a0c15','abcdefef'), raw.replace('r=180000','r=NaN')])
    assert.equal(checkFar(bad).ok, false)
})
test('FAR covers every frame and compares geographic range independently', () => {
  assert.equal(checkFar(trace(), true).ok, false)
  const raw = trace(true)
  assert.equal(checkFar(raw, true).ok, true)
  assert.equal(checkFar(raw).far.maxRangeError, 2)
  for (const bad of [raw.replace('geo=180002', 'geo=2'), raw.replace('err=3', 'err=167000'),
    raw.replace('mode=IDLE','mode=UPDATE'), raw.replace('200 state','202 state')])
    assert.equal(checkFar(bad).ok, false)
})
