# Local Radio NG

Welcome to my modified version of ETS2/ATS Local Radio!

A brief introduction:<br>
Thanks to a mention in a [YouTube video](https://youtu.be/5deO5xB0AWU?t=256), the renewed motivation that mostly came from it, and the possibilities offered by ChatGPT Work and Codex, I’ve been able to bring many ideas to life for Local Radio over the past few weeks and months - especially ideas that have emerged from my work at Local Radio over the past eight years.

Many of these new features in Local Radio - since I primarily work on North American radio stations in Local Radio -, mainly benefit ATS for now, though some additions are also visible in ETS2 already.

The work I've done over the past few weeks and months has culminated in Local Radio Next Gen (NG), and I'd like to share it with you.

**To be clear:**<br>
Without the use of AI, I wouldn’t have been able to implement these ideas so easily or at all.<br>
Even though I’ve personally been working in IT for several years, my knowledge of programming - especially when it comes to such extensive modifications - is unfortunately very limited. <br>
Nevertheless, I’ve done my best to adhere to the standard guidelines, such as those regarding functionality, commenting, and code maintenance.<br>
If you do happen to notice any issues, bug reports in the Github issues section or in the SCS Forums are always welcome!

In addition and most importantly, this entire project would not have been possible without Koen’s great work on [ETS2/ATS Local Radio](https://github.com/Koenvh1/ets2-local-radio).

But now, let’s move on to some of the changes and new features included:

---

## Main Features

![Realistic conturs](https://i.imgur.com/VNnSLGr.png)

- **Independent Stations (ATS only):** <br>
  Each station has its own tower coordinates, radius, format assignment, callsign, frequency and frequency band, as well as reception contour.
  - This allows each station to operate independently and enables the simulation of real-world reception contours.<br> 
  In ATS, cities are now considered merely as “markets” that have no effect on the station.
  - AM stations, for example, now have a significantly wider coverage area than FM stations
  - HD stations are tied to the FM coverage contours but have a shorter range
  - Main Data sources:
    - [Radio-Locator](https://radio-locator.com/)
    - [FCCInfo](https://fccinfo.com/)
    - [FCC](https://fcc.gov/)
  - These features are also available for European stations in ETS2, but have not yet been implemented due to the different structure of stations-europe.js
- **Separate frequency bands:**<br>
  FM, HD and AM stations now behave differently when switching stations or experiencing poor reception
  - HD: No static is heard when switching stations; during poor reception, audio dropouts occur with increasing frequency instead of static
  - AM: When switching stations or experiencing poor reception, there is now a distinct sound effect - Source: https://www.youtube.com/watch?v=n88Emv4uqg8
  - DAB+ (ETS2): The feature to handle digital dropouts caused by poor DAB reception has been prepared but has not yet been implemented in stations-europe.js
- **Favorites - New Features:**
  - Removal of the limit of one favorite per city/area
    - You can now mark an unlimited number of stations as favorites and switch between them in a fixed order
    - Additionally, a station can be set as a preferred favorite. This station will then be played first as soon as it is receivable in the corresponding area
  - Generating personal favorites lists:
    - In the new “Local Radio NG Management” feature, favorites lists can be created by selecting individual stations or - currently available only for ATS - by categories and genres.
    - For example, it’s possible to generate a list of all country stations with only a few clicks
- **New map design**
  - A completely new map design in Dark Mode, including road layouts, various filtering and sorting options, and the ability to play stations directly from the map view
    - Display of the exact reception contours for all stations
    - Right-clicking displays the receivable stations on the map, including the option to play them at their current reception quality
    - Background maps for ETS2 and ATS Base Maps, including DLCs, as well as support for Coast to Coast, Reforma Mexico, and ProMods Canada
      - Source for the road layouts of the ETS2/ATS Base Maps + DLCs: https://github.com/truckermudgeon/maps
- **Local Radio NG Administration**
  - Allows you to configure basic settings and make adjustments in Local Radio NG
    - ATS: Enable/disable permitted frequency bands
    - Set the permitted reception quality for stations
    - ATS: Enable/disable entire categories/genres in Local Radio NG
    - Block/allow individual stations
    - Manage and generate custom favorites lists
- ... and a lot more

## Local Radio Server & Overlay

![New Local Radio NG design](https://i.imgur.com/oJfvh7F.png)

- Local Radio NG opens with a redesigned, compact layout.
- A new WebView2 audio player with a built-in station display and a selection from the favorites list ensures that a separate browser is no longer needed. However, it is still possible to use the browser for playback too.
  - The built-in player and the browser window automatically coordinate which player is used. The WebView2 player is automatically hidden.
- **Additional new keyboard shortcuts:**
  - “Make station a preferred favorite”: Ensures that Local Radio NG jumps first to the set favorite if multiple favorites are available
  - “Switch to the station with the best reception”: Especially useful in rural areas with many but weak stations
  - “Switch between FM and AM”: Switches to the first favorite or station in the respective frequency band. Currently available only in ATS.
- **New overlay options:**
  - Separate overlay customization options for ATS and ETS2.
    - ETS2: Displays the live track title (if available) as well as the country or region of the currently displayed station.
    - ETS2: Optional translation of region and station names into Latin characters
    - ATS: Displays live track titles (where available), the station’s format, and the location—including frequency, callsign, and an additional HD logo
  - The overlay can be customized to suit your needs:
    - various positions 
    - information can be moved or shown/hidden 
    - all with a live preview of the changes 

### Fixes since 4.1.0:

- The overlay is displayed in ETS2/ATS even if Local Radio NG was launched after the games had already started, or if it was closed and reopened while the games were running
- The freezes that sometimes occurred after switching between Windows and games due to the overlay have been fixed
- The issue where streams would start playing prematurely in the main menu with an incorrect location has been fixed. The game now always waits until the game world has loaded for the first time and a unique position has been transmitted via the telemetry.

## Screenshots:
<details>
<summary>Show the Screenshots</summary>

![New Overlay settings](https://i.imgur.com/Ogn7JsI.png)
![New Overlay settings](https://i.imgur.com/oFCA5cG.png)
![Local Radio NG Administration](https://i.imgur.com/B0aO8ZM.png)
![Local Radio NG Administration](https://i.imgur.com/JUJH09x.png)
![New Local Radio NG Map](https://i.imgur.com/Kl5zTnT.png)
![New Local Radio NG Map](https://i.imgur.com/O9BxrQ8.png)
![Different Overlay positions](https://i.imgur.com/avDuKRl.jpeg)
![Live preview of Overlay settings](https://i.imgur.com/i8nSmGb.png)
![Live preview of Overlay settings](https://i.imgur.com/OXNpA1W.jpeg)

</details>

## Files
Below is a list of the files that have either been added or at least modified since Local Radio 4.1.0.
The lists are organized by release and source code.

**Release version**:
<details>
<summary>Show new/modified files</summary>

| Path | Purpose | Status | Description |
|---|---|---|---|
| `\LocalRadioNG.exe`, `\LocalRadioNG.exe.config` | Desktop application | Modified | Runs the player, local server, controls and update checks. |
| `\Capture.dll` | In-game overlay | Modified | Injects and renders the station overlay in ATS and ETS2. |
| `\SCSSdkClient.dll` | Telemetry | Modified | Reads simulator telemetry used for location and reception. |
| `\Microsoft.Web.WebView2.Core.dll`, `\Microsoft.Web.WebView2.WinForms.dll`, `\WebView2Loader.dll` | Embedded player | Modified, New | WebView2 SDK assemblies and the app-local loader. |
| `\LocalRadioNG.portable`, `\README-Portable.txt` | Portable edition | New | Portable mode marker and English setup instructions. |
| `\web\` · `index.html`, `config.js`, `manifest.json`, `favicon.ico` | Web player | Modified | Player page, station catalogue configuration and branding. |
| `\web\lib\js\` · `main.js`, `reception-model.js`, `radio-now-playing.js`, `settings-core.js`, `settings-player.js`, `favourite-areas.json`, `radio-formats.js`, `radio-formats.json` | Playback and station data | New, Modified | Handles tuning, reception, live titles, station formats and assignment of legacy favourites to each game. |
| `\web\lib\audio\` · `am_radio_switch.mp3`, `am_whitestatic.mp3` | AM reception | New | Recordings for AM tuning and reception noise. |
| `\web\map.html` | Radio map | Modified | Displays station coverage, reception tests and the truck position. |
| `\web\lib\map\` · `ats.pmtiles`, `ets2.pmtiles`, `winterland.pmtiles`, `ats-coast-to-coast.pmtiles`, `ats-promods-canada.pmtiles`, `ats-reforma.pmtiles`, `map-profiles.js` | Map data | New | Base maps, the shared Winterland archive and supported ATS map profiles. |
| `\web\settings\` · `index.html`, `app.js`, `favourites.js`, `pickers.js`, `settings.css`, `i18n\*.json` | Local Radio NG Administration | New | Manages stations, categories, favourites and logs, including import from 4.1.0. |
| `\web\lang\*.json` | Localisation | Modified | Provides translated player and desktop labels and simulator status. |

</details>

**Source code**
<details>
<summary>Show new/modified files</summary>

| Path | Purpose | Status | Description |
|---|---|---|---|
| `\installer\` · `Build-Installer.ps1`, `LocalRadioNG.nsi`, `Installer-Languages.nsh` | Windows packaging | New | Builds Setup and Portable and defines the translated installer screens. |
| `\docs\` · `Dependencies.md`, `Reception.md`, `Settings-2.4.md` | Documentation | New | Describes dependencies, reception behaviour, administration and verification. |
| `\server\ETS2 Local Radio desktop\` · `Main.cs`, `Main.Designer.cs`, `MainRadio.cs`, `NativeRadio.cs`, `NativeRadio.resx`, `SimpleServer.cs` | Desktop and web server | New, Modified | Builds the main window, embedded player and local HTTP service. |
| `\server\ETS2 Local Radio desktop\` · `Favourites.cs`, `GameFavourites.cs`, `LocalRadioSettingsApi.cs`, `NgData.cs`, `Settings.cs`, `Log.cs` | Settings and favourites | New, Modified | Implements the settings API, per-game libraries, legacy import, backups and event logging. |
| `\server\ETS2 Local Radio desktop\` · `MainControllers.cs`, `ControllerHub.cs`, `ControllerModel.cs`, `Joystick.cs` | Input bindings | New, Modified | Sets up keyboard and controller controls. |
| `\server\ETS2 Local Radio desktop\` · `MainOverlay.cs`, `OverlayDesign.cs`, `OverlayOptions.cs`, `OverlayBridge.js`, `Overlay*.resx` | Overlay configuration | New | Defines the overlay layout, previews and data passed to the renderer. |
| `\server\ETS2 Local Radio desktop\` · `NgUpdater.cs`, `WebViewRuntimeMaintenance.cs`, `RadioNowPlaying.cs`, `RadioLiveMp3.cs`, `RadioLiveMp3.js` | Updates and stream metadata | New | Handles application updates, WebView2 maintenance and live track data. |
| `\server\Capture\` · `Capture.csproj`, `CaptureProcess.cs`, `Hook\`, `Interface\CaptureInterface.cs` | In-game renderer source | New, Modified | Builds the DirectX overlay, including logo rendering and live-title scrolling. |
| `\tests\` · `game-favourites.cjs`, `settings-core.cjs`, `receiver.cjs`, `preload.cjs`, `SettingsHost.cs`, `OperationalLogTests.cs`, `OverlaySongTitleTests.cs` | Verification | New | Checks favourites, reception, preloading, logging and overlay titles. |
| `\tools\build-log-catalogue.cjs` | Log catalogue maintenance | New | Regenerates the public station catalogue used by the event log. |

</details>
