# Explicit batch cache implementation plan

Tracking: [nextorm #419](https://github.com/AlexeyShirshov/nextorm/issues/419), milestone `1.0.12`. This checklist implements the [approved design](../specs/2026-11-25-explicit-batch-cache-design.md) in the #419 worktree without changing public APIs.

- [x] **Initial L2 checkout.** Mark eligible public batches without marking implicit lazy-temp batches. In `BatchRunner`, lease the complete executable on the selected connection by exact statement text, ordered parameter layout, result shape, and execution route. Rebind with the existing provider factories, keep ownership until reader disposal, and discard failed or invalidated objects. Cover sync, async, multiple results, and streams.
- [x] **Initial independent L1 templates.** Reuse resolved plain mapped scalar reads in a bounded static store. Record logical placeholders on a miss. On a hit, extract current values without generating SQL, validate every slot, and write placeholder names for the current batch position.
- [x] **Initial batch-scoped L1 templates.** Reuse a plain named read over a known explicit temporary CTAS producer. Include all producer SQL and parameter layouts and all result shapes in order in the key. Never look up such a read in the standalone store.
- [x] **Initial insert templates.** Reuse independent, single-row `INSERT ... VALUES` steps with directly bound integral or Boolean values. Key on the target, ordered columns, binding types, and rendering settings. Bind from the current insert and allocate names at its current batch position.
- [x] **Multi-row insert templates.** Include row count in the key. Bind values row by row in the renderer's order, with a consistent supported binding type per column. Use the existing renderer for inserts with more than 256 bindings or any unsupported value.
- [x] **Simple delete templates.** Reuse independent, unbounded `DELETE` steps of the form `Where(row => row.Column == value)` for a mapped integer column and a directly captured value. Record the predicate's slots where the delete renderer appends the clause. Preserve the fresh path for active global filters, converters, and unsupported predicates.
- [x] **Simple update templates.** Reuse independent `UPDATE` steps with the same equality predicate as the delete templates and direct integral or Boolean `SET` values. Include assignment order and binding types in the key. Render fresh for active global filters, converters, dynamic columns, expression assignments, and writes above the 256-binding limit.
- [x] **Execution settings and transactions.** Refresh the SQLite connection's mutable default timeout on an L2 hit. A configured context timeout takes precedence. Verify executable reuse before, during, and after a rolled-back transaction on a joined and a native route.
- [x] **Flat multi-column projections.** Reuse projections that construct a row or initialize properties from 2–32 direct mapped columns of type `int`, `long`, `short`, `byte`, or `bool`. Verify the prepared column order and aliases before the lookup. Keep multi-column projections with computed or nested values on the existing renderer.
- [x] **Flat projections of a batch-local table.** Admit direct named scalar accessors only over a proven temporary CTAS producer in the same explicit batch. Verify the accessor and simple column name after preparation. Compare the complete ordered batch shape before reuse; never publish a standalone template for the consumer.
- [x] **Deferred view reads in an explicit batch.** Match the read's view definition to a plain, parameter-free definition expanded into the batch. Include the rendered create and drop statements and their order in the scope key. Leave implicit batches and unproven definitions on their existing paths.
- [x] **Nested deferred views.** Admit a plain view whose direct source is an already-proven deferred view in the same explicit batch. Require a matching defining command, not just a matching name. Keep dependency-first creation and reverse-order cleanup on cache hits.
- [x] **Deferred tables in an explicit batch.** Match each generated drop step to its paired temporary CTAS without treating caller-supplied SQL as a producer. Reuse the consumer template and complete executable only for a proven ordered batch. Run the drop and creation on every execution, and keep implicit batches and unproven shapes uncached.
- [x] **Simple table-variable capture reads.** Admit a flat `FromOutputTable()` read when a single-row `INSERT` with direct `int` values captures mapped integer columns into a plain `name int` declaration. Include the exact declaration and rendered mutation in the ordered scope. Treat other declaration text as opaque for both caches; execute it as before.
- [x] **Compound update and delete predicates.** Reuse predicates with up to 16 direct comparisons between a mapped integer column and a captured value, combined with `&&` or `||`. Include the operators and grouping in the key. Record every placeholder occurrence even when several comparisons share a binding. Keep computed operands and predicates outside this bound on the normal rendering path.
- [x] **Table-variable reads after updates and deletes.** Admit the same plain integer declarations and flat reads for predicate-based `UPDATE` and `DELETE` with proven predicates and direct assignments. Render each producer on every execution; use its exact SQL and binding layout to key the scoped reads. Leave computed assignments outside scoped L1.
- [x] **Table-variable reads after multi-row inserts.** Admit `VALUES` captures with directly bound `int` cells and up to 256 bindings. Keep the rendered row layout in the scope key. Oversize captures still execute and can reuse L2, but they don't publish a scoped L1 template.
- [x] **Mapped text and decimal projections.** Reuse flat projections of direct mapped `string`, `decimal`, and `decimal?` columns. Verify the same prepared column layout as for integer projections. Leave computed projections, untyped accessors of these types, and comparisons of these types on their existing paths.
- [x] **Single-column text and decimal projections.** Reuse direct mapped reads of `string`, `decimal`, and `decimal?` when the prepared select list has one matching column. Keep computed scalar expressions and untyped accessors outside this eligibility rule.
- [x] **Mutation comparisons with a capture on the left.** Admit a direct numeric capture on either side of a mapped column comparison in `UPDATE` and `DELETE`, including capture producers. Keep the operand order in the key and preserve the existing comparison limit.
- [x] **Boolean mutation predicates.** Admit `==` and `!=` between a mapped `bool` column and a directly captured `bool` in `UPDATE` and `DELETE`. Leave nullable comparisons, computed operands, and read eligibility unchanged.
- [x] **Boolean read predicates.** Admit direct mapped `bool` comparisons against a captured `bool` in `WHERE`, including leaves joined by `&&` or `||`. Keep nullable comparisons, computed operands, Boolean captures in projections, and name-only accessors on their existing paths.
- [x] **Native executable identity.** Observe the PostgreSQL batch factory and check that a compatible repeat keeps the exact `DbBatch` and every child. A different batch shape must create its own batch and children.
- [x] **Negated Boolean columns in read predicates.** Reuse L1 for `!row.Flag` in `WHERE`, including in a compound condition. Keep negated comparisons, computed operands, and negated projections on their existing paths.
- [x] **Negated direct comparisons in read predicates.** Reuse L1 for a negated comparison between a direct mapped column and a captured non-nullable integer or `bool`. Record the nested placeholder at its final offset, including when the same capture also appears outside `NOT`. Keep negated computed operands outside L1.
- [x] **Decimal read predicates.** Admit built-in comparisons between a direct mapped `decimal` column and a directly captured `decimal` in `WHERE`, including under `NOT`. Leave nullable and computed operands, untyped accessors, and mutation eligibility on their existing paths.
- [x] **Decimal mutation predicates.** Reuse the same direct mapped `decimal` comparison proof for `UPDATE` and `DELETE`, including SQL Server capture producers. Keep the existing comparison budget and assignment rules.
- [x] **Decimal write values.** Admit directly bound `decimal` values in `INSERT ... VALUES` and constant `UPDATE ... SET` assignments. Keep the existing limits and continue to bypass L1 for null values, converters, and computed assignments.
- [x] **Bigint table-variable captures.** Admit plain `name bigint` columns alongside `name int` in SQL Server capture declarations and support directly bound `long` insert cells and mapped `long` output columns. Keep declarations with constraints or other syntax on the uncached path.
- [x] **Independent mapped reads beside table-variable captures.** In a fully proven batch whose only producers are table-variable captures, reuse plain mapped reads independently when a sibling changes or moves. Keep variable consumers scoped to the full batch and keep opaque captures and table/view shadowing on their existing paths.
- [x] **Negated direct comparisons in mutation predicates.** Admit `NOT` over a proven mapped column and capture comparison in `UPDATE` and `DELETE`, including under `AND` or `OR` and in SQL Server capture producers. Keep the comparison budget and render the inner predicate with the outer statement's table alias settings.
- [x] **Bit table-variable captures.** Admit plain `name bit` columns in SQL Server capture declarations. Bind direct Boolean insert values and read captured bit columns in flat result projections. Keep declarations with constraints on the uncached path.
- [x] **Smallint and tinyint table-variable captures.** Admit plain `smallint` and `tinyint` columns in SQL Server capture declarations. Bind direct `short` and `byte` insert values and read captured columns through their corresponding typed accessors.
- [x] **Negated groups in mutation predicates.** Admit `NOT` over groups of proven comparisons joined by `AND` or `OR` in `UPDATE` and `DELETE`. Count each inner comparison toward the existing limit and retain the `NOT` and grouping in the template key.
- [x] **Negated groups in read predicates.** Admit `NOT` over `AND` or `OR` when the group passes the existing read-predicate proof. Keep unsupported operands and computed captures on the regular rendering path.
- [x] **Decimal table-variable captures.** Admit plain `decimal(p,s)` declarations with explicit precision and scale, direct decimal insert values, and direct `GetDecimal` result projections. Use the exact declaration in the cache key. Declarations with constraints stay uncached.
- [x] **SQLite `main` reads beside temporary objects.** Reuse a plain, explicitly mapped `main` read independently in a proven batch even if a temporary table or view has the same name. Keep named temporary consumers scoped to the full batch.
- [x] **PostgreSQL `public` reads beside temporary objects.** Reuse a plain, explicitly mapped `public` read independently in a proven batch using the built-in PostgreSQL dialect. Keep unqualified reads and named temporary consumers scoped to the full batch.
- [x] **PostgreSQL application-schema reads beside temporary objects.** Apply the same proof to plain, explicitly mapped schemas outside the reserved `pg_` namespace. Keep `pg_temp` reads scoped to the full batch.
- [x] **SQLite attached-database reads beside temporary objects.** Reuse plain mapped reads from an explicitly named attached database. Match SQLite's case-insensitive `temp` qualifier and keep those reads scoped to the full batch.
- [x] **SQLite unqualified reads beside differently named temporary objects.** Reuse a mapped read independently when all relevant temporary names are plain identifiers and none matches the read's table name case-insensitively. Keep reads scoped if a name matches or the mapping can normalize the table name.
- [x] **Mapped nullable Boolean projections.** Reuse direct `bool?` columns in scalar and flat mapped projections. Preserve the existing paths for nullable Boolean predicates and computed projections.
- [x] **Mapped nullable integer projections.** Reuse direct `int?`, `long?`, `short?`, and `byte?` columns in scalar and flat mapped projections. Keep nullable comparisons and computed operands on the existing path.
- [x] **Mapped floating-point projections.** Reuse direct `float`, `double`, `float?`, and `double?` columns in scalar and flat mapped projections. Keep floating-point comparisons, arithmetic, and name-only accessors on the existing path.
- [x] **Mapped timestamp projections.** Reuse direct `DateTime` and `DateTime?` columns in scalar and flat mapped projections. Keep timestamp comparisons, computed projections, and name-only accessors on the existing path.
- [x] **Mapped GUID projections.** Reuse direct `Guid` and `Guid?` columns in scalar and flat mapped projections. Keep GUID comparisons, computed projections, and name-only accessors on the existing path.
- [x] **Mapped time-of-day projections.** When the provider supports them, reuse direct `TimeOnly` and `TimeOnly?` columns in flat mapped projections and `TimeOnly?` in scalar projections. Keep bare scalar `TimeOnly`, `DateOnly`, comparisons, computed projections, and name-only accessors on the existing path.
- [x] **Mapped timestamp-with-offset projections.** Reuse direct `DateTimeOffset` and `DateTimeOffset?` columns in scalar and flat mapped projections without changing the provider's timestamp mapping. Keep comparisons, computed projections, and name-only accessors on the existing path.
- [x] **Mapped binary projections.** Reuse direct, buffered `byte[]` columns in scalar and flat mapped projections. Keep streaming LOBs, comparisons, computed projections, and name-only accessors on the existing path.
- [x] **Mapped duration projections.** Reuse direct `TimeSpan` and `TimeSpan?` columns in scalar and flat mapped projections. Preserve the provider's duration mapping and leave comparisons, computed projections, and name-only accessors on the existing path.
- [x] **Mapped unsigned integer projections.** Reuse direct `uint`, `ulong`, `uint?`, and `ulong?` columns in scalar and flat mapped projections. Preserve the provider's unsigned column mapping and keep comparisons, computed projections, and name-only accessors on the existing path.
- [x] **Literal null read predicates.** Admit `== null` and `!= null` over direct mapped nullable integer or Boolean columns. Keep captured nullable values, computed operands, and mutation predicates on the existing path.
- [x] **Literal null read predicates on text and decimal columns.** Admit the built-in `== null` and `!= null` comparisons on direct mapped `string` and `decimal?` columns, including under `NOT`. Keep custom operators and captured nullable values on the existing path.
- [x] **Literal null mutation predicates.** Admit the same mapped null checks in `UPDATE` and `DELETE`, including checks without any bindable operands. Count them toward the comparison budget without expecting placeholders. Keep captured nullable values on the existing path.
- [x] **Direct Boolean mutation predicates.** Admit a direct mapped `bool` column and its negation in `UPDATE` and `DELETE`, including in compound predicates. Count each column check toward the predicate budget without expecting placeholders. Keep computed and nullable operands on the existing path.
- [x] **Column-to-column mutation comparisons.** Admit built-in comparisons between two direct mapped columns of the same supported integer or Boolean type in `UPDATE` and `DELETE`. Count them toward the predicate budget without expecting placeholders. Keep computed, nullable, and mixed-type operands on the existing path.
- [x] **Decimal column-to-column mutation comparisons.** Apply the same rule to two direct, nonnullable mapped `decimal` columns with a built-in comparison. Keep decimal arithmetic, nullable comparisons, and converters on the existing path.
- [x] **Column-to-column read comparisons.** Use the same proof in read predicates to admit two direct, nonnullable mapped `decimal` columns and negation of a supported column comparison. Keep computed and nullable operands on the existing path for the new shapes.
- [x] **Eligibility boundary.** Render unsupported shapes using the existing path. Reuse a complete executable only when its rendered identity and lifetime are safe. Further expansion of eligible shapes is outside this issue's acceptance criteria.
- [x] **Verification of the implemented paths.** Assert cache reuse separately from current results and repeated effects. Use joined SQLite, native PostgreSQL, and MySQL literal lowering as live checks. Follow the repository's bounded integration workflow for any further eligibility expansion.

## L1 implementation notes

- Do not store an ordinary `QueryPlan` clone as a batch template. `QueryCommand.CopyTo` copies prepared predicates and select lists; those can still reference the inputs whose values the batch cache must not retain.
- Extend `QueryPlanner.RenderSource` with the existing `SqlParameterTemplateCapture` when it renders a candidate step. Compile the captured occurrences into a logical slot layout on a miss. A hit must assign the current batch's placeholder names without searching for tokens inside SQL strings or comments.
- Before admitting a structural key, establish the effective mapping and SQL options as well as whether prepared filters, raw fragments, converters, or value-dependent lowering change the text. Keep unsupported cases on the existing renderer. An exact SQL hash after rendering is a valid L2 probe, not evidence that L1 avoided rendering.

## Initial L2 evidence

- The core build passed for `net10.0` and `net11.0`. On one frozen integration build, all 20 selected SQLite cases and the PostgreSQL case passed, with one passing event per native xUnit case ID and no skips.
- The integration test on PostgreSQL 17 returned two result sets with current values on both executions (`[1, 2]` cold and `[3, 4]` warm). It reached the native `DbBatch` route and recorded one complete-executable checkout from L2.
- These checks cover the first L2 slice in `d8fa43a4`, not the full acceptance matrix.

## Initial L1 evidence

- On one frozen build, 24 SQLite cases and one PostgreSQL 17 case passed, with one passing event per selected native xUnit case ID and no skips.
- SQLite verified independent reuse after changing a sibling and moving the step, including repeated use of the moved step's captured value. It also verified two scoped read hits on an exact CTAS batch repeat, no additional scoped hit after changing the tail, and fresh temp rows on every execution.
- PostgreSQL verified two L1 template hits and one L2 executable hit on the same warm native batch.
- This slice recognizes scalar projections and direct numeric captures compared to columns. It does not treat SQL that the renderer cannot prove safe as eligible.

## Insert templates and expanded live verification

- The core build passed for `net10.0` and `net11.0`. On one frozen integration build, all 28 SQLite, one PostgreSQL 17, and one MySQL 8.4 cases passed. Reconciliation found one passing event per selected native xUnit case ID and no skips.
- SQLite verified that moving an insert rebinds all current values, reordering its columns changes the shape, and switching connections shares L1 but not L2. It also verified fresh persisted reads, raw temp schema changes, cache opt-out after warming, and executable lifetime with overlapping readers and failed or incomplete executions.
- PostgreSQL verified one insert-template hit, two read-template hits, and one complete native batch checkout on the warm run. The new row was persisted.
- MySQL verified that a text insert stays off L1. Reusing the same lowered literal hit L2 with a new row ID; changing the literal missed L2 and wrote the new text.

## Multi-row insert evidence

- One frozen integration build passed 30 SQLite cases, both PostgreSQL 17 theory rows, and one MySQL 8.4 case. Reconciliation accounted for every selected case and both expanded PostgreSQL result IDs, with no skips or missing results. The core also built for `net10.0`.
- SQLite verified row-to-column binding after a warm repeat and a move, with no L1 or L2 hit after changing the row count. PostgreSQL verified native executable reuse with both one and two inserted rows.
- A SQLite probe verified that a 256-binding insert reuses L1, while a 258-binding insert bypasses L1 and still reuses L2. Every execution wrote the current values.
- SQLite verified that cancellation after the first row discards the checked-out executable. The next complete execution supplies a reusable executable.

## Simple delete evidence

- The core built for `net10.0` and `net11.0`. A frozen integration build passed 32 SQLite, three PostgreSQL 17, and one MySQL 8.4 case, with exactly one passing outcome per selected native xUnit case ID and no skips.
- SQLite verified that an equivalent delete reuses L1 and L2 with the current predicate value. Moving the delete after an insert still hits L1, uses the new placeholder prefix, and doesn't reuse the earlier complete executable. A delete with an active global filter bypasses L1 and preserves the filter.
- PostgreSQL verified that a warm native batch reuses the delete template and the complete executable while deleting a different row.

## Simple update evidence

- The core built for `net10.0` and `net11.0`. One frozen integration build passed 35 SQLite, four PostgreSQL 17, and two MySQL 8.4 cases. Each selected native xUnit case ID had exactly one passing outcome and no skips.
- SQLite verified that a moved update reuses L1 with new generated `SET` placeholders and a new `WHERE` prefix. Reordering the assignments misses both caches. Database reads confirmed the values in both updated columns. Active filters and expression assignments bypass L1 and retain their behavior.
- PostgreSQL verified that a warm native batch reuses the update template and complete executable while binding a new assignment value and updating a different row.
- MySQL verified that a text update bypasses L1. An unchanged lowered literal reuses L2 with a different row ID; a changed literal misses L2 and writes the new text.
- The focused unit run passed all 45 selected cases for placeholder recording, template composition, command-template reuse, and the in-memory batch contract. Every selected native xUnit case ID had one passing outcome.

## Execution settings evidence

- Before the fix, a SQLite probe changed `DefaultTimeout` from five to nine seconds. A fresh command used nine seconds; the same joined command checked out from L2 still used five.
- With the fix, the same SQLite probe observed nine seconds on both the fresh command and the reused command. The reused command returned the row for the new parameter value.
- The SQLite integration tests observed the same `DbCommand` instance on the second run. It used the new connection default without a context override and retained the configured 13 seconds with an override.
- SQLite and PostgreSQL both reused the executable on runs inside and after a transaction. The rolled-back row was absent, and both writes outside the transaction remained visible.
- The core and SQLite provider built for `net10.0` and `net11.0`. One frozen integration build passed 37 SQLite, five PostgreSQL 17, and two MySQL 8.4 cases. Every selected native xUnit case ID had one passing outcome.

## Flat projection evidence

- A SQLite SQL-rendering probe reproduced the same SQL on an equivalent projection and observed an L1 hit. Changing an alias in the prepared select list rendered the new alias and produced no L1 hit.
- A sorted sibling is outside L1, so the step-movement test counts only the relocated projection's hit, independent of which queries other tests warm.
- SQLite verified current row values and L1 reuse after moving the projection. A reordered or renamed member initializer missed both caches. A computed multi-column projection bypassed L1 and still reused L2.
- PostgreSQL verified that rerunning an anonymous projection with a new predicate value reused the template and the complete native batch, and returned the new row.
- The core built for `net10.0` and `net11.0`. The equivalent product binaries passed 40 SQLite, six PostgreSQL 17, and two MySQL 8.4 cases, reconciled by native xUnit ID without skips. Only the SQLite tests were rerun after correcting the movement test; the provider binaries and PostgreSQL/MySQL tests did not change.

## Flat temporary-table projection evidence

- A SQLite probe observed L1 and L2 hits for a rebuilt flat projection and read the new row. An accessor argument that was not a simple identifier bypassed L1 and returned the current value through the normal renderer.
- SQLite verified scoped reuse on an exact batch repeat and misses after replacing either the producer or the trailing result. Repeated reads of the resulting table outside its producing batch returned the current values without an L1 hit.
- PostgreSQL verified scoped reuse and native `DbBatch` checkout with a new row from the current temporary-table creation.
- The core built for `net10.0` and `net11.0`. The frozen integration build passed 41 SQLite, seven PostgreSQL 17, and two MySQL 8.4 cases, with exactly one passing outcome per selected native xUnit case ID and no skips.

## Deferred view evidence

- Targeted SQLite and PostgreSQL probes rebuilt the explicit batch with a different predicate value and the same deferred view handle. Both probes observed an L1 hit, an L2 hit, the new row, and no remaining temporary view. The SQLite probe also confirmed that the implicit read used neither batch cache.
- SQLite additionally verified a scope miss after replacing the trailing result and confirmed that cleanup still ran. The existing lifecycle tests on both providers passed for nested deferred views and views that shadow a permanent table.
- The core built for `net10.0` and `net11.0`. With identical product binaries, 44 SQLite, 10 PostgreSQL 17, and two MySQL 8.4 cases passed without skips, reconciled by native xUnit ID. The PostgreSQL batch tests were rerun after rebuilding the test module with the two-column fixture definition; the other test cases did not change.

## Nested deferred view evidence

- A SQLite probe used both cache levels on a repeat with a different predicate value. It returned the current value and found neither temporary view after either run.
- SQLite and PostgreSQL both verified a warm L1 and L2 hit with an updated value from the underlying table. They found neither view after execution, confirmed dependency-first creation and reverse-order cleanup in the generated SQL, and observed no batch-cache hits on the implicit read.
- The core built for `net10.0` and `net11.0`. A frozen integration build passed 45 SQLite, 11 PostgreSQL 17, and two MySQL 8.4 cases, with exactly one passing outcome per selected native xUnit case ID and no skips.

## Deferred table evidence

- A SQLite probe repeated the same explicit batch with a new producer parameter. Both caches hit and the consumer returned the new row. The implicit read and explicit reads with an unsupported sort returned correct rows without hitting either cache.
- A PostgreSQL probe verified the same current-value behavior and both cache hits on the native `DbBatch` route.
- SQLite integration tests verified misses after replacing the trailing read and a bypass when either the producer or the consumer is outside the supported shape. PostgreSQL verified both cache hits while rematerializing a different row.
- The core built for `net10.0` and `net11.0`. One frozen integration build passed 48 SQLite, 12 PostgreSQL 17, and two MySQL 8.4 cases. Each selected native xUnit case ID had exactly one passing outcome and no skips.

## Table-variable capture evidence

- A SQL Server 2025 probe used the joined route and verified L1 and L2 hits for a repeat with different values. Both runs returned the current captured row. A change in declaration text missed both caches. An `int NOT NULL` declaration still executed and returned fresh values without either cache.
- SQL Server integration tests verified that replacing the trailing query or changing the declaration text missed both caches. The capture read was rejected outside its owning batch, and all four batch inserts remained visible in the database.
- The core built for `net10.0` and `net11.0`. One frozen integration build passed 48 SQLite, 12 PostgreSQL 17, two MySQL 8.4, and two SQL Server 2025 cases. Each selected native xUnit case ID had exactly one passing outcome and no skips.

## Compound mutation predicate evidence

- SQLite verified that a compound delete reused both caches while deleting different rows, including two comparisons that shared one parameter. Changing the comparison operator missed both caches and preserved the row excluded by the new predicate.
- SQLite verified that moving a compound update kept the L1 hit but missed L2. The update used the new range and assignment. A predicate with 16 comparisons shared one binding and reused L1; a 17-comparison predicate and predicates with computed operands bypassed L1 without losing eligible L2 reuse.
- PostgreSQL verified reuse of both mutation templates and the complete native batch with separate current values for each step. Reads confirmed the updated scores and remaining row IDs.
- The core built for `net10.0` and `net11.0`. One frozen integration build passed 53 SQLite, 13 PostgreSQL 17, two MySQL 8.4, and two SQL Server 2025 cases. Each selected native xUnit case ID had exactly one passing outcome and no skips.

## Update and delete capture evidence

- A SQL Server 2025 probe verified that a warm joined batch reused the scoped reads and full executable while capturing the current `inserted` and `deleted` rows. Reversing the two producers while preserving the read order missed both caches. A computed assignment still ran with current values and reused L2 without hitting scoped L1.
- The SQL Server integration tests also checked the remaining row IDs and persisted scores after all executions. Neither capture reused a standalone template.
- The core built for `net10.0` and `net11.0`. One frozen integration build passed 53 SQLite, 13 PostgreSQL 17, two MySQL 8.4, and four SQL Server 2025 cases. Each selected native xUnit case ID had exactly one passing outcome and no skips.

## Multi-row capture evidence

- A SQL Server 2025 probe verified new captured rows on a warm repeat and a miss when the row count changed. The probe verified L1 and L2 reuse at 256 producer bindings, and L2-only reuse at 258. The target table retained all 524 inserted rows.
- SQL Server integration tests verified both caches could warm again at the new row count. The captured results used the current filter, and all inserted IDs and scores persisted in row order.
- The core built for `net10.0` and `net11.0`. One frozen integration build passed 53 SQLite, 13 PostgreSQL 17, two MySQL 8.4, and seven SQL Server 2025 cases. Each selected native xUnit case ID had exactly one passing outcome and no skips.

## Mapped text and decimal projection evidence

- SQLite and PostgreSQL probes verified L1 and L2 hits for a flat mapped projection and returned the current text, decimal values, and nulls. A computed text projection bypassed L1 and still reused L2.
- SQLite retained the projection's L1 hit after moving it behind a sibling, but didn't reuse the old executable. The moved read returned the values and nulls written after the first two runs. PostgreSQL verified a warm native `DbBatch` checkout with a different predicate value.
- The core built for `net10.0` and `net11.0`. One frozen integration build passed 54 SQLite, 14 PostgreSQL 17, two MySQL 8.4, and seven SQL Server 2025 cases. Each selected native xUnit case ID had exactly one passing outcome and no skips.

## Single-column text and decimal projection evidence

- SQLite and PostgreSQL probes verified three scalar template hits and one executable hit for a rebuilt three-result batch. Text and decimal results reflected the current predicate, including `NULL`. Computed text reused only L2.
- SQLite also verified single-statement reuse and a computed projection that returned updated text without an L1 hit. PostgreSQL verified two scalar L1 hits and native executable reuse for the new decimal values.
- The core built for `net10.0` and `net11.0`. One frozen integration build passed 55 SQLite, 15 PostgreSQL 17, two MySQL 8.4, and seven SQL Server 2025 cases. Each selected native xUnit case ID had exactly one passing outcome and no skips.

## Mutation comparisons with captures on the left

- SQLite verified that moving both mutations preserves their L1 hits and rebinds the repeated capture in the update. Swapping one comparison's operands misses the update template and the complete executable; the unchanged delete still hits L1. The final persisted rows and scores match the current inputs.
- PostgreSQL verified warm native reuse for compound predicates in both mutations. SQL Server verified scoped read reuse for the capture producers, with fresh output rows and a miss when the producer order changes.
- The core built for `net10.0` and `net11.0`. One frozen integration build passed 56 SQLite, 16 PostgreSQL 17, two MySQL 8.4, and eight SQL Server 2025 cases. Each selected native xUnit case ID had exactly one passing outcome and no skips.

## Boolean mutation predicate evidence

- SQLite and PostgreSQL confirmed both mutation template hits and complete executable reuse when the `bool` inputs changed. The update and delete affected different rows on each execution. SQLite also confirmed that `bool?` comparisons bypass L1 and keep the existing behavior for `true`, `false`, and `NULL`.
- SQL Server confirmed scoped read and executable reuse with a new `bit` value in an `UPDATE ... OUTPUT INTO` producer. The captured rows and persisted scores reflected the current inputs.
- The core built for `net10.0` and `net11.0`. One frozen integration build passed 58 SQLite, 17 PostgreSQL 17, two MySQL 8.4, and nine SQL Server 2025 cases. Each selected native xUnit case ID had exactly one passing outcome and no skips.

## Boolean read predicate evidence

- SQLite verified single-statement L1 and L2 reuse with a different Boolean and an L1 hit after moving the read. The moved read returned the row matching the updated flags. Nullable comparisons, computed operands, and Boolean captures in projections returned the expected results without L1 hits.
- PostgreSQL verified native executable reuse with two result sets, fresh Boolean bindings, and both comparison orientations. SQL Server verified single-statement L1 and L2 reuse with a new `bit` value on the joined route.
- The core built for `net10.0` and `net11.0`. One frozen integration build passed 60 SQLite, 18 PostgreSQL 17, two MySQL 8.4, and 10 SQL Server 2025 cases. Each selected native xUnit case ID had exactly one passing outcome and no skips.

## Native executable identity evidence

- For single-row and multi-row inserts on PostgreSQL 17, a compatible repeat kept the original `DbBatch` and all three child commands. It returned the current result sets and inserted new rows. A shortened batch created a different `DbBatch` with its own child, while the original inserts remained visible on the same connection.
- The final targeted run passed both theory cases, reconciled by native xUnit ID. The other 16 PostgreSQL cases passed on the earlier test build; only the two identity cases changed between builds, and the core and provider binaries matched.

## Negated Boolean read predicate evidence

- SQLite reused both caches with a new bound threshold. Moving the read preserved the L1 hit and returned recently updated rows. A negated comparison that reused the same capture outside the negation bypassed L1 and still returned current results on the L2 hit.
- PostgreSQL verified a template hit for each of three reads in the reused native batch. SQL Server reused the joined command for `!row.Active` over a `bit` column, returning the rows for the current threshold.
- The core built for `net10.0` and `net11.0`. One frozen build passed 62 SQLite, 18 PostgreSQL 17, two MySQL 8.4, and 11 SQL Server 2025 cases. Each selected native xUnit case ID had exactly one passing outcome and no skips.

## Negated direct comparison evidence

- SQLite reused the template with a capture shared inside and outside `NOT`. Moving the read still hit L1 and returned the rows for the new threshold, which verifies both occurrences use the new step's binding. A negated computed comparison bypassed L1 while retaining correct results on an L2 hit.
- PostgreSQL verified four read-template hits and one native executable hit on a repeat with changed bindings. SQL Server verified both cache hits with a negated comparison against a captured `bit` parameter.
- The core built for `net10.0` and `net11.0`. One frozen build passed 63 SQLite, 18 PostgreSQL 17, two MySQL 8.4, and 12 SQL Server 2025 cases. Each selected native xUnit case ID had exactly one passing outcome and no skips.
- The same core binary passed all 50 selected unit cases for parameter occurrences, command template reuse, and nullable comparison behavior, reconciled by native xUnit ID without skips.

## Decimal read predicate evidence

- SQLite reused both caches after changing the value and scale of a decimal threshold. Moving the read preserved the L1 hit and returned the row updated since the previous execution. Nullable and computed decimal comparisons returned the expected results without L1 hits.
- PostgreSQL reused both read templates and the complete native executable with a new decimal value and scale. The two results covered a direct comparison and a negated comparison with the captured value on the left.
- The core built for `net10.0` and `net11.0`. One frozen build passed 65 SQLite, 19 PostgreSQL 17, two MySQL 8.4, and 12 SQL Server 2025 cases. Each selected native xUnit case ID had exactly one passing outcome and no skips.

## Decimal mutation predicate evidence

- SQLite and PostgreSQL reused both mutation templates and the executable after changing the value and scale of each decimal binding. The update rebound both occurrences of its threshold, the delete used the new amount, and the final persisted IDs matched the current writes.
- SQL Server reused the scoped read and joined executable for an `UPDATE ... OUTPUT INTO` filtered by a different decimal amount. Both the captured output and the persisted scores reflected the new assignments.
- The core built for `net10.0` and `net11.0`. A frozen integration build passed 66 SQLite, 20 PostgreSQL 17, and 13 SQL Server 2025 cases. A WSL interop failure prevented the two selected MySQL 8.4 cases from starting; both passed after verifying the endpoint and rerunning the identical roster and binaries. All 101 selected native xUnit case IDs had one passing outcome and no skips.

## Decimal write value evidence

- SQLite and PostgreSQL reused the multi-row insert template, update template, and complete executable with new decimal values and scales. Each execution inserted two rows and updated the requested row. Readback confirmed that values stayed paired with their row IDs.
- SQL Server reused the scoped read and joined executable with a new decimal `SET` value in the `UPDATE ... OUTPUT INTO` producer. The capture returned fresh rows, and the decimal assignments persisted.
- The core built for `net10.0` and `net11.0`. One frozen build passed 67 SQLite, 21 PostgreSQL 17, two MySQL 8.4, and 13 SQL Server 2025 cases. Each selected native xUnit case ID had exactly one passing outcome and no skips.

## Bigint capture evidence

- SQL Server returned and persisted current values above `Int32.MaxValue` across multi-row inserts. An equivalent batch reused the scoped read and complete joined executable. Changing the declaration text missed both caches; `bigint NOT NULL` bypassed both on repeated executions.
- The core built for `net10.0` and `net11.0`. On the frozen integration build, 67 SQLite, 21 PostgreSQL 17, two MySQL 8.4, and 13 SQL Server 2025 cases passed on the initial run. Two existing SQL Server cases failed during the pre-login handshake. Both passed on the same binaries after endpoint verification, with an exact native xUnit ID match to the failures. All 105 selected cases passed without skips across the initial runs and targeted retry.

## Independent mapped reads beside table-variable captures

- SQL Server 2025 confirmed that a plain mapped read reuses its standalone template after moving next to a changed sibling while the capture read misses its scoped entry. Changing the declaration also misses the scoped entry. An opaque declaration bypasses both caches.
- The core built for `net10.0` and `net11.0`. On one frozen integration build after bringing in `1.0.12`, 55 SQLite, 22 PostgreSQL 17, 15 SQL Server 2025, and two MySQL 8.4 cases passed. There were no skipped or missing results. Two separate PostgreSQL membership-array tests failed on both the feature build and a fresh build of the base branch.

## Negated mutation predicates

- The first live run found an unbound table alias inside `NOT` on SQLite and SQL Server. After the renderer carried the outer alias settings into the nested predicate, SQLite reused both mutation templates and the joined command, rebinding comparisons inside and outside `NOT`. Readback confirmed the updated scores and the deletion of the requested rows.
- SQL Server reused a scoped read template and the joined command with a changed `bit` binding in an `UPDATE ... OUTPUT INTO` producer. Both captured and persisted values reflected the current update.
- The core built for `net10.0` and `net11.0`. The frozen integration build passed 56 SQLite, 21 PostgreSQL 17, 16 SQL Server 2025, and two MySQL 8.4 cases. Each selected native xUnit case ID had one passing outcome and no skips.

## Bit capture evidence

- SQL Server reused the scoped read and joined executable for `INSERT` and `UPDATE` with `OUTPUT INTO` and plain `bit` declarations. Each capture returned the current Boolean value, and readback confirmed the persisted values. Repeats with `bit NOT NULL` executed without hits in either cache.
- The core built for `net10.0` and `net11.0`. The frozen integration build passed 56 SQLite, 21 PostgreSQL 17, 19 SQL Server 2025, and two MySQL 8.4 cases. Each selected native xUnit case ID had one passing outcome and no skips.

## Smallint and tinyint capture evidence

- SQL Server reused the scoped read and the joined command for repeated multi-row inserts with `OUTPUT INTO`. Each capture returned the current `smallint` and `tinyint` boundary values; readback confirmed all four rows. A `tinyint NOT NULL` declaration executed without hits in either cache.
- The core built for `net10.0` and `net11.0`. The frozen integration build passed 56 SQLite, 21 PostgreSQL 17, 21 SQL Server 2025, and two MySQL 8.4 cases. Each selected native xUnit case ID had one passing outcome and no skips.

## Negated group evidence

- SQLite reused both mutation templates and the joined executable with a comparison group under `NOT`. The repeat rebound all occurrences of the captured values, including one used both inside and outside the group. Readback confirmed the updated and deleted rows.
- SQL Server reused the scoped read template and joined executable with a negated group of Boolean and integer comparisons in an `UPDATE ... OUTPUT INTO` producer. The captured rows and persisted scores reflected the current update.
- The core built for `net10.0` and `net11.0`. The frozen integration build passed 57 SQLite, 21 PostgreSQL 17, 22 SQL Server 2025, and two MySQL 8.4 cases. Each selected native xUnit case ID had one passing outcome and no skips.

## Negated read group evidence

- SQLite reused a read template after the step moved, rebinding a value used both inside and outside a negated group. A comparison of a computed column expression to a capture still missed L1, and repeating the equivalent executable used the current parameter.
- SQL Server reused both caches for a negated group of mapped `bit` and integer comparisons and returned the row for the current bindings.
- The core built for `net10.0` and `net11.0`. The frozen integration build passed 59 SQLite, 21 PostgreSQL 17, 23 SQL Server 2025, and two MySQL 8.4 cases. Each selected native xUnit case ID had one passing outcome and no skips.

## Decimal capture evidence

- SQL Server reused the scoped templates for both a record and a scalar `GetDecimal` result and reused the joined executable. The repeat rounded the current values to the declared scale while the source table retained its original precision. Changing only the scale missed both caches. Adding `NOT NULL` bypassed both caches.
- The core built for `net10.0` and `net11.0`. The frozen integration build passed 59 SQLite, 21 PostgreSQL 17, 25 SQL Server 2025, and two MySQL 8.4 cases. Each selected native xUnit case ID had one passing outcome and no skips.

## SQLite `main` read evidence

- A batch created `temp.batch_cache_419` beside `main.batch_cache_419`. Both unqualified reads returned the current temporary rows and reused their scoped templates only when the full ordered batch matched. The read mapped with `Schema("main")` hit its standalone template after moving beside a changed sibling and returned the updated persisted value. The changed batch did not reuse the joined executable.
- The SQLite provider and core built for `net10.0` and `net11.0`. The frozen integration build passed 60 SQLite, 21 PostgreSQL 17, 25 SQL Server 2025, and two MySQL 8.4 cases. Each selected native xUnit case ID had one passing outcome and no skips.

## PostgreSQL `public` read evidence

- A native PostgreSQL batch created a temporary table with the same name as a table in `public`. The unqualified read returned fresh temporary rows and reused its scoped template only when the complete ordered batch matched. The `public` read reused its standalone template after moving beside a changed temporary read and returned the updated persisted value. The changed batch did not reuse the native executable.
- After rollback, the same connection confirmed that neither test relation remained. The PostgreSQL provider and core built for `net10.0` and `net11.0`. The frozen integration build passed 22 PostgreSQL 17, 60 SQLite, 25 SQL Server 2025, and two MySQL 8.4 cases. Each selected native xUnit case ID had one passing outcome and no skips.

## PostgreSQL application-schema read evidence

- A read from an explicitly mapped application schema reused its standalone template after moving beside a changed temporary read, even with a same-named temporary table. A typed read explicitly qualified with `pg_temp` instead reused only its scoped template and returned the current temporary rows. Rollback removed both test relations and the application schema.
- The PostgreSQL provider and core built for `net10.0` and `net11.0`. The frozen integration build passed 24 PostgreSQL 17, 60 SQLite, 25 SQL Server 2025, and two MySQL 8.4 cases. Each selected native xUnit case ID had one passing outcome and no skips.

## SQLite attached-database read evidence

- A read qualified with `archive` reused its standalone template after moving beside a changed temporary read, even when the temporary table had the same name. It returned the current attached-database value. A mapped read qualified with uppercase `TEMP` reused only its scoped template and returned the current temporary rows.
- The SQLite provider and core built for `net10.0` and `net11.0`. The frozen integration build passed 62 SQLite, 24 PostgreSQL 17, 25 SQL Server 2025, and two MySQL 8.4 cases. Each selected native xUnit case ID had one passing outcome and no skips.

## SQLite unqualified read evidence

- A mapped read reused its standalone template after moving beside a changed temporary consumer. The dependent template and joined executable hit on an equivalent repeat and missed when the batch order and sibling changed. An uppercase temporary table name also shadowed its lowercase mapped name: the unqualified read returned current temporary rows and reused only the scoped template.
- With deferred tables and views, the temporary consumer hit scoped L1 and the unrelated mapped read hit standalone L1. Implicit runs did not increment either counter.
- The SQLite provider and core built for `net10.0` and `net11.0`. The frozen integration build passed all 73 selected in-process SQLite cases, with one passing outcome per native xUnit case ID and no skips. The PostgreSQL, SQL Server, and MySQL `wslc` containers were stopped, so those groups were not rerun for this change.

## Mapped nullable Boolean projection evidence

- A scalar `bool?` read reused L1 and L2 when the bound ID changed from a `NULL` row to a `false` row. After an update and a move to the second result, it reused L1, missed L2, and returned the current `NULL`. A flat projection also reused both caches and read the new `NULL`.
- The SQLite provider and core built for `net10.0` and `net11.0`. The same frozen integration build passed all 122 selected cases: 74 SQLite, 21 PostgreSQL 17.12, 25 SQL Server 2025 (17.0.5065.9), and two MySQL 8.4.11. Each selected native xUnit case ID had one passing outcome and no skips. The server groups ran serially against authenticated endpoints on existing `wslc` containers.

## Mapped nullable integer projection evidence

- A scalar SQLite `int?` read reused both caches and distinguished zero from `NULL`. A flat projection containing all four nullable integer types reused both caches on a repeat. After an update and a move, it reused L1, missed L2, and returned the updated values, including a `long` greater than `Int32.MaxValue` and a `byte` at its maximum.
- The SQLite provider and core built for `net10.0` and `net11.0`. The same frozen integration build passed all 123 selected cases: 75 SQLite, 21 PostgreSQL 17.12, 25 SQL Server 2025 (17.0.5065.9), and two MySQL 8.4.11. Each selected native xUnit case ID had one passing outcome and no skips.

## Mapped floating-point projection evidence

- Scalar and flat SQLite projections reused both caches on equivalent repeats and preserved `double` precision and nullable columns. After an update and a move, the flat projection reused L1, missed L2, and returned the current values.
- The SQLite provider and core built for `net10.0` and `net11.0`. The same frozen integration build passed all 124 selected cases: 76 SQLite, 21 PostgreSQL 17.12, 25 SQL Server 2025 (17.0.5065.9), and two MySQL 8.4.11. Each selected native xUnit case ID had one passing outcome and no skips.

## Mapped timestamp projection evidence

- SQLite reused both caches for a scalar nullable timestamp with a different bound ID. After an update and a move, it reused L1, missed L2, and read the current `NULL`. PostgreSQL reused L1 and the complete native batch for a flat projection of timestamp and nullable timestamp columns, returning the newly selected row.
- The SQLite provider and core built for `net10.0` and `net11.0`. The same frozen integration build passed all 126 selected cases: 77 SQLite, 22 PostgreSQL 17.12, 25 SQL Server 2025 (17.0.5065.9), and two MySQL 8.4.11. Each selected native xUnit case ID had one passing outcome and no skips.

## Mapped GUID projection evidence

- PostgreSQL reused the L1 template and the complete native batch for scalar and flat UUID projections. The repeat selected a different row, returned its current UUID, and distinguished `Guid.Empty` from `NULL`.
- The SQLite provider and core built for `net10.0` and `net11.0`. The same frozen integration build passed all 127 selected cases: 77 SQLite, 23 PostgreSQL 17.12, 25 SQL Server 2025 (17.0.5065.9), and two MySQL 8.4.11. Each selected native xUnit case ID had one passing outcome and no skips.

## Mapped time-of-day projection evidence

- PostgreSQL reused L1 and the complete native batch for flat time-of-day and scalar nullable time-of-day projections. The repeat preserved microsecond precision and distinguished midnight from `NULL`. SQLite rejected the nullable projection with its existing provider error and recorded no L1 hits.
- The SQLite provider and core built for `net10.0` and `net11.0`. The same frozen integration build passed all 129 selected cases: 78 SQLite, 24 PostgreSQL 17.12, 25 SQL Server 2025 (17.0.5065.9), and two MySQL 8.4.11. Each selected native xUnit case ID had one passing outcome and no skips.

## Mapped timestamp-with-offset projection evidence

- PostgreSQL reused the L1 template and complete native batch for flat and scalar nullable timestamp-with-offset projections. Different bound IDs selected current values, PostgreSQL normalised the offsets to UTC, and a scalar repeat returned `NULL`.
- The SQLite provider and core built for `net10.0` and `net11.0`. The same frozen integration build passed all 130 selected cases: 78 SQLite, 25 PostgreSQL 17.12, 25 SQL Server 2025 (17.0.5065.9), and two MySQL 8.4.11. Each selected native xUnit case ID had one passing outcome and no skips.

## Mapped binary projection evidence

- PostgreSQL reused the L1 template and complete native batch for scalar and flat `bytea` projections. Changing the bound ID returned different payload bytes, and the projections distinguished an empty array from `NULL`.
- The SQLite provider and core built for `net10.0` and `net11.0`. The same frozen integration build passed all 131 selected cases: 78 SQLite, 26 PostgreSQL 17.12, 25 SQL Server 2025 (17.0.5065.9), and two MySQL 8.4.11. Each selected native xUnit case ID had one passing outcome and no skips.

## Mapped duration projection evidence

- PostgreSQL reused L1 and the complete native batch for scalar and flat interval projections. The flat projection preserved microseconds and returned the negative duration on the repeat. The scalar projection distinguished a zero interval from `NULL`.
- The SQLite provider and core built for `net10.0` and `net11.0`. The same frozen integration build passed all 132 selected cases: 78 SQLite, 27 PostgreSQL 17.12, 25 SQL Server 2025 (17.0.5065.9), and two MySQL 8.4.11. Each selected native xUnit case ID had one passing outcome and no skips.

## Mapped unsigned integer projection evidence

- MySQL reused L1 and L2 for flat and scalar unsigned integer projections. The flat repeat returned `uint.MaxValue` and `ulong.MaxValue` without narrowing, and the scalar repeat distinguished zero from `NULL`.
- The MySQL provider and core built for `net10.0` and `net11.0`. The same frozen integration build passed all 133 selected cases: 78 SQLite, 27 PostgreSQL 17.12, 25 SQL Server 2025 (17.0.5065.9), and three MySQL 8.4.11. Each selected native xUnit case ID had one passing outcome and no skips.

## Literal null read predicate evidence

- SQLite used separate templates for `IS NULL` and `IS NOT NULL`. Each repeat reused L1 and L2 with a different bound ID threshold. A move reused L1 without reusing the original executable. The null test selected the newly updated row, and the existing captured-null regression continued to bypass L1.
- The SQLite provider and core built for `net10.0` and `net11.0`. The same frozen integration build passed all 134 selected cases: 79 SQLite, 27 PostgreSQL 17.12, 25 SQL Server 2025 (17.0.5065.9), and three MySQL 8.4.11. Each selected native xUnit case ID had one passing outcome and no skips.

## Literal null predicates on text and decimal columns evidence

- PostgreSQL reused L1 and the complete native batch for a predicate combining a text null check and a negated decimal null check. Changing the bound ID threshold and filling in a missing text value returned the current matching row.
- The PostgreSQL provider and core built for `net10.0` and `net11.0`. The same frozen integration build passed all 135 selected cases: 79 SQLite, 28 PostgreSQL 17.12, 25 SQL Server 2025 (17.0.5065.9), and three MySQL 8.4.11. Each selected native xUnit case ID had one passing outcome and no skips.

## Literal null mutation predicate evidence

- SQLite reused separate L1 templates for an update combining `IS NOT NULL` with a bound ID and a delete with only `IS NULL`. The repeat reused the complete executable, updated another row with the current assignment value, and deleted the row that became null between executions. Captured nullable comparisons still bypassed L1.
- The SQLite provider and core built for `net10.0` and `net11.0`. The same frozen integration build passed all 136 selected cases: 80 SQLite, 28 PostgreSQL 17.12, 25 SQL Server 2025 (17.0.5065.9), and three MySQL 8.4.11. Each selected native xUnit case ID had one passing outcome and no skips.

## Direct Boolean mutation predicate evidence

- SQLite reused L1 for an update combining a direct Boolean column with a bound ID and for a delete with a negated Boolean column alone. The warm execution reused L2, updated another row, and deleted the false row inserted between runs.
- The SQLite provider and core built for `net10.0` and `net11.0`. The same frozen integration build passed all 137 selected cases: 81 SQLite, 28 PostgreSQL 17.12, 25 SQL Server 2025 (17.0.5065.9), and three MySQL 8.4.11. Each selected native xUnit case ID had one passing outcome and no skips.

## Column-to-column mutation comparison evidence

- SQLite reused L1 for an update combining a column comparison with a bound ID and for a delete with a column comparison alone. The repeat reused L2, updated the row matched by the new ID, and deleted the row whose column values changed between runs.
- The SQLite provider and core built for `net10.0` and `net11.0`. The same frozen integration build passed all 138 selected cases: 82 SQLite, 28 PostgreSQL 17.12, 25 SQL Server 2025 (17.0.5065.9), and three MySQL 8.4.11. Each selected native xUnit case ID had one passing outcome and no skips.

## Decimal column-to-column mutation comparison evidence

- SQLite reused both mutation templates and the complete executable. The update bound a different ID and decimal assignment. The delete compared current database values and removed the row whose ceiling had fallen below its amount since the first execution.
- The SQLite provider and core built for `net10.0` and `net11.0`. The same frozen integration build passed all 139 selected cases: 83 SQLite, 28 PostgreSQL 17.12, 25 SQL Server 2025 (17.0.5065.9), and three MySQL 8.4.11. Each selected native xUnit case ID had one passing outcome and no skips.

## Column-to-column read comparison evidence

- SQLite used separate L1 templates and L2 executables for the direct and negated comparisons of mapped `decimal` columns. Repeat executions bound different ID thresholds and read updated table values. Moving the direct read after a sibling query reused its L1 template.
- A local `net11.0` integration build passed without warnings. The same binaries passed all 139 selected cases: 68 SQLite explicit batch cache cases, 15 SQLite temporary table batch cases, 28 PostgreSQL 17.12 cases, 25 SQL Server 2025 (17.0.5065.9) cases, and three MySQL 8.4.11 cases. Every selected native xUnit case ID had one passing outcome and no skips.

## Acceptance matrix traceability

The [integration tests](../../../tests/nextorm.integration.tests/Core/Step4/Mutations/ExplicitBatchExecutableCacheTests.cs) cover each scenario in the approved design:

| Scenario | Test and observable result |
| --- | --- |
| Equivalent batch with new bindings | `JoinedCommandReuseHonorsTheCurrentConnectionTimeoutOrContextOverride` checks the same joined command with a new value. `OrderedShapeKeepsTwoResultSetsAndTheirCurrentBindings` verifies joined result order and L2 reuse. `NativeBatchRebindsEveryChildBeforeItsNextExecution` checks L1 hits and exact native batch and child identity for both one- and multiple-statement batches. |
| Replace an independent sibling | `IndependentTemplateReadsCurrentPersistedRowsWhenTheTailChanges` checks the unchanged step's L1 hit, the complete L2 miss, and the new tail result. |
| Move an independent step | `IndependentStepReusesItsTemplateAfterSiblingReplacementAndReorder` checks two steps with separate, same-named captures, one repeated within a step. Reversing the steps preserves their L1 hits and result order; the complete L2 executable misses. |
| Use a separate live connection | `OptOutAndConnectionResetDoNotCheckOutAnOldExecutable` checks an L1 hit on the second open SQLite connection, an L2 miss, and the second connection's bound result. |
| Repeat a batch-local consumer, then change the tail | `FlatTempProjectionRequiresTheSameProducerAndOrderedResults` checks scoped L1 and L2 hits on an equivalent CTAS batch. Replacing the tail misses both scoped L1 and L2; repeating the named consumer alone yields no standalone L1 hit. |
| Change an opaque producer or its result schema | `VerbatimTempProducerBypassesBothCaches` checks equivalent raw batches with new bindings, a changed tail, and a different raw table schema and projection. The current SQL executes in all cases without cache hits. |
| Read current persisted rows after changing a sibling | `IndependentTemplateReadsCurrentPersistedRowsWhenTheTailChanges` changes both the stored value and the bound ID and verifies the new value on an L1 hit. |
| Change a value that requires different literal SQL | `ChangedLoweredLiteralCannotReuseTheOldExecutable` verifies distinct lowered MySQL SQL, an L2 miss for the changed literal, and the new text written and read back. |
| Repeat actual writes and reads | `ARepeatRunsTheWriteAndUsesOnlyTheCurrentTransaction` checks write-template and executable reuse alongside fresh reads and persisted row IDs. The native test also verifies all rows written on both executions. |
| Overlap and release a reader | `OverlappingReaderDoesNotShareTheLeasedExecutable` keeps a reader open while SQLite runs the same shape with different bindings. `EarlyStreamDisposalDoesNotRepublishTheLeasedExecutable`, `CancelledStreamDoesNotReturnTheLeasedExecutable`, and `FailedCheckoutDiscardsTheExecutable` verify that the next execution doesn't get the retired object and that a later completed execution can reuse its replacement. |
| Refresh settings and transaction | `JoinedCommandReuseHonorsTheCurrentConnectionTimeoutOrContextOverride` observes the timeout on the same joined command. `ARepeatRunsTheWriteAndUsesOnlyTheCurrentTransaction` and `NativeBatchIsReusedBeforeDuringAndAfterATransaction` verify rollback and a subsequent hit outside the transaction. |
| Disable caching with warm entries | `OptOutAndConnectionResetDoNotCheckOutAnOldExecutable` checks both hit counters on the opted-out query and confirms that a normal repeat can still reuse both caches. `ContextCacheOptOutBypassesBothLevels` also checks opted-out reads and inserts after equivalent templates have been warmed. |

The final local `net11.0` verification passed all 139 selected cases on a single build: 83 SQLite, 28 PostgreSQL 17.12, 25 SQL Server 2025 (17.0.5065.9), and three MySQL 8.4.11. The native xUnit results matched the discovery roster with no skips or duplicates. The integration assembly SHA-256 was `97718a10ac72c28a15bbb6cf99b2fa6dd5d6414947c070096c1dea292388266a`.

The [last feature-branch CI run](https://github.com/AlexeyShirshov/nextorm/actions/runs/46418309940), at `95b3ce58`, failed 65 PostgreSQL integration cases with the same `Int32[]` parameter binding error. The failure also reproduced on the earlier `1.0.12` baseline. The fix (`e291d3c2`) is in the current `1.0.12`, whose [CI run passed](https://github.com/AlexeyShirshov/nextorm/actions/runs/46394934503). The feature branch still needs integration with the current `1.0.12` and verification of the combined candidate in CI.
