# Security

## Reporting a problem

If a recipe, a CSV file or a `sources.json` can make Canvario run code, read files outside the data folder, take over the page, or hang the viewer, please tell us privately first, through GitHub:

- Use GitHub's **Report a vulnerability** button on the repository's Security tab (private reporting). Please do not open a public issue for a security problem.

Please include the smallest file that shows the problem and what you expected. We will reply, say whether we agree, and tell you when it is fixed. Please give us a reasonable time before you publish details.

## What is in scope

Everything in `docs/threat-model.md`: the viewer, `canvasctl`, the CSV source and the loader. Out of scope: the sample data being "wrong", and recipes that are merely ugly.

## Supported versions

Only the latest release and the main branch get fixes while Canvario is v0.x.
