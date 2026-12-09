# ADR-005: Redis Cache-Aside (Stampede Protection), PostgreSQL FTS + pg_trgm vs Elasticsearch, Keyset Pagination & Output Compression

- **Status:** Accepted
- **Date:** 2026-11-28
- **Phase:** Phase 5 - Caching, Search & Database Optimization

## Context

Movie catalog browsing, search, and showtime lookup represent >85% of total read traffic. Under free-tier RAM/CPU limits (Render 512MB + small PostgreSQL connection pool), naive `ILIKE '%...%'` queries, deep `OFFSET` pagination, and cold-cache stampedes rapidly saturate PostgreSQL CPU.

## Decisions

### 1. Redis/Valkey Cache-Aside with Single-Flight Stampede Protection & O(1) Namespace Versioning
- **Stampede Protection:** `RedisCacheAsideService` uses a per-key `SemaphoreSlim` with double-checked locking so that if 500 concurrent requests miss the same expired key, only **1 request** queries PostgreSQL while the remaining 499 coalesce and read the freshly populated cache.
- **TTL Jitter (`+/-10%`):** Prevents synchronized mass-expiration waves.
- **O(1) Namespace Invalidation:** Rather than executing blocking `KEYS`/`SCAN` commands on Redis when Admin edits a movie, we increment `cinerush:ver:movies` (`INCR`). All new reads shift instantaneously to the next key version; old keys expire naturally via LRU/TTL.
- **Graceful Degradation:** Any Redis disconnection falls back directly to PostgreSQL so free-tier cache eviction never causes downtime.

### 2. Primary Search: PostgreSQL Generated `tsvector` + `pg_trgm` GIN Index (vs Elasticsearch)
- `movies.search_vector` is mapped as an **EF Core Shadow Property** (`GENERATED ALWAYS AS (...) STORED`) so `CineRush.Domain` stays 100% free of Npgsql types.
- Combined with `pg_trgm` (`gin_trgm_ops`) on `movies.title`, PostgreSQL supports full-text search across title/director/cast AND fuzzy typo tolerance (`title % term`) inside the same ACID database with **\$0 extra hosting cost**.
- **When is Elasticsearch/OpenSearch truly worth using?**
  - Multi-million to billion document corpora where inverted indexes need horizontal sharding across dedicated search nodes.
  - Complex relevance tuning (BM25 field boosting, synonyms, phonetic analyzers, multi-language stemming, nested faceted aggregations, autocomplete edge-ngrams at high QPS).
  - Decoupling heavy analytical/search workloads from transactional OLTP databases.
  - For CineRush's free-tier production deployment (<100k movies), running an ES cluster (minimum 1–2 GB RAM + dual-write sync pipeline) is unnecessary operational overhead; we run ES locally via Docker Compose in Phase 9 solely for empirical benchmark comparison.

### 3. Keyset (Cursor) Pagination, Compiled Queries & Targeted Composite Indexes
- `GET /api/v1/movies/cursor` uses an opaque Base64Url `(release_date, id)` cursor backed by `ix_movies_status_release_date_id (status, release_date DESC, id DESC)`, delivering consistent O(log N) seek performance even on deep pages where `OFFSET` degrades linearly.
- Hot movie detail reads use `EF.CompileAsyncQuery` + single projected SQL queries (zero N+1).

### 4. Built-in Output Caching & Brotli/Gzip Compression
- `BypassableOutputCachePolicy` caches public 200 GET catalog responses for 30 seconds at the HTTP edge (`X-Output-Cache: HIT|MISS`) while supporting `X-Cache-Bypass: true` for honest benchmarking.
- Brotli + Gzip compression (`CompressionLevel.Fastest`) cuts JSON/HTML transfer payload substantially with minimal CPU cost.
