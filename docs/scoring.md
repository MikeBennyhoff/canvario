# Scoring: how well does an AI write a Canvario report?

The scoring set measures one thing: given a plain-English request and the same sample data, does the AI write a recipe that is **accepted**, **draws**, and **does what was asked**? It uses no model of its own and no network: anyone can run it on any AI and compare.

## What is in the set

- `scoring/tasks/`: 30 tasks, each a short request ("A bar chart of the total amount by stage, biggest first."). 22 ask for a new report; 8 ask for a change to an existing one (the starting recipe is one of the examples). The data is the invented sample data in `examples/data`.
- `scoring/reference/`: one reference answer per task, written by hand. They exist to prove the tasks can be solved and the checks are sound: all 30 score 100 % (a test enforces it).
- `scoring/prompt-guide.md`: the short guide every model is given with every task.
- `scoring/adapters/`: a script that runs the set against Ollama. Other models: see below.

## The three levels

| Level | Question | Decided by |
|---|---|---|
| Checks | Does the recipe pass the validator? | `canvasctl validate` (same code as the spec's conformance cases) |
| Draws | Does it draw against the example data? | the reference renderer |
| Task met | Does it contain what the task asked for? | the task's own checks, read from the recipe (blocks used, columns used, aggregate, filter, limit, title text; for a change: blocks that must stay exactly as they were) |

A recipe that fails an earlier level is not checked at the later ones. The checks read the recipe, not the model, so two runs are comparable.

## Running it on any AI

```
canvasctl prompts --root <canvario folder> --out-dir prompts     # one prompt per task: <task>.txt
# give each prompt to your model; save each reply as answers/<task>.txt   (a code fence or chatter around the JSON is fine)
canvasctl score   --root <canvario folder> --answers answers     # prints a table and a summary
```

`canvasctl score` exits 0 only when every task is met. For Ollama, `scoring/adapters/ollama.ps1` does the middle step for you (temperature 0, one task at a time, resumable). For a hosted model, write the same loop around its API: send the text of each prompt file, save the reply text.

## Reporting a result fairly

When you publish a score, say: the date, the exact model name and version, the temperature, the version of this set (the Git commit), how many tasks, and the three percentages. Do not compare numbers across different versions of the set. A score here says how the model did on these 30 tasks and this one dataset; it does not say how good the model is in general.

## Results

Two models have been scored so far. Each run's answers, score table and settings are in `scoring/published-results/`, so anyone can re-score them.

| Date | Model (version) | Temperature | Set version | Checks | Draws | Task met |
|---|---|---|---|---|---|---|
| (the reference answers) | handwritten | n/a | this commit | 100 % | 100 % | 100 % |
| 2026-11-13 | gemma3:27b (Ollama, Q4_K_M as pulled) | 0 | `e6e84d56` | 97 % | 90 % | 90 % (27 of 30) |
| 2026-11-13 | qwen2.5-coder:32b (Ollama, as pulled) | 0 | `e6e84d56` | 97 % | 97 % | 87 % (26 of 30) |

**The gemma3:27b run:** one pass, one task at a time, context 8192 tokens, reply cap 3000, on a single local GPU (the model took about 3 minutes to load once, then 13 to 40 seconds a task). All 30 answered. The three misses were all the model's own mistakes: task 14 used the wrong table (`Opportunity` instead of `OpportunityLineItem`), task 17 wrote `measures` as objects instead of column names (refused as a wrong shape), task 20 wrote a dotted name, `Opportunity.StageName` (refused as not a valid identifier). Every miss came with a message that says what to fix.

**The qwen2.5-coder:32b run:** same settings as above. All 30 answered. Four misses: tasks 09 and 26 drew but had no callout block, task 17 drew but had no KPI block, and task 16 wrote a filter with min (refused as a wrong shape). The model gets the shape right more often than gemma3:27b (draws 97 % against 90 %) but misses more of what the task asked for (87 % against 90 %). The gap is one task.

## The guide changed after these runs

Both runs above used the guide as it was at set version `e6e84d56`. On 2026-11-13 the guide gained a line about `highlights` (colouring a named bar or point). No task asks for highlights and its example overlaps no task, so scores should not move, but the set version is now different: re-run before comparing a new score with these rows. A task that asks for a highlight is not in the set yet.

## Known limits of this set (version `e6e84d56`)

- **The guide gives away three tasks.** `scoring/prompt-guide.md` carries worked examples that match tasks 03 (deals won), 09 (top five) and 21 (a Headline section). A model can copy them, so those three are easier than the rest. Without them gemma3:27b met 24 of 27 tasks (89 %).
- **The examples also steer answers.** In task 14 the model pasted the guide's "Deals won" block into an unrelated report. A later version of the set should use examples that overlap no task; its scores will not be comparable with this version's.
- **One run, one model, one dataset, temperature 0.** A different run, a different quantisation or another dataset can score differently. Two models have been run, and the gap between them is one task, so nothing here says which is better.

## Adding a task

Add `scoring/tasks/NN-name.json` (`id`, `kind`, `prompt`, optional `start`, and `checks`) and `scoring/reference/NN-name.json`. Run the tests: the reference answer must pass all three levels. The available checks are listed in `src/Canvario.Cli/TaskChecks.cs`.


Note (2026-11-14): the prompt guide now says a pie or donut exists (`renderAs` pie, donut). Runs made before this date used a guide that said there was no pie; the task set itself is unchanged.
