import { readFileSync, readdirSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import { posix } from 'node:path'
import assert from 'node:assert/strict'

const root = fileURLToPath(new URL('../', import.meta.url))
const rulesPath = 'specs/01-regras.md'
const casesPath = 'tests/aceitacao.md'
const skills = ['nsp-planejar', 'nsp-revisar-sincronia', 'nsp-ensaio']
const docs = new Map()

function readDirectory(dir) {
  for (const entry of readdirSync(new URL('../' + dir, import.meta.url), { withFileTypes: true })) {
    const path = dir + entry.name
    if (entry.isDirectory()) readDirectory(path + '/')
    else if (entry.isFile() && /\.(md|txt|yaml|cs|ps1|mjs|inc)$/.test(path)) docs.set(path, readFileSync(root + path, 'utf8').replaceAll('\r', ''))
  }
}
for (const name of ['README.md', 'STATUS.md', 'AGENTS.md']) docs.set(name, readFileSync(root + name, 'utf8'))
for (const dir of ['docs/', 'tests/', 'specs/', 'tools/luna/', '.agents/skills/', '.github/']) readDirectory(dir)

function validate(files) {
  const errors = []
  const forward = new Set()
  const backward = new Set()
  const rules = new Set()
  const cases = new Set()
  const add = (set, key) => {
    if (set.has(key)) errors.push('Duplicado ' + key)
    set.add(key)
  }
  const matrix = files.get(rulesPath) ?? ''
  for (const line of matrix.split('\n').filter(l => /^\| R\d/.test(l))) {
    const fields = line.split('|').map(s => s.trim())
    const [, rule, topic, description, tests] = fields
    add(rules, rule)
    if (fields.length !== 6 || !topic || !description || !/^T\d{2}(, T\d{2})*$/.test(tests)) {
      errors.push('Linha incompleta ' + rule)
      continue
    }
    for (const id of tests.split(', ')) add(forward, rule + '/' + id)
  }
  const spec = files.get(casesPath) ?? ''
  for (const section of spec.split(/^## /m).slice(1)) {
    const id = section.match(/^(T\d{2}) • /)?.[1]
    const list = section.match(/^Cobre (R\d{2}(?:, R\d{2})*)\.$/m)?.[1]
    if (!id || !list || !section.includes('**Aceite**')) {
      errors.push('Cenário incompleto ' + section.split('\n')[0])
      continue
    }
    add(cases, id)
    for (const rule of list.split(', ')) add(backward, rule + '/' + id)
  }
  for (const [items, prefix, min] of [[rules, 'R', 42], [cases, 'T', 14]]) {
    for (let i = 1; i <= Math.max(min, items.size); i++) {
      const id = prefix + String(i).padStart(2, '0')
      if (!items.has(id)) errors.push('Falta ' + id)
    }
  }
  for (const edge of new Set([...forward, ...backward])) {
    if (!forward.has(edge) || !backward.has(edge)) errors.push('Divergência ' + edge)
  }
  for (const [path, text] of files) {
    if (text.includes('\uFFFD') || /^(<<<<<<< |=======|>>>>>>> )/m.test(text)) errors.push('Revisar ' + path)
    if (!path.endsWith('.md')) continue
    for (const match of text.matchAll(/\[[^\]\n]*\]\(([^)\n]+)\)/g)) {
      const link = match[1].split('#')[0]
      if (!link || /^https?:\/\//.test(link)) continue
      const target = posix.normalize(posix.join(posix.dirname(path), link))
      if (!files.has(target)) errors.push('Link ausente ' + path + ' -> ' + link)
    }
  }
  for (const name of skills) {
    const path = '.agents/skills/' + name + '/'
    if (!files.get(path + 'SKILL.md')?.startsWith('---\nname: ' + name + '\ndescription: ') ||
        !files.get(path + 'agents/openai.yaml')?.includes('$' + name + ' ')) errors.push('Skill inválida ' + name)
  }
  return { errors, rules: rules.size, cases: cases.size, edges: forward.size }
}
const result = validate(docs)
if (result.errors.length) {
  console.error(result.errors.join('\n'))
  process.exitCode = 1
} else {
  console.log(result.rules + ' regras, ' + result.cases + ' cenários, ' + result.edges + ' vínculos e ' + skills.length + ' skills. Links internos conferidos.')
  if (process.argv.includes('--self-test')) {
    function reject(path, change, message) {
      const copy = new Map(docs)
      copy.set(path, change(copy.get(path)))
      assert(validate(copy).errors.some(e => e.startsWith(message)), message)
    }
    reject(rulesPath, s => s.replace(/^(\| R01 .*?\| )T\d{2}(, T\d{2})* \|$/m, '$1 |'), 'Linha incompleta R01')
    reject(casesPath, s => s.replace('Cobre R01, ', 'Cobre '), 'Divergência R01/T01')
    reject('README.md', s => s + '\n[inválido](ausente.md)', 'Link ausente')
    reject(rulesPath, s => s + '\n' + s.match(/^\| R01 .*$/m)[0], 'Duplicado R01')
    console.log('4 defeitos simulados detectados em memória.')
  }
}
