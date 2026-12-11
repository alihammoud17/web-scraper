# ADR 0021: Vector store: pgvector in the existing PostgreSQL

**Status:** Accepted (2026-12-07, P15a). Built in P15b.

## Context
Chunk embeddings (ADR 0020) need storage and a nearest-neighbour search. Every answer must cite its source page and
licence, so a search result has to join the chunk to its version, document, page and site. Hybrid search (P17)
combines that vector score with the existing full-text rank: a `tsvector` with a GIN index (ADR 0016). All worker
writes are `INSERT … ON CONFLICT` on a natural key (ADR 0010).

## Decision
**pgvector in the existing PostgreSQL 17**:
- **Storage:** a `vector(768)` column for `nomic-embed-text`.
- **Index and distance:** an HNSW index, cosine distance.
- **What that gives us:**
  - **One store:** one database, one backup, one connection string.
  - **One query:** the vector score, the full-text rank and the citation joins to versions, pages, sites and licences
    are all in SQL.
  - **The same write rules:** embedding writes follow `INSERT … ON CONFLICT` in the same transactions as the rest
    (ADR 0010).

## Rejected alternatives
| Decision | Rejected alternative |
|---|---|
| pgvector | **Qdrant:** another container and another store to keep in step with PostgreSQL. Citations would need a second lookup, and "hybrid" would merge two result lists in application code. It has no transaction with the version rows. Its strengths (sharding, very large collections) don't matter for a few thousand chunks. |

## Consequences
- **Image:** P15b switches the PostgreSQL image to a pgvector build of PostgreSQL 17, and adds the extension in a
  migration.
- **Fixed dimensions:** the column is fixed at 768. Changing the embedding model (e.g. `bge-m3`, 1024) means a
  migration and re-embedding every chunk. The content-hash cache (ADR 0020) includes the model, so old entries are
  never mixed with new ones.
- *Updated 2026-12-11 (as built in P16b): the vectors are not a column on `chunks` but a separate cache table,
  `embeddings`, keyed by `(model, content_hash)`, with `vector(768)` and an HNSW index (cosine). Chunks reach their
  vector by joining on the hash and model, so one vector serves every chunk with that text. The table is hand-written
  SQL outside the EF model (no pgvector client package). Writes are `INSERT … ON CONFLICT DO NOTHING` in one short
  transaction per batch, after the version has committed (ADR 0020), not in the version's transaction.*
- *Updated 2026-12-11 (P17): hybrid search doesn't use the HNSW index. It filters by site, current version and chunker,
  and the index's approximate nearest neighbours, filtered afterwards, could return fewer than the 20 it asks for; an
  exact scan of the about 3,900 current heading-path chunks takes about 60 ms. The index stays for unfiltered searches,
  and a filtered index scan (pgvector's iterative scans) is the step if the corpus grows.*
