import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import * as fs from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import test from 'node:test';
import { fileURLToPath } from 'node:url';
import { buildInstalls, GAMES, openInstallsPool, renderText } from '../node/installs.mjs';
import { openDatabase } from '../node/sqlite.mjs';
import { forgetEvents, validateEvent } from '../src/events.js';

const T = 20783; // 2026-11-26
const OLD = '0.9.0';
const NEW = '0.16.1';
const cli = fileURLToPath(new URL('../node/installs.mjs', import.meta.url));
const command = (...args) => spawnSync(process.execPath, [cli, ...args], { encoding: 'utf8', timeout: 30_000 });
const iid = n => 'a' + n.toString(16).padStart(31, '0');

function folder(t) {
  const dir = fs.mkdtempSync(path.join(tmpdir(), 'hp-installs-'));
  t.after(() => fs.rmSync(dir, { recursive: true, force: true }));
  return dir;
}

function pool(t, today = T) {
  const dir = folder(t);
  const store = openDatabase(path.join(dir, 'pool.sqlite'));
  const db = store.sqlite;
  t.after(() => { if (db.isOpen) store.close(); });
  const insert = db.prepare('INSERT INTO e(id, iid, day, mode, v, body) VALUES(?, ?, ?, ?, 1, ?)');
  let serial = 0;
  function play(first, count, age, app, mode = 'ranked') {
    for (let n = first; n < first + count; n++) {
      const id = (++serial).toString(16).padStart(32, '0');
      const game = { id, day: today - age, app, mode, res: 'W', deck: 'AAECAf0EHiddenDeck' };
      if (mode === 'arena_run') game.run = { kind: 'arena', cls: 'MAGE', wins: 3, losses: 3 };
      const row = validateEvent(game, today);
      assert.ok(row);
      insert.run(id, iid(n), row.day, row.mode, row.body);
    }
  }
  return { dir, db, store, play, report: days => buildInstalls(db, { today, days }) };
}

test('each install counts once after upgrades, downgrades and repeat games', t => {
  const { play, report } = pool(t);
  play(1, 6, 6, OLD);
  play(1, 6, 0, NEW);
  play(1, 6, 0, NEW, 'casual');
  play(7, 5, 6, NEW);
  play(7, 5, 1, OLD);
  play(12, 5, 29, OLD);
  const { windows, daily } = report();
  assert.deepEqual(windows.map(w => [w.days, w.installs, w.byVersion, w.newest, w.newestShare]), [
    [1, 6, { [NEW]: 6 }, NEW, 1],
    [7, 11, { [NEW]: 6, [OLD]: 5 }, NEW, 6 / 11],
    [30, 16, { [NEW]: 6, [OLD]: 10 }, NEW, 6 / 16],
  ]);
  assert.equal(daily.length, 30);
  assert.deepEqual(daily[0], { day: '2026-10-28', installs: 5, byVersion: { [OLD]: 5 } });
  assert.deepEqual(daily[1], { day: '2026-10-29', installs: 0, byVersion: {} });
  assert.deepEqual(daily.at(-7), { day: '2026-11-20', installs: 11, byVersion: { [NEW]: 5, [OLD]: 6 } });
  assert.deepEqual(daily.at(-1), { day: '2026-11-26', installs: 6, byVersion: { [NEW]: 6 } });
  assert.match(renderText(report()), /7d from 2026-11-20 +active 11 +newest 0\.16\.1 +share 54\.5%/);
});

test('same-day ties use numeric versions in either order, known beats unknown only on that day', t => {
  const { play, report } = pool(t);
  play(1, 5, 0, NEW);
  play(1, 5, 0, OLD);
  play(6, 5, 0, OLD);
  play(6, 5, 0, '0.016.01');
  play(1, 10, 0, undefined);
  play(11, 5, 1, '1.2.0');
  play(11, 5, 0, undefined);
  const { windows, daily } = report(2);
  assert.deepEqual(windows, [{ days: 2, from: '2026-11-25', installs: 15, byVersion: { [NEW]: 10, unknown: 5 },
    newest: '1.2.0', newestShare: 0 }]);
  assert.deepEqual(daily.at(-1).byVersion, { [NEW]: 10, unknown: 5 });
  assert.equal(report(1).windows[0].newestShare, 10 / 15);
});

test('only tracked games in the selected UTC days count, including Arena games but excluding run summaries', t => {
  const { play, report } = pool(t);
  play(1, 5, 2, undefined, 'arena');
  play(1, 10, 0, '3.0.0', 'arena_run');
  play(1, 10, -1, '4.0.0');
  play(11, 5, 3, '5.0.0');
  const r = report(3);
  assert.equal(r.daily.length, 3);
  assert.deepEqual(r.windows, [{ days: 3, from: '2026-11-24', installs: 5, byVersion: { unknown: 5 },
    newest: null, newestShare: null }]);
  assert.deepEqual(report(1).windows[0], { days: 1, from: '2026-11-26', installs: 0, byVersion: {}, newest: null, newestShare: null });
});

test('other takes the smallest listed version only when the small counts together fall short', t => {
  const { play, report } = pool(t);
  play(1, 14, 0, NEW);
  play(15, 5, 0, OLD);
  play(20, 3, 0, '0.8.0');
  play(23, 1, 0, undefined);
  const r = report();
  for (const row of [...r.windows, r.daily.at(-1)]) {
    assert.equal(row.installs, 23);
    assert.deepEqual(Object.entries(row.byVersion), [[NEW, 14], ['other', 9]]);
  }
  for (const w of r.windows) assert.equal(w.newestShare, 14 / 23);
  assert.match(renderText(r), /active 23 +newest 0\.16\.1 +share 60\.9%\n +0\.16\.1 +14\n +other +9/);

  play(24, 1, 0, '1.0.0');
  const w = report(1).windows[0];
  assert.deepEqual(Object.entries(w.byVersion), [[NEW, 14], [OLD, 5], ['other', 5]]);
  assert.equal(w.newest, '1.0.0');
  assert.equal(w.newestShare, null);
});

test('a folded newest version keeps its name but no share even when it has five installs', t => {
  const { play, report } = pool(t);
  play(1, 5, 0, NEW);
  play(6, 6, 0, undefined);
  play(12, 1, 0, OLD);
  const r = report(1);
  assert.deepEqual(r.windows[0].byVersion, { unknown: 6, other: 6 });
  assert.equal(r.windows[0].newestShare, null);
  const text = renderText(r);
  assert.match(text, /active 12 +newest 0\.16\.1 +share -/);
  assert.match(text, /folded into other/);
  assert.doesNotMatch(text, /0\.9\.0|%/);

  play(13, 1, 0, NEW);
  const tie = report(1).windows[0];
  assert.deepEqual(tie.byVersion, { [NEW]: 6, other: 7 });
  assert.equal(tie.newestShare, 6 / 13);
});

test('one to four installations show only a small total and no version counts or shares', t => {
  const { play, report } = pool(t);
  for (let i = 1; i <= 4; i++) {
    play(i, 1, 0, `1.0.${i}`);
    const r = report(1);
    for (const row of [r.windows[0], r.daily[0]]) {
      assert.equal(row.installs, '<5');
      assert.deepEqual(row.byVersion, {});
    }
    assert.equal(r.windows[0].newest, `1.0.${i}`);
    assert.equal(r.windows[0].newestShare, null);
  }
});

test('overlapping windows and individual days group independently', t => {
  const { play, report } = pool(t);
  play(1, 5, 0, NEW);
  play(6, 5, 1, NEW);
  play(11, 2, 2, NEW);
  const r = report(3);
  assert.deepEqual(r.daily.map(d => d.installs), ['<5', 5, 5]);
  assert.deepEqual(r.daily[0].byVersion, {});
  assert.equal(report(2).windows[0].installs, 10);
  assert.deepEqual(r.windows[0], { days: 3, from: '2026-11-24', installs: 12, byVersion: { [NEW]: 12 },
    newest: NEW, newestShare: 1 });
  assert.equal(report().windows[1].installs, 12);
});

test('generated daily and window counts sum to each exact total with every row at least five', t => {
  const { play, report } = pool(t);
  const sizes = [0, 1, 4, 5, 6];
  const totals = [];
  // Each day uses the first N installs, so a window contains exactly its largest daily population.
  for (const a of sizes) for (const b of sizes) for (const c of sizes) {
    const age = totals.length;
    play(1, a, age, NEW);
    play(1 + a, b, age, OLD);
    play(1 + a + b, c, age, undefined);
    totals.push(a + b + c);
  }
  function check(row, total) {
    if (total > 0 && total < 5) {
      assert.equal(row.installs, '<5');
      assert.deepEqual(row.byVersion, {});
      return;
    }
    assert.equal(row.installs, total);
    const counts = Object.values(row.byVersion);
    assert.ok(counts.every(n => Number.isInteger(n) && n >= 5));
    assert.equal(counts.reduce((sum, n) => sum + n, 0), total);
  }
  const r = report(totals.length);
  r.daily.forEach((row, i) => check(row, totals.at(-1 - i)));
  for (const w of [...report().windows, ...r.windows]) check(w, Math.max(...totals.slice(0, w.days)));
});

test('a committed forget removes that installation from the next report including older days', async t => {
  const { store, dir, play } = pool(t);
  play(1, 5, 0, NEW);
  play(1, 5, 6, OLD);
  const reader = openInstallsPool(dir);
  t.after(() => reader.close());
  const read = () => buildInstalls(reader, { today: T, days: 7 });
  assert.equal(read().windows[0].installs, 5);
  assert.deepEqual(await forgetEvents({ iid: iid(1) }, store, result => result), { ok: true, deleted: 2 });
  const r = read();
  assert.equal(r.windows[0].installs, '<5');
  assert.equal(r.windows[0].newestShare, null);
  assert.deepEqual(r.daily.map(d => d.installs), ['<5', 0, 0, 0, 0, 0, '<5']);
});

test('one indexed day range, without a temporary sort', t => {
  const { db } = pool(t);
  const plan = db.prepare('EXPLAIN QUERY PLAN ' + GAMES).all({ from: T - 29, to: T });
  assert.equal(plan.length, 1);
  assert.match(plan[0].detail, /SEARCH e USING INDEX e_by_day/);
});

test('both CLI formats read committed WAL games only, with no identifiers or other record fields', t => {
  const { dir, play, db } = pool(t, Math.floor(Date.now() / 86_400_000));
  play(1, 8, 2, NEW);
  play(9, 1, 2, OLD);
  db.exec('BEGIN IMMEDIATE');
  play(9, 5, 2, '9.9.9');
  const json = command('--data', dir, '--days', '5', '--format', 'json');
  const text = command('--data', dir);
  db.exec('ROLLBACK');
  for (const result of [json, text]) {
    assert.equal(result.status, 0, result.stderr);
    assert.equal(result.stderr, '');
    assert.doesNotMatch(result.stdout, /[a-f0-9]{32}|iid|HiddenDeck|9\.9\.9/);
  }
  const r = JSON.parse(json.stdout);
  assert.equal(r.daily.length, 5);
  assert.equal(r.windows.length, 1);
  assert.equal(r.windows[0].installs, 9);
  assert.deepEqual(r.windows[0].byVersion, { other: 9 });
  assert.equal(r.windows[0].newestShare, null);
  assert.equal(text.stdout.match(/d from /g).length, 3);
  assert.match(text.stdout, /active 9 +newest 0\.16\.1 +share -\n +other +9/);
  assert.doesNotMatch(text.stdout, /0\.9\.0/);
});

test('live and stopped connections reject writes and leave no new files', t => {
  const { dir, store, play } = pool(t);
  play(1, 5, 0, OLD);
  for (const live of [true, false]) {
    if (!live) store.close();
    const before = fs.readdirSync(dir);
    const db = openInstallsPool(dir);
    try {
      assert.equal(buildInstalls(db, { today: T }).windows[0].installs, 5);
      assert.throws(() => db.exec('DELETE FROM e'), e => e.errcode === 8);
    } finally { db.close(); }
    const result = command('--data', dir);
    assert.equal(result.status, 0, result.stderr);
    assert.deepEqual(fs.readdirSync(dir), before);
  }
});

test('a missing pool or incomplete WAL fails without creating files', t => {
  const dir = folder(t);
  const missing = command('--data', dir);
  assert.equal(missing.status, 1);
  assert.equal(missing.stdout, '');
  assert.deepEqual(JSON.parse(missing.stderr), { ok: false, error: 'pool_missing' });
  assert.deepEqual(fs.readdirSync(dir), []);
  fs.writeFileSync(path.join(dir, 'pool.sqlite'), '');
  fs.writeFileSync(path.join(dir, 'pool.sqlite-wal'), '');
  const incomplete = command('--data', dir);
  assert.equal(incomplete.status, 1);
  assert.equal(JSON.parse(incomplete.stderr).error, 'pool_incomplete');
  assert.equal(fs.existsSync(path.join(dir, 'pool.sqlite-shm')), false);
});

test('bad arguments print only usage on stderr', () => {
  for (const args of [[], ['--data'], ['--data', 'd', '--format', 'csv'], ['--data', 'd', '--days', '181'],
    ['--data', 'd', '--days', '0'], ['--data', 'd', '--days', '2.5'], ['--data', 'd', '--iid', 'private']]) {
    const bad = command(...args);
    assert.equal(bad.status, 1);
    assert.equal(bad.stdout, '');
    assert.equal(JSON.parse(bad.stderr).error, 'usage');
    assert.match(JSON.parse(bad.stderr).usage, /installs\.mjs --data/);
    assert.doesNotMatch(bad.stderr, /private/);
  }
});
