# Owned test fixtures overlapped during cleanup

This internal record documents the lifecycle failure for maintainers running
serial integration tests with test-owned containers. It does not change the
accepted product or certify resource usage.

## owned-fixture-lifecycle-overlap

- **Cycle:** N2/r1/n1, candidate `1e68e5b7b3db96e130f7a6148f01f9082074cc5b`.
  See [the cycle status](../../../.pdca/status/issue-451-app-raw-policy-n2.md#defect-history).
- **Symptom:** Readiness checks and test processes ran serially, but previously
  created fixtures remained alive when the next provider started. This violated
  the one-live-fixture requirement.
- **Cause:** The cleanup routine looked for the full container name in the
  table-form inventory. The inventory truncated names, so the lookup missed the
  owned rows and the routine continued without confirming removal.
- **Effect:** The overlap occurred within attempt 1. It caused no new attempt or
  plan revision. Independent CHECK accepted functional criteria C1–C6; the runs
  do not establish performance or resource compliance.
- **Recovery:** The executor removed all ten owned containers by their full IDs
  from the successful creation receipts. The final inventory preserved all 13
  pre-existing IDs and contained none of those ten owned IDs.

### Prevent recurrence

1. When creating a fixture, record its full returned container ID in the run's
   ownership ledger. Do not infer ownership from a display name.
2. Remove the completed fixture by its recorded ID. Verify that the inventory
   no longer contains that ID before starting the next provider.
3. If removal or verification fails, stop before creating another fixture.
   Record the outstanding owned ID and the error. Never remove baseline resources.

These steps specify the prevention measure; they do not claim a launcher fix
was implemented or tested.

### Evidence

- [Accepted CHECK](../../../.pdca/issue-451-app-raw-policy/rv1/report-24320f8adea78f968fc674758cb8f333037e66f3f61160383ccf695fccee8c8a.md), lines 12–16.
- [Retrospective](../../../.pdca/issue-451-app-raw-policy/rv1/report-71037f75a14317242d0f5abc2603e4ef9eb03d8c3111f9de4b9e96fd083b06f9.md), lines 5–9.
- [Cleanup by exact ID](../../../.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/owned-fixtures/cleanup-id.log) and
  [final container inventory](../../../.pdca/issue-451-app-raw-policy/rv1/attempts/n2-r1-n1/owned-fixtures/inventory-final.log).
