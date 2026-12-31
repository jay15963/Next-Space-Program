import test from 'node:test'
import assert from 'node:assert/strict'
import {join,resolve} from 'node:path'
import {roundFiles} from '../round-files.mjs'

const folder=resolve('fixture','network'),parent=resolve(folder,'../..')
const meta={Trace:'/lab/KSP-B/T-15.log',Log:'/lab/KSP-B-player-010203.log',Number:15,Tag:'010203'}
const files=(m={},exists=()=>false)=>roundFiles(folder,{...meta,...m},'KSP-B',exists)
test('legacy traces remain readable until archived',()=>{
  assert.equal(files().trace,join(parent,'KSP-B','T-15.log'))
  assert.equal(files({},x=>x===join(folder,'traces')).trace,join(folder,'traces','T-15.log'))
  assert.equal(files({},()=>true).log,join(folder,'traces','KSP-B-player-010203.log'))
})
test('a fresh isolated trace can never fall back to a previous process',()=>{
  const m={Trace:'X:\\lab\\different\\network\\traces\\T-15.log'}
  assert.equal(files(m).trace,join(folder,'traces','T-15.log'))
  assert.notEqual(files(m).trace,roundFiles(resolve(folder,'../../other/network'),{...meta,...m},'KSP-B').trace)
})
test('never follow foreign names or a PID outside this launch',()=>{
  for(const input of [{Number:16},{Number:-1},{Tag:'12/456'},{Log:'/other/no.log'},
    {Trace:'/other/KSP-C/T-15.log'},{Trace:'/x/traces/T-15.log'},{Trace:'../network/traces/T-16.log'}])
    assert.throws(()=>files(input))
  assert.throws(()=>roundFiles(folder,meta,'../KSP-B'))
})
