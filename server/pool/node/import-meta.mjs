import { writeFileSync } from 'node:fs';
import path from 'node:path';
import { parseArgs } from 'node:util';
import { buildMeta, HEROES, MINIONS, mmr, PERIOD } from './base-meta.mjs';
import { parseJson } from './validation.mjs';

// One complete solo refresh, in the same slices as HearthpulseData. No site lists or per-hero calls.
const API = 'https://api.kolodahearthstone.com';
export async function fetchSlices(fetchImpl = fetch) {
  async function get(route) {
    const response = await fetchImpl(API + route, {
      redirect: 'error', signal: AbortSignal.timeout(40_000), headers: { 'user-agent': 'Hearthpulse-Pool/Meta' },
    });
    if (response.status !== 200) throw new Error(`${route}: HTTP ${response.status}`);
    return parseJson(await response.text());
  }
  const heroes = {}, minions = {};
  for (const top of HEROES) heroes[top] = await get(`/api/bg/heroes?mode=solo&mmr=${mmr(top)}`);
  for (const top of MINIONS) minions[top] = await get(`/v1/battlegrounds/minions/stats?mmr=${mmr(top)}&period=${PERIOD}&limit=500`);
  const compositions = await get('/v1/battlegrounds/heroes/compositions?mmr=TOP_50_PERCENT');
  return { heroes, minions, compositions };
}

export async function run(argv, { env = process.env, fetchImpl = fetch, now } = {}) {
  const { values: { apply, data, out, clear } } = parseArgs({ args: argv, options: {
    apply: { type: 'boolean' }, data: { type: 'string' }, out: { type: 'string' }, clear: { type: 'boolean' },
  } });
  if (apply ? !data || !path.isAbsolute(data) || out !== undefined : data !== undefined || clear || out === '')
    throw new Error('usage: [--out NEW.json] OR --apply --data /absolute/pool/dir [--clear]');
  const port = Number(env.POOL_PORT ?? 3181);
  if (apply && (!env.POOL_OPERATOR_TOKEN || !Number.isInteger(port) || port < 1 || port > 65535))
    throw new Error('operator_configuration_missing');
  const doc = clear ? null : buildMeta(await fetchSlices(fetchImpl), now);
  const bytes = doc ? Buffer.byteLength(JSON.stringify(doc)) : 0;
  if (out) writeFileSync(out, JSON.stringify(doc), { mode: 0o600, flag: 'wx' });
  let changed;
  if (apply) {
    // Never open the service's database beside it. The data root is an assertion, never a path for the server to open.
    const response = await fetchImpl(`http://127.0.0.1:${port}/v1/operator/meta`, {
      method: 'POST', redirect: 'error', signal: AbortSignal.timeout(30_000),
      headers: { authorization: `Bearer ${env.POOL_OPERATOR_TOKEN}`, 'content-type': 'application/json' },
      body: JSON.stringify({ dataDir: path.resolve(data), action: clear ? 'clear' : 'replace', doc }),
    });
    const answer = await response.json();
    if (response.status !== 200 || answer.ok !== true || answer.bytes !== bytes)
      throw new Error('apply_failed_' + (answer.error ?? response.status));
    changed = answer.changed;
  }
  return { ok: true, mode: clear ? 'clear' : apply ? 'apply' : 'dry-run', bytes, changed, updated: doc?.updated, slices: doc?.slices };
}

if (import.meta.main) {
  try { console.log(JSON.stringify(await run(process.argv.slice(2)))); }
  catch (e) {
    console.error(JSON.stringify({ ok: false, error: e.code ?? e.message, ...e.details }));
    process.exitCode = 1;
  }
}
