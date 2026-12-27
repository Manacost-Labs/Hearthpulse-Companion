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
const iid = n => n.toString(16).padStart(32, 'a');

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
      const id = (++serial).toString(16).padStart(32, 'b');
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

test('complement suppression withholds totals and shares in every window, day and text output', t => {
  const { play, report } = pool(t);
  play(1, 8, 0, NEW);
  play(9, 1, 0, OLD);
  const r = report();
  for (const w of [...r.windows, r.daily.at(-1)]) {
    assert.equal(w.installs, null);
    assert.deepEqual(w.byVersion, { [NEW]: 8, [OLD]: '<5' });
  }
  for (const w of r.windows) assert.equal(w.newestShare, null);
  const text = renderText(r);
  assert.equal(text.match(/active - +newest 0\.16\.1 +share -/g).length, 3);
  assert.match(text, /0\.9\.0 +<5/);
  assert.doesNotMatch(text, /active 9|%/);
  play(10, 4, 0, '1.0.0');
  const w = report(1).windows[0];
  assert.deepEqual([w.installs, w.byVersion['1.0.0'], w.newestShare], [null, '<5', null]);
});

test('four populated versions cannot be combined with a total below five to identify four singletons', t => {
  const { play, report } = pool(t);
  for (let i = 1; i <= 4; i++) play(i, 1, 0, `1.0.${i}`);
  const r = report(1);
  for (const row of [r.windows[0], r.daily[0]]) {
    assert.equal(row.installs, null);
    assert.deepEqual(Object.values(row.byVersion), Array(4).fill('<5'));
  }
});

test('a larger window minus a day or shorter window cannot give a suppressed version count', t => {
  const { play, report } = pool(t);
  play(1, 5, 0, NEW);
  play(6, 5, 1, NEW);
  play(11, 2, 2, NEW);
  const r = report(3);
  assert.deepEqual(r.daily.map(d => d.installs), ['<5', 5, 5]);
  assert.deepEqual(r.daily[0].byVersion, { [NEW]: '<5' });
  assert.equal(report(2).windows[0].installs, 10);
  assert.deepEqual(r.windows[0], { days: 3, from: '2026-11-24', installs: null, byVersion: { [NEW]: null },
    newest: NEW, newestShare: null });
  assert.equal(report().windows[1].installs, null);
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
  assert.equal(r.windows[0].installs, null);
  assert.deepEqual(r.windows[0].byVersion, { [NEW]: 8, [OLD]: '<5' });
  assert.equal(text.stdout.match(/d from /g).length, 3);
  assert.match(text.stdout, /0\.9\.0 +<5/);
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
