-- Base Battlegrounds data for /v1/meta: one JSON document split into numbered chunks.
-- Hearthpulse ships the table empty. The Node service can populate it via node/import-meta.mjs.
-- /v1/meta answers 503 "meta not imported" until rows from a source we may use are added.
CREATE TABLE IF NOT EXISTS meta (seq INTEGER PRIMARY KEY, body TEXT NOT NULL);
