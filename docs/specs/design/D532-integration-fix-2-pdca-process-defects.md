# D532 — PDCA process defects for the milestone-1.1.7-r2 integration fix-2

Internal specification for the linked corrective cycle `collection-milestone-1.1.7-r2-integration-fix-2`, cycle `N=1`, plan revision `r1`, attempt `n=1/3`, on the integrated collection tree `milestone-1.1.7-r2` (base/integration tip `99a9618512da786963db2d4a413209d476566f9f`). This records the process defect identified by the ACT retrospective; it does not alter the accepted CHECK result (all 6 criteria `met`) or the `PARENT-A-DOC-USAGE-COMBINATION` fix outcome. Public documentation does not link to this internal spec.

## FIX2-CHECK-HANDOFF-ACCESS

- **Stable key:** `FIX2-CHECK-HANDOFF-ACCESS` (category: `Evidence transport`).
- **Symptom:** Reading the CHECK handoff by its path under `.pdca/**` was blocked by `external_directory`. The driver had to retransmit the handoff in full inline, with a host-confirmed SHA-256. The same barrier was noted for the retrospective dispatch, which was likewise already sent inline.
- **Root cause:** The evidence-transport path through `.pdca/**` was unavailable to the reading role under the `external_directory` limitation. It is not established at what point the driver could have known in advance that the path was unavailable.
- **Effect on attempts/cycles:** One extra transmission step for CHECK round 1; no context loss and no candidate change are associated with it. No new attempt was consumed (`N=1`, `r=1`, `n=1/3` unchanged) and the accepted candidate was unaffected.
- **Evidence pointers:** `.pdca/milestone-1.1.7-r2/rv1/integration-fix-2/check-handoff-r1-n1.md` (sha256 `d8f81cc1163fabfbe9d6680881899ec4a9a3b24fd63005ff7143fe4106dbec7b`); CHECK round-1 transmission description recorded in `.pdca/status/collection-milestone-1.1.7-r2-integration-fix-2.md` §CHECK record (inline full handoff after `external_directory` blocker, driver-confirmed handoff sha256); ACT/retrospective handoff `.pdca/milestone-1.1.7-r2/rv1/integration-fix-2/retrospective-handoff.md` (host-reported sha256 `1625b6e2f06b1ef602f98a1943e0feb289d7a5b5cf1b32aef20aedab9490d9a1`); `.pdca/milestone-1.1.7-r2/rv1/integration-fix-2/retrospective-report.md`.
- **Prevention:** When the `external_directory` limitation is known, transmit the full handoff inline immediately if permitted, citing the original path plus the host-confirmed SHA-256. This avoids the retransmission step without widening role permissions.

## Context notes (not defects of this cycle)

- **Recovery after server restart worked.** The same CHECK session continued with its context intact after a server restart and no work was lost; the restart itself is not a process defect of this cycle.
- **Origin context not attributed.** The parent observation missed the wrong `Usage` line until parent recheck 1, which led to this corrective cycle. Why the line was missed does not follow from the transmitted materials; it was NOT attributed as a defect of this cycle, and no second key is assigned for it here.
- **CHECK round 1 raw report.** The raw CHECK round 1 report was not provided as a separate artifact and was not reconstructed; the retrospective used the driver-transmitted description and the persisted authoritative round 2 report `.pdca/milestone-1.1.7-r2/rv1/integration-fix-2/check-report-r1-n1-round2.md`.
- **Handoff identity used.** The ACT/retrospective handoff SHA-256 `1625b6e2f06b1ef602f98a1943e0feb289d7a5b5cf1b32aef20aedab9490d9a1` was used as reported by the host.

## Limits

- This specification records the process defect of this linked corrective cycle only; it is not a skill edit, does not reopen the accepted result, and does not change the `PARENT-A-DOC-USAGE-COMBINATION` outcome (`refuted on candidate; fixed/accepted, closed`).
- Whether the driver could have detected the `.pdca/**` path unavailability earlier is not established by the available evidence.
