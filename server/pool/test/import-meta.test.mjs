import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import path from 'node:path';
import test from 'node:test';
import { setup } from './capture-fixture.mjs';
import { fixtureFile, fixtureTime, slices } from './meta-fixture.mjs';
import { buildMeta } from '../node/base-meta.mjs';
import { run } from '../node/import-meta.mjs';

function local(f, source) {
  const endpoint = new URL(f.pool.url);
  return {
    env: { POOL_OPERATOR_TOKEN: 'test-operator', POOL_PORT: endpoint.port },
    fetchImpl: async (url, opts) => {
      const u = new URL(url);
      assert.equal(opts.redirect, 'error');
      if (u.origin === endpoint.origin) return fetch(url, opts);
      assert.equal(u.origin, 'https://api.kolodahearthstone.com');
      assert.equal(opts.headers.authorization, undefined);
      const top = Number(u.searchParams.get('mmr').split('_')[1] ?? 100);
      if (u.pathname === '/api/bg/heroes') return Response.json(source.heroes[top]);
      if (u.pathname === '/v1/battlegrounds/heroes/compositions') return Response.json(source.compositions);
      assert.equal(u.pathname, '/v1/battlegrounds/minions/stats');
      assert.equal(u.searchParams.get('period'), 'CURRENT_BATTLEGROUNDS_PATCH');
      assert.equal(u.searchParams.get('limit'), '500');
      return Response.json(source.minions[top]);
    },
  };
}

const start = t => setup(t, { operatorToken: 'test-operator' });
const apply = f => ['--apply', '--data', f.dataDir];
const read = f => fetch(f.pool.url + '/v1/meta');
const chunks = f => f.pool.store.sqlite.prepare('SELECT seq,body FROM meta ORDER BY seq').all();

test('dry run produces the exact ParseMeta fixture, with no writes to the pool', async t => {
  const f = await start(t), out = path.join(f.dataDir, 'out.json');
  const options = { ...local(f, slices()), now: fixtureTime };
  assert.equal((await run([], options)).mode, 'dry-run');
  const report = await run(['--out', out], options);
  assert.equal(report.bytes, readFileSync(out).length);
  assert.equal(readFileSync(out, 'utf8'), readFileSync(fixtureFile, 'utf8').trim());
  assert.deepEqual(chunks(f), []);
  await assert.rejects(run(['--clear'], options), /usage/);
  await assert.rejects(run(['--apply'], options), /usage/);
  await assert.rejects(run(['--data', f.dataDir], options), /usage/);
});

test('thin hero rows are omitted, and the oldest hero slice dates the fallback', () => {
  const s = slices();
  s.heroes[1].fetched_at = '2026-12-25T09:00:00Z';
  Object.assign(s.heroes[1].heroes[0], { avg_placement: null, placement_distribution: [] });
  const doc = buildMeta(s, fixtureTime);
  assert.equal(doc.updated, '2026-12-25T09:00:00.000Z');
  assert.equal(doc.heroes[1].length, 29);
  assert.deepEqual(doc.heroes[50][0], ['BG_HERO_1', 0, 10000, 2614, 4.1, 0.6, 0.2]);
  assert.deepEqual(Object.keys(doc).sort(), ['heroes', 'pickUnit', 'slices', 'source', 'updated']);
});

test('refuse mixed, unknown, missing and forbidden sources including nested unused rows', () => {
  for (const change of [
    s => { s.heroes[50].list_source_id = 'other'; },
    s => { delete s.heroes[50].list_source_id; },
    s => { s.heroes[20].source.api_url = 'https://example.org/'; },
    s => { s.heroes[5].heroes[0].source = 'HSReplay + FiReStoNe'; },
    s => { s.minions[50].meta.source_id = 'firestone_battlegrounds_minion_stats'; },
    s => { s.minions[100].data[0].source_id = 'other'; },
    s => { s.compositions.data[0].compositions[0].url = 'https://static.zerotoheroes.com'; },
    s => { s.compositions.meta.tribes_source_id = 'unknown'; },
  ]) {
    const s = slices();
    change(s);
    assert.throws(() => buildMeta(s, fixtureTime), /source|slice/);
  }
});

test('stale, malformed, missing, empty, partial or failed fetches leave the last publication intact', async t => {
  const f = await start(t), now = Date.now();
  await run(apply(f), local(f, slices(now)));
  const before = chunks(f), out = path.join(f.dataDir, 'out.json');
  for (const change of [
    s => { s.heroes[50].heroes.pop(); },
    s => { s.heroes[5].heroes[0].avg_placement = 9; },
    s => { s.heroes[1].stale = true; },
    s => { s.heroes[1].filters.mmr_percentile = 'TOP_5_PERCENT'; },
    s => { s.heroes[20].heroes[0].id = 'BG_HERO_2'; },
    s => { s.minions[50].meta.offset = 10; },
    s => { s.minions[100].meta.cached_after_failure = true; },
    s => { s.minions[20].data.pop(); },
    s => { s.compositions.meta.fetched_at = '2020-01-01T10:00:00Z'; },
    s => { s.compositions.meta.stale = true; },
    s => { s.compositions.meta.count = 0; s.compositions.data = []; },
  ]) {
    const source = slices(now);
    change(source);
    await assert.rejects(run(apply(f), local(f, source)), /meta_/);
    assert.deepEqual(chunks(f), before);
  }
  const error = local(f, slices(now)), request = error.fetchImpl;
  error.fetchImpl = (url, opts) => url.includes('compositions') ? new Response('', { status: 503 }) : request(url, opts);
  await assert.rejects(run(apply(f), error), /HTTP 503/);
  await assert.rejects(run(['--out', out], error), /HTTP 503/);
  assert.equal(existsSync(out), false);
  assert.deepEqual(chunks(f), before);
});

test('real service: 503 to 200, chunk order, idempotence, rollback, cache invalidation, restart and clear', async t => {
  const f = await start(t), now = Date.now(), source = slices(now, 120), opts = local(f, source);
  const empty = await read(f);
  assert.equal(empty.status, 503);
  assert.deepEqual(await empty.json(), { error: 'meta not imported' });
  assert.equal((await run(apply(f), opts)).changed, true);
  const rows = chunks(f);
  assert.ok(rows.length > 1);
  const first = await read(f);
  assert.equal(first.status, 200);
  assert.equal(first.headers.get('cache-control'), 'public, max-age=1800');
  assert.equal(await first.text(), rows.map(r => r.body).join(''));
  assert.equal((await run(apply(f), opts)).changed, false);
  assert.deepEqual(chunks(f), rows);
  await assert.rejects(run(apply(f), local(f, slices(now, 90))), /shrank/);
  await assert.rejects(run(apply(f), local(f, slices(now - 1000, 120))), /regressed/);
  const db = f.pool.store.sqlite;
  db.exec("CREATE TRIGGER broken BEFORE INSERT ON meta WHEN NEW.seq = 1 BEGIN SELECT RAISE(ABORT, 'test'); END");
  source.heroes[50].heroes[0].avg_placement = 4.2;
  await assert.rejects(run(apply(f), opts), /temporarily_unavailable/);
  assert.deepEqual(chunks(f), rows);
  db.exec('DROP TRIGGER broken');
  assert.equal((await run(apply(f), opts)).changed, true);
  assert.deepEqual(await (await read(f)).json(), buildMeta(source));
  await f.restart();
  assert.deepEqual(await (await read(f)).json(), buildMeta(source));
  await run([...apply(f), '--clear'], local(f, {}));
  assert.equal((await read(f)).status, 503);
  assert.deepEqual(chunks(f), []);
});

test('operator only, matching data root and strict revalidation at the writer', async t => {
  const f = await start(t);
  const post = (body, authorization) => fetch(f.pool.url + '/v1/operator/meta', {
    method: 'POST', headers: { authorization }, body: JSON.stringify(body),
  });
  const payload = { dataDir: f.dataDir, action: 'replace', doc: buildMeta(slices(Date.now())) };
  assert.equal((await post(payload, 'Bearer wrong')).status, 403);
  const token = 'Bearer test-operator';
  assert.equal((await post({ ...payload, dataDir: '/' }, token)).status, 400);
  assert.equal((await post({ ...payload, doc: null }, token)).status, 400);
  payload.doc.heroes[50][0][1] = 100;
  assert.equal((await post(payload, token)).status, 422);
  payload.doc.heroes[50][0][1] = 0;
  payload.doc.heroes[1][0][0] = 'Firestone';
  assert.equal((await post(payload, token)).status, 422);
  assert.deepEqual(chunks(f), []);
});

test('older apps cannot mistake the fallback for player data, even on a cache hit', async t => {
  const f = await start(t);
  await run(apply(f), local(f, slices(Date.now())));
  const url = f.pool.url + '/v1/meta';
  const client = { headers: { 'user-agent': 'Hearthpulse/0.16.1' } };
  const doc = await (await fetch(url)).json();
  const old = await fetch(url, client);
  assert.equal(old.status, 200);
  assert.equal(old.headers.get('vary'), 'User-Agent');
  assert.deepEqual(await old.json(), { fallback: doc });
  assert.deepEqual(await (await fetch(url + '?fallback=heroes', client)).json(), doc);
  assert.deepEqual(await (await fetch(url)).json(), doc);
});
