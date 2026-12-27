// Rebuild the cross-language fixture from the checkout root with node server/pool/test/meta-fixture.mjs.
import { writeFileSync } from 'node:fs';
import { buildMeta } from '../node/base-meta.mjs';

export const fixtureFile = new URL('../../../tests/Hearthpulse.Tests/Fixtures/BgMeta/pool-base.json', import.meta.url);
export const fixtureTime = Date.parse('2026-12-25T10:00:00Z');

export function slices(now = fixtureTime, count = 30) {
  const period = 'CURRENT_BATTLEGROUNDS_PATCH', heroes = {}, minions = {};
  const common = { fetched_at: new Date(now).toISOString(), stale: false };
  for (const top of [50, 20, 5, 1]) {
    const mmr = `TOP_${top}_PERCENT`;
    const source = { backend: 'hsreplay_json_api' };
    if (top !== 50) source.api_url = 'https://hsreplay.net/api/v1/battlegrounds/heroes/?BattlegroundsMMRPercentile='
      + mmr + '&BattlegroundsTimeRange=' + period + '&format=json';
    heroes[top] = {
      ...common, type: 'bg_heroes', mode: 'solo', count, source,
      filters: { mmr_percentile: mmr, time_range: period },
      heroes: Array.from({ length: count }, (_, i) => ({
        id: 'BG_HERO_' + (i + 1), avg_placement: 4.1, pick_rate_value: 26.14,
        placement_distribution: ['20%', '10%', '10%', '20%', '10%', '10%', '10%', '10%'],
      })),
    };
    if (top === 50) heroes[top].list_source_id = 'hsreplay_battlegrounds_heroes';
  }
  for (const top of [100, 50, 20]) {
    minions[top] = {
      meta: { ...common, source_id: 'hsreplay_battlegrounds_minion_stats', count: 100, offset: 0, limit: 500 },
      data: Array.from({ length: 100 }, (_, i) => ({
        card_id: 'BG_CARD_' + i, normal: { avg_placement_with: 4, games_with_minion: 1000 },
      })),
    };
  }
  const compositions = {
    meta: { ...common, source_id: 'hsreplay_battlegrounds_hero_details', tribes_source_id: 'hsreplay_battlegrounds_compositions',
      count, mmr: 'TOP_50_PERCENT', time_range: period },
    data: heroes[50].heroes.map(({ id }) => ({ id, compositions: [{ composition_id: 2, num_games: 40, avg_placement: 3.9 }] })),
  };
  return { heroes, minions, compositions };
}

if (import.meta.main) writeFileSync(fixtureFile, JSON.stringify(buildMeta(slices(), fixtureTime)) + '\n');
