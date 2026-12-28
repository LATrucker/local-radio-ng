# Reception and station diagnostics

## HD Radio in American Truck Simulator

The map and the player use the same receiver functions in `web/lib/js/reception-model.js`.
HD1 keeps the parent FM service area to represent analogue fallback. HD2, HD3 and HD4 use the directional FM fringe radius multiplied by `radio.hd-range-factor` in `web/config.js`. The default changed from 0.65 to 0.75. An explicit factor greater than zero and at most one takes precedence.

The FCC [2010 order](https://www.govinfo.gov/content/pkg/FR-2010-04-08/pdf/2010-8012.pdf) describes the coverage shortfall at 1% digital power. The [2024 FCC order, paragraph 12](https://www.govinfo.gov/content/pkg/FR-2024-10-21/pdf/2024-24105.pdf) describes a combined digital ERP of −14 dBc (approximately 4% of analogue ERP) and authorisation up to −10 dBc (10%). These are transmitter power ratios. Neither order specifies a universal digital radius. Terrain, antenna patterns, interference and receiver sensitivity all matter.

The default approximates a reliable service contour using the ATS data available for this build. Of 1,116 HD2–4 records, 621 had three directional profiles. Keeping one per tower and frequency left 447 profiles of 32 directions each. Across those 14,304 directions, the arithmetic mean of `distant[i] / fringe[i]` was 0.74923, with a median of 0.76773. Counting all 621 profiles gave 0.74884. These are ratios from the station catalogue, not field measurements of HD decoding range. Distances are in game coordinates. A value of 0.75 is a radius ratio, not an area ratio.

HD audio stays at the listener's chosen level. The first 68% of its digital radius is stable. Near the edge the model increases the frequency and length of interruptions before digital lock is lost. FM gradually adds hiss and uses shorter level dips. AM uses its own noise and slower, deeper fades. The curves and interruption timings simulate reception and have not been calibrated against road recordings. ETS2 retains its existing analogue audio model.

ATS reports its current map scale as `CommonValues.Scale` via the [SCS Telemetry SDK](https://github.com/RenCloud/scs-sdk-plugin/blob/master/scs_sdk/readme.txt#L365-L366). The usual scales are [1:20 on open roads and 1:3 in cities, depots and rest areas](https://trucksimulator.wiki.gg/wiki/Time_Compression). The simulation divides the time between HD dropouts by the square root of that factor. The shorter waits make weak coverage noticeable on compressed roads. Mutes keep their real-time duration, and a minimum playback interval lets the audio recover between them. The map preview and telemetry without a scale use the default road factor of 20.

## Analogue audio levels

The player and the map use the same balance in `LRReception.analogueMix`. On the map, enable **Playback at reception quality** to hear the effect. The default clean preview bypasses it. Apply the master level to both gains once. If the receiver changes stations, apply the new gain before playback starts. HD subchannels use dropouts.

The strong-signal reference points come from [ITU-R BS.703, sections 1 and 6](https://www.itu.int/dms_pubrec/itu-r/rec/bs/R-REC-BS.703-0-199006-I!!PDF-E.pdf) and [ITU-R BS.412-9](https://www.itu.int/dms_pubrec/itu-r/rec/bs/R-REC-BS.412-9-199812-I!!PDF-E.pdf). BS.703 assumes 26 dB unweighted audio S/N for AM sensitivity at 30% modulation, rising to at least 40 dB for stronger signals. BS.412 distinguishes usable field strengths for mono and stereo reception in rural and urban areas. Automotive receivers can reduce noise and stereo separation as the received signal weakens. See [NXP's automotive receiver design guide](https://www.nxp.com/docs/en/brochure/75017463.pdf#page=35).

In ATS the catalogue provides the directional coverage geometry. FCC FM predictions depend on factors such as effective radiated power and antenna height above terrain. AM groundwave also depends on frequency and ground conductivity. Local Radio NG uses the existing station contours to estimate where coverage ends and does not apply the live clock scale to those distances. The contour labels are simulation inputs and do not establish receiver audio quality at a specific point. [FCC FM coverage prediction](https://www.govinfo.gov/content/pkg/CFR-2025-title47-vol4/xhtml/CFR-2025-title47-vol4-sec73-313.html) · [FCC AM groundwave field strength](https://www.govinfo.gov/content/pkg/CFR-2025-title47-vol4/xhtml/CFR-2025-title47-vol4-sec73-184.html)

The five bars describe an estimated position in coverage. For ATS AM, the band between the red Local and purple Distant lines is mostly three bars, with two bars at its outer edge. One bar begins halfway from purple to blue. Zero bars begin in the last 4% of that span. Distances follow each directional contour. Stations with a single coverage ring use approximate inner contours. The physical horizon remains the blue Fringe line.

In ATS the FM Distant contour has a nominal programme-to-static ratio of +20 dB. Across the two-bar range it falls to +12 dB, so the programme is still audible well into the fringe. Static overtakes it nearer the outer edge. AM's two-bar range stays at +12 to +3 dB, with a gentler decline around the middle of the one-bar range. At zero bars both bands taper the programme to silence. While driving with two bars or less, the live player uses the ATS scale to shorten the waits between short fades. A minimum normal playback interval separates fades. ETS2 uses its legacy mix.

EBU R128 analysis of the bundled static recordings yielded −16.4 LUFS for FM and −19.6 LUFS for AM. The model assumes a programme at −16 LUFS and compensates for that 3.2 LU difference when computing gains. Actual stream loudness and device processing vary. The values describe an estimated audio balance, not a measured RF signal-to-noise ratio.

## ATS booster transmitters

The player, map and Settings load the ATS catalogue from Koen's service using the URL in `web/config.js`. A user-supplied `web/stations/stations-america.js` can override the remote catalogue.

Keep one catalogue entry per programme. The top-level `tower`, `radius` and `coverage` describe the main transmitter. Add a `boosters` array for additional sites. Each object provides a `tower` in the same `x;y;z` format and its own positive `radius` multiplier. Add `coverage` for a directional pattern and `callsign` to identify the site on the map. A site with no coverage pattern uses a circle. `relative_whitenoise` is inherited from the programme unless the site specifies it.

```js
{
    name: "Example Radio 99.7",
    url: "https://example.invalid/radio",
    callsign: "KEXM-FM",
    frequency: "99.7",
    tower: "1000;0;2000",
    radius: 1.0,
    boosters: [
        { callsign: "KEXM-FM2", tower: "5000;0;2000", radius: 0.6 }
    ]
}
```

Player and map evaluate each site at its own position and use the strongest in-range signal. Moving between sites keeps the same selected programme, player session and URL. Separate HD programmes retain their own entries and use the same booster schema when that site carries them. The HD2–HD4 range factor applies to each site independently.

## Signal loss

With an active game and no eligible station, the receiver displays the crossed-out radio. In ATS the next and previous controls switch the noise bed between FM and AM. The noise option, master volume and pause remain effective. An eligible favourite has priority on recovery. Otherwise the receiver uses the first eligible frequency on the selected band, falling back to another band if necessary. The 1.4 second crossfade begins on playback, even when stream loading takes longer.

## Reading the local event log

For a map preview on the local server, `player=Map` identifies the source. A `ReceptionLevel` event records whether the simulation is enabled (1 or 0) and both volume settings in thousandths of full scale. A value of 285 means 28.5% volume. The bar count is included when the simulation is applied. These are gain settings, independent of the audio content. Check for a separate static playback error if the user hears no noise. Receiver changes are sampled at transitions, never on every animation frame.

Network diagnostics include the Windows network status if available. A secure-channel negotiation failure allows one TLS 1.2 retry within the metadata deadline. Persistent channel and certificate failures pause metadata requests for that URL for one minute. Playback and title lookup are independent.

The operation number links player events for one selection. Catalogue indices are zero-based. The place is the public station's catalogue location. It is not the vehicle location. The ready and network fields use the HTML media element state numbers. Media errors 1–4 mean aborted, network, decode and unsupported source. Script diagnostics use file IDs from a fixed list and line and column numbers when available. No raw exception messages are included.

The public reference table is a diagnostic resource only. It does not replace the live station sources. The player supplies a numeric reference. Names, places and endpoints in the log come exclusively from the embedded table. Error URLs exclude credentials, query strings, fragments, IP addresses and sensitive-looking paths. Unknown or modified entries are labelled unverified, with the source index where available. Ambiguous network requests are marked shared-endpoint. The player selection still identifies the specific public entry. Log files contain a listening history and should be shared only when needed.

To refresh this optional diagnostic table, use Node.js with JSON5 2.2.3 installed for development. Run the following in a clean source checkout with reviewed public data only. Do not feed user files to this command.

```text
node tools/build-log-catalogue.cjs stations-america.js cities-ats.js stations-europe.js cities-ets2.js
```

Recompile the desktop executable after refreshing the table. The operational log tests include known public catalogue references. Update them if the corresponding records have changed.
