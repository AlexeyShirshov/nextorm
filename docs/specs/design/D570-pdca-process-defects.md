# D570 — PDCA process defects (linqpad-providers-autonomous, cycle 1)

## LP-PDCA-01 — CRLF normalization via git-cygwin perl corrupted touched files (`r?n→rn`)

- **Symptom:** after the CRLF-normalization step, `dotnet build` failed with
  MSB4232 in `nextorm.linqpad.tests.csproj`, whose content read `rnet11.0-wirndows`,
  `PackageReferernce`, `FluerntAssertiorns` — an `r` inserted before nearly every `n`.
- **Root cause:** the normalization ran Git-for-Windows' cygwin `perl.exe -pi -e
  's/\r?\n/\r\n/g'` from PowerShell. The backslash escapes did not survive argv
  translation, so perl executed the literal program `s/r?n/rn/g`, inserting `r`
  before every `n` not already preceded by `r` in 22 touched files. A first run
  reported exit 0 with a byte-wise no-op (timestamps updated, LF unchanged), which
  masked the failure; the second run corrupted the text.
- **Effect on the cycle:** all 22 task files (tracked modifications, untracked new
  files, docs, status) were textually corrupted mid-DO. Recovery required an
  inverse transform matched line-by-line against HEAD (`518e0699`) for tracked
  files, naive inversion plus compiler-oracle fixes (`retun→return`,
  `Waning→Warning`, `intenal→internal`, …) for untracked files, and a full
  rebuild + 57-test offline re-run to re-establish the candidate. No commit,
  push or CHECK evidence was affected (evidence logs were not in the file list);
  the attempt counter was not changed (same attempt n=1, recovery inside DO).
- **Evidence:** `.pdca/linqpad-providers-autonomous/rv1/attempts/recover-rn.py`
  (HEAD-matched recovery; moved readers matched 107/107 and 113/113 lines),
  `build-recovery.log` (CS0117 `Waning`), `build-recovery2.log` (0W/0E),
  `test-recovery.log` (57 passed / 6 live-skipped, exit 0), status
  `.pdca/status/linqpad-providers-autonomous-1.md` §Defect history.
- **Prevention:** on native Windows, never pass regexes containing `\r`/`\n` to
  cygwin tools through PowerShell argv. Normalize line endings with a byte-exact
  method whose output is verified (read back: LF count == CRLF count, bare LF ==
  0, and a probe build) before running the destructive in-place edit on the real
  files — run the exact command on a scratch copy first and diff it. Treat a
  "successful" in-place rewrite that does not change the diagnosed property
  (LF-only → CRLF) as failure, not success.
