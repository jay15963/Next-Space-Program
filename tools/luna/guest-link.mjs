// T11. One local guest uses 18801, the local host goes directly to 8800.
// Run from a fresh lab round directory. Create guest-link.stop there to drain.
import {createSocket} from 'node:dgram'
import {existsSync} from 'node:fs'
import {pathToFileURL} from 'node:url'

const loopback = '127.0.0.1', listen = 18801, host = 8800
const stopFile = 'guest-link.stop'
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

export function routes() {
  let guest
  return ({address, port}) => {
    if (address !== loopback || port === listen || port < 1024) return
    if (port === host) return guest && {dir:'down', port:guest}
    guest ??= port
    if (port === guest) return {dir:'up', port:host}
  }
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

function run() {
  if (existsSync(stopFile)) throw Error('Use a fresh lab directory')
  const socket = createSocket('udp4')
  const route = routes(), plan = {up:schedule(seeds.up), down:schedule(seeds.down)}
  const total = bucket(), seconds = new Map()
  let origin, cursor = 0, stopping = false, timer
  function window(index) {
    if (!seconds.has(index)) seconds.set(index, bucket())
    return seconds.get(index)
  }
  function tick() {
    const now = mono()
    if (!stopping && (existsSync(stopFile) || now-origin >= 900)) stopping = true
    const end = stopping ? Math.ceil(now-origin) : Math.floor(now-origin)
    while (cursor < end && !window(cursor).pending) {
      const b = window(cursor)
      emit({event:'second', start:origin+cursor, up:stats(b.up), down:stats(b.down),
        lostUp:b.up.loss, lostDown:b.down.loss, ignored:b.ignored})
      seconds.delete(cursor++)
    }
    if (stopping && !total.pending) {
      clearInterval(timer)
      socket.close(() => emit({event:'final', start:origin, end:mono(),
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
    if (wait === null) {
      b[dir].loss.push(at)
      total[dir].loss.push(at)
      return
    }
    b.pending++
    total.pending++
    // Measured at the UDP send callback, grouped by arrival second. No
    // inference of end-to-end client latency from this local queue time.
    function deliver() {
      const left = wait - (mono()-at)*1000
      if (left > 0) return setTimeout(deliver, Math.ceil(left))
      socket.send(data, port, loopback, err => {
        if (err) throw err
        const ms = (mono()-at)*1000
        b[dir].ms.push(ms)
        total[dir].ms.push(ms)
        b.pending--
        total.pending--
      })
    }
    setTimeout(deliver, wait)
  })
  socket.bind(listen, loopback, () => {
    origin = mono()
    timer = setInterval(tick, 100)
    emit({event:'ready', start:origin, seeds, delayMs:40, jitterMs:10, loss:.01})
  })
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) run()
