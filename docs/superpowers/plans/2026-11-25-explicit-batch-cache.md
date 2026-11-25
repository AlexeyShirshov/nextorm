# Explicit batch cache implementation plan

Tracking: [nextorm #419](https://github.com/AlexeyShirshov/nextorm/issues/419), milestone `1.0.12`. This checklist implements the [approved design](../specs/2026-11-25-explicit-batch-cache-design.md) in the #419 worktree without changing public APIs.

- [x] **Initial L2 checkout.** Mark eligible public batches without marking implicit lazy-temp batches. In `BatchRunner`, lease the complete executable on the selected connection by exact statement text, ordered parameter layout, result shape, and execution route. Rebind with the existing provider factories, keep ownership until reader disposal, and discard failed or invalidated objects. Cover sync, async, multiple results, and streams.
- [ ] **Independent L1 templates.** Extend batch rendering with a bounded static template store. Admit only structurally proven independent steps. Use renderer-recorded logical placeholder occurrences instead of matching text. Validate shape without retaining the input command or closures, extract values from the current invocation, and assign physical names at the step's current position.
- [ ] **Batch-scoped L1 templates.** Classify dependencies before probing standalone templates. Key dependent templates on the entire ordered expanded batch, including effective temp/capture definitions. Do not admit opaque inputs unless the available identity and binding evidence is sufficient; preserve the fresh path on a miss or refusal.
- [ ] **Verification.** Run focused unit tests for keys, binding, and lifetime and live tests for joined SQLite and native PostgreSQL execution. Assert cache reuse separately from current results and repeated effects. Include changed siblings, moved steps, isolated connections, changed dependent scope, literal specialization, transaction changes, cancellation, and cache opt-out. Follow the repository's bounded integration workflow; record unavailable provider evidence separately.

## L1 implementation notes

- Do not store an ordinary `QueryPlan` clone as a batch template. `QueryCommand.CopyTo` copies prepared predicates and select lists; those can still reference the inputs whose values the batch cache must not retain.
- Extend `QueryPlanner.RenderSource` with the existing `SqlParameterTemplateCapture` when it renders a candidate step. Compile the captured occurrences into a logical slot layout on a miss. A hit must assign the current batch's placeholder names without searching for tokens inside SQL strings or comments.
- Before admitting a structural key, establish the effective mapping and SQL options as well as whether prepared filters, raw fragments, converters, or value-dependent lowering change the text. Keep unsupported cases on the existing renderer. An exact SQL hash after rendering is a valid L2 probe, not evidence that L1 avoided rendering.

## Initial L2 evidence

- The core build passed for `net10.0` and `net11.0`. On one frozen integration build, all 20 selected SQLite cases and the PostgreSQL case passed, with one passing event per native xUnit case ID and no skips.
- The integration test on PostgreSQL 17 returned two result sets with current values on both executions (`[1, 2]` cold and `[3, 4]` warm). It reached the native `DbBatch` route and recorded one complete-executable checkout from L2.
- These checks cover the first L2 slice, not the full acceptance matrix. Shared templates for independent and dependent steps are still outstanding.
