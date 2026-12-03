-- Schema version 3, for a new database. WalkRepository.EnsureCreated migrates older databases.
CREATE TABLE IF NOT EXISTS walks (
    id                 INTEGER PRIMARY KEY,
    started_at         TEXT NOT NULL,
    ended_at           TEXT NULL,
    elapsed_sec        INTEGER,
    distance_m         REAL,
    steps              INTEGER,
    kcal               REAL,
    last_active_at     TEXT NULL,
    offset_elapsed_sec INTEGER NOT NULL DEFAULT 0,
    offset_distance_m  REAL NOT NULL DEFAULT 0,
    offset_steps       INTEGER NOT NULL DEFAULT 0,
    offset_kcal        REAL NOT NULL DEFAULT 0,
    end_reason         TEXT NULL,
    pad_address        INTEGER NULL
);

CREATE TABLE IF NOT EXISTS samples (
    walk_id     INTEGER REFERENCES walks(id) ON DELETE CASCADE,
    at          TEXT,
    speed_kmh   REAL,
    elapsed_sec INTEGER,
    distance_m  REAL,
    steps       INTEGER,
    kcal        REAL
);

CREATE INDEX IF NOT EXISTS ix_walks_started_at ON walks(started_at);
CREATE INDEX IF NOT EXISTS ix_samples_walk_at ON samples(walk_id, at);
