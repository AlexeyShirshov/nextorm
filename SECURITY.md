# Security policy

## Supported versions

Security fixes are applied to the latest released version of each package.

## Reporting a vulnerability

Please report security issues **privately** — do not open a public issue.

Use GitHub private vulnerability reporting:
<https://github.com/AlexeyShirshov/nextorm/security/advisories/new>
(Security tab → Report a vulnerability).

A useful report includes:

- the affected package and version (or commit),
- a minimal reproduction (query/API call and provider),
- the impact you observed (for example: SQL injection, unsafe deserialization, path traversal).

We aim to acknowledge a report within 3 business days and to keep you informed while a fix is
prepared. Once a fix is released we publish an advisory and credit the reporter unless you ask to
stay anonymous.

## Scope

The shipped libraries under `src/` (the engine, SQL providers and extensions). Test, benchmark and
example code is not part of the published surface and is out of scope.

## Safe harbor

We will not pursue legal action against researchers who act in good faith: they report privately,
do not exfiltrate or modify data, and do not disrupt services while testing.
