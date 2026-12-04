# Threat model: what the viewer does with files it does not trust

Canvario's viewer opens a recipe file and a folder of CSV files. Once the project is public, **both can come from anyone**: an email attachment, a download, a pull request, an AI that was fed hostile text. This page says what could go wrong and what the code does about it. Every row with a test name is checked by the test suite on every change.

## What is protected

- The person's files and computer: nothing outside the data folder is read; nothing is run.
- The person's attention: the page they are looking at is not replaced or blanked by someone else's edit.
- Anyone the page is shown to later (in another tool): the page contains no script and fetches nothing.

## Who the attacker is

Someone who can write a recipe file, a CSV file, a `sources.json`, or the text inside them, and wants the viewer to run their code, read other files, take over the page, or hang. They cannot change the viewer program itself and have no access to the person's logins (the viewer holds none: v0.1 reads CSV files only and uses no network).

## What the viewer does

| Threat | What happens | Checked by |
|---|---|---|
| Script or markup in a title, label, note or caption | Shown as plain text (encoded), never drawn as markup | `Hostile_text_anywhere_in_a_recipe_is_encoded_not_drawn_as_markup` |
| Script or markup inside a CSV value | Encoded the same way | `Hostile_values_in_the_data_are_encoded_not_drawn_as_markup` |
| A link that runs code (`javascript:`, `data:`, `vbscript:`, `file:`) | Not a link; only `http`, `https`, `mailto` and relative targets are | `Only_http_https_mailto_and_relative_links_become_links` |
| SQL or punctuation in a column, table or schema name | Refused: a name is letters, digits and underscores | conformance cases, `A_table_or_schema_name_with_punctuation...` |
| A filter value that is an expression | Refused: a plain number or an ISO date only | conformance case `problem-filter-value-is-not-a-literal` |
| A page that fetches something when it opens | None does: no script, no `src`, no `link`, no style import; the only web address in a page is the SVG namespace name | `Every_example_is_valid_draws_...` (checks every example page) |
| `sources.json` pointing at `..\..\Windows` | Refused: a data folder must be inside the folder that holds `sources.json` | `Mapping_refuses_a_folder_outside_its_own_folder`, `A_mapping_that_points_outside_its_folder_is_refused` |
| A symlink or junction inside the data folder leading elsewhere | Refused: links are not followed | `A_junction_to_a_folder_outside...`, `A_symlink_to_a_folder_or_a_file...` (the symlink test needs a machine that may create symlinks; the junction test runs on any Windows account) |
| A huge recipe file | Refused above 2 MB, before it is read into memory | `A_file_over_the_size_cap...` |
| A huge CSV | Refused above 100 MB, before it is loaded | `A_csv_over_the_size_cap...` |
| A recipe that draws a page too big to show | Refused above 1.5 million characters | `A_page_too_large_to_show_is_refused` |
| JSON nested a thousand deep | A plain "not valid JSON" message, no crash | `Deeply_nested_json_is_a_problem_not_a_crash` |
| A draw that never ends | The viewer gives up after 30 seconds and shows a message | `A_draw_that_ignores_the_cancel_signal...` |
| A bad save while someone is looking | The last good page stays; the problems are listed beside it | `ViewerStateTests` |
| A new version while someone is reading | Waits behind a banner; the page never changes by itself | `ViewerStateTests` |
| A script in the page | Does not run (a script that changes the page title was seen not to) | `Canvario --selftest` in the running window, run by `tools/Smoke-Viewer.ps1` |
| A redirect (meta refresh) or a frame pointing at the web | Canceled; the window stays on its own page | `--selftest` |
| An image or style sheet from a web address | Refused at the network layer (any request to an http, https, ftp or file address gets a 403) | `--selftest` |
| Developer tools, right-click menus, script dialogs, browser shortcut keys, web messages, host objects, downloads, permission prompts | Off or refused; the settings are read back from the running window | `--selftest` (settings read back); downloads and permissions are refused in code and not exercised |
| History written next to the recipe | A copy of recipe text only, never data rows; a revert refuses if the file changed since you looked | `RecipeHistoryTests`, and a revert through the real window in `tools/Smoke-Viewer.ps1` |

## Known limits (be honest about these)

- **Two lockdown pieces are not exercised live:** a person clicking a link, and a page asking for a new window. They need a click, so `--selftest` cannot do them. Both are one-line handlers (a navigation is canceled; a new window is marked handled), and the redirect, frame and resource checks above go through the same handlers.
- **A draw that is given up on is not killed.** The viewer stops waiting after the time limit, but a query that ignores the cancel signal keeps running in the background until it ends. A deliberately slow recipe can keep a core busy for a while; it cannot take over the window.
- **`allowedRoles` is ignored.** The viewer shows any recipe to whoever opens it. Do not rely on it to hide a report.
- **Local files are only as private as the folder.** The viewer reads what it is pointed at and keeps nothing: it stores the last file name and the window size, never data.
- **Signing says who built it, not that it is safe.** From 0.1.1 the app and the installer are signed; 0.1.0 is not. The DLLs and the uninstaller are not signed, and Windows may still warn on a new release. See `signing.md`.
- **The installer has not been run on a clean machine.** It is built and the published app was run on a development PC; nobody has yet installed it on a fresh Windows 11 virtual machine.
- **Live databases are out of scope for v0.1.** When they arrive they bring credentials, and this page will need a new section.

## Reporting a problem

Follow `SECURITY.md`. Please do not open a public issue for something that lets a file run code or read other files.
