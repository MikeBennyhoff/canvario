# Contributing to Canvario

Thank you for helping. Every pull request is reviewed by the maintainer, so small and focused ones move fastest.

## Sign your commits (DCO)

There is no contributor licence agreement. Instead every commit carries a sign-off saying you have the right to contribute it, under the [Developer Certificate of Origin](https://developercertificate.org/):

```
git commit -s -m "Describe the change"
```

This adds a `Signed-off-by: Your Name <you@example.com>` line. A pull request with an unsigned commit fails the check; fix it with `git commit --amend -s` (one commit) or `git rebase --signoff` (several).

## Before you open a pull request

1. Run the tests: `dotnet test tests/Canvario.Tests`. They take a few seconds and include the conformance cases, the 17 examples, the scoring set and the security tests.
2. If you change what a recipe may contain, change **the spec, the schema and the conformance cases** in the same pull request. The schema is generated: run the tests once with `CANVARIO_UPDATE_GOLDEN=1`, then read the diff.
3. A new rule or message needs a conformance case. A new field needs an example.
4. Keep samples invented. Never add real company names, real people or real data, and never add a secret.
5. Say in the description what you checked and what you did not.

## What fits

- Fixes, clearer messages, more examples, more scoring tasks (with a reference answer that passes), better docs.
- A new data source (a database) is a bigger change: open an issue first so we can agree how credentials are handled (see `docs/threat-model.md`).

## What does not fit (yet)

Anything that makes the viewer fetch from the network, run a recipe's content, or hold credentials without a threat-model update.

## Behaviour

Be kind and be specific. Disagree about the work, not the person.
