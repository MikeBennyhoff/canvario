| Task | Checks | Draws | Task met | Why not |
|---|---|---|---|---|
| 01-total-pipeline | yes | yes | yes |  |
| 02-count-opportunities | yes | yes | yes |  |
| 03-deals-won | yes | yes | yes |  |
| 04-average-deal | yes | yes | yes |  |
| 05-largest-deal | yes | yes | yes |  |
| 06-amount-by-stage | yes | yes | yes |  |
| 07-count-by-owner | yes | yes | yes |  |
| 08-amount-over-time | yes | yes | yes |  |
| 09-top-five-accounts | yes | yes | yes |  |
| 10-top-ten-table | yes | yes | yes |  |
| 11-stage-mix | yes | yes | yes |  |
| 12-stage-by-owner | yes | yes | yes |  |
| 13-lineitem-totals | yes | yes | yes |  |
| 14-product-mix | yes | no | no | draw: The report could not be drawn: Binder Error: Referenced column "Product2Id" not found in FROM clause! Candidate bindings: "AccountId", "Amount", "Id"  LINE 1: ...("Quantity") AS Value FROM "salesforce"."Opportunity" GROUP BY "Product2Id" ORDER BY "Product2Id" ASC                                                                           ^ |
| 15-first-half-2026 | yes | yes | yes |  |
| 16-big-deals | yes | yes | yes |  |
| 17-stage-card | no | no | no | check: The recipe has a wrong shape: The JSON value could not be converted to System.String. Path: $.blocks[0].query.measures[0] / LineNumber: 0 / BytePositionInLine: 254. |
| 18-owner-cards | yes | yes | yes |  |
| 19-amount-and-count | yes | yes | yes |  |
| 20-lineitems-by-stage | yes | no | no | draw: The report could not be drawn: block 'bar-chart' (Bar): dimension 'Opportunity.StageName' is not a valid identifier. |
| 21-overview-page | yes | yes | yes |  |
| 22-amount-with-trend | yes | yes | yes |  |
| 23-edit-title | yes | yes | yes |  |
| 24-edit-add-total | yes | yes | yes |  |
| 25-edit-group-by-owner | yes | yes | yes |  |
| 26-edit-top-five | yes | yes | yes |  |
| 27-edit-leave-out-lost | yes | yes | yes |  |
| 28-edit-count-instead | yes | yes | yes |  |
| 29-edit-average | yes | yes | yes |  |
| 30-edit-add-note | yes | yes | yes |  |

30 tasks: checks 97%, draws 90%, task met 90%, answered 100%.
