# BPS.Canvario.Tool (canvasctl)

The command line of Canvario. A report is one small JSON file (a "recipe"); `canvasctl` checks it and draws it.

```
dotnet tool install --global BPS.Canvario.Tool

canvasctl validate report.json            # check a recipe, in plain words
canvasctl schema                          # print the recipe format (JSON Schema)
canvasctl plan report.json --dialect postgres                      # list the SQL a report needs (any language)
canvasctl draw report.json --rows rows.json --dialect postgres     # draw the page from the rows your code fetched
```

`plan` and `draw` let an app in any language (Node, Python...) keep its own database connection: it runs the planned SQL itself and hands back the rows. Dialects: sqlserver (default), postgres, sqlite, duckdb, mysql. Exit code 3 from `draw` means more queries are needed.

Apache 2.0. The library is the `BPS.Canvario` package.
