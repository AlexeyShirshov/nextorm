# Adopt migrations in an existing project

If the database already contains tables, do not run a generated Initial against it. NextORM cannot automatically mark an Initial as applied or reconcile the live catalog with a snapshot.

## Existing NextORM mapping

Generate Initial into isolated empty directories, inspect it and compare the intended schema to the real catalog. Test the Initial on a fresh database. Treat this as a candidate baseline, not proof of equivalence. Keep the existing production migration mechanism until a separately reviewed baseline procedure is available.

## Database-first or another migration system

Use [Scaffold](../advanced/schema-scaffolding.md) to obtain a mapping, review conversions, defaults, nullability, keys and objects not managed by NextORM. Repeat the comparison above. Do not copy EF Core history into the goose journal or assume matching version numbers mean matching schema.

A supported alternative is to begin a new empty database using [quick start](quickstart.md), then migrate data using a separately tested process. Existing database adoption is not an automated feature of 1.1.7.

---

[← Previous: Daily development](daily.md) · [Next: Advanced migration scenarios →](model-migrations.md)
