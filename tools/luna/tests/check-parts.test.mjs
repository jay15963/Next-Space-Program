import test from 'node:test'
import assert from 'node:assert/strict'
import { audit } from '../check-parts.mjs'
import { mkdtempSync, writeFileSync, unlinkSync, rmdirSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { execFileSync } from 'node:child_process'
import { fileURLToPath } from 'node:url'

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

test('grupo maior que a linha de comando do Windows, com divisão desigual', () => {
  const folder = mkdtempSync(join(tmpdir(), 'nsp-t04-'))
  const ids = Array.from({length: 65536}, (_, i) => i + 1)
  const scope = join(folder, 'NSP-Parts.txt')
  const file = join(folder, 'probe.trace')
  try {
    writeFileSync(scope, ids.join('.') + '\n')
    writeFileSync(file, [row(1, ids.join('.')), row(2, '1', ids.slice(1).join('.'))].join('\n'))
    const tool = fileURLToPath(new URL('../check-parts.mjs', import.meta.url))
    const result = JSON.parse(execFileSync(process.execPath, [tool, file, '--scope', scope], {encoding:'utf8'}))
    assert.equal(result.samples, 2)
    assert.equal(result.bad, 0)
  } finally {
    unlinkSync(scope)
    unlinkSync(file)
    rmdirSync(folder)
  }
})

test('ausência de dados ou referência inválida não passa', () => {
  assert.throws(() => audit('', '1.2'))
  assert.throws(() => audit(row(1, '1.2'), '1.1'))
  assert.throws(() => audit(row(1, '1.2') + '\n2 ERROR test', '1.2'))
})
