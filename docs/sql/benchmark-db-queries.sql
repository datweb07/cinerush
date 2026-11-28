-- ============================================================================
-- CineRush Phase 5: 100,000-Row Benchmark Seed & EXPLAIN (ANALYZE, BUFFERS)
-- Run against local Docker PostgreSQL:
--   docker exec -i cinerush-postgres psql -U cinerush -d cinerush < docs/sql/benchmark-db-queries.sql
-- ============================================================================

-- 1. Seed 100,000 synthetic movies (tagged with slug prefix 'bench-100k-' for easy cleanup)
INSERT INTO movies (
    id, title, slug, synopsis, director, cast_list,
    duration_minutes, release_date, status, rating_label, created_at
)
SELECT
    gen_random_uuid(),
    CASE
        WHEN g % 5000 = 0 THEN 'Interstellar Chronicles Part ' || g
        WHEN g % 2500 = 0 THEN 'Saigon Midnight Runner ' || g
        ELSE 'Cinema Feature Film #' || g || ' Episode ' || (g % 97)
    END,
    'bench-100k-' || g,
    'Synthetic benchmark synopsis for performance analysis of full-text search and pagination #' || g,
    'Director ' || (g % 500),
    'Actor Alpha ' || (g % 1000) || ', Actor Beta ' || (g % 750),
    90 + (g % 90),
    DATE '2000-01-01' + ((g % 9500)::int),
    CASE WHEN g % 3 = 0 THEN 'NowShowing' ELSE 'Archived' END,
    'T13',
    NOW() - ((g % 1000) || ' minutes')::interval
FROM generate_series(1, 100000) AS g
ON CONFLICT (slug) DO NOTHING;

ANALYZE movies;

-- 2A. Search BEFORE: Naive ILIKE across unindexed text columns (Sequential Scan)
EXPLAIN (ANALYZE, BUFFERS)
SELECT id, title, director, release_date
FROM movies
WHERE title ILIKE '%Interstellar%'
   OR director ILIKE '%Interstellar%'
   OR cast_list ILIKE '%Interstellar%'
ORDER BY release_date DESC, id DESC
LIMIT 12;

-- 2B. Search AFTER: PostgreSQL Full-Text Search GIN index (search_vector)
EXPLAIN (ANALYZE, BUFFERS)
SELECT id, title, director, release_date
FROM movies
WHERE search_vector @@ plainto_tsquery('simple', 'Interstellar')
ORDER BY release_date DESC, id DESC
LIMIT 12;

-- 2C. Search AFTER (Fuzzy / Typo): pg_trgm GIN index on title
EXPLAIN (ANALYZE, BUFFERS)
SELECT id, title, similarity(title, 'Interstelar') AS sim
FROM movies
WHERE title % 'Interstelar'
ORDER BY sim DESC
LIMIT 12;

-- 3A. Pagination BEFORE: Deep OFFSET 50,000 (scans & discards 50k rows)
EXPLAIN (ANALYZE, BUFFERS)
SELECT id, title, release_date
FROM movies
WHERE status = 'NowShowing'
ORDER BY release_date DESC, id DESC
OFFSET 25000 LIMIT 12;

-- 3B. Pagination AFTER: Keyset (Cursor) Seek using composite index (status, release_date DESC, id DESC)
EXPLAIN (ANALYZE, BUFFERS)
SELECT id, title, release_date
FROM movies
WHERE status = 'NowShowing'
  AND (release_date, id) < (DATE '2015-01-01', 'ffffffff-ffff-ffff-ffff-ffffffffffff'::uuid)
ORDER BY release_date DESC, id DESC
LIMIT 12;

-- ============================================================================
-- 4. CLEANUP (run manually after finishing Benchmark #4 & #5):
--    DELETE FROM movies WHERE slug LIKE 'bench-100k-%';
--    ANALYZE movies;
-- ============================================================================
