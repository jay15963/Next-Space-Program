// Prints aggregate evidence only. Local KSP logs may include user names, paths and network addresses.
import { readFileSync } from 'node:fs'

function session(text) {
  const build = text.match(/Kerbal Space Program - ([\d.]+)/)?.[1] ?? null
  const errors = text.match(/^\[(?:EXC|ERR) .*$/gm) ?? []
  const readings = Array.from(text.matchAll(/Adjusted time from: .*?due to error: ([-+\d.,]+)/g), m => Math.abs(Number(m[1].replace(',', '.'))))
  const clock = readings.filter(Number.isFinite)
  const patches = Array.from(text.matchAll(/\[LMP\]: Patching method ([^\r\n]+)/g), m => m[1]).sort()
  const stages = [
    /\[LMP\]: LMP Finished awakening/,
    /\[LMP\]: Handshake successful/,
    /\[LMP\]: Started!/,
    /OnSceneLoadedGUIReady: scene SPACECENTER/,
    /\[LMP\]\[HEARTBEAT\].*scene=SPACECENTER/
  ]
  let tail = text
  const chain = stages.every(re => {
    const found = re.exec(tail)
    if (!found) return false
    tail = tail.slice(found.index + found[0].length)
    return true
  })
  return {
    build,
    testedSerializer: text.includes('[NSP] Retooled 1.13.0.11134 ConfigNode round trip: True'),
    awake: stages[0].test(text),
    handshake: stages[1].test(text),
    kscSequence: chain,
    flight: /OnSceneLoadedGUIReady: scene FLIGHT/.test(text),
    patchAttempts: patches.length,
    systemFailures: errors.filter(s => s.includes('Exception loading system type')).length,
    xmlBinderErrors: errors.filter(s => s.includes('Cannot resolve assembly: LmpClient.XmlSerializers')).length,
    exceptions: errors.filter(s => s.startsWith('[EXC')).length,
    totalErrorLines: errors.length,
    clockCorrections: clock.length,
    maxCorrectionMs: clock.length ? Math.round(Math.max(...clock)) : null,
    patches
  }
}

const files = process.argv.slice(2)
if (!files.length) throw new Error('Provide local KSP.log files for one or more runs.')
let reference
for (const [i, file] of files.entries()) {
  const { patches, ...report } = session(readFileSync(file, 'utf8'))
  reference ??= patches
  const samePatchListAsFirst = reference.length > 0 && JSON.stringify(reference) === JSON.stringify(patches)
  console.log(JSON.stringify({ run: i + 1, ...report, samePatchListAsFirst }))
}
