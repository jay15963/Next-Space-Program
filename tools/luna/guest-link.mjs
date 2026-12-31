// T11. One local guest uses 18801, the local host goes directly to 8800.
// Run from a fresh lab round directory. Create guest-link.stop there to drain.
// With --outage, create guest-link.cut once to drop both directions for 1.2 s.
// With --disconnect, create guest-link.cut, wait for the old guest to leave,
// create guest-link.restore and restart B with a different local source port.
// --repeat extends --disconnect: do this twice (.cut2, .restore2), then
// after a voluntary departure create .rejoin before starting the fourth guest.
import {createSocket} from 'node:dgram'
import {existsSync} from 'node:fs'
import {pathToFileURL} from 'node:url'

const loopback = '127.0.0.1', listen = 18801, host = 8800
const stopFile = 'guest-link.stop'
const cutFile = 'guest-link.cut'
const restoreFile = 'guest-link.restore'
const seeds = {up: 17311, down: 90427}
const mono = () => Number(process.hrtime.bigint()) / 1e9
const emit = row => console.log(JSON.stringify(row))

// Independent sequences by direction and packet ordinal. Delays can reorder
// packets. We never inspect, modify, duplicate or retry the UDP payload.
export function schedule(seed) {
  let x = seed
  function random() {
    x ^= x << 13
    x ^= x >>> 17
    x ^= x << 5
    return (x >>> 0) / 4294967296
  }
  return () => {
    const delay = 30 + Math.floor(21 * random())
    return random() < .01 ? null : delay
  }
}

export function routes(report = () => {}, repeat = false) {
  let guest, rejectedOld = 0
  const retired = new Map(), seen = new Set()
  function route({address, port}) {
    if (address !== loopback || !Number.isInteger(port) || port === listen || port < 1024 || port > 65535) return
    if (port === host) return guest && {dir:'down', port:guest}
    if (retired.has(port)) {
      rejectedOld++
      if (!seen.has(port)) report({event:'old-guest-rejected', at:mono(), ...(repeat && {cycle:retired.get(port)})})
      seen.add(port)
      return
    }
    if (guest === undefined) {
      guest = port
      if (retired.size) report({event:'guest-rebound', at:mono(), ...(repeat && {cycle:retired.size})})
    }
    if (port === guest) return {dir:'up', port:host}
  }
  // A server packet cannot open a new session. Reject the old endpoint
  // both before and after the new guest binds, even on delayed delivery.
  route.retire = () => {
    if (guest === undefined || retired.size >= (repeat ? 3 : 1)) throw Error('Expected a single connected guest')
    retired.set(guest,retired.size+1)
    guest = undefined
  }
  route.connected = () => guest !== undefined
  route.summary = () => ({rebound:retired.size > 0 && guest !== undefined, rejectedOld})
  return route
}

function bucket() {
  return {up:{ms:[], loss:[]}, down:{ms:[], loss:[]}, pending:0, ignored:0}
}
export function stats({ms, loss}) {
  const n = ms.length
  ms.sort((a,b) => a-b)
  return {received:n+loss.length, dropped:loss.length, sent:n,
    meanMs:n ? ms.reduce((a,b) => a+b,0)/n : null,
    p95Ms:n ? ms[Math.ceil(.95*n)-1] : null, maxMs:ms.at(-1) ?? null}
}

// Only queued messages can still be cancelled. A datagram already submitted
// to the OS has left the link. No old traffic is held for release on recovery.
export function outage(report, onRestore) {
  const queued = new Map(), lost = {up:0, down:0}
  let start, end, finished = false
  function summary() {
    return {start, end, droppedUp:lost.up, droppedDown:lost.down}
  }
  function active(now) {
    if (start === undefined || finished) return false
    if (end === undefined || now < end) return true
    finished = true
    report({event:'outage-end', ...summary(), observed:now})
    return false
  }
  function flush(now) {
    for (const [cancel, dir] of queued) {
      lost[dir]++
      cancel(now)
    }
    queued.clear()
  }
  return {
    flush,
    trigger(now) {
      if (start !== undefined) return
      start = now
      if (!onRestore) end = start + 1.2
      flush(now)
      report({event:'outage-start', ...summary()})
    },
    restore(now) {
      if (!onRestore || start === undefined || finished || now < start) return
      onRestore()
      end = now
      active(now)
    },
    drop(dir, now) {
      if (!active(now)) return false
      lost[dir]++
      return true
    },
    watch(dir, cancel) { if (start === undefined) queued.set(cancel, dir) },
    release(cancel) { queued.delete(cancel) },
    active, summary
  }
}

const rejoinFile = 'guest-link.rejoin'
const flags = [cutFile, restoreFile, cutFile+'2', restoreFile+'2', rejoinFile]

// Each new link starts with an empty queue. Flags from previous cycles
// remain on disk and are never replayed. No socket is rebound by the bridge.
export function repeatedOutages(report,route) {
  const outages = []
  let step = 0, rejoin
  const next = () => outage(row=>report({...row,cycle:outages.length+1}),route.retire)
  let current = next()
  return {
    poll(now,present) {
      if (step===flags.length) return true
      if (flags.slice(step+1).some(present)) throw Error('Expected '+flags[step]+' before subsequent signals')
      if (!present(flags[step])) return false
      if (!route.connected()) throw Error('Signal without an active guest: '+flags[step])
      if (step===4) {
        current.flush(now)
        route.retire()
        const {droppedUp,droppedDown} = current.summary()
        rejoin = {cycle:3,at:now,droppedUp,droppedDown}
        report({event:'guest-rejoin',...rejoin})
      } else if (step%2===0) {
        current.trigger(now)
      } else {
        current.restore(now)
        outages.push({cycle:outages.length+1,...current.summary()})
        current = next()
      }
      return ++step===flags.length
    },
    drop:(dir,now)=>current.drop(dir,now),
    watch:(dir,cancel)=>{ if (!rejoin) current.watch(dir,cancel) },
    release:cancel=>current.release(cancel),
    active:now=>current.active(now),
    summary:()=>current.summary().start===undefined ? outages.at(-1)??{} : current.summary(),
    final:()=>({repeat:true,outages:[...outages],rejoin})
  }
}

function run() {
  const timed = process.argv.includes('--outage'), repeat = process.argv.includes('--repeat')
  const disconnect = repeat || process.argv.includes('--disconnect')
  if (timed && disconnect) throw Error('Choose either --outage or --disconnect')
  const route = routes(emit,repeat), plan = {up:schedule(seeds.up), down:schedule(seeds.down)}
  const cut = repeat ? repeatedOutages(emit,route) : disconnect ? outage(emit, route.retire) : timed ? outage(emit) : null
  if (existsSync(stopFile) || (cut && existsSync(cutFile)) ||
      (disconnect && existsSync(restoreFile)) || (repeat && flags.some(existsSync))) throw Error('Use a fresh lab directory')
  const socket = createSocket('udp4')
  const total = bucket(), seconds = new Map()
  let origin, cursor = 0, stopping = false, timer, watcher
  function window(index) {
    if (!seconds.has(index)) seconds.set(index, bucket())
    return seconds.get(index)
  }
  function tick() {
    const now = mono()
    if (!stopping && (existsSync(stopFile) || now-origin >= (repeat ? 1800 : 900))) stopping = true
    const end = stopping ? Math.ceil(now-origin) : Math.floor(now-origin)
    while (cursor < end && !window(cursor).pending) {
      const b = window(cursor)
      emit({event:'second', start:origin+cursor, up:stats(b.up), down:stats(b.down),
        lostUp:b.up.loss, lostDown:b.down.loss, ignored:b.ignored})
      seconds.delete(cursor++)
    }
    if (stopping && !total.pending && (disconnect || !cut?.active(now))) {
      clearInterval(timer)
      clearInterval(watcher)
      socket.close(() => emit({event:'final', start:origin, end:mono(),
        ...(disconnect && {disconnect:route.summary(), stoppedDuringCut:cut.active(now)}),
        ...(cut && {outage:cut.summary()}),
        ...(repeat && cut.final()),
        up:stats(total.up), down:stats(total.down), ignored:total.ignored}))
    }
  }
  socket.on('message', (data, peer) => {
    if (stopping) return
    const at = mono(), b = window(Math.floor(at-origin))
    const target = route(peer)
    if (!target) { b.ignored++; total.ignored++; return }
    const {dir, port} = target
    const wait = plan[dir]()
    if (cut?.drop(dir, at) || wait === null) {
      b[dir].loss.push(at)
      total[dir].loss.push(at)
      return
    }
    b.pending++
    total.pending++
    function cancel(now) {
      clearTimeout(handle)
      b.pending--
      total.pending--
      b[dir].loss.push(now)
      total[dir].loss.push(now)
    }
    // Measured at the UDP send callback, grouped by arrival second. No
    // inference of end-to-end client latency from this local queue time.
    function deliver() {
      const left = wait - (mono()-at)*1000
      if (left > 0) return handle = setTimeout(deliver, Math.ceil(left))
      cut?.release(cancel)
      socket.send(data, port, loopback, err => {
        if (err) throw err
        const ms = (mono()-at)*1000
        b[dir].ms.push(ms)
        total[dir].ms.push(ms)
        b.pending--
        total.pending--
      })
    }
    let handle = setTimeout(deliver, wait)
    cut?.watch(dir, cancel)
  })
  socket.bind(listen, loopback, () => {
    origin = mono()
    timer = setInterval(tick, 100)
    if (cut) watcher = setInterval(() => {
      if (repeat) {
        if (!stopping && cut.poll(mono(),existsSync)) clearInterval(watcher)
        return
      }
      if (cut.summary().start === undefined) {
        if (disconnect && existsSync(restoreFile)) throw Error('Restore must follow outage-start')
        if (!stopping && existsSync(cutFile)) cut.trigger(mono())
      } else if (disconnect) {
        if (!stopping && existsSync(restoreFile)) {
          cut.restore(mono())
          clearInterval(watcher)
        }
      } else if (!cut.active(mono())) clearInterval(watcher)
    }, 8)
    emit({event:'ready', start:origin, seeds, delayMs:40, jitterMs:10, loss:.01,
      ...(disconnect && {disconnect:true}),...(repeat && {repeat:true})})
  })
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) run()
