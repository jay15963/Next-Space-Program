// node clock-pair.mjs A.csv B.csv [startSeconds] [endSeconds]
// Both probes must use the same machine's monotonic Stopwatch clock.
import { readFileSync } from 'node:fs';
import { pathToFileURL } from 'node:url';

const decimal = /^[+-]?(?:\d+\.?\d*|\.\d+)(?:e[+-]?\d+)?$/i;
const number = value => decimal.test(value) ? Number(value) : NaN;
const integer = value => Number.isSafeInteger(value) && value >= 0;

function series(csv, start, end) {
  const rows = [];
  let previous, maxGap = null, continuous = false;
  for (const line of csv.split(/\r?\n/)) {
    const f = line.split(',').map(field => field.trim());
    const [t, frame, , ut, sub, rate, scale, err] = f.map(number);
    const scene = f[2];
    // A discarded row also breaks the interpolation segment. Never sort
    // a late sample into an existing segment or bridge missing telemetry.
    const connected = continuous;
    continuous = false;
    if (f.length !== 8 || !Number.isFinite(t) || t < 0 || t < start || t > end ||
        !integer(frame) || !Number.isFinite(ut) || ut < 0 || !integer(sub) ||
        rate !== 1 || !Number.isFinite(scale) || scale <= 0 || !Number.isFinite(err) ||
        (scene !== 'SPACECENTER' && scene !== 'FLIGHT')) continue;
    if (previous && (t <= previous.t || frame <= previous.frame)) continue;
    if (previous) maxGap = Math.max(maxGap ?? 0, t - previous.t);
    const canInterpolate = connected && t <= previous.t + 0.7 &&
      scene === previous.scene && sub === previous.sub;
    previous = { t, ut, frame, scene, sub, canInterpolate };
    rows.push(previous);
    continuous = true;
  }
  // Includes gaps between eligible samples across discarded rows.
  return { rows, maxGap };
}

export function compare(csvA, csvB, start = 0, end = Infinity) {
  const a = series(csvA, start, end);
  const b = series(csvB, start, end);
  const errors = [];
  let j = 0, first = null, last = null;
  for (const sample of a.rows) {
    while (j < b.rows.length && b.rows[j].t < sample.t) j++;
    const right = b.rows[j];
    if (!right) break;
    // The players can be in different scenes, but must share a subspace.
    if (right.sub !== sample.sub) continue;
    let ut = right.ut;
    if (right.t !== sample.t) {
      if (!right.canInterpolate) continue;
      const left = b.rows[j - 1];
      ut = left.ut + (right.ut - left.ut) * ((sample.t - left.t) / (right.t - left.t));
    }
    first ??= sample.t;
    last = sample.t;
    errors.push(Math.abs(sample.ut - ut) * 1000);
  }
  errors.sort((x, y) => x - y);
  // Nearest-rank percentiles over paired samples, not weighted by time.
  const percentile = p => errors[Math.ceil(errors.length * p) - 1] ?? null;
  return {
    interval: { start: first, end: last },
    pairs: errors.length,
    p50Ms: percentile(0.50),
    p95Ms: percentile(0.95),
    maxMs: errors.at(-1) ?? null,
    over250Ms: errors.filter(ms => ms > 250).length,
    maxGapSeconds: { a: a.maxGap, b: b.maxGap }
  };
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const [fileA, fileB, from, to] = process.argv.slice(2);
  const start = from === undefined ? 0 : number(from);
  const end = to === undefined ? Infinity : number(to);
  if (!fileA || !fileB || process.argv.length > 6 || !Number.isFinite(start) ||
      start < 0 || !(end >= start) || (to !== undefined && !Number.isFinite(end))) {
    console.error('Usage: node clock-pair.mjs A.csv B.csv [startSeconds] [endSeconds]');
    process.exitCode = 1;
  } else {
    const result = compare(readFileSync(fileA, 'utf8'), readFileSync(fileB, 'utf8'), start, end);
    console.log(JSON.stringify(result, null, 2));
  }
}
