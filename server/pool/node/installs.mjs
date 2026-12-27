// Owner-only report over existing game records. See docs/analytics-coverage.md.
import { existsSync, statSync } from 'node:fs';
import path from 'node:path';
import { DatabaseSync } from 'node:sqlite';
import { pathToFileURL } from 'node:url';
import { MIN_INSTALLS, openPool, parseArgs, shown } from './report.mjs';

const USAGE = 'node server/pool/node/installs.mjs --data <POOL_DATA_DIR> [--days 30] [--format text|json]';
const DAY = 86_400_000;
const date = day => new Date(day * DAY).toISOString().slice(0, 10);
const UNKNOWN = 'unknown';

// A live pool needs the normal WAL reader, including commits still in the WAL. Even a read-only
// SQLite open can create sidecars on a stopped pool. Only use immutable for a standalone file.
export function openInstallsPool(dir) {
  const file = path.join(dir, 'pool.sqlite');
  if (!statSync(file, { throwIfNoEntry: false })?.isFile()) throw new Error('pool_missing');
  const wal = existsSync(file + '-wal');
  const shm = existsSync(file + '-shm');
  if (wal && shm) return openPool(dir);
  if (wal || shm || existsSync(file + '-journal')) throw new Error('pool_incomplete');
  return new DatabaseSync(pathToFileURL(file).href + '?immutable=1', { readOnly: true });
}

// Same bounds as common() in src/events.js. Normalize leading zeros and never echo arbitrary body text.
function version(app) {
  return typeof app === 'string' && /^\d{1,3}\.\d{1,3}\.\d{1,4}$/.test(app)
    ? app.split('.').map(Number).join('.') : UNKNOWN;
}

function order(app) {
  if (app === UNKNOWN) return -1;
  const [major, minor, patch] = app.split('.').map(Number);
  return (major * 1000 + minor) * 10000 + patch;
}

// Newest day first, so the first day we see an install decides its version for every longer window.
// Buffer just that day's winners, including empty days for a continuous chart.
export const GAMES = `SELECT day, iid, json_extract(body, '$.app') AS app
  FROM e WHERE day BETWEEN :from AND :to AND mode <> 'arena_run' ORDER BY day DESC`;

function* daysOf(db, from, to) {
  const rows = db.prepare(GAMES).iterate({ from, to });
  let row = rows.next();
  for (let day = to; day >= from; day--) {
    const winners = new Map();
    while (!row.done && row.value.day === day) {
      const { iid, app } = row.value;
      const v = version(app);
      if (!winners.has(iid) || order(v) > order(winners.get(iid))) winners.set(iid, v);
      row = rows.next();
    }
    yield { day, winners };
  }
}

function add(counts, v) {
  counts.set(v, (counts.get(v) ?? 0) + 1);
}

// Group each day or window independently. Comparing overlapping periods can still reveal small changes.
function summarize(counts, installs) {
  const byVersion = {};
  if (installs < MIN_INSTALLS) return { installs: shown(installs), byVersion };

  let other = 0;
  let smallest;
  for (const [v, n] of [...counts].sort(([a], [b]) => order(b) - order(a))) {
    if (n < MIN_INSTALLS) {
      other += n;
    } else {
      byVersion[v] = n;
      if (smallest === undefined || n <= byVersion[smallest]) smallest = v;
    }
  }
  // One listed version always suffices. On ties keep the newer version visible.
  if (other > 0 && other < MIN_INSTALLS) {
    other += byVersion[smallest];
    delete byVersion[smallest];
  }
  if (other) byVersion.other = other;
  return { installs, byVersion };
}

export function buildInstalls(db, { today, days }) {
  const spans = days === undefined ? [1, 7, 30] : [days];
  const windows = [];
  const daily = [];
  const seen = new Set();
  const latest = new Map();
  let newest = null;
  for (const { day, winners } of daysOf(db, today - spans.at(-1) + 1, today)) {
    const counts = new Map();
    for (const [iid, v] of winners) {
      add(counts, v);
      if (v !== UNKNOWN && (newest === null || order(v) > order(newest))) newest = v;
      if (seen.has(iid)) continue;
      seen.add(iid);
      add(latest, v);
    }
    daily.push({ day: date(day), ...summarize(counts, winners.size) });
    const length = today - day + 1;
    if (spans.includes(length)) {
      const summary = summarize(latest, seen.size);
      // A downgrade can leave zero on newest. A folded count is missing from byVersion, not zero.
      const assigned = latest.has(newest) ? summary.byVersion[newest] : 0;
      const newestShare = newest !== null && seen.size >= MIN_INSTALLS && assigned !== undefined ? assigned / seen.size : null;
      windows.push({ days: length, from: date(day), ...summary, newest, newestShare });
    }
  }
  return { v: 1, through: date(today), windows, daily: daily.reverse() };
}

export function renderText(report) {
  const lines = [
    `Hearthpulse active installations through ${report.through} UTC (tracked games only)`,
    '<5 means 1 to 4. Share is - for totals under 5, an unknown newest version or one folded into other.',
  ];
  for (const w of report.windows) {
    const share = w.newestShare === null ? '-' : (100 * w.newestShare).toFixed(1) + '%';
    lines.push('', `${w.days}d from ${w.from}   active ${w.installs}   newest ${w.newest ?? '-'}   share ${share}`);
    for (const [v, count] of Object.entries(w.byVersion)) lines.push(`  ${v.padEnd(12)}  ${count}`);
  }
  return lines.join('\n') + '\n';
}

if (import.meta.main) {
  let db;
  try {
    const argv = process.argv.slice(2);
    const args = parseArgs(argv);
    db = openInstallsPool(args.data);
    const report = buildInstalls(db, { today: Math.floor(Date.now() / DAY), days: argv.includes('--days') ? args.days : undefined });
    process.stdout.write(args.format === 'json' ? JSON.stringify(report, null, 2) + '\n' : renderText(report));
  } catch (e) {
    const error = ['usage', 'pool_missing', 'pool_incomplete'].includes(e?.message) ? e.message : 'report_failed';
    console.error(JSON.stringify({ ok: false, error, ...(error === 'usage' ? { usage: USAGE } : {}) }));
    process.exitCode = 1;
  } finally {
    db?.close();
  }
}
