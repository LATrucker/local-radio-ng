# Dependencies and release checks

Local Radio NG targets .NET Framework 4.8 as the minimum Windows runtime. Windows uses the installed 4.x runtime, including .NET Framework 4.8.1 on current systems. Keep Windows Update enabled for framework servicing. There is no Java runtime requirement. JavaScript runs in WebView2 or the browser, and Node.js is used only for the test suite. [Microsoft .NET Framework versions](https://learn.microsoft.com/dotnet/framework/install/versions-and-dependencies)

The embedded player uses Microsoft's Evergreen WebView2 Runtime. Microsoft services it independently of NG. NG uses an installed update at its next launch, and its startup maintenance requests the official Microsoft bootstrapper on systems where the runtime is missing. Build and ship `Microsoft.Web.WebView2.Core.dll`, `Microsoft.Web.WebView2.WinForms.dll` and the x86 `WebView2Loader.dll` from the same SDK package. [WebView2 Evergreen distribution](https://learn.microsoft.com/microsoft-edge/webview2/concepts/distribution)

## Before each release

1. Compare both `server/**/packages.config` files with the latest stable NuGet packages. For a WebView2 SDK update, change the package entry and all matching paths in the desktop project. Restore and rebuild the x86 server before packaging. [NuGet WebView2 SDK](https://www.nuget.org/packages/Microsoft.Web.WebView2/)
2. Compare the browser dependencies with their stable upstream versions. Replace the bundled distributions and their license notices together, then update the versions below. Check the browserplayer, embedded playback, map player, settings and remote controls after changes. Keep Bootstrap 3 and jQuery 3 paired until the UI is migrated and retested. Test new MapLibre major versions with existing map styles and tiles before switching.
3. Check for serviced versions of Visual Studio Build Tools, NSIS, 7-Zip and Node.js LTS. Use the supported tools in the Windows build environment and record the versions used for the release. [Visual Studio Build Tools](https://visualstudio.microsoft.com/downloads/) · [NSIS](https://nsis.sourceforge.io/Download) · [7-Zip](https://www.7-zip.org/download.html) · [Node.js LTS](https://nodejs.org/en/download)
4. Verify that Setup and Portable contain the same rebuilt host, Capture DLL and SDK files. On Windows, run `node tests/settings-core.cjs`, `node tests/game-favourites.cjs`, and the playback and ATS/ETS2 overlay checks before release.

## Browser libraries in this build

| Library | Version | Used by |
|---|---|---|
| [jQuery](https://www.npmjs.com/package/jquery) | 3.8.0 | Browser and embedded player, map |
| [Bootstrap](https://www.npmjs.com/package/bootstrap) | 3.4.1 | Player pages |
| [HLS.js](https://www.npmjs.com/package/hls.js) | 1.7.5 | Browser and embedded player, map |
| [PeerJS](https://www.npmjs.com/package/peerjs) | 1.5.5 | Remote controls |
| [Leaflet](https://www.npmjs.com/package/leaflet) | 1.9.4 | Map, CDN |
| [MapLibre GL JS](https://www.npmjs.com/package/maplibre-gl) | 6.23.1 | Road map, CDN module and its matching worker |
| [PMTiles](https://www.npmjs.com/package/pmtiles) | 4.5.0 | Map, CDN |

The bundled browser libraries keep their original license notices under `web/lib/licenses/`.
