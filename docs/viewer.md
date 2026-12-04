# Using Canvario – The Open Canvas Editor

The viewer shows one report file and follows it. You (or an AI) edit the file anywhere; the viewer shows the result.

## Install

Windows 11, 64-bit. Download from the [Releases page](https://github.com/MikeBennyhoff/canvario/releases). Either run `Canvario-Setup-<version>.exe` (installs for your own account, no administrator needed), or unzip the app folder anywhere and run `Canvario.exe`. From version 0.1.1 the app and the installer are **signed**. Windows may still warn on a new release: choose **More info**, check that the publisher is Bennyhoff Products And Services LLC, then **Run anyway** (see [signing.md](signing.md)). Nothing else has to be installed.

## The toolbar

Under the menu, each button has a small picture and a short label, in three groups: **Open**, **Save** (saves what you typed in the code box), **PDF** and **Email**; then **Refresh** (read the file again, F5), **Code** (View code) and **History**; then the two blue AI buttons, **Select area** and **Copy for AI**. The buttons and the menu items are the same switches, so either one works. A button that is switched on (Code, History, Select area) has a clear outline. Hover a button for its name and shortcut.

On the right is a **status chip** (hover it to see how long the page took to draw and how big it is): *Up to date*, *New version waiting*, *Problems (n)* or *No report open*. It only repeats what the colored bars below say.

- **Drag a report file (.json) onto the window** to open it.

- **Copy for AI** (the blue toolbar button, also Help > Copy AI instructions) copies everything an AI needs in one paste: this file's path, what you selected and your note, the problems on the red bar when it is showing, and the rules for writing a Canvario report. A part with nothing to say is left out, so with nothing selected and no problems it is the file path and the rules. Paste it into any AI, then ask for the change you want. The AI edits the file and the viewer shows the result.
- **Ideas** (the lightbulb) lists sentences to start from, such as "Make the selected bar yellow." Pick one and it is copied with the file, your selection and the rules. Nothing is sent anywhere; you paste it into your AI.
- **Copy for AI** on the red bar copies the file path and the problems it lists, so an AI can fix them.
- **View > Load new versions automatically** (off by default): a new valid version then replaces the page at once instead of waiting behind the blue bar. A version with problems never replaces the page.
- **File > Copy publish line** copies the words to give an AI that has your Data-Studio-MCP tools, to import this report and then publish or schedule it, each step after your yes. The viewer starts nothing.
- **File > Copy schedule line** (daily, weekly or monthly) copies the words to give an AI that has your Data-Studio-MCP tools, to import this report and set up a schedule, each step after your yes. The viewer starts nothing.
- **File > Open a saved page**: open a page a run left behind (a `.html` from "Save as web page" or a page you saved from a link) to look at it. It is read only: no code, no history, no save, no selection, and a bar says "Saved page from <date>, not live". It is a copy of one moment, never refreshed.
- **File > Open report requests** shows what readers asked to have changed, from a `requests.json` that Data-Studio-MCP wrote: the ask in their words and the part they pointed at. Pick one and press **Open this report** to start the edit. It is read only; a request is closed in Data-Studio-MCP.
- **File > Open example** lists the example reports. They open from a copy in `%LOCALAPPDATA%\Canvario\Examples`, so you can edit them; a copy you changed is never overwritten.

## Open a report

- **File > Open report** (Ctrl+O): choose the `.json` file. **File > Open recent** lists the last eight.
- Or from a command line: `Canvario.exe C:\path\to\report.json`.
- The data is found beside the file: a `sources.json` says where the CSV (or JSON) files are, or a folder called `data` is used. A JSON file is an array of row objects, one file per table, with the same size limit as a CSV. See `spec/canvario-report-spec.md`, section 9.

## When the file changes

You do not have to do anything. When a new version of the file is saved:

- **A valid new version:** a blue bar says "A new version of this report is available" and the page you are reading does **not** change. The bar also says what changed, for example "1 block changed (bar), 1 added (note)", so you can decide whether to load it. Press **Load it** when you are ready.
- **A version with problems:** a red bar lists what is wrong in plain words and says "The last good version is still shown". The page stays as it was.
- **A yellow bar** means a field was not understood and was ignored (usually a spelling mistake), or that the page drew something empty or differently from what the file asked, for example a chart with no values or all zeros.
- Putting the version you are looking at back clears the bars.

## Select an area, to show an AI exactly what you mean

**View > Select an area** (Ctrl+K), then click a bar, a table row, a number or a block on the page. The part you picked is outlined, and a bar under the page says what it is, for example: `bar "Closed Won: 3.6M" in block "bar" (Bar)`.

- **Copy for AI** copies text to paste into any AI: the file path, the block's id and type, and the bar or row with its label and value. Then you can say "make this bar yellow" and the AI knows which one.
- **Copy picture** copies a picture of just the selected part, without the outline.
- **For AIs that read files:** while something is selected, the viewer keeps a small file `.canvario/<report file name>.selection.json` beside the report with the block ids, bar or row labels and your note (no data). It is deleted when you clear the selection or close the window.
- **Note box**: type what you want about the selected part ("too small"); it goes into Copy for AI.
- **Add another** picks one more area. Copy for AI then lists them all; the newest one is outlined.
- **When the file changes** and the page is drawn again, the viewer finds the same block, bar or row again by its name and keeps it selected. If it is gone, you are told.
- **"Where this number comes from"** is shown under the selection bar for a block with a query: the total or count, the column, the table, the grouping, the period and the filters, in plain words. It is read from the file, never from the data.
- **Clear** removes the outline. Loading a new version of the page also clears it.
- Clicking space that is not part of any block selects nothing.
- The page still runs no script: the viewer uses the browser's own element picker and outline from outside the page.

## The file path and the code

- **The full path of the open file is always shown at the bottom**, with a **Copy path** button. Paste it to an AI so it knows which file to edit.
- **View > Report code** (Ctrl+E) shows the file as text. **Copy code** puts all of it on the clipboard to paste to an AI. You can also type in the box and press **Save**.
- A save from the box works like any other save of the file: it is kept in History, and the page changes at once only if the new text is a valid report. If it has problems, the red bar lists them and the last good page stays.
- If an AI or another program saved the file after you opened the code box, **Save is refused** so their work is not overwritten. Copy what you need, press **Reload from file**, and make your change again.
- The box follows the file while you have typed nothing. Once you have typed, it leaves your text alone.
- **A live check runs as you type** and says under the box, in green, amber or red, either "Looks valid." or what is wrong, with the line and column for broken JSON. Click the message to jump to that line. It uses the same checks as a saved file but needs no data, so "Looks valid" means the file would be accepted, not that it will draw: a missing data file only shows after a save.

## Undo, the Reports list and getting help

- **Edit > Undo last change to the file** and **Redo** step back and forward through the versions of the file, whoever made them (an AI, an editor or this window). The file on disk is replaced, the page shows it at once, and every version is also kept in History. Opening another report starts the list again.
- **View > Reports list** (Ctrl+L) lists the other reports in the open file's folder, then the ones you opened lately. Double-click one, or press Enter, to open it. It lists file names only.
- **Help > Copy problem report** copies the viewer version, your system, the report's file name (never its folder, contents or data) and the problems shown, to paste into an email. Nothing is sent.
- **Keyboard and screen readers:** every button, box and list has a name a screen reader can say, Tab moves through the toolbar in order, and the focused button has a heavy dark outline. Every menu item has a key letter (Alt+F, Alt+E, Alt+V, Alt+H).

## History: going back

**View > History** (Ctrl+H) opens a panel with every version of this file the viewer has seen, newest first, including the ones that had problems. Choose one and press **Put this version back**: the file on disk is replaced by that version and the page shows it.

- The box under the list shows what would change: the chosen version against the file as it is now (- was there, + is there now).
- The version it replaced is kept in the history, so you can undo a revert the same way.
- If the file was saved again since you last looked, nothing is reverted and you are told; reload and choose again.
- The newest 50 versions are kept in `.canvario\history\<file name>\` beside the report. It is safe to delete that folder. It is a good idea to leave it out of anything you share.

## Put a report in an email (Outlook)

Press **Email** on the toolbar (or **File > Copy for email**), then paste into a new Outlook message (Ctrl+V). You get the report's title and subtitle, a **picture of the whole page**, and the **headline numbers** (the KPI tiles) as a small table under it. The picture carries the look, because Outlook cannot draw a web page's charts; the table keeps the numbers readable on a phone or with images blocked. A report with no KPI tiles pastes its title and the picture.

- The same copy also holds a plain-text version (title and numbers), for an app that takes no pictures.
- The picture file the pasted message points at is a picture of your page, so it does not stay: files older than an hour are removed each time you press Email, and when you close the viewer anything older than ten minutes goes (the newest stays briefly so a paste a moment after closing still works).
- The viewer never opens Outlook and never sends anything: it only fills the clipboard.
- If your Outlook shows a picture placeholder (Outlook settings can block pictures), choose **File > Save as PNG** and attach the file instead.

## Exported customer data

If Data-Studio-MCP exported data for a report into its folder, the yellow bar says so: who it was for, when, and when it is meant to be deleted. Past that date it says **EXPIRED**, and if any exported CSV no longer matches the checksum recorded at export it says **DATA CHANGED** and names the file (it still opens: you may have edited it on purpose). Treat that folder as confidential and delete its `data` folder (or ask for `purge_canvas_exports`). The viewer only reads the small marker file for this; it never opens your data to say it.

## Save as web page is locked down

Every page the viewer draws carries a strict Content-Security-Policy tag (no script, no network, no frames, styles and data pictures only), so a saved web page opened in any browser cannot run code or load anything from outside, even if the file is edited.

## Share a report

- **File > Save as web page** saves the page you are looking at as one HTML file. It holds no script and needs no other file, so you can email it to someone who does not have the viewer.
- **File > Save as PNG** saves a picture of the whole page at the width you choose (the window's width, 800, 1200 or 1600 pixels). **File > Copy picture of the page** puts the same picture, at the window's width, on the clipboard to paste into an email or a chat. Very tall pages are cut at 16,000 pixels and you are told.
- **File > New report from an example** saves a copy of any example, with its data, under a name and folder you choose, and opens it. It never replaces a data mapping or data files that are already in that folder.
- From a command line: `Canvario.exe report.json --png out.png --width 1200` and `Canvario.exe report.json --html out.html` save and exit, like `--pdf`.

## Zoom and find

**View > Zoom in / Zoom out / Actual size** (Ctrl + plus, Ctrl + minus, Ctrl+0) changes how big the page is drawn. **View > Find on the page** (Ctrl+F) opens a bar: type, press Enter for the next match, Shift+Enter for the previous one. It searches the text you can see (not tag or class names), outlines every match and scrolls to the current one, and says "2 of 5". The page still runs no script.

## Save as PDF and print

**File > Save as PDF** (Ctrl+S) and **File > Print** (Ctrl+P) use the page as drawn, with its colors. **File > Page layout (PDF)** chooses portrait or landscape and a scale (100, 90, 75 or 50 percent); it is remembered, and applies to Save as PDF. From a command line, `Canvario.exe report.json --pdf out.pdf` always uses portrait at 100 percent, saves the PDF and exits (exit code 0 on success): handy in a script.

## About

**Help > About Canvario** shows the version, who made it and the website address with a **Copy link** button. The viewer never starts a browser or any other program itself.

## Check that the lockdown works

`Canvario.exe --selftest result.json` loads deliberately hostile pages into the real window (a script, a redirect, a frame, an image and a style sheet from the web) and writes what happened. It exits 0 only if every one of them was seen to be refused. `tools/Smoke-Viewer.ps1` runs this and the rest of the checklist against the real window.

## If something looks wrong

| You see | Probably |
|---|---|
| "The page viewer (Microsoft Edge WebView2) could not start" | The WebView2 runtime is missing or blocked. It ships with Windows 11; on older Windows install the "Evergreen Runtime" from Microsoft. |
| A red bar with "No data found" | There is no `sources.json` and no `data` folder beside the report. |
| A red bar naming a column | The column is not in the CSV; copy the name from the CSV's first row. |
| Nothing happens when the file is saved | Some editors save by replacing the file, which is handled; a file on a network share or a sync folder can be slow. Press F5. |
