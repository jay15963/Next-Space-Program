import test from 'node:test'
import assert from 'node:assert/strict'
import { audit } from '../check-parts.mjs'

const row = (t, ...groups) => t + ' UT=1 ' + groups.map((g, i) =>
  i + ':ORBITING:True:False:120000:210:' + g).join(' ')

test('separação e união preservando as peças', () => {
  const trace = [row(1, '2.1'), row(2, '1', '2'), row(3, '1.2')].join('\n')
  assert.equal(audit(trace, '1.2').bad, 0)
})

test('registrar duplicação, ausência e substituição apesar da recuperação', () => {
  const trace = [row(1, '1.2', '2'), row(2, '1'), row(3, '1.3'), row(4, '1.2')].join('\n')
  const r = audit(trace, '1.2')
  assert.equal(r.bad, 3)
  assert.equal(r.lastClean, true)
  assert.deepEqual(r.episodes, [
    { first: 1, nextClean: 4, samples: 3, missing: 1, extra: 1, duplicates: 1 }
  ])
})

test('ausência de dados ou referência inválida não passa', () => {
  assert.throws(() => audit('', '1.2'))
  assert.throws(() => audit(row(1, '1.2'), '1.1'))
  assert.throws(() => audit(row(1, '1.2') + '\n2 ERROR test', '1.2'))
})
