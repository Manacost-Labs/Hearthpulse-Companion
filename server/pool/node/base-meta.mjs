// The only base format this operator can publish. See docs/bg-meta-sources.md for the two client merges.
import { exact, fail, int, object, parseJson } from './validation.mjs';

export const HEROES = [50, 20, 5, 1];
export const MINIONS = [100, 50, 20];
export const PERIOD = 'CURRENT_BATTLEGROUNDS_PATCH';
export const mmr = top => top === 100 ? 'ALL' : `TOP_${top}_PERCENT`;
const HERO_SOURCE = 'hsreplay_battlegrounds_heroes';
const MINION_SOURCE = 'hsreplay_battlegrounds_minion_stats';
const COMP_SOURCE = 'hsreplay_battlegrounds_hero_details';
const TRIBE_SOURCE = 'hsreplay_battlegrounds_compositions';
const check = (ok, code) => { if (!ok) fail(422, 'meta_' + code); };
const placement = x => Number.isFinite(x) && x >= 1 && x <= 8;
const share = x => Number.isFinite(x) && x >= 0 && x <= 1;
const card = id => typeof id === 'string' && /^[a-z0-9_]{1,80}$/i.test(id);
const noForbidden = value => check(!/firestone|zerotoheroes/i.test(JSON.stringify(value)), 'forbidden_source');

function unique(rows, key, count, label) {
  check(Array.isArray(rows) && rows.length === count && count > 0, label + '_count');
  const ids = rows.map(r => r?.[key]);
  check(ids.every(card) && new Set(ids).size === count, label + '_ids');
}

// Even ignored fields (nested detail, source URL, etc.) must not name a forbidden provider.
function provenance(value, expected) {
  noForbidden(value);
  function visit(o) {
    if (!o || typeof o !== 'object') return;
    for (const [k, v] of Object.entries(o)) {
      if (/^(source(_id)?|site|list_source_id)$/i.test(k) && !object(v)) {
        check(v === expected || v === 'hsreplay', 'source');
      }
      visit(v);
    }
  }
  visit(value);
}

function compactHero(row) {
  // A thin high-MMR row has no placement and an empty distribution. Leave it out as the app does.
  const dist = row.placement_distribution;
  if (row.avg_placement === null && Array.isArray(dist) && !dist.length) return [];
  check(placement(row.avg_placement) && Array.isArray(dist) && dist.length === 8, 'hero_placement');
  const points = dist.map(p => {
    check(typeof p === 'string' && /^\d{1,3}(\.\d{1,2})?%$/.test(p), 'hero_distribution');
    return Math.round(Number.parseFloat(p) * 100);
  });
  // Each of eight independently rounded percentages can be off by half a basis point.
  check(points.every(p => p <= 10000) && Math.abs(points.reduce((a, b) => a + b) - 10000) <= 4, 'hero_distribution');
  const pick = row.pick_rate_value;
  check(Number.isFinite(pick) && pick >= 0 && pick <= 100 && Math.abs(pick * 100 - Math.round(pick * 100)) < 1e-6, 'hero_pick');
  // ParseMeta divides slots 3/2. Encode the published share as basis points, never a sample in slot 1.
  return [[row.id, 0, 10000, Math.round(pick * 100), row.avg_placement,
    Math.min(1, points.slice(0, 4).reduce((a, b) => a + b) / 10000), points[0] / 10000]];
}

export function buildMeta({ heroes, minions, compositions }, now = Date.now()) {
  const slices = {}, rows = {}, rejected = [];
  function record(label, meta, usable, source) {
    const time = Date.parse(meta.fetched_at);
    check(Number.isFinite(time) && /(?:Z|[+-]\d\d:\d\d)$/.test(meta.fetched_at), label + '_date');
    slices[label] = { source, at: new Date(time).toISOString(), count: meta.count, usable };
    if (meta.stale !== false && !(label === 'heroes50' && meta.stale === undefined)) rejected.push(label + '_stale');
    if (meta.cached_after_failure || meta.fresh_candidate_published === false) rejected.push(label + '_failed_refresh');
  }
  for (const top of HEROES) {
    const s = heroes[top], label = 'heroes' + top;
    provenance(s, HERO_SOURCE);
    check(s.type === 'bg_heroes' && s.mode === 'solo' && s.filters?.mmr_percentile === mmr(top)
      && s.filters.time_range === PERIOD && s.source?.backend === 'hsreplay_json_api', label + '_slice');
    // Only the scheduled list names an id. On-demand lists attest their origin with backend + HSReplay API URL.
    if (top === 50) check(s.list_source_id === HERO_SOURCE, label + '_source');
    else {
      const url = new URL(s.source.api_url);
      check(url.origin === 'https://hsreplay.net' && url.pathname === '/api/v1/battlegrounds/heroes/'
        && url.searchParams.get('BattlegroundsMMRPercentile') === mmr(top)
        && url.searchParams.get('BattlegroundsTimeRange') === PERIOD, label + '_source');
    }
    unique(s.heroes, 'id', s.count, label);
    rows[top] = s.heroes.flatMap(compactHero);
    record(label, s, rows[top].length, HERO_SOURCE);
  }
  // Required coverage checks only. The client already has the minion samples and the hero-family breakdown.
  for (const top of MINIONS) {
    const { meta, data } = minions[top], label = 'minions' + top;
    provenance(minions[top], MINION_SOURCE);
    check(meta.source_id === MINION_SOURCE && meta.offset === 0 && meta.limit === 500
      && (meta.mmr === undefined || meta.mmr === mmr(top))
      && (meta.time_range === undefined || meta.time_range === PERIOD), label + '_slice');
    unique(data, 'card_id', meta.count, label);
    let usable = 0;
    for (const { normal } of data) {
      if (normal?.games_with_minion === 0 && normal.avg_placement_with === null) continue;
      check(int(normal?.games_with_minion, 1, 2147483647) && placement(normal.avg_placement_with), label + '_row');
      usable++;
    }
    record(label, meta, usable, MINION_SOURCE);
  }
  provenance(compositions, COMP_SOURCE);
  const { meta, data } = compositions;
  check(meta.source_id === COMP_SOURCE && meta.tribes_source_id === TRIBE_SOURCE
    && meta.mmr === mmr(50) && meta.time_range === PERIOD, 'compositions_slice');
  unique(data, 'id', meta.count, 'compositions');
  const roster = new Set(heroes[50].heroes.map(h => h.id));
  check(data.length === roster.size && data.every(h => roster.has(h.id)), 'compositions_roster');
  let families = 0;
  for (const hero of data) {
    check(Array.isArray(hero.compositions) && hero.compositions.length > 0, 'compositions_empty');
    for (const c of hero.compositions) {
      check(int(c.composition_id, 1) && int(c.num_games, 1, 2147483647) && placement(c.avg_placement), 'compositions_row');
      families++;
    }
  }
  record('compositions', meta, families, COMP_SOURCE);
  const updated = HEROES.map(top => slices['heroes' + top].at).sort()[0];
  const doc = { updated, source: HERO_SOURCE, pickUnit: 'basisPoints', heroes: rows, slices };
  const report = { slices, bytes: Buffer.byteLength(JSON.stringify(doc)) };
  if (rejected.length) fail(422, 'meta_unavailable', { rejected, ...report });
  validateMeta(doc, now);
  return doc;
}

const labels = [...HEROES.map(t => 'heroes' + t), ...MINIONS.map(t => 'minions' + t), 'compositions'];
function validateMeta(doc, now) {
  noForbidden(doc);
  check(exact(doc, ['updated', 'source', 'pickUnit', 'heroes', 'slices']) && doc.source === HERO_SOURCE
    && doc.pickUnit === 'basisPoints' && exact(doc.heroes, HEROES) && exact(doc.slices, labels), 'format');
  for (const name of labels) {
    const s = doc.slices[name];
    const hero = name.startsWith('heroes'), minion = name.startsWith('minions');
    check(exact(s, ['source', 'at', 'count', 'usable']) && s.source === (hero ? HERO_SOURCE : minion ? MINION_SOURCE : COMP_SOURCE)
      && int(s.count, minion ? 100 : 30, 500)
      && int(s.usable, minion ? 100 : hero ? 10 : s.count, name === 'compositions' ? 50000 : s.count), name + '_coverage');
    const time = Date.parse(s.at);
    check(Number.isFinite(time) && new Date(time).toISOString() === s.at && time <= now + 300_000
      && now - time <= 48 * 3600_000, name + '_stale');
  }
  check(doc.slices.compositions.count === doc.slices.heroes50.count, 'compositions_count');
  check(doc.updated === HEROES.map(top => doc.slices['heroes' + top].at).sort()[0], 'updated');
  for (const top of HEROES) {
    const rows = doc.heroes[top];
    unique(rows, 0, doc.slices['heroes' + top].usable, 'heroes' + top);
    for (const row of rows) {
      check(Array.isArray(row) && row.length === 7 && row[1] === 0 && row[2] === 10000 && int(row[3], 0, 10000)
        && placement(row[4]) && share(row[5]) && share(row[6]) && row[6] <= row[5], 'hero_row');
    }
  }
}

// Called inside the service queue. Check the previous publication under the same lock as the replacement.
export function replaceMeta(db, doc, now = Date.now()) {
  if (doc !== null) validateMeta(doc, now);
  const body = doc === null ? '' : JSON.stringify(doc);
  db.exec('BEGIN IMMEDIATE');
  try {
    const previous = db.prepare('SELECT body FROM meta ORDER BY seq').all().map(row => row.body).join('');
    if (body && previous) {
      const old = parseJson(previous);
      for (const [name, s] of Object.entries(doc.slices)) {
        const before = old.slices?.[name];
        check(before && s.at >= before.at, name + '_regressed');
        check(s.count >= before.count * 0.8 && s.usable >= before.usable * 0.8, name + '_shrank');
      }
    }
    if (previous !== body) {
      db.exec('DELETE FROM meta');
      const insert = db.prepare('INSERT INTO meta(seq,body) VALUES(?,?)');
      // Only ASCII keys, validated card ids and numbers. Bound parameters keep the statement itself constant.
      const size = 16 * 1024;
      for (let i = 0; i < body.length; i += size) insert.run(i / size, body.slice(i, i + size));
    }
    db.exec('COMMIT');
    return { changed: previous !== body, bytes: body.length };
  } catch (e) {
    db.exec('ROLLBACK');
    throw e;
  }
}
