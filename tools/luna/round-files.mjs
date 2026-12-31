import {existsSync} from 'node:fs'
import {join, resolve} from 'node:path'

// Older probes wrote to a shared KSP folder. A later process can reuse its PID.
// Once a round owns an archive, never mix missing traces with the shared files.
export function roundFiles(folder,m,instance,exists=existsSync) {
  if(!['KSP-113','KSP-B','KSP-C'].includes(instance)||!Number.isSafeInteger(m.Number)||
     m.Number<=0||!/^\d{6}$/.test(m.Tag)||typeof m.Trace!=='string'||typeof m.Log!=='string')
    throw Error('bad client metadata')
  const logName=instance+'-player-'+m.Tag+'.log',name='T-'+m.Number+'.log'
  const local=join(folder,'traces'),lab=resolve(folder,'../..')
  const trace=m.Trace.replaceAll('\\','/'),log=m.Log.replaceAll('\\','/')
  const isolated=trace.endsWith('/network/traces/'+name)
  if((!isolated&&!trace.endsWith('/'+instance+'/'+name))||!log.endsWith('/'+logName))
    throw Error('unexpected trace or player log name')
  // Only derive paths from the verified basenames and the requested round.
  const archived=exists(local)
  return {
    trace: archived||isolated ? join(local,name) : join(lab,instance,name),
    log: archived&&exists(join(local,logName)) ? join(local,logName) : join(lab,logName)
  }
}
