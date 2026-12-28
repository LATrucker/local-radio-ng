# Local Radio NG Administration

## Getting started

Select **Local Radio NG Administration** in the desktop info panel to open the default browser. NG determines the port, which defaults to 8331. The administration address stays local when you select a network adapter for remote playback. The desktop reports server failures or missing web assets. If Windows cannot open the browser, the desktop displays the address so you can copy it. [Default local settings address](http://127.0.0.1:8331/settings/)

Administration requires JavaScript, a current browser and a running NG server. Open the settings address through NG instead of opening `index.html` from disk. Playback continues on its current device. Configure keyboard and controller bindings, the simulator plugin, the overlay and volume in their existing controls.

Administration supports English, French, German, Italian, Polish and Spanish. The application language option follows NG. The system language option follows the browser. Unknown languages fall back to English. Use Ctrl+K to search settings. The game selection follows the running simulator and shows both games when neither is running. Select ATS or ETS2 to change the view for that browser tab.

At first startup, NG uses the Windows display language or an available regional variant. If neither is available, it uses UK English. A saved language choice takes precedence.

If you switch to browser playback from the simulator menu, the player restores the last valid truck position of the current session. Live telemetry takes over when it returns. In ATS, automatic tuning starts at the first allowed FM frequency when no favourite is in range.

## Data and recovery

| File in the application folder | Purpose |
|---|---|
| `settings/settings.json` | Port, language, bindings, overlay and other application settings. A damaged configuration stops startup before the main window opens. |
| `settings/local-radio-user-settings.json` | Schema 3 personalisation, including language, theme and filter profiles for each game. Older game and profile fields retain compatibility. Subsequent changes create a `.bak` copy. |
| `favourites/favourites_ats.json`, `favourites/favourites_ets2.json` | The **Original** lists for ATS and ETS2. An upgrade splits combined lists and archives the previous files. |
| `favourites/*_ats.json`, `favourites/*_ets2.json`, `favourites/favourites-active-<game>.txt` | Game-specific lists and the selection for the current session. |
| `favourites/favourites-default-<game>.txt` | The startup list for each game. **Original** is the default until you choose another. |
| `web/lib/js/radio-formats.json` | Format catalogue 1.14.0 with 17 categories and 78 genres from the ATS station list. The ETS2 online list currently has no format fields. |

Close NG and back up the application folder and user data before upgrading. The API can read a valid 2.3 server file in the application folder. The first-run migration can copy the settings file from local application data when the migration marker is absent. It reads the local data folder, while importing from another installation requires selecting the file. The old browser demo uses a separate store.

## Stations and filters

Administration opens in dark mode by default. **Manage stations** supports selecting multiple cities or areas, states, categories and genres. **Show** selects one view at a time. Categories and genres reflect the entries used by the ATS catalogue. Location names include the original name and an available translation.

Use **Overview** to allow or block ATS FM, HD, WX and AM for playback. All four bands start enabled and apply to favourites as well. The frequency band filter in **Manage stations** filters the displayed list. Allowed reception quality starts with all levels enabled. Turning off a level hides stations with that signal level from the offered stations and automatic tuning in both games. A currently playing station continues while it can be received.

Before the player provides its first inventory, Administration previews the configured station source in an isolated frame. The confirmed inventory includes any changes from `custom.js`. Bulk station edits require that inventory. Individual exclusions are available when ATS formats are unconfirmed. Reception still applies.

1. An individual exclusion or a disabled ATS band takes precedence.
2. An unambiguously matched favourite takes precedence over category and genre filters.
3. ATS applies confirmed categories and genres. A station in multiple valid genres is allowed when at least one of them is allowed. ETS2 currently skips genre filtering.
4. Other player restrictions, reception and stream availability still apply.

A unique `stationId` from the source takes precedence. Old composite IDs remain valid aliases. For duplicate old IDs, the position suffix depends on station order. Favourites can be matched or reassigned only where a station name is unique within its area. The existing favourite format cannot distinguish two streams with the same area and name.

## Favourites

In **Favorites**, search by city or area to open its favourites and stations. **Show all favorites** displays the selected file. Pages contain up to ten cities or areas and keep the favourites for each location together. The searchable filters support multiple states in ATS and multiple regions in ETS2, including when both games are selected. Removing a favourite preserves the current position in the list. Use the help icons alongside the favourites controls for details.

With **Both games** selected, **Active favorites file** lists files from both games. Switching a file keeps the other game's selection. **More options** reports the totals for both games. **Remove orphaned entries** requires confirmation and affects both active lists. Load all your custom stations before using it.

**More options → Create a new empty favorites list** asks for a name and at least one game. Both games are preselected. NG creates a separate file for each selected game and preserves existing files.

**Import Favorites** recognises the Local Radio 4.1.0 format and merges stations into the **Original** ATS or ETS2 lists. Known stations and areas are assigned to their game. The selected game supplies the fallback for unknown areas, or ATS when upgrading automatically at startup. A matching original inside the NG installation is archived in `favourites` as `favourites_4.1.0.json.bak`. For an external file, NG reads the source and writes a byte-for-byte copy to `favourites/favourites_4.1.0.bak.json`. NG uses numbered names for additional backups when necessary.

**Generate a favorites list** lets you select stations or combine whole categories and genres. Expanded categories show the names from the catalogue. The list shows up to 20 stations per page. Name, location and format filters contain available catalogue entries even when the preview is empty. Filtering changes the visible results and keeps the existing selection. **Show all stations** opens the selected game's catalogue for manual selection. The checkbox next to **Name** selects or clears all filtered results across pages.

Name the selection before saving. For a single-game selection, NG offers an optional empty list for the other game. Drag the genres to set their order, then select **Save list**. NG saves lists such as `favourites_pop_dance_ats.json` and `favourites_pop_dance_ets2.json`, activates the new files for the current session and opens the installation's `favourites` folder. You can also download extra copies. Declining an empty companion leaves the other game's selection in place.

In **Manage favorites**, **Adjust categories & genres** shows the current order on the right and the catalogue on the left. Search filters categories and genres and expands matching categories. Use checkboxes to add a category or genre. The order shows a category when it has no associated genre in the list. Select × to remove an entry and its stations. **Rename list** changes the display name and filename, for example to `favourites_list_name_ats.json`. The current and default selections follow the filename.

Use **Set as default** to choose a startup list independently for each game. The **Show favorites selection in Radio Player** option also controls the **Manage favorites** shortcut. The controls appear when the option is enabled and at least one custom list exists. When no simulator is running, the player also offers a game selector. Changing the list in the player only applies to the current session.

**Export for Local Radio 4.1.0** combines the active lists into `favourites.json` with one preferred station per area. Where area identifiers overlap, the running game takes priority, with ATS as the fallback.

Assign **Prefer station as favorite** under **Keyboard / Controller** to put the current station first in its area, ahead of the genre order. At equal priority, automatic tuning considers signal quality and distance. Exclusions and allowed reception quality still apply.

Assign **Switch between FM and AM** to a key or controller button. ATS treats HD as FM for this shortcut. It selects an available, allowed favourite in the destination band, or the first available frequency if there is no favourite. This requires band or frequency data in the catalogue.

## Map and logs

The map's reception filter starts with the levels allowed in **Overview**. Changes made on the map apply to that view. In ATS, **Show transmitter radius** draws the outer coverage contours. Click a contour to inspect its station. If more than one station shares the contour, choose one from the list. Selecting a city limits the contours to stations assigned to it. Placing a test point shows stations receivable there at the selected quality. ETS2 uses city radii. Station details are read-only.

Select the truck marker to view stations at that position. When a simulator is running, the local map offers **Switch to station** for receivable, allowed stations and tunes them in the NG player. **Go to truck position** centres the map and zooms to the local area, retaining a closer zoom if you already have one.

Under **Advanced**, enable the reception test point panel to see coordinates. With no simulator running, **Play at reception quality** simulates reception in the map player from the test point, selected city or map default position. Out-of-range analogue playback produces static and HD subchannels fall silent. Both options start disabled.

The **Event Viewer** reads recent operational messages from `logs`. Open the folder from the page or use **Export logs** to save a ZIP, normally to Downloads depending on your browser. The log can show public station names and locations and sanitised stream URLs on errors. Review the log before sharing it because it can reveal when you listened to a station.

## API and conflicting edits

The API prefix is `/api/settings-manager/`. Administration and its files are limited to the local computer. The authorised playback client can use the engine endpoints through a network address with its valid client and session identifiers. Other remote control routes have their own access rules.

| Request | Behaviour |
|---|---|
| `GET bootstrap` | Returns version, settings revisions, language, simulator, recent player, inventory and catalogue data. Known `revision` and `catalog` parameters omit unchanged content. |
| `POST personalization` | Requires `If-Match: "<revision>"`. The browser sends `deltaVersion = 1` with `set`, `profiles` and `removed`. Exclusion lists support `add` and `remove` deltas. The server also accepts a full schema 3 document. |
| `GET runtime?game=ats` | Returns the active profile filters and revisions for ATS or ETS2. |
| `POST inventory?game=ats`, `GET inventory?game=ats` | Shares the confirmed player station data with Administration. Inventory is rebuilt after restart. |
| `GET favourites` | Returns the active documents for both games and a shared revision. |
| `POST favourites` | Applies validated changes for each game in `games` with the supplied `revision`. |
| `GET reception` | Returns blocked signal levels for the map. |
| `GET favourite-files`, `POST favourite-files` | Lists files or creates, imports, selects, renames, deletes or sets a startup file. The selection is part of the favourites revision. A selected import sends `sourceName`, the JSON `document` and optional catalogue `hints`. |
| `GET player-favourites` | Returns the visibility of the desktop list picker and, when needed, the files and active selection. |
| `POST favourite-export` | Saves `documents` with `action: "export-list"` and an optional `emptyGame`. Returns filenames for optional copies. |
| `POST favourite-files` with `action: "create-empty"` | Creates a named empty list for each selected game in `games`. |
| `GET logs`, `GET logs-export` | Returns the recent event log as text or the logs as a ZIP download. |
| `POST open-logs`, `POST open-favourites` | Opens the corresponding application folder in File Explorer. |

Writes use JSON, the same origin and the `X-LocalRadio-Settings: 2.4` header. The client can send inventory revisions through `X-LR-Inventory-ats` and `X-LR-Inventory-ets2`. A stale revision yields HTTP 412. Invalid data, origin, size or content type can produce HTTP 400, 403, 413 or 415. Administration blocks edits when it cannot read the store and checks the visible tab again every five seconds. The player normally polls 4.5 seconds after its previous request finishes and retains the last valid rules during an interruption.

If another client changes the settings, download your pending changes as JSON, reload and reapply the relevant filters. Close NG before recovering a damaged store. Keep a separate copy of the damaged file and restore a verified backup.

Limits include 30 profiles, 70 characters per profile name, 50,000 station exclusions per game and profile, 4,000 entries per category or genre list, 50,000 stations per game and 32 MiB per API request or saved personalisation document. A settings batch can change up to 5,000 favourite areas.

## Reproducing the Windows checks

Install Visual Studio with .NET desktop development and the .NET Framework 4.8 targeting pack. Run these commands from the source folder in Developer PowerShell:

```powershell
MSBuild.exe "server/ETS2 Local Radio desktop.sln" /t:Restore /p:RestorePackagesConfig=true /p:Configuration=Release /p:Platform=x86
MSBuild.exe "server/ETS2 Local Radio desktop.sln" /t:Build /p:Configuration=Release /p:Platform=x86
node tests/settings-core.cjs
node tests/preload.cjs
node tests/game-favourites.cjs
```

The settings core and preload tests have no extra dependencies. The game favourites integration test requires Node.js 22 or later, Playwright, Microsoft Edge and Roslyn's `csc.exe` on PATH. Set `LR_RELEASE_DIR` to an extracted Portable folder or use the Release build directory. The test host uses a temporary copy and a free local port, which `LR_TEST_PORT` can override. It simulates the Windows save dialog and simulator detection. Run a real save and game switch on Windows for acceptance testing.

