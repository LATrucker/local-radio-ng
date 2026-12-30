// Based on Koenvh's Local Radio 4.1.0. Enhanced by LATrucker for Local Radio NG.

// index.html uses these globals directly. The WebView2 engine in NativeRadio.resx
// and the overlay bridge also read them from window.
var g_api = "";
var g_game = "ats";
var g_language = "en-GB";
var g_volume = 1;
var g_show_all = false;
var g_translation;
var g_countries = {};
var g_stations = [];
var g_favourites = {};
var g_favourite_capabilities = null;
var g_current_country = null;
var g_current_url = "";
var g_current_station = null;
var g_current_station_index = -1;
var g_radio_world_ready = false;
var g_programme_loading = false;
var g_reception_user_paused = false;
var g_am_whitenoise_player = null;
var g_am_switch_player = null;

// Keep transient tuning, telemetry and playback state here. The Settings API
// owns persisted rules and favourites.
const radioState = {
    telemetry: {
        lastNearestCountry: "",
        lastCommand: "0",
        lastTruckX: null,
        lastTruckZ: null,
        atsMapScale: null,
        playerMoving: false,
        worldValidSamples: 0,
        worldLastTimestamp: null,
        overlayWorldRevision: 0,
        worldReloadPending: false,
        waitingForSources: false,
        serverGame: null,
        runtimeInitialised: false,
        lastTelemetryGame: null,
        firstWorldEntered: false,
        offlineManualActive: false,
        lastSdkGameAt: 0,
        previousCities: null
    },
    catalogue: {
        showAllDefaultApplied: false,
        darkThm: false,
        stationListSignature: "",
        runtimeRadioFilters: { ats: null, ets2: null },
        showAllRenderChunkSize: 180,
        showAllRenderedCount: 0,
        showAllLastState: false,
        showAllRenderScheduled: false,
        stationListEventsBound: false
    },
    reception: {
        stationReceptions: {},
        stationReceptionSources: {},
        cityAnchorIndex: null,
        cityAnchorSource: null,
        cityAnchorLength: -1,
        receptionProfileCache:
            typeof WeakMap === "function" ? new WeakMap() : null,
        radioCityData: null,
        ets2LegacyAreas: Object.create(null),
        ets2LegacyPreloadAreas: Object.create(null)
    },
    audio: {
        whitenoise: true,
        gap: null,
        gapPlayer: null,
        gapFade: null,
        hls: null,
        stationSwitching: false,
        switchNoiseTimer: null,
        switchNoiseStartTimer: null,
        switchNoiseGeneration: 0,
        switchNoisePlayListener: null,
        switchNoiseStartedAt: 0,
        switchNoiseActiveGeneration: -1,
        switchNoisePending: false,
        switchNoiseAudible: false,
        switchNoiseFadeIn: 90,
        switchNoiseMaxDuration: 900,
        switchNoiseTimeoutFade: 120,
        streamFadeInDuration: 160,
        resumeRadioAfterWorldReload: false,
        tuningSoundGain: 0.65,
        tuningMinAudibleMs: 220,
        tuningStartGraceMs: 250,
        tuningHandoff: null,
        radioAudioSession: null,
        radioAudioSequence: 0,
        pendingPreloadCancel: null,
        retiredRadioAudio: null,
        audioDiagnostics: false,
        audioDiagnosticEvents: [],
        lastStationNotificationKey: null,
        receptionResumeRequested: false,
        loadingReception: null,
        streamStartTimeout: 30000
    },
    fm: {
        fadeTimer: null,
        restoreTimer: null,
        fadeActive: false,
        fadeLevel: 5,
        fadeSettings: null,
        baseVolumeFactor: 1,
        lastReception: 0,
        receptionChange: 0,
        cochannel: {}
    },
    am: {
        fadeTimer: null,
        restoreTimer: null,
        fadeActive: false,
        fadeLevel: 5,
        fadeSettings: null,
        programVolume: 1,
        noiseVolume: 0,
        whitenoiseFailed: false,
        switchFailed: false,
        switchPlayListener: null,
        switchNoiseActive: false,
        switchStartedAt: null,
        switchWaitTimer: null,
        switchNoiseDuration: 700,
        switchFadeIn: 55,
        switchFadeOut: 140,
        noiseRetryDelay: 90,
        noiseRetryLimit: 3
    },
    hd: {
        rangeFactor: 0.75,
        dropoutTimer: null,
        dropoutWait: null,
        restoreTimer: null,
        dropoutSettings: null
    },
    preload: {
        limit: 20,
        earlyRadiusFactor: 1.2,
        pool: {},
        lastAttempt: Object.create(null),
        gracePeriod: 60000,
        startInterval: 200,
        lastStart: 0,
        fillTimer: null,
        cooldown: 30000,
        readyTimeout: 25000,
        activationTimeout: 1200
    },
    favourites: {
        mutationPending: false,
        favouriteMutationQueue: [],
        noticeTimer: null,
        favouriteReadSequence: 0,
        favouriteAppliedSequence: 0,
        diagnostics: {
            enabled: false,
            snapshots: [],
            evaluations: [],
            cycles: []
        },
        receptionBuild: null,
        geographicArea: null,
        manualAreaStarted: false,
        genrePriorities: new Map(),
        preferredNames: new Map(),
        lastPreferredReception: null
    },
    language: {
        translationLanguage: "",
        languageRequest: 0,
        defaultTranslationRequest: null,
        radioStatus: null
    },
    overlay: {
        lastOverlaySignature: "",
        manualStationRevision: 0,
        manualStationSelection: null,
        formatScriptRequested: false,
        ets2OverlayLocaleCache: null
    }
};

// Preload some audio streams to avoid Preroll messages
// The rules match a host, URL, /path or .extension and accept * as a wildcard
var g_preload_url_rules = [
    "streamtheworld.com",
    "*.streamtheworld.com",
    "amperwave.net",
    "*.amperwave.net",
    "streamway.net",
    "*.streamway.net",
    "nwm.streamguys1.com",
    // Include 181.fm's domains and the streaming host used by the station catalogue.
    "181.fm",
    "*.181.fm",
    "181fm.com",
    "*.181fm.com",
    "listen.livestreamingservice.com"
];

// ATS and ETS2 | Settings and startup

function getSettingsSection(key) {
    return (
        (typeof g_skinConfig !== "undefined" &&
            g_skinConfig &&
            g_skinConfig[key]) ||
        {}
    );
}

// Game: ATS and ETS2 | File: config.js | Parameters: whitenoise
// The mixer checks the whitenoise setting to decide whether to add reception noise.
function isReceptionNoiseEnabled() {
    return g_skinConfig.whitenoise !== false;
}

// Game: ATS and ETS2 | File: config.js | Parameters: preload.enabled
// The player checks the preload setting before preparing streams in the background.
function isPreloadEnabled() {
    return getSettingsSection("preload").enabled !== false;
}

function finiteRadioNumber(value) {
    if (
        (typeof value !== "number" && typeof value !== "string") ||
        String(value).trim() === ""
    ) {
        return null;
    }
    var number = Number(value);
    return Number.isFinite(number) ? number : null;
}

// Game: ATS and ETS2 | File: config.js
// Parameters: radio.hd-range-factor, preload.limit, preload.early-radius-factor, development.show-all-default
// The player applies HD range and preload overrides and sets the initial Show All view.
function applyUserConfig() {
    var preload = getSettingsSection("preload");
    var development = getSettingsSection("development");

    radioState.hd.rangeFactor = LRReception.range(g_skinConfig);

    var preloadLimit = finiteRadioNumber(preload.limit);
    if (preloadLimit !== null && preloadLimit >= 0) {
        radioState.preload.limit = Math.floor(preloadLimit);
    }

    var earlyFactor = Number(preload["early-radius-factor"]);
    if (isFinite(earlyFactor) && earlyFactor >= 1) {
        radioState.preload.earlyRadiusFactor = earlyFactor;
    }

    if (!radioState.catalogue.showAllDefaultApplied) {
        if (typeof development["show-all-default"] === "boolean") {
            g_show_all = development["show-all-default"];
        }
        radioState.catalogue.showAllDefaultApplied = true;
        updateShowAllToggleState();
    }
}

// Game: ATS and ETS2 | File: index.html, config.js, remote-control.js
// Parameters: transition-whitenoise, connect(peerID)
// The player starts its listeners once and rechecks station and map data on later calls.
function initialise() {
    confirmRadioSourcesLoaded();
    if (radioState.telemetry.runtimeInitialised) {
        return;
    }
    radioState.telemetry.runtimeInitialised = true;
    installRadioWorldAudioGuard();
    applyUserConfig();
    refreshOfflineShowAllCatalogue();
    loadRadioFormatsCatalog();

    $(document).ready(function () {
        var switchNoisePlayer = document.getElementById("switchStation");
        if (switchNoisePlayer) {
            switchNoisePlayer.volume = 0;
            switchNoisePlayer.preload = "auto";
            try {
                switchNoisePlayer.load();
            } catch (e) {}
        }
        var receptionNoise = document.getElementById("whitenoise");
        if (receptionNoise) {
            receptionNoise.volume = 0;
        }
        if (g_game === "ats") {
            ensureAmWhitenoisePlayer();
            ensureAmSwitchPlayer();
        }
        if (!g_radio_world_ready) {
            silenceRadioForUnloadedWorld();
        }
        if (
            switchNoisePlayer &&
            g_skinConfig["transition-whitenoise"] === false
        ) {
            switchNoisePlayer.removeAttribute("src");
        }
    });

    var browser = getBrowser();
    if (browser.ie || browser.safari) {
        $(".unsupported-browser").show();
    }
    if (location.protocol === "https:") {
        $(".https").show();
    }

    if (localStorage.getItem("volume") == null) {
        localStorage.setItem("volume", g_volume);
    }
    if (localStorage.getItem("theme") == null) {
        localStorage.setItem("theme", "false");
    }
    g_volume = readVolume(localStorage.getItem("volume"), Number(g_volume));
    radioState.catalogue.darkThm = localStorage.getItem("theme") == "true";
    radioState.audio.whitenoise = isReceptionNoiseEnabled();
    $("#volumeControl").val(g_volume * 100);
    $(document).ready(function () {
        $("body").toggleClass("dark", radioState.catalogue.darkThm);
    });

    refreshLanguage();
    refreshFavourites();

    var telemetryRequestActive = false;
    setInterval(function () {
        if (telemetryRequestActive) {
            return;
        }
        telemetryRequestActive = true;
        $.ajax({ url: g_api + "/api/", dataType: "json", timeout: 3000 })
            .always(function () {
                telemetryRequestActive = false;
            })
            .done(refresh);
    }, 1000);

    var commands = new EventSource(g_api + "/commands/");
    commands.addEventListener("commands", function (event) {
        try {
            processCommand(JSON.parse(event.data));
        } catch (error) {
            console.warn("Invalid Local Radio command", error);
        }
    });

    $("#volumeControl").on("change mousemove", function () {
        updateVolume();
    });

    $(document).ready(function () {
        setTimeout(function () {
            var hash = parseInt(location.hash.substring(1), 10);
            if (
                hash >= 10000 &&
                hash <= 99999 &&
                typeof connect === "function"
            ) {
                connect(hash);
            }
        }, 5000);
    });
}

function getBrowser() {
    var isOpera =
        (!!window.opr && !!opr.addons) ||
        !!window.opera ||
        navigator.userAgent.indexOf(" OPR/") >= 0;

    var isFirefox = typeof InstallTrigger !== "undefined";

    var isSafari =
        Object.prototype.toString
            .call(window.HTMLElement)
            .indexOf("Constructor") > 0 ||
        (function (p) {
            return String(p) === "[object SafariRemoteNotification]";
        })(!window["safari"] || safari.pushNotification);

    var isIE = !!document.documentMode;

    var isEdge = !isIE && !!window.StyleMedia;

    var isChrome = !!window.chrome && !!window.chrome.webstore;

    return {
        opera: isOpera,
        firefox: isFirefox,
        safari: isSafari,
        ie: isIE,
        edge: isEdge,
        chrome: isChrome
    };
}

function toggleTheme() {
    radioState.catalogue.darkThm = !radioState.catalogue.darkThm;
    localStorage.setItem("theme", String(radioState.catalogue.darkThm));
    $("body").toggleClass("dark", radioState.catalogue.darkThm);
}

// ATS and ETS2 | Telemetry and game changes

// Game: ATS and ETS2 | File: LocalRadioNG.exe | Parameters: /api/, Game, GameName, gameId
// The player reads the simulator name or identifier to select the correct game data.
function identifyTelemetryGame(data) {
    if (!data || typeof data !== "object") {
        return null;
    }
    var values = [data.Game, data.gameName, data.GameName, data.gameId];
    var state = data.GameState || data.gameState || {};
    values.push(state.Game, state.game, state.GameName);
    if (data.game && typeof data.game === "object") {
        values.push(data.game.Game, data.game.gameName, data.game.name);
    } else {
        values.push(data.game);
    }
    for (var i = 0; i < values.length; i++) {
        var raw = values[i];
        if (raw === null || raw === undefined || raw === "") {
            continue;
        }
        if (raw === 1 || raw === "1") {
            return "ets2";
        }
        if (raw === 2 || raw === "2") {
            return "ats";
        }
        var value = String(raw)
            .toLowerCase()
            .replace(/[^a-z0-9]/g, "");
        if (value === "ets2" || value === "eurotrucksimulator2") {
            return "ets2";
        }
        if (value === "ats" || value === "americantrucksimulator") {
            return "ats";
        }
    }
    return null;
}

function radioTelemetryTimestamp(data) {
    var values = [
        data && data.Timestamp,
        data && data.timestamp,
        data && data.TelemetryTimestamp,
        data && data.telemetryTimestamp
    ];
    for (var i = 0; i < values.length; i++) {
        if (values[i] === null || values[i] === undefined || values[i] === "") {
            continue;
        }
        var stamp = Number(values[i]);
        if (isFinite(stamp) && stamp > 0) {
            return stamp;
        }
    }
    return null;
}

function radioSourcesLoadedForGame() {
    if (
        typeof stations === "undefined" ||
        !stations ||
        typeof country_properties === "undefined" ||
        !country_properties
    ) {
        return false;
    }
    if (g_game !== "ats") {
        return (
            typeof cities !== "undefined" &&
            Array.isArray(cities) &&
            typeof city_properties !== "undefined" &&
            !!city_properties
        );
    }
    return getRadioCityRows().length > 0;
}

function radioStationCatalogueLoaded() {
    if (
        typeof stations === "undefined" ||
        !stations ||
        typeof stations !== "object"
    ) {
        return false;
    }
    for (var area in stations) {
        if (
            Object.prototype.hasOwnProperty.call(stations, area) &&
            Array.isArray(stations[area])
        ) {
            return true;
        }
    }
    return false;
}

// Game: ATS and ETS2 | File: config.js, index.html | Parameters: ats.map, ats.stations, ets2.map, ets2.stations
// The player checks that station and map data are loaded before resuming reception.
function confirmRadioSourcesLoaded() {
    if (!radioSourcesLoadedForGame()) {
        return false;
    }
    if (radioState.telemetry.waitingForSources) {
        radioState.telemetry.waitingForSources = false;
        radioState.telemetry.previousCities = null;
        radioState.telemetry.worldValidSamples = 0;
        radioState.telemetry.worldLastTimestamp = null;
        radioState.catalogue.stationListSignature = "";
    }
    refreshOfflineShowAllCatalogue();
    return true;
}

function refreshOfflineShowAllCatalogue() {
    if (
        !g_show_all ||
        radioState.telemetry.waitingForSources ||
        !radioStationCatalogueLoaded()
    ) {
        return false;
    }
    refreshStations();
    return true;
}

function isOfflineManualPlaybackAllowed() {
    return (
        !g_radio_world_ready &&
        g_show_all &&
        !radioState.telemetry.waitingForSources &&
        radioStationCatalogueLoaded() &&
        radioState.telemetry.offlineManualActive &&
        !!currentStationRecord()
    );
}

function isRadioAudioAllowed() {
    return g_radio_world_ready || isOfflineManualPlaybackAllowed();
}

function stopOfflineManualPlayback() {
    if (!radioState.telemetry.offlineManualActive) {
        return;
    }
    cancelRadioAudioSession("unavailable", false);
    finishRetiredRadioAudio();
    radioState.telemetry.offlineManualActive = false;
    stopTransitionNoise();
    stopHdDropouts();
    stopFmFades(false);
    stopAmFades(false);
    stopAmWhitenoise();
    if (g_am_switch_player) {
        stopAmSwitchPlayer();
    }
    var player = document.getElementById("player");
    var fm = document.getElementById("whitenoise");
    if (player) {
        $(player).stop(true, false);
        player.volume = 0;
        player.muted = true;
        try {
            player.pause();
            player.removeAttribute("src");
            player.load();
        } catch (e) {}
    }
    if (fm) {
        fm.volume = 0;
        try {
            fm.pause();
        } catch (e) {}
    }
    if (radioState.audio.hls) {
        try {
            radioState.audio.hls.destroy();
        } catch (e) {}
        radioState.audio.hls = null;
    }
    radioState.audio.stationSwitching = false;
    g_current_station = null;
    g_current_station_index = -1;
    g_current_country = null;
    g_current_url = "";
    radioState.audio.resumeRadioAfterWorldReload = false;
    togglePlayVisual(false);
    publishRadioOverlayMetadata(true);
}

function selectServerGameOnLiveTelemetry(data, sdkGame, x, y, z) {
    if (
        sdkGame ||
        radioState.telemetry.firstWorldEntered ||
        (radioState.telemetry.serverGame !== "ats" &&
            radioState.telemetry.serverGame !== "ets2") ||
        radioState.telemetry.serverGame === g_game ||
        !radioTelemetryWorldActive(data) ||
        !validRadioWorldPosition(x, y, z)
    ) {
        return;
    }
    switchRadioGame(radioState.telemetry.serverGame);
}

function validRadioWorldPosition(x, y, z) {
    return Number.isFinite(x) && Number.isFinite(y) && Number.isFinite(z) &&
        !(x === 0 && y === 0 && z === 0);
}

function radioTelemetryWorldActive(data) {
    if (!data) return false;
    const state = data.GameState || data.gameState || {};
    const gameStatus = data.game || {};
    const timestamp = data.Timestamp ?? data.timestamp;
    return timestamp !== 0 && timestamp !== "0" &&
        data.SdkActive !== false &&
        data.sdkActive !== false &&
        state.GameConnected !== false &&
        state.GameLoaded !== false &&
        state.IsGameLoaded !== false &&
        state.GameInMenu !== true &&
        gameStatus.connected !== false &&
        gameStatus.loaded !== false &&
        data.Paused !== true &&
        data.paused !== true &&
        gameStatus.paused !== true;
}

// ATS and ETS2 confirm live world entry from the SDK before starting reception.
function updateRadioWorldState(data, x, y, z) {
    var detected = identifyTelemetryGame(data);
    var sourceGame = detected || radioState.telemetry.serverGame;
    var state = (data && (data.GameState || data.gameState)) || {};
    var gameStatus = data?.game || {};
    var positionValid = validRadioWorldPosition(x, y, z);
    var worldActive = radioTelemetryWorldActive(data);

    if (radioState.telemetry.firstWorldEntered && g_radio_world_ready) {
        // Detached gap audio must not survive unloading the map or losing telemetry.
        if ((radioState.audio.gap || radioState.audio.gapPlayer || radioState.audio.gapFade) &&
            (!worldActive || !positionValid || radioState.telemetry.waitingForSources ||
             !radioSourcesLoadedForGame() || (sourceGame && sourceGame!==g_game))) {
            g_radio_world_ready=false;
            radioState.telemetry.firstWorldEntered=false;
            radioState.telemetry.worldValidSamples=0;
            radioState.telemetry.worldLastTimestamp=null;
            silenceRadioForUnloadedWorld();
            return false;
        }
        if (
            !positionValid ||
            !worldActive ||
            radioState.telemetry.waitingForSources ||
            !radioSourcesLoadedForGame() ||
            (sourceGame && sourceGame !== g_game)
        ) {
            return false;
        }
        return true;
    }

    var valid = !!(
        sourceGame &&
        sourceGame === g_game &&
        !radioState.telemetry.waitingForSources &&
        radioSourcesLoadedForGame() &&
        positionValid &&
        worldActive
    );
    var stamp = radioTelemetryTimestamp(data);

    if (
        valid &&
        stamp !== null &&
        radioState.telemetry.worldLastTimestamp !== null &&
        stamp <= radioState.telemetry.worldLastTimestamp
    ) {
        valid = false;
    }

    if (!valid) {
        radioState.telemetry.worldValidSamples = 0;
        radioState.telemetry.worldLastTimestamp = null;
        return false;
    }

    radioState.telemetry.worldValidSamples++;
    radioState.telemetry.worldLastTimestamp = stamp;

    var positivelyLoaded =
        state.GameLoaded === true ||
        state.IsGameLoaded === true ||
        gameStatus.loaded === true;
    var required = detected && stamp !== null && positivelyLoaded ? 1 : 2;
    if (radioState.telemetry.worldValidSamples < required) {
        return false;
    }

    markRadioWorldReady();
    return true;
}

function markRadioWorldReady() {
    radioState.telemetry.offlineManualActive = false;
    radioState.telemetry.firstWorldEntered = true;
    g_radio_world_ready = true;
    radioState.catalogue.stationListSignature = "";

    var elements = [
        document.getElementById("player"),
        document.getElementById("whitenoise"),
        document.getElementById("switchStation"),
        g_am_whitenoise_player,
        g_am_switch_player
    ];
    for (var a = 0; a < elements.length; a++) {
        if (elements[a]) {
            elements[a].muted = false;
        }
    }
}

// Game: ATS and ETS2 | File: index.html | Parameters: player, whitenoise, switchStation
// The startup listener pauses automatic audio and allows manual Show All playback while offline.
function installRadioWorldAudioGuard() {
    if (
        typeof document === "undefined" ||
        document._localRadioWorldGuardInstalled
    ) {
        return;
    }
    document._localRadioWorldGuardInstalled = true;

    function guard(event) {
        if (g_radio_world_ready) {
            return;
        }
        var audio = event && event.target;
        if (
            audio &&
            audio === document.getElementById("player") &&
            isOfflineManualPlaybackAllowed()
        ) {
            return;
        }
        if (
            !audio ||
            !/^(AUDIO|VIDEO)$/.test(String(audio.tagName || "").toUpperCase())
        ) {
            return;
        }
        try {
            audio.muted = true;
            audio.volume = 0;
            audio.pause();
        } catch (e) {}
    }
    document.addEventListener("play", guard, true);
    document.addEventListener("playing", guard, true);
}

function silenceRadioForUnloadedWorld() {
    resetReceptionGap();
    var priorPlayer = document.getElementById("player");
    radioState.audio.resumeRadioAfterWorldReload =
        radioState.audio.resumeRadioAfterWorldReload ||
        radioState.audio.receptionResumeRequested ||
        !!(
            radioState.audio.radioAudioSession &&
            radioState.audio.radioAudioSession.active
        ) ||
        !!(priorPlayer && !priorPlayer.paused);
    radioState.audio.receptionResumeRequested = false;
    cancelRadioAudioSession("unavailable", false);
    finishRetiredRadioAudio();
    stopTransitionNoise();
    stopHdDropouts();
    stopFmFades(false);
    stopAmFades(false);
    stopAmWhitenoise();
    clearPreloadPool();
    var player = document.getElementById("player");
    var fm = document.getElementById("whitenoise");
    if (player) {
        radioState.audio.resumeRadioAfterWorldReload =
            radioState.audio.resumeRadioAfterWorldReload || !player.paused;
        $(player).stop(true, false);
        player.muted = true;
        player.volume = 0;
        try {
            player.pause();
        } catch (e) {}
    }
    if (fm) {
        fm.volume = 0;
        try {
            fm.pause();
        } catch (e) {}
    }
    if (g_am_switch_player) {
        stopAmSwitchPlayer();
    }
    togglePlayVisual(false);
    radioState.audio.stationSwitching = false;
    publishRadioOverlayMetadata(true);
}

// Game: ATS and ETS2 | File: index.html | Parameters: nextGame, loadScripts()
// The player clears its reception and audio state before loading the new game's data.
function switchRadioGame(nextGame) {
    if ((nextGame !== "ats" && nextGame !== "ets2") || nextGame === g_game) {
        return;
    }

    stopOfflineManualPlayback();
    clearPreloadPool();
    stopTransitionNoise();
    stopHdDropouts();
    stopFmFades(false);
    stopAmFades(false);
    stopAmWhitenoise();
    g_game = nextGame;
    // Invalidate queued reads before the next game can reuse the same area or station name.
    radioState.favourites.favouriteAppliedSequence = ++radioState.favourites.favouriteReadSequence;
    g_favourites = Object.create(null);
    radioState.favourites.genrePriorities = new Map();
    radioState.favourites.preferredNames = new Map();
    radioState.favourites.lastPreferredReception = null;
    radioState.telemetry.lastNearestCountry = "";
    radioState.reception.ets2LegacyAreas = Object.create(null);
    radioState.reception.ets2LegacyPreloadAreas = Object.create(null);
    radioState.favourites.geographicArea = null;
    radioState.favourites.manualAreaStarted = false;
    // The next game's telemetry must confirm world entry again.
    radioState.telemetry.firstWorldEntered = false;
    g_current_station = null;
    g_current_station_index = -1;
    g_current_country = null;
    g_current_url = "";
    g_radio_world_ready = false;
    radioState.telemetry.worldValidSamples = 0;
    radioState.telemetry.worldLastTimestamp = null;
    radioState.telemetry.worldReloadPending = false;
    radioState.telemetry.waitingForSources = true;
    radioState.telemetry.previousCities =
        typeof cities !== "undefined" ? cities : null;
    silenceRadioForUnloadedWorld();
    radioState.reception.stationReceptions = {};
    radioState.reception.stationReceptionSources = {};
    radioState.favourites.receptionBuild = null;
    radioState.fm.cochannel = {};
    radioState.catalogue.stationListSignature = "";
    radioState.preload.lastAttempt = Object.create(null);
    radioState.telemetry.lastTruckX = radioState.telemetry.lastTruckZ = null;
    radioState.telemetry.atsMapScale = null;
    radioState.telemetry.playerMoving = false;
    radioState.fm.lastReception = radioState.fm.receptionChange = 0;
    radioState.reception.cityAnchorSource = null;
    radioState.reception.radioCityData = null;
    if (g_game === "ats") {
        ensureAmWhitenoisePlayer();
        ensureAmSwitchPlayer();
    }
    $(".game").text(g_game);
    refreshFavourites();
    loadScripts();
}

// Game: ATS and ETS2 | File: LocalRadioNG.exe, remote-control.js
// Parameters: /commands/, id, action, amount, game, language
// The player syncs game and language settings and uses command IDs to skip repeated actions.
function processCommand(data) {
    if (!data || typeof data !== "object") {
        return;
    }
    try {
        var language = normalizeRadioLanguage(data.language);
        if (language && language !== g_language) {
            g_language = language;
            refreshLanguage();
        }

        if (data.game === "ats" || data.game === "ets2") {
            var sdkRecentlyIdentified =
                radioState.telemetry.lastTelemetryGame &&
                Date.now() - radioState.telemetry.lastSdkGameAt < 6000;
            if (
                !sdkRecentlyIdentified ||
                data.game === radioState.telemetry.lastTelemetryGame
            ) {
                radioState.telemetry.serverGame = data.game;
                if (
                    radioState.telemetry.firstWorldEntered ||
                    sdkRecentlyIdentified
                ) {
                    switchRadioGame(data.game);
                }
            }
        }

        if (data.id == null || radioState.telemetry.lastCommand == data.id) {
            return;
        }
        radioState.telemetry.lastCommand = data.id;
        if (data.action === "favouritesChanged") {
            if (!controlRemote && conn && conn.open) {
                remoteFavouriteSend(conn, {
                    type: "favouritesChanged",
                    version: 2,
                    id: data.id
                });
            }
            refreshFavourites();
            return;
        }
        if (controlRemote) {
            return;
        }

        switch (data.action) {
            case "stop":
                togglePlay();
                break;
            case "next":
                nextStation(parseInt(data.amount, 10));
                break;
            case "volume":
                volumeChange(data.amount);
                break;
            case "favourite":
                setCurrentAsFavourite();
                break;
            case "preferFavourite":
                preferCurrentRadioStation();
                break;
            case "bestReception":
                goToBestReceptionStation();
                break;
            case "switchBand":
                switchAmFmStation();
                break;
            case "goToFavourite":
                goToFavouriteStation();
                break;
        }
    } catch (error) {
        console.error("Failed to process Local Radio command:", error);
    }
}

// Game: ATS and ETS2 | File: LocalRadioNG.exe, config.js
// Parameters: TruckValues.Positioning.HeadPositionInWorldSpace, threshold.ets2
// A new browser or desktop playback owner can join while the game is in its menu.
// Use the last fix held by the local server. It belongs to the current process only.
function restoreRadioReceptionPosition(xhr) {
    const coordinates = xhr.getResponseHeader("X-LocalRadio-Truck-Position")?.split(",");
    if (coordinates?.length !== 2) return false;
    const [x,z] = coordinates.map(finiteRadioNumber);
    if (x === null || z === null || (x === 0 && z === 0)) return false;
    if (radioState.telemetry.waitingForSources || !radioSourcesLoadedForGame()) return true;
    if (g_radio_world_ready && radioState.telemetry.lastTruckX === x && radioState.telemetry.lastTruckZ === z) return true;
    if (!g_radio_world_ready) markRadioWorldReady();
    refreshRadioReception(x, z, false);
    return true;
}

function clearEndedRadioWorld() {
    const telemetry = radioState.telemetry;
    telemetry.serverGame = telemetry.lastTelemetryGame = null;
    telemetry.lastSdkGameAt = 0;
    telemetry.worldValidSamples = 0;
    telemetry.worldLastTimestamp = null;
    telemetry.atsMapScale = null;
    telemetry.worldReloadPending = false;
    if (!telemetry.firstWorldEntered && !g_radio_world_ready) return;

    telemetry.firstWorldEntered = false;
    telemetry.lastTruckX = telemetry.lastTruckZ = null;
    telemetry.lastNearestCountry = "";
    g_radio_world_ready = false;
    g_current_station = g_current_country = null;
    g_current_station_index = -1;
    g_current_url = "";
    g_countries = {};
    radioState.reception.stationReceptions = {};
    radioState.reception.stationReceptionSources = {};
    radioState.favourites.receptionBuild = null;
    radioState.favourites.lastPreferredReception = null;
    radioState.catalogue.stationListSignature = "";
    silenceRadioForUnloadedWorld();
    refreshStations();
}

// Live coordinates take precedence. Menu packets may have a zero or stale position.
function refresh(data, status, xhr) {
    const simulator = xhr?.getResponseHeader("X-LocalRadio-Simulator");
    if (simulator === "none") {
        clearEndedRadioWorld();
        return;
    }
    const position = data?.TruckValues?.Positioning?.HeadPositionInWorldSpace;
    const truckX = finiteRadioNumber(position?.X);
    const truckY = finiteRadioNumber(position?.Y);
    const truckZ = finiteRadioNumber(position?.Z);
    const gameState = data?.GameState || data?.gameState;
    // Pausing keeps the last world fix usable. A reported unload needs a fresh live sample.
    if (radioState.telemetry.firstWorldEntered &&
        (data?.SdkActive === false || data?.sdkActive === false ||
            gameState?.GameLoaded === false || gameState?.IsGameLoaded === false || data?.game?.loaded === false)) {
        radioState.telemetry.worldReloadPending = true;
    }
    if (simulator === "ats" || simulator === "ets2") {
        radioState.telemetry.serverGame = simulator;
        if (!radioTelemetryWorldActive(data) || !validRadioWorldPosition(truckX, truckY, truckZ)) {
            switchRadioGame(simulator);
            if (!restoreRadioReceptionPosition(xhr)) updateRadioWorldState(data, truckX, truckY, truckZ);
            return;
        }
    }
    var sdkGame = identifyTelemetryGame(data);
    if (
        sdkGame &&
        data &&
        data.SdkActive !== false &&
        data.sdkActive !== false
    ) {
        radioState.telemetry.lastTelemetryGame = sdkGame;
        radioState.telemetry.lastSdkGameAt = Date.now();
        switchRadioGame(sdkGame);
        $(".game").text(sdkGame);
    }
    selectServerGameOnLiveTelemetry(data, sdkGame, truckX, truckY, truckZ);
    if (!updateRadioWorldState(data, truckX, truckY, truckZ)) {
        return;
    }
    // The local SDK scale accounts for cities, open roads and modded maps.
    const scale = data?.CommonValues?.Scale;
    if (g_game === "ats" && Number.isFinite(scale) && scale >= 1) {
        radioState.telemetry.atsMapScale = scale;
    }
    refreshRadioReception(truckX, truckZ, true);
}

function refreshRadioReception(truckX, truckZ, live) {
    var country_lowest_distance = "nothing";
    var city_lowest_distance = "nothing";
    var lowest_distance = 999999999999999999;
    var available_countries = Object.create(null);
    available_countries.global = {
        country: "global",
        distance: lowest_distance,
        whitenoise: 0
    };
    updatePlayerMovement(truckX, truckZ);
    if (live && radioState.telemetry.worldReloadPending) {
        radioState.telemetry.overlayWorldRevision++;
        radioState.telemetry.worldReloadPending = false;
    }
    if (g_game !== "ets2") {
        buildStationReceptions(truckX, truckZ);
    }
    var legacyAreas = Object.create(null);
    var legacyPreloadAreas = Object.create(null);
    var nearestLegacy = null;
    var radioCities = getRadioCityRows();
    for (var i = 0; i < radioCities.length; i++) {
        var radioCity = radioCities[i];
        var market = String(radioCity.country || "").toLowerCase();
        var marketProps = country_properties[market];
        if (!marketProps) {
            continue;
        }
        var dxCity = Number(truckX) - Number(radioCity.x);
        var dzCity = Number(truckZ) - Number(radioCity.z);
        var distance = Math.sqrt(dxCity * dxCity + dzCity * dzCity);
        if (!isFinite(distance)) {
            continue;
        }
        if (distance < lowest_distance) {
            lowest_distance = distance;
            country_lowest_distance = market;
            city_lowest_distance = radioCity.gameName;
        }
        var legacyCity =
            typeof city_properties !== "undefined" &&
            city_properties &&
            radioCity.gameName
                ? city_properties[radioCity.gameName] || {}
                : {};
        var radiusFactor = radioCity.__lrNormalized
            ? radioCity.__lrRadiusFactor
            : (marketProps.relative_radius || 1) *
              (legacyCity.relative_radius || 1);
        if (!(radiusFactor > 0) || !isFinite(radiusFactor)) {
            continue;
        }
        var cityRange = g_skinConfig.radius * radiusFactor;
        if (g_game === "ets2") {
            var legacyNoise =
                (distance / g_skinConfig.radius / radiusFactor) *
                (legacyCity.relative_whitenoise === undefined
                    ? 1
                    : legacyCity.relative_whitenoise);
            var legacyArea = {
                country: market,
                distance: distance,
                whitenoise: legacyNoise
            };
            if (!nearestLegacy || distance < nearestLegacy.distance) {
                nearestLegacy = legacyArea;
            }
            if (
                distance < cityRange &&
                (!legacyAreas[market] ||
                    legacyNoise < legacyAreas[market].whitenoise)
            ) {
                legacyAreas[market] = legacyArea;
            }
            // Track early preload coverage separately from the playable legacy markets.
            if (
                distance < cityRange * radioState.preload.earlyRadiusFactor &&
                (!legacyPreloadAreas[market] ||
                    legacyNoise < legacyPreloadAreas[market].whitenoise)
            ) {
                legacyPreloadAreas[market] = legacyArea;
            }
        }
        if (distance < cityRange || g_show_all) {
            var whitenoise = distance / g_skinConfig.radius / radiusFactor;
            whitenoise *= radioCity.__lrNormalized
                ? radioCity.__lrNoiseFactor
                : legacyCity.relative_whitenoise || 1;
            if (
                !available_countries[market] ||
                available_countries[market].whitenoise > whitenoise
            ) {
                available_countries[market] = {
                    country: market,
                    distance: distance,
                    whitenoise: whitenoise
                };
            }
        }
    }
    if (g_game === "ets2") {
        // Legacy ETS2 keeps the nearest market available outside its radius.
        if (nearestLegacy && !legacyAreas[nearestLegacy.country]) {
            legacyAreas[nearestLegacy.country] = nearestLegacy;
            if (!available_countries[nearestLegacy.country]) {
                available_countries[nearestLegacy.country] = nearestLegacy;
            }
        }
        radioState.reception.ets2LegacyAreas = legacyAreas;
        radioState.reception.ets2LegacyPreloadAreas = legacyPreloadAreas;
        buildStationReceptions(truckX, truckZ);
    }
    radioState.favourites.receptionBuild.city =
        city_lowest_distance !== "nothing" ? city_lowest_distance : null;
    radioState.favourites.receptionBuild.market =
        country_lowest_distance !== "nothing" ? country_lowest_distance : null;
    available_countries = sortObject(available_countries);
    // Automatic tuning uses the market order from this telemetry sample.
    g_countries = available_countries;
    updateFavouriteGeographicArea(country_lowest_distance);
    $(".nearestCity").text(
        city_lowest_distance + "; " + country_lowest_distance
    );
    $(".distance").text(parseFloat(lowest_distance).toFixed(2));
    var current = currentStationRecord();
    var currentSignal = current
        ? getStoredStationReception(g_current_country, current)
        : null;
    var currentPlayable = !!(
        currentSignal &&
        currentSignal.available &&
        (isRadioSeparator(current) || isReceptionAllowed(currentSignal)) &&
        isStationAllowed(current, g_current_country)
    );
    const inGap = !!radioState.audio.gap;
    const session = radioState.audio.radioAudioSession;
    // A failed stream pauses the audio element, but the receiver is still tuned to the station.
    const streamFailed = !controlRemote && session?.phase === "failed" &&
        session.url === g_current_url && session.country === g_current_country;
    var preferred = inGap || g_reception_user_paused ? null : preferredReceptionChoice(current, currentPlayable);

    var legacyChoice =
        !inGap && g_game === "ets2" && (!current || isEts2LegacyStation(current))
            ? getEts2LegacyAreaChoice()
            : null;
    var threshold = Number(
        g_skinConfig.threshold && g_skinConfig.threshold.ets2
    );
    var legacyHandoff =
        currentPlayable &&
        legacyChoice &&
        current &&
        g_current_country !== "global" &&
        legacyChoice.country !== g_current_country &&
        legacyChoice.country !== radioState.telemetry.lastNearestCountry &&
        isFinite(threshold) &&
        legacyChoice.volume + threshold < currentSignal.whitenoise;
    var handoffPlayer = legacyHandoff
        ? document.getElementById("player")
        : null;
    if (inGap) {
        recoverReception();
    } else if (preferred) {
        setRadioStation(preferred.url, preferred.country, preferred.volume, preferred.station);
    } else if (
        legacyHandoff &&
        !g_reception_user_paused &&
        (!hasFavouritePriorities() || comparePreferredRank(preferredFavouriteRank(current,g_current_country),
            preferredFavouriteRank(legacyChoice.station,legacyChoice.country))>=0) &&
        !radioState.audio.stationSwitching &&
        (!handoffPlayer || !handoffPlayer.paused || streamFailed)
    ) {
        radioState.telemetry.lastNearestCountry = legacyChoice.country;
        setRadioStation(
            legacyChoice.url,
            legacyChoice.country,
            legacyChoice.volume,
            legacyChoice.station
        );
    } else if (currentPlayable) {
        if (
            radioState.audio.receptionResumeRequested &&
            (!radioState.audio.radioAudioSession ||
                !radioState.audio.radioAudioSession.active)
        ) {
            setRadioStation(
                current.url,
                g_current_country,
                currentSignal.whitenoise,
                current
            );
        }
        if (
            radioState.audio.stationSwitching &&
            radioState.audio.loadingReception
        ) {
            updateLoadingReceptionNoise(currentSignal.whitenoise);
        }
        if (!radioState.audio.stationSwitching) {
            var player = document.getElementById("player");
            if (
                radioState.audio.resumeRadioAfterWorldReload &&
                player &&
                player.paused
            ) {
                setRadioStation(
                    current.url,
                    g_current_country,
                    currentSignal.whitenoise,
                    current
                );
            } else {
                if (
                    player &&
                    player.muted &&
                    g_radio_world_ready &&
                    !(
                        g_game === "ats" &&
                        isHdSubchannel(current) &&
                        radioState.hd.restoreTimer !== null
                    )
                ) {
                    player.muted = false;
                }
                setWhitenoise(currentSignal.whitenoise);
            }
        }
    } else {
        var best = (hasFavouritePriorities() ? getReceivableFavouriteEntries()[0] : null) ||
            legacyChoice || bestReceivableStation();
        if (!best) {
            applyStationModeNoSignal();
        } else if (!g_reception_user_paused || isRadioSeparator(current)) {
            var oldPlayer = document.getElementById("player");
            if (
                !current || isRadioSeparator(current) || radioState.audio.stationSwitching ||
                !oldPlayer || streamFailed ||
                !oldPlayer.paused ||
                radioState.audio.resumeRadioAfterWorldReload ||
                radioState.audio.receptionResumeRequested
            ) {
                if (isEts2LegacyStation(best.station)) {
                    radioState.telemetry.lastNearestCountry = best.country;
                }
                setRadioStation(
                    best.url,
                    best.country,
                    best.volume,
                    best.station
                );
            }
        }
    }
    publishRadioOverlayMetadata(false);
    var listSignature = "";
    if (g_show_all) {
        listSignature =
            "show-all-catalog:" + g_game + ":" + Object.keys(stations).length;
    }
    if (!g_show_all || window.LRSettingsPlayer?.hasReceptionFilter?.()) {
        for (var area in radioState.reception.stationReceptions) {
            if (!radioState.reception.stationReceptions.hasOwnProperty(area)) {
                continue;
            }
            for (
                var r = 0;
                r < radioState.reception.stationReceptions[area].length;
                r++
            ) {
                var signal = radioState.reception.stationReceptions[area][r];
                if (g_show_all) {
                    // Catalog mode only needs to rebuild when a station enters or leaves the filtered list.
                    if (!isReceptionAllowed(signal)) listSignature += "|" + area + ":" + r;
                    continue;
                }
                listSignature +=
                    area +
                    ":" +
                    r +
                    ":" +
                    (signal && signal.available
                        ? calculateReception(signal.whitenoise)
                        : "off") +
                    "|";
            }
        }
        if (!g_show_all) {
            listSignature +=
                g_game === "ets2"
                    ? "area-order:" + Object.keys(g_countries).join("|")
                    : "frequency-order";
        }
    }
    var listChanged =
        listSignature !== radioState.catalogue.stationListSignature;
    radioState.catalogue.stationListSignature = listSignature;
    if (listChanged) {
        refreshStations();
    } else {
        preloadStations();
        var updateLimit = g_show_all
            ? Math.min(
                  radioState.catalogue.showAllRenderedCount,
                  g_stations.length
              )
            : g_stations.length;
        for (var v = 0; v < updateLimit; v++) {
            var visible = g_stations[v];
            var visibleReception = stationListCurrentReception(visible);
            visible.volume = visibleReception
                ? visibleReception.whitenoise
                : Infinity;
        }
        if (g_show_all) {
            updateRenderedShowAllSignals();
        }
    }
}

// ATS and ETS2 | Station catalogue and filters

function currentRadioFilters() {
    var radio = getSettingsSection("radio");
    return (
        radioState.catalogue.runtimeRadioFilters[g_game] || radio.filters || {}
    );
}

// Game: ATS and ETS2 | File: config.js | Parameters: settings.game, radio.filters
// Interface LocalRadioMain.applySettings(), localradio:settings-changed
// The player stores filters per game and refreshes the list when they affect the active game.
function applyLocalRadioSettings(settings) {
    if (!settings || typeof settings !== "object") {
        return;
    }
    var game =
        settings.game === "ats" || settings.game === "ets2"
            ? settings.game
            : g_game;
    var section =
        settings[game] && typeof settings[game] === "object"
            ? settings[game]
            : settings;
    radioState.catalogue.runtimeRadioFilters[game] = section;
    if (game === g_game) {
        radioState.catalogue.stationListSignature = "";
        var selected = currentStationRecord();
        if (selected && !isStationAllowed(selected, g_current_country)) {
            if (g_radio_world_ready) {
                applyStationModeNoSignal();
                recoverReception();
            } else {
                stopOfflineManualPlayback();
            }
        }
        refreshStations();
        publishRadioOverlayMetadata(true);
    }
}

// Game: ATS and ETS2 | File: config.js
// Parameters: excludedStations, blockedStations, item.url, item.name, item.country
// The filter identifies a blocked station by its stream URL, name or market and name.
function radioExclusionMatches(item, station, country) {
    var url = String(station.url || "");
    var name = String(station.name || "");
    if (typeof item === "string") {
        return (
            item === url ||
            item === name ||
            item === String(country) + "|" + name
        );
    }
    if (!item || typeof item !== "object") {
        return false;
    }
    if (item.url && String(item.url) === url) {
        return true;
    }
    return !!(
        item.name &&
        String(item.name) === name &&
        (!item.country || String(item.country) === String(country))
    );
}

function isStationAllowed(station, country) {
    if (!station) {
        return false;
    }
    var favourite = isFavouriteStation(country, station);
    if (window.LRSettingsPlayer &&
        !LRSettingsPlayer.allowed(station, country, favourite)) return false;
    var filters = currentRadioFilters();
    var excluded = filters.excludedStations || filters.blockedStations || [];
    if (Array.isArray(excluded)) {
        for (var i = 0; i < excluded.length; i++) {
            if (radioExclusionMatches(excluded[i], station, country)) {
                return false;
            }
        }
    }

    if (g_game !== "ats" || isFavouriteStation(country, station)) {
        return true;
    }
    var format = getStationFormat(station);
    if (!format) {
        return true;
    }
    var categories = filters.disabledCategories || [];
    var genres = filters.disabledGenres || [];
    if (
        Array.isArray(categories) &&
        categories.indexOf(String(format[0])) !== -1
    ) {
        return false;
    }
    if (format.length > 1 && Array.isArray(genres)) {
        var pair = String(format[0]) + "/" + String(format[1]);
        for (var j = 0; j < genres.length; j++) {
            var value = genres[j];
            if (
                value === pair ||
                value === String(format[1]) ||
                (Array.isArray(value) &&
                    value[0] === format[0] &&
                    value[1] === format[1])
            ) {
                return false;
            }
        }
    }
    return true;
}

// Game: ATS and ETS2 | File: config.js | Parameters: url-prefix, logo
// The player adds the configured base URL to relative logo paths and keeps absolute URLs.
function getFullLogoUrl(logo) {
    var value = typeof logo === "string" ? logo : "";
    if (!value) {
        return "";
    }
    if (/^https?:\/\//i.test(value)) {
        return value;
    }
    var prefix =
        typeof g_skinConfig !== "undefined" &&
        g_skinConfig &&
        typeof g_skinConfig["url-prefix"] === "string"
            ? g_skinConfig["url-prefix"]
            : "";
    if (!prefix) {
        return value.replace(/^\/+/, "");
    }
    return prefix.replace(/\/+$/, "") + "/" + value.replace(/^\/+/, "");
}

// Game: ATS and ETS2 | File: LocalRadioNG.exe, stations-america.js, stations-europe.js
// Parameters: station.logo, row.logo
// The desktop player, web list and overlay share the resolved station logo URL.
function stationListLogoUrl(station) {
    return getFullLogoUrl(station && station.logo);
}

// Game: ATS and ETS2 | File: stations-america.js, stations-europe.js | Parameters: band, frequency, name, dab
// The list uses band and frequency keys and keeps legacy ETS2 entries in their market's order.
function getStationDisplaySortInfo(station) {
    if (isEts2LegacyStation(station)) {
        return { band: -1, frequency: NaN };
    }
    var explicitBand = String((station && (station.band || station.type)) || "")
        .trim()
        .toUpperCase();
    var band = isWxStation(station)
        ? 3
        : g_game === "ats" && isAmStation(station)
          ? 2
          : isEts2DabStation(station)
            ? 1
            : g_game === "ets2" && getEts2ExplicitBand(station) === "am"
              ? 2
              : 0;
    var name = String((station && station.name) || "");
    var frequency = NaN;

    if (
        station &&
        station.frequency !== undefined &&
        station.frequency !== null &&
        String(station.frequency).trim() !== ""
    ) {
        frequency = Number(String(station.frequency).trim().replace(",", "."));
    }
    var validFrequency =
        band === 3
            ? isFinite(frequency) &&
              frequency >= 162.4 &&
              frequency <= 162.55 &&
              Math.abs(
                  (frequency - 162.4) / 0.025 -
                      Math.round((frequency - 162.4) / 0.025)
              ) < 0.00001
            : band === 2
              ? frequency >= 530 && frequency <= 1710
              : band === 1
                ? frequency > 0 && isFinite(frequency)
                : frequency >= 87.5 && frequency <= 108;
    if (validFrequency) {
        return { band: band, frequency: frequency };
    }

    if (band === 3) {
        return { band: band, frequency: NaN };
    }

    var tokens = name.match(/\d{2,4}(?:[.,]\d+)?/g) || [];
    for (var pass = 0; pass < 2; pass++) {
        for (var i = 0; i < tokens.length; i++) {
            var token = tokens[i].replace(",", ".");
            var value = Number(token);
            var decimal = token.indexOf(".") !== -1;
            if (
                band === 0 &&
                value >= 87.5 &&
                value <= 108 &&
                (pass === 0 ? decimal : !decimal)
            ) {
                return { band: band, frequency: value };
            }
            if (band === 2 && !decimal) {
                if (pass === 0 && value >= 530 && value <= 1710) {
                    return { band: band, frequency: value };
                }
                if (
                    pass === 1 &&
                    explicitBand === "AM" &&
                    value >= 53 &&
                    value <= 99
                ) {
                    return { band: band, frequency: value * 10 };
                }
            }
        }
    }
    return { band: band, frequency: NaN };
}

function compareStationDisplayEntries(a, b) {
    if (a.sort.band !== b.sort.band) {
        return a.sort.band - b.sort.band;
    }
    if (a.sort.band === -1) {
        if (a.country !== b.country) {
            var catalogue = Object.keys(stations);
            var areas = g_show_all ? catalogue : Object.keys(g_countries);
            var ai = areas.indexOf(a.country);
            var bi = areas.indexOf(b.country);
            if (ai !== bi) {
                return (ai < 0 ? Infinity : ai) - (bi < 0 ? Infinity : bi);
            }
            return catalogue.indexOf(a.country) - catalogue.indexOf(b.country);
        }
        return a.sourceIndex - b.sourceIndex;
    }
    var aKnown = isFinite(a.sort.frequency);
    var bKnown = isFinite(b.sort.frequency);
    if (aKnown !== bKnown) {
        return aKnown ? -1 : 1;
    }
    if (aKnown && a.sort.frequency !== b.sort.frequency) {
        return a.sort.frequency - b.sort.frequency;
    }
    return a.order - b.order;
}

// Game: ATS and ETS2 | File: index.html | Parameters: force
// The player switches between receivable stations and the full catalogue for offline selection.
function toggleShowAll(force) {
    var enabled = typeof force === "boolean" ? force : !g_show_all;
    if (enabled === g_show_all) {
        return g_show_all;
    }
    if (!enabled && !g_radio_world_ready) {
        stopOfflineManualPlayback();
    }
    g_show_all = enabled;
    radioState.catalogue.showAllRenderScheduled = false;
    radioState.catalogue.showAllRenderedCount = 0;
    radioState.catalogue.showAllLastState = false;
    radioState.catalogue.stationListSignature = "";
    updateShowAllToggleState();
    if (g_show_all) {
        refreshOfflineShowAllCatalogue();
    } else if (
        !radioState.telemetry.waitingForSources &&
        radioStationCatalogueLoaded()
    ) {
        refreshStations();
    }
    return g_show_all;
}

function updateShowAllToggleState() {
    var controls = $(
        "#toggleShowAll, #showAll, .toggle-show-all, .lang-show-all, [data-action='toggle-show-all']"
    );
    controls.attr("aria-pressed", g_show_all ? "true" : "false");
    controls.toggleClass("active", !!g_show_all);
}

function bindLegacyShowAllButton() {
    $(".lang-show-all[onclick]").each(function () {
        var inlineHandler = this.getAttribute && this.getAttribute("onclick");
        if (
            inlineHandler &&
            /\bg_show_all\s*=\s*!\s*g_show_all\b/.test(inlineHandler)
        ) {
            this.removeAttribute("onclick");
        }
    });
    $(".game").text(g_game);
    updateShowAllToggleState();
}

function escapeRadioHtml(value) {
    var entities = {
        "&": "&amp;",
        "<": "&lt;",
        ">": "&gt;",
        '"': "&quot;",
        "'": "&#39;"
    };
    return String(value == null ? "" : value).replace(
        /[&<>"']/g,
        function (character) {
            return entities[character];
        }
    );
}

function stationListTileHtml(entry, index) {
    var station = entry.station;
    var separator = isRadioSeparator(station);
    var country = entry.country;
    var selected = isCurrentStationEntry(station, country, entry.sourceIndex);
    var cityDisplay =
        (typeof country_properties !== "undefined" &&
            country_properties &&
            country_properties[country]) ||
        {};
    var reception = stationSignalLevel(stationListCurrentReception(entry));
    var favourite = isFavouriteStation(country, station);
    var favouriteClass = favourite
        ? "lang-remove-favourite"
        : "lang-make-favourite";
    return (
        '<div class="col-lg-2 col-md-3 col-sm-4 col-xs-6">' +
        '<div class="thumbnail ' +
        (selected ? "thumbnail-selected" : "") +
        '" data-station-index="' +
        index +
        '">' +
        '<div class="frame text-center"><div class="station-image-container"><img loading="lazy" decoding="async" src="' +
        escapeRadioHtml(stationListLogoUrl(station)) +
        '"></div><br>' +
        '<h3 class="station-title overflow">' +
        escapeRadioHtml(station.name) +
        "</h3>" +
        '<span class="overflow station-subtitle">' +
        escapeRadioHtml(cityDisplay.name || country.toUpperCase()) +
        (cityDisplay.code
            ? " <img loading='lazy' decoding='async' src='lib/flags/" +
              escapeRadioHtml(cityDisplay.code) +
              ".svg' class='flag' alt='Flag'>"
            : "") +
        "</span>" +
        (separator ? "" : '<img src="lib/img/signal/' +
        reception +
        '.png" class="signal" data-signal-level="' +
        reception +
        '">') +
        '</div>' + (separator ? "" : '<div class="play-button"></div>') + '</div>' +
        (separator ? "" : '<button class="btn btn-default btn-xs top-right ' +
        favouriteClass +
        '" data-favourite-index="' +
        index +
        '">' +
        escapeRadioHtml(favouriteText(favourite ? "remove" : "add")) +
        "</button>") + "</div>"
    );
}

function stationListCurrentReception(entry) {
    return entry
        ? getIndexedStationReception(
              entry.country,
              entry.sourceIndex,
              entry.station
          )
        : null;
}

function bindStationListEvents() {
    if (radioState.catalogue.stationListEventsBound) {
        return;
    }
    var list = $("#stationsList");
    if (!list.length) {
        return;
    }
    list.on("click.localRadioStationList", ".thumbnail", function (event) {
        var entry = g_stations[Number($(this).attr("data-station-index"))];
        if (entry) {
            setRadioStation(
                entry.url,
                entry.country,
                entry.volume,
                entry.station,
                { manualOffline: !g_radio_world_ready, manualSelection: true }
            );
        }
        event.preventDefault();
    });
    list.on(
        "click.localRadioStationList",
        ".lang-make-favourite",
        function (event) {
            event.stopPropagation();
            var entry =
                g_stations[Number($(this).attr("data-favourite-index"))];
            if (entry) {
                setFavouriteStation(entry.country, entry.station.name);
            }
            event.preventDefault();
        }
    );
    list.on(
        "click.localRadioStationList",
        ".lang-remove-favourite",
        function (event) {
            event.stopPropagation();
            var entry =
                g_stations[Number($(this).attr("data-favourite-index"))];
            if (entry) {
                removeFavouriteStation(entry.country, entry.station.name);
            }
            event.preventDefault();
        }
    );
    radioState.catalogue.stationListEventsBound = true;
}

// Game: ATS and ETS2 | File: index.html | Parameters: minimumCount, #stationsList
// The full catalogue adds tiles in batches so the browser can render large lists gradually.
function renderNextShowAllChunk(minimumCount) {
    if (
        !g_show_all ||
        !Array.isArray(g_stations) ||
        radioState.catalogue.showAllRenderedCount >= g_stations.length
    ) {
        return;
    }
    var requested = Math.max(
        radioState.catalogue.showAllRenderedCount +
            radioState.catalogue.showAllRenderChunkSize,
        Number(minimumCount) || 0
    );
    var end = Math.min(g_stations.length, requested);
    var html = "";
    for (var i = radioState.catalogue.showAllRenderedCount; i < end; i++) {
        var entry = g_stations[i];
        var signal = stationListCurrentReception(entry);
        if (signal) {
            entry.volume = signal.whitenoise;
        }
        html += stationListTileHtml(entry, i);
    }
    if (html) {
        $("#stationsList").append(html);
    }
    radioState.catalogue.showAllRenderedCount = end;

    if (
        radioState.catalogue.showAllRenderedCount < g_stations.length &&
        $(document).height() <= $(window).height() + $(window).scrollTop() + 700
    ) {
        scheduleShowAllChunkRender();
    }
}

function scheduleShowAllChunkRender() {
    if (
        !g_show_all ||
        radioState.catalogue.showAllRenderScheduled ||
        radioState.catalogue.showAllRenderedCount >= g_stations.length
    ) {
        return;
    }
    radioState.catalogue.showAllRenderScheduled = true;
    var run = function () {
        radioState.catalogue.showAllRenderScheduled = false;
        if (g_show_all) {
            renderNextShowAllChunk();
        }
    };
    if (typeof window.requestAnimationFrame === "function") {
        window.requestAnimationFrame(run);
    } else {
        setTimeout(run, 16);
    }
}

function updateRenderedShowAllSignals() {
    if (!g_show_all) {
        return;
    }
    $("#stationsList .thumbnail").each(function () {
        var index = Number($(this).attr("data-station-index"));
        var entry = g_stations[index];
        if (!entry) {
            return;
        }
        var signal = stationListCurrentReception(entry);
        entry.volume = signal ? signal.whitenoise : Infinity;
        var reception = stationSignalLevel(signal);
        var image = $(this).find("img.signal").first();
        if (image.attr("data-signal-level") !== String(reception)) {
            image.attr("src", "lib/img/signal/" + reception + ".png");
            image.attr("data-signal-level", reception);
        }
    });
}

// Game: ATS and ETS2 | File: index.html, remote-control.js | Parameters: #stationsList
// The player rebuilds the visible list and selected station display from the current reception.
function refreshStations() {
    if (!radioStationCatalogueLoaded()) {
        return;
    }
    var current = currentStationRecord();
    var pending = [];
    var areas = new Set(Object.keys(g_countries).concat(Object.keys(stations)));
    var sortCatalogue = g_game === "ets2" || !g_show_all;
    areas.forEach(function (country) {
        var list = stations[country];
        if (!Array.isArray(list)) {
            return;
        }
        // An intentional marker separates entries in their catalogue order.
        const keepCatalogueOrder = sortCatalogue && list.some(isRadioSeparator);
        list.forEach(function (station, index) {
            var signal = getIndexedStationReception(country, index, station);
            if (
                (!g_show_all && !(signal && signal.available)) ||
                !station ||
                (!String(station.url || "").trim() && !isRadioSeparator(station)) ||
                (station.url && !isReceptionAllowed(signal)) ||
                !isStationAllowed(station, country)
            ) {
                return;
            }
            pending.push({
                station: station,
                country: country,
                sourceIndex: index,
                url: station.url,
                volume: signal ? signal.whitenoise : 1,
                sort: sortCatalogue ? keepCatalogueOrder ? {band:-1, frequency:NaN} : getStationDisplaySortInfo(station) : null,
                order: pending.length
            });
        });
    });
    if (sortCatalogue) {
        pending.sort(compareStationDisplayEntries);
    }
    g_stations = pending.map(function (entry) {
        return {
            station: entry.station,
            country: entry.country,
            sourceIndex: entry.sourceIndex,
            url: entry.url,
            volume: entry.volume
        };
    });
    preloadStations();
    bindStationListEvents();

    var list = $("#stationsList");
    if (g_show_all) {
        var previousRendered = radioState.catalogue.showAllLastState
            ? radioState.catalogue.showAllRenderedCount
            : 0;
        list.empty();
        radioState.catalogue.showAllRenderedCount = 0;
        renderNextShowAllChunk(previousRendered);
    } else {
        list.html(g_stations.map(stationListTileHtml).join(""));
        radioState.catalogue.showAllRenderedCount = 0;
    }
    radioState.catalogue.showAllLastState = g_show_all;

    var area =
        (current &&
            typeof country_properties !== "undefined" &&
            country_properties &&
            country_properties[g_current_country]) ||
        {};
    if (radioState.audio.gap) { showReceptionGap(); return; }
    $(".current-station").text(current ? current.name : "");
    $(".current-station-image").attr("src", stationListLogoUrl(current));
    $(".current-station-country").text(
        current ? area.name || g_current_country : ""
    );
    var flag = $(".current-station-flag");
    if (area.code) {
        flag.attr("src", "lib/flags/" + area.code + ".svg");
    } else {
        flag.removeAttr("src");
    }
    $(".music-controller-favourite > button").css(
        "color",
        isFavouriteStation(g_current_country, current) ? "#f65454" : "#ffffff"
    );
}

function sortObject(areas) {
    var entries = Object.entries(areas);
    entries.sort(function (a, b) {
        return a[1].distance - b[1].distance;
    });
    return Object.fromEntries(entries);
}

// Game: ATS and ETS2 | File: LocalRadioNG.exe, stations-america.js, stations-europe.js
// Parameters: station, country
// A station's position in its market list identifies it when several stations share a stream.
function stationSourceIndex(station, country) {
    var list =
        (typeof stations !== "undefined" && stations && stations[country]) ||
        [];
    return Array.isArray(list) ? list.indexOf(station) : -1;
}

function isCurrentStationEntry(station, country, sourceIndex) {
    if (!station || country !== g_current_country) {
        return false;
    }
    var index =
        typeof sourceIndex === "number"
            ? sourceIndex
            : stationSourceIndex(station, country);
    if (index < 0) {
        return false;
    }
    if (g_current_station_index >= 0) {
        return index === g_current_station_index;
    }
    return station === currentStationRecord();
}

function findStationRecord(country, url, sourceIndex) {
    var entries =
        typeof stations !== "undefined" && stations && stations[country];
    if (!Array.isArray(entries)) {
        return null;
    }
    var exact = Number.isInteger(sourceIndex) && entries[sourceIndex];
    if (exact && exact.url === url) {
        return exact;
    }
    return (
        entries.find(function (station) {
            return station && station.url === url;
        }) || null
    );
}

function isRadioSeparator(station) {
    // Older catalogues express named separators as station-like entries with no stream.
    return !!station && !String(station.url||"").trim() &&
        (station.separator===true || /\bstations\b.*\b(?:follow(?:s|ing)?|upcoming)[\s.…!?]*$/i.test(String(station.name||"").trim()));
}

function currentStationRecord() {
    var entries =
        g_current_country &&
        typeof stations !== "undefined" &&
        stations &&
        stations[g_current_country];
    if (!Array.isArray(entries)) {
        return null;
    }
    if (g_current_station && g_current_station.url === g_current_url) {
        var index = entries.indexOf(g_current_station);
        if (index >= 0) {
            g_current_station_index = index;
            return g_current_station;
        }
    }
    g_current_station = findStationRecord(
        g_current_country,
        g_current_url,
        g_current_station_index
    );
    g_current_station_index = g_current_station
        ? entries.indexOf(g_current_station)
        : -1;
    return g_current_station;
}

// ATS and ETS2 | Favourites

function getFavouriteNames(country) {
    var saved = g_favourites && g_favourites[country];
    var names = Array.isArray(saved)
        ? saved
        : typeof saved === "string"
          ? [saved]
          : [];
    var result = [];
    for (var i = 0; i < names.length; i++) {
        if (
            typeof names[i] === "string" &&
            names[i].length &&
            !(window.LRSettingsPlayer && LRSettingsPlayer.ambiguous(country, names[i])) &&
            result.indexOf(names[i]) === -1
        ) {
            result.push(names[i]);
        }
    }
    return result;
}

function isFavouriteStation(country, station) {
    return !!station && getFavouriteNames(country).indexOf(station.name) !== -1;
}

function hasFavouritePriorities() {
    const preferences=radioState.favourites;
    return preferences.genrePriorities.size>0 || preferences.preferredNames.size>0;
}

function isPreferredFavourite(country, name) {
    return radioState.favourites.preferredNames.get(country)===name;
}

function preferredFavouriteRank(station, country) {
    const preferences=radioState.favourites;
    if(!station || !isFavouriteStation(country,station))return {explicit:false,genre:Infinity};
    const explicit=isPreferredFavourite(country,station.name);
    const genre=preferences.genrePriorities.size&&window.LRPolicy
        ?LRPolicy.favouriteFormatRank(LRPolicy.favouriteFormats(station.format,window.RadioFormats?.getCatalog()),preferences.genrePriorities)
        :Infinity;
    return {explicit,genre};
}

function comparePreferredRank(a,b) {
    return Number(b.explicit)-Number(a.explicit) || (a.genre===b.genre?0:a.genre-b.genre);
}

function favouriteReceptionIdentity(entry) {
    return JSON.stringify([g_game,entry.country,entry.sourceIndex,entry.station.name]);
}

function preferredReceptionChoice(current, currentPlayable) {
    if(!hasFavouritePriorities())return null;
    const selected=getReceivableFavouriteEntries()[0];
    const preferences=radioState.favourites;
    if(!selected || !selected.preference.explicit && selected.preference.genre===Infinity){
        preferences.lastPreferredReception=null;
        return null;
    }
    if(radioState.audio.stationSwitching || (current && document.getElementById("player")?.paused))return null;
    const identity=favouriteReceptionIdentity(selected);
    const newlyReceivable=preferences.lastPreferredReception!==identity;
    preferences.lastPreferredReception=identity;
    // Keep an equally ranked stream in range and respect a manual switch after the preferred signal was seen.
    return newlyReceivable && (!currentPlayable || comparePreferredRank(selected.preference,
        preferredFavouriteRank(current,g_current_country))<0)?selected:null;
}

function orderedFavouriteAreas() {
    var areas = [];

    function add(area) {
        if (
            area &&
            area !== "global" &&
            areas.indexOf(area) === -1 &&
            typeof stations !== "undefined" &&
            Array.isArray(stations[area])
        ) {
            areas.push(area);
        }
    }
    if (typeof g_countries !== "undefined" && g_countries) {
        Object.keys(g_countries).forEach(function (area) {
            add(area);
        });
    }
    add(g_current_country);
    if (typeof stations !== "undefined" && stations) {
        Object.keys(stations).forEach(function (area) {
            add(area);
        });
    }
    return areas;
}

// Game: ATS and ETS2 | File: LocalRadioNG.exe | Parameters: /favourite/, market key, station name
// The player ranks saved favourites that pass filters and are in range for tuning.
function getReceivableFavouriteEntries() {
    var result = [];
    var trace = [];
    var areas = orderedFavouriteAreas();

    if (radioState.favourites.diagnostics.enabled) {
        Object.keys(g_favourites || {})
            .sort()
            .forEach(function (area) {
                if (areas.indexOf(area) === -1) {
                    areas.push(area);
                }
            });
    }
    for (var a = 0; a < areas.length; a++) {
        var country = areas[a];
        var list =
            (typeof stations !== "undefined" &&
                stations &&
                stations[country]) ||
            [];
        var savedNames = getFavouriteNames(country);
        for (var f = 0; f < savedNames.length; f++) {
            var found = false;
            for (var i = 0; i < list.length; i++) {
                var station = list[i];
                if (!station || station.name !== savedNames[f]) {
                    continue;
                }
                found = true;
                var signal = getIndexedStationReception(country, i, station);
                var allowed = isStationAllowed(station, country);
                var reason = !allowed
                    ? "excluded"
                    : country === "global"
                      ? "area-not-cycled"
                      : !station.url
                        ? "missing-stream"
                        : !signal
                          ? "reception-data-missing"
                          : !signal.available
                            ? "not-receivable"
                            : !isReceptionAllowed(signal)
                              ? "reception-filtered"
                              : "selectable";
                if (radioState.favourites.diagnostics.enabled) {
                    var build = radioState.favourites.receptionBuild;
                    trace.push({
                        area: country,
                        name: savedNames[f],
                        sourceIndex: i,
                        reason: reason,
                        allowed: allowed,
                        exclusion: !allowed
                            ? favouriteExclusionDetails(station, country)
                            : null,
                        genreBypass: g_game === "ats" && allowed,
                        sourceMatches:
                            build &&
                            build.receptions ===
                                radioState.reception.stationReceptions &&
                            build.game === g_game &&
                            build.catalogue === stations &&
                            build.sources[country]
                                ? build.sources[country][i] === station
                                : null,
                        reception: signal
                            ? favouriteDiagnosticCopy(signal)
                            : null
                    });
                }
                if (reason !== "selectable" || country === "global") {
                    continue;
                }
                result.push({
                    station: station,
                    country: country,
                    sourceIndex: i,
                    url: station.url,
                    volume: signal.whitenoise,
                    distance: signal.distance ?? g_countries[country]?.distance ?? Infinity
                });
                break;
            }
            if (!found && radioState.favourites.diagnostics.enabled) {
                trace.push({
                    area: country,
                    name: savedNames[f],
                    reason: "station-not-found"
                });
            }
        }
    }
    if (radioState.favourites.diagnostics.enabled) {
        radioState.favourites.diagnostics.evaluations = trace;
    }
    if(hasFavouritePriorities()){
        for(const entry of result)entry.preference=preferredFavouriteRank(entry.station,entry.country);
        result.sort((a,b)=>comparePreferredRank(a.preference,b.preference)||
            (a.preference.explicit||a.preference.genre<Infinity?a.volume-b.volume||a.distance-b.distance:0));
    }
    return result;
}

function bestReceivableStation() {
    var favourites = getReceivableFavouriteEntries();
    if (favourites.length) {
        return favourites[0];
    }
    // ATS starts with the first available FM frequency when no favourite can be heard.
    if (g_game === "ats") {
        const firstFm = firstStationInRange("FM", station => window.LRPolicy?.atsBand(station) === "FM");
        if (firstFm) return firstFm;
    }
    var best = null;
    for (var country in stations) {
        if (
            !Object.prototype.hasOwnProperty.call(stations, country) ||
            !Array.isArray(stations[country])
        ) {
            continue;
        }
        var list = stations[country];
        for (var i = 0; i < list.length; i++) {
            var candidate = list[i];
            var signal = getIndexedStationReception(country, i, candidate);
            if (
                !candidate?.url || country === "global" ||
                !signal ||
                !signal.available ||
                !isReceptionAllowed(signal) ||
                !isStationAllowed(candidate, country)
            ) {
                continue;
            }
            var priority = Number(signal.whitenoise);
            if (!best || priority < best.priority) {
                best = {
                    station: candidate,
                    country: country,
                    sourceIndex: i,
                    url: candidate.url,
                    volume: signal.whitenoise,
                    priority: priority
                };
            }
        }
    }
    return best;
}

function favouriteText(key) {
    var labels = {
        add: "make-favourite",
        preferred: "favourite-preferred",
        remove: "remove-favourite",
        added: "favourite-added",
        removed: "favourite-removed",
        unavailable: "favourite-unavailable",
        disconnected: "favourite-disconnected",
        unsupported: "favourite-unsupported",
        remoteUnsupported: "favourite-remote-unsupported",
        saveFailed: "favourite-save-failed",
        unconfirmed: "favourite-unconfirmed"
    };
    var web = (g_translation && g_translation.web) || {};
    if(key==="preferred"&&!web[labels[key]]){
        const language=String(g_language||"en").split("-")[0];
        return {de:"Sender bevorzugt.",fr:"Station prioritaire.",es:"Emisora preferida."}[language]||"Preferred station saved.";
    }
    return web[labels[key]] || web["favourite-save-failed"] || "";
}

function showFavouriteNotice(message) {
    if (!message) {
        return;
    }
    clearTimeout(radioState.favourites.noticeTimer);
    var now = Date.now();
    window.g_favourite_overlay_notice = {
        text: message,
        id: now.toString(36) + "-" + Math.random().toString(36).slice(2),
        until: now + 3000
    };
    if (window.LocalRadioOverlayDesign) {
        window.LocalRadioOverlayDesign.tick();
    }
    var notice = $("#snackbar").text(message).addClass("show");
    radioState.favourites.noticeTimer = setTimeout(function () {
        notice.removeClass("show");
    }, 3000);
}

function enqueueFavouriteMutation(task) {
    radioState.favourites.favouriteMutationQueue.push(task);
    drainFavouriteMutations();
}

function drainFavouriteMutations() {
    if (
        radioState.favourites.mutationPending ||
        !radioState.favourites.favouriteMutationQueue.length
    ) {
        return;
    }
    radioState.favourites.mutationPending = true;
    radioState.favourites.favouriteMutationQueue.shift()(function () {
        radioState.favourites.mutationPending = false;
        drainFavouriteMutations();
    });
}

function favouriteCapabilitiesValid(value, remote) {
    return (
        !!value &&
        Number(value.version) >= 2 &&
        value.multi === true &&
        value.add === true &&
        value.remove === true &&
        (!remote || value.remote === true)
    );
}

function loadFavouriteCapabilities(callback) {
    if (controlRemote) {
        requestRemoteFavourite("capabilities", function (ok, data, error) {
            callback(
                ok && favouriteCapabilitiesValid(data, true),
                data,
                error || "remoteUnsupported"
            );
        });
    } else {
        $.ajax({
            url: g_api + "/favourite/capabilities",
            dataType: "json",
            cache: false,
            timeout: 10000
        })
            .done(function (data) {
                callback(
                    favouriteCapabilitiesValid(data, false),
                    data,
                    "unsupported"
                );
            })
            .fail(function (xhr) {
                callback(
                    false,
                    null,
                    xhr && xhr.status === 0 ? "disconnected" : "unsupported"
                );
            });
    }
}

// Game: ATS and ETS2 | File: LocalRadioNG.exe, remote-control.js
// Parameters: /favourite/, action, country, name, callback
// The player queues favourite edits so the playback host can save and verify them in order.
function changeFavouriteStation(action, country, name, callback, options) {
    options = options || {};
    if (action !== "remove" && window.LRSettingsPlayer && LRSettingsPlayer.ambiguous(country, name)) {
        showFavouriteNotice(favouriteText("unavailable"));
        if (callback) callback({ ok: false, error: "unavailable" });
        return;
    }
    if (
        !["add","remove","toggle","prefer"].includes(action) ||
        typeof country !== "string" ||
        !country ||
        typeof name !== "string" ||
        !name
    ) {
        if (callback) {
            callback({ ok: false, error: "saveFailed" });
        }
        return;
    }
    var favouriteGame = g_game;
    var requestWasRemote = controlRemote;
    var requestChannel = conn;
    enqueueFavouriteMutation(function (release) {
        var finished = false;
        function sameTarget() {
            return (
                favouriteGame === g_game && requestWasRemote === controlRemote &&
                (!requestWasRemote ||
                    (conn === requestChannel && conn && conn.open))
            );
        }
        function finish(result) {
            if (finished) {
                return;
            }
            finished = true;
            try {
                showFavouriteNotice(
                    result.ok
                        ? favouriteText(
                              result.action === "prefer" ? "preferred" : result.action === "add" ? "added" : "removed"
                          )
                        : favouriteText(result.error || "saveFailed")
                );
                if (callback) {
                    callback(result);
                }
            } finally {
                release();
            }
        }

        function uncertain(error) {
            if (!sameTarget()) {
                finish({ ok: false, error: "disconnected" });
                return;
            }
            refreshFavourites(function () {
                finish({ ok: false, error: error || "unconfirmed" });
            });
        }
        if (!sameTarget()) {
            finish({ ok: false, error: "disconnected" });
            return;
        }
        loadFavouriteCapabilities(function (supported, capabilities, error) {
            if (!sameTarget()) {
                finish({ ok: false, error: "disconnected" });
                return;
            }
            if (
                !supported ||
                (options.remote &&
                    !favouriteCapabilitiesValid(capabilities, true))
            ) {
                finish({
                    ok: false,
                    error: options.remote ? "remoteUnsupported" : error
                });
                return;
            }
            refreshFavourites(function (loaded) {
                if (!loaded || !sameTarget()) {
                    finish({ ok: false, error: "disconnected" });
                    return;
                }
                var resolvedAction =
                    action === "toggle"
                        ? getFavouriteNames(country).indexOf(name) < 0
                            ? "add"
                            : "remove"
                        : action;

                function verify(result) {
                    if (!sameTarget()) {
                        finish({ ok: false, error: "disconnected" });
                        return;
                    }
                    if (!result || result.ok !== true) {
                        uncertain((result && result.error) || "saveFailed");
                        return;
                    }
                    refreshFavourites(function (ok) {
                        var actual = getFavouriteNames(country);
                        var persisted = ok && (resolvedAction==="prefer"
                            ? actual[0]===name && radioState.favourites.preferredNames.get(country)===name
                            : (actual.indexOf(name)!==-1)===(resolvedAction==="add"));
                        if (persisted && Array.isArray(result.names)) {
                            var survivors = result.names.filter(function (n) {
                                return actual.indexOf(n) >= 0;
                            });
                            var pos = -1;
                            persisted = survivors.every(function (n) {
                                var next = actual.indexOf(n);
                                var valid = next > pos;
                                pos = next;
                                return valid;
                            });
                        }
                        finish({
                            ok: !!persisted,
                            game: favouriteGame,
                            action: resolvedAction,
                            error: persisted ? null : "unconfirmed",
                            names: actual
                        });
                    });
                }
                if (requestWasRemote) {
                    requestRemoteFavouriteMutation(
                        resolvedAction,
                        country,
                        name,
                        function (ok, result, error) {
                            if (ok) {
                                verify(result);
                            } else {
                                uncertain(error || "unconfirmed");
                            }
                        }
                    );
                } else {
                    $.ajax({
                        url: g_api + "/favourite/",
                        type: "POST",
                        timeout: 10000,
                        contentType: "application/json; charset=utf-8",
                        dataType: "json",
                        data: JSON.stringify({
                            game: favouriteGame,
                            action: resolvedAction,
                            country: country,
                            name: name
                        })
                    })
                        .done(verify)
                        .fail(function (xhr) {
                            uncertain(
                                xhr && xhr.status === 0
                                    ? "disconnected"
                                    : "saveFailed"
                            );
                        });
                }
            });
        });
    });
}

function setFavouriteStation(country, name) {
    changeFavouriteStation("add", country, name);
}

function removeFavouriteStation(country, name) {
    changeFavouriteStation("remove", country, name);
}

function setCurrentAsFavourite() {
    var station = currentStationRecord();
    if (g_current_country != null && station) {
        changeFavouriteStation("toggle", g_current_country, station.name);
    }
}

function preferCurrentRadioStation(callback) {
    const station=currentStationRecord();
    if(station && station.url && g_current_country && !controlRemote){
        changeFavouriteStation("prefer",g_current_country,station.name,callback);
    }else if(callback)callback({ok:false,error:"unavailable"});
}

// Game: ATS and ETS2 | File: LocalRadioNG.exe | Parameters: /favourite/, market names or lists
// The player refreshes its favourites from the server's single names or ordered lists.
function applyFavouriteSnapshot(data, callback) {
    traceFavouriteSnapshot("apply-input", data);
    if (!data || typeof data !== "object" || Array.isArray(data)) {
        if (typeof callback === "function") {
            callback(false);
        }
        return;
    }
    var country = g_current_country;
    var station = currentStationRecord();
    var wasFavourite = isFavouriteStation(country, station);
    var valid = Object.create(null);
    Object.keys(data).forEach(function (area) {
        if (!area.startsWith("_") && area.toLowerCase()!=="listname" && (typeof data[area] === "string" || Array.isArray(data[area]))) {
            valid[area] = data[area];
        }
    });
    g_favourites = valid;
    const preferences=radioState.favourites;
    const order=Array.isArray(data._genreOrder)?data._genreOrder.filter(value=>typeof value==="string"):[];
    preferences.genrePriorities=new Map(order.map((value,index)=>[value,index]));
    preferences.preferredNames=new Map(Object.entries(data._preferred||{}).filter(([area,name])=>
        typeof name==="string" && getFavouriteNames(area).includes(name)));
    if(!hasFavouritePriorities())preferences.lastPreferredReception=null;
    traceFavouriteSnapshot("applied", g_favourites);
    var nowFavourite = isFavouriteStation(country, station);
    if (
        window.__localRadioFavouritesSnapshot &&
        !radioState.favourites.mutationPending &&
        g_radio_world_ready &&
        station &&
        wasFavourite !== nowFavourite
    ) {
        showFavouriteNotice(favouriteText(nowFavourite ? "added" : "removed"));
    }
    window.__localRadioFavouritesSnapshot = true;
    radioState.catalogue.stationListSignature = "";
    if (typeof callback === "function") {
        callback(true);
    }
    if (window.LocalRadioOverlayDesign) {
        window.LocalRadioOverlayDesign.tick();
    }
    setTimeout(function () {
        if (window.LRSettingsPlayer && (station && wasFavourite !== nowFavourite))
            LRSettingsPlayer.refresh();
        else refreshStations();
    }, 0);
}

function refreshFavourites(callback) {
    var sequence = ++radioState.favourites.favouriteReadSequence;
    var remote = typeof controlRemote !== "undefined" && !!controlRemote;
    var channel = remote ? conn : null;
    function apply(data) {
        var remoteNow = typeof controlRemote !== "undefined" && !!controlRemote;
        var stale =
            sequence < radioState.favourites.favouriteAppliedSequence ||
            remote !== remoteNow ||
            (remote && conn !== channel);
        traceFavouriteSnapshot(
            stale
                ? "stale-response"
                : remote
                  ? "remote-response"
                  : "GET /favourite/",
            data,
            sequence
        );
        if (stale) {
            if (callback) {
                callback(false);
            }
            return;
        }
        radioState.favourites.favouriteAppliedSequence = sequence;
        applyFavouriteSnapshot(data, callback);
    }
    try {
        if (remote) {
            requestRemoteFavourite("snapshot", function (ok, data) {
                if (ok) {
                    apply(data);
                } else if (typeof callback === "function") {
                    callback(false);
                }
            });
            return;
        }
        $.ajax({
            url: g_api + "/favourite/?game=" + g_game,
            dataType: "json",
            cache: false,
            timeout: 10000
        })
            .done(function (data) {
                apply(data);
            })
            .fail(function (xhr, status) {
                console.warn(
                    "Local Radio: favourites request failed",
                    status || (xhr && xhr.status)
                );
                if (typeof callback === "function") {
                    callback(false);
                }
            });
    } catch (error) {
        console.warn("Local Radio: could not start favourites request", error);
        if (typeof callback === "function") {
            callback(false);
        }
    }
}

function favouriteCycleEntry(entry) {
    var areas = Object.keys(g_favourites || {}).sort();
    var order = 0;
    for (var a = 0; a < areas.length; a++) {
        var names = getFavouriteNames(areas[a]);
        if (areas[a] === entry.country) {
            order += names.indexOf(entry.station.name);
            break;
        }
        order += names.length;
    }
    return {
        station: entry.station,
        country: entry.country,
        sourceIndex: entry.sourceIndex,
        url: entry.url,
        volume: entry.volume,
        sort: getStationDisplaySortInfo(entry.station),
        order: order
    };
}

function getManualFavouriteEntries() {
    const favourites=getReceivableFavouriteEntries();
    const entries=favourites.map(favouriteCycleEntry);
    return hasFavouritePriorities()?entries:entries.sort(compareStationDisplayEntries);
}

// Game: ATS and ETS2 | File: remote-control.js | Parameters: type = goToFavourite
// The player cycles through receivable favourites, starting with the local market's preference.
function goToFavouriteStation() {
    if (controlRemote) {
        traceFavouriteCycle([], null, "forwarded-to-playback-host");
        requestRemoteGoToFavourite();
        return;
    }
    if (!g_radio_world_ready) {
        traceFavouriteCycle([], null, "world-not-ready");
        showFavouriteNotice(favouriteText("unavailable"));
        return false;
    }
    var choices = getManualFavouriteEntries();
    if (!choices.length) {
        traceFavouriteCycle(choices, null, "no-eligible-favourite");
        showFavouriteNotice(favouriteText("unavailable"));
        return false;
    }

    if (
        !radioState.favourites.manualAreaStarted &&
        !hasFavouritePriorities() &&
        radioState.favourites.geographicArea
    ) {
        radioState.favourites.manualAreaStarted = true;
        var preferredName = getFavouriteNames(
            radioState.favourites.geographicArea
        )[0];
        for (var p = 0; p < choices.length; p++) {
            var preferred = choices[p];
            if (
                preferred.country !== radioState.favourites.geographicArea ||
                preferred.station.name !== preferredName
            ) {
                continue;
            }
            traceFavouriteCycle(choices, preferred, "preferred-area-entry");
            if (
                !isCurrentStationEntry(
                    preferred.station,
                    preferred.country,
                    preferred.sourceIndex
                )
            ) {
                setRadioStation(
                    preferred.url,
                    preferred.country,
                    preferred.volume,
                    preferred.station,
                    { manualSelection: true }
                );
            }
            return true;
        }
    }
    var currentPosition = -1;
    for (var i = 0; i < choices.length; i++) {
        if (
            isCurrentStationEntry(
                choices[i].station,
                choices[i].country,
                choices[i].sourceIndex
            )
        ) {
            currentPosition = i;
            break;
        }
    }
    var next = choices[(currentPosition + 1) % choices.length];

    if (currentPosition < 0) {
        var selected = currentStationRecord();
        if (selected) {
            var cursor = favouriteCycleEntry({
                station: selected,
                country: g_current_country,
                sourceIndex: stationSourceIndex(selected, g_current_country)
            });
            if (!isFavouriteStation(g_current_country, selected)) {
                cursor.order = Infinity;
            }
            for (var n = 0; n < choices.length; n++) {
                if (compareStationDisplayEntries(choices[n], cursor) > 0) {
                    next = choices[n];
                    break;
                }
            }
        }
    }
    traceFavouriteCycle(choices, next, "next-in-ring");
    if (isCurrentStationEntry(next.station, next.country, next.sourceIndex)) {
        return;
    }
    setRadioStation(next.url, next.country, next.volume, next.station, { manualSelection: true });
}

function updateFavouriteGeographicArea(area) {
    var next =
        typeof area === "string" && area !== "nothing" && area !== "global"
            ? area
            : null;
    if (next === radioState.favourites.geographicArea) {
        return;
    }
    radioState.favourites.geographicArea = next;
    radioState.favourites.manualAreaStarted = false;
}

function getBestReceptionEntry() {
    var best = null;
    for (var area in radioState.reception.stationReceptions) {
        if (
            !Object.prototype.hasOwnProperty.call(
                radioState.reception.stationReceptions,
                area
            )
        ) {
            continue;
        }
        var list = stations[area];
        if (!Array.isArray(list)) {
            continue;
        }
        for (var i = 0; i < list.length; i++) {
            var station = list[i];
            var signal = getIndexedStationReception(area, i, station);
            if (
                !station ||
                !station.url ||
                !signal ||
                !signal.available ||
                !isReceptionAllowed(signal) ||
                typeof signal.whitenoise !== "number" ||
                !isFinite(signal.whitenoise) ||
                !isStationAllowed(station, area)
            ) {
                continue;
            }
            var quality = Number(signal.whitenoise);
            if (
                !best ||
                quality < best.volume ||
                (quality === best.volume &&
                    isCurrentStationEntry(station, area, i))
            ) {
                best = {
                    station: station,
                    country: area,
                    sourceIndex: i,
                    url: station.url,
                    volume: quality
                };
            }
        }
    }
    return best;
}

// Game: ATS and ETS2 | File: remote-control.js | Parameters: type = bestReception
// The player tunes the strongest allowed signal and keeps the current station on a tie.
function goToBestReceptionStation() {
    if (controlRemote) {
        requestRemoteBestReception();
        return;
    }
    if (!g_radio_world_ready) {
        return false;
    }
    var best = getBestReceptionEntry();
    if (!best) {
        return false;
    }
    if (!isCurrentStationEntry(best.station, best.country, best.sourceIndex)) {
        setRadioStation(best.url, best.country, best.volume, best.station, { manualSelection: true });
    }
    return true;
}

function atsShortcutBand(station) {
    const band = LRPolicy.atsBand(station, false);
    // HD uses the FM dial for this shortcut. Other band rules use the original classification.
    return band === "HD" ? "FM" : band;
}

// ATS band changes use maintained catalogue fields and live reception filters.
function switchAmFmStation() {
    if (g_game !== "ats" || !g_radio_world_ready || controlRemote) return false;
    const station = currentStationRecord();
    const currentBand = station?.url && atsShortcutBand(station);
    if (currentBand !== "AM" && currentBand !== "FM") return false;

    const targetBand = currentBand === "AM" ? "FM" : "AM";
    const favourites = getReceivableFavouriteEntries();
    const matchesBand = candidate => atsShortcutBand(candidate) === targetBand;
    const choice = favourites.find(entry => matchesBand(entry.station)) || firstStationInRange(targetBand, matchesBand);
    if (!choice) return false;

    // A preferred favourite already in range must not undo the manual switch on the next telemetry update.
    const preferred = favourites[0];
    if (preferred?.preference?.explicit || preferred?.preference?.genre < Infinity) {
        radioState.favourites.lastPreferredReception = favouriteReceptionIdentity(preferred);
    }
    setRadioStation(choice.url, choice.country, choice.volume, choice.station, { manualSelection: true });
    return true;
}

// ATS and ETS2 | Language and overlay

// Game: ATS and ETS2 | File: radio-formats.js, stations-america.js, stations-europe.js | Parameters: station.format
// The player resolves station format IDs so filters and labels use the same classification.
function getStationFormat(station) {
    var value = station && station.format;
    if (
        !Array.isArray(value) ||
        !value.length ||
        typeof value[0] !== "string"
    ) {
        return null;
    }
    try {
        if (
            typeof RadioFormats !== "undefined" &&
            RadioFormats &&
            typeof RadioFormats.normalizeFormat === "function"
        ) {
            var normalized = RadioFormats.normalizeFormat(value);
            if (Array.isArray(normalized) && normalized.length) {
                return normalized;
            }
        }
    } catch (e) {}
    return value.slice(0, 2);
}

function getStationFormatLabel(station, normalized) {
    if (normalized === undefined) {
        normalized = getStationFormat(station);
    }
    if (!normalized) {
        return "";
    }
    var raw =
        station && Array.isArray(station.format) && station.format.length
            ? station.format
            : normalized;
    var leaf = String(raw[raw.length - 1] || "");
    var category = String(raw[0] || "")
        .toLowerCase()
        .replace(/[^a-z0-9]/g, "");
    var genre = leaf.toLowerCase().replace(/[^a-z0-9]/g, "");
    var publicNews = category === "publicradio" && genre === "newstalk";
    try {
        if (
            typeof RadioFormats !== "undefined" &&
            RadioFormats &&
            typeof RadioFormats.formatLabel === "function"
        ) {
            var lookup =
                raw.length > 1 && !publicNews
                    ? [raw[0], raw[raw.length - 1]]
                    : [raw[0]];
            var label = RadioFormats.formatLabel(lookup, {
                locale: g_language
            });
            if (typeof label === "string" && label) {
                return label
                    .split(/\s+(?:›|→|>|\/)\s+/)
                    .pop()
                    .trim();
            }
        }
    } catch (e) {}
    return publicNews ? "Public Radio" : leaf;
}

function getStationOverlayFrequency(station) {
    if (
        !station ||
        station.frequency === undefined ||
        station.frequency === null
    ) {
        return null;
    }
    var raw = String(station.frequency).trim();
    if (!/^\d+(?:[.,]\d+)?$/.test(raw)) {
        return null;
    }
    var frequency = Number(raw.replace(",", "."));
    return isFinite(frequency) && frequency > 0 ? frequency : null;
}

function stationNameContainsOverlayFrequency(station, frequency) {
    var name =
        station && station.name !== undefined && station.name !== null
            ? String(station.name)
            : "";
    var tokens = /\d+(?:[.,]\d+)*/g;
    var match;
    while ((match = tokens.exec(name)) !== null) {
        var token = match[0];
        if (!/^\d+(?:[.,]\d+)?$/.test(token)) {
            continue;
        }
        var start = match.index;
        var end = start + token.length;
        var before = start > 0 ? name.charAt(start - 1) : "";
        var after = end < name.length ? name.charAt(end) : "";
        if (
            /[A-Za-z]/.test(before) &&
            !/(?:FM|AM)$/i.test(name.slice(0, start))
        ) {
            continue;
        }
        if (
            /[A-Za-z]/.test(after) &&
            !/^(?:FM|AM)(?![A-Za-z])/i.test(name.slice(end))
        ) {
            continue;
        }
        if (Number(token.replace(",", ".")) === frequency) {
            return true;
        }
    }
    return false;
}

function getOverlayAreaLabel(value) {
    var label = String(value || "");
    return g_game === "ets2"
        ? label.replace(/(?:\s*\[[^\[\]]*\]\s*)+$/, "").trim()
        : label;
}

function loadRadioFormatsCatalog() {
    if (radioState.overlay.formatScriptRequested) {
        return;
    }
    radioState.overlay.formatScriptRequested = true;

    function ready() {
        try {
            if (
                typeof RadioFormats !== "undefined" &&
                RadioFormats &&
                typeof RadioFormats.load === "function"
            ) {
                var promise = RadioFormats.load();
                if (promise && promise.then) {
                    promise
                        .then(function () {
                            publishRadioOverlayMetadata(true);
                        })
                        .catch(function () {});
                }
            }
        } catch (e) {}
    }
    if (typeof RadioFormats !== "undefined") {
        ready();
        return;
    }
    if (typeof $ !== "undefined" && $.getScript) {
        $.getScript("lib/js/radio-formats.js")
            .done(ready)
            .fail(function () {
                radioState.overlay.formatScriptRequested = false;
            });
    }
}

function getStationTuneInfo(station) {
    if (!station) {
        return null;
    }
    var sort = getStationDisplaySortInfo(station);
    if (!sort || !isFinite(sort.frequency)) {
        return null;
    }
    var subchannel =
        g_game === "ats" && !isWxStation(station)
            ? getHdSubchannelNumber(station)
            : 0;
    var frequency = Number(sort.frequency);
    var key =
        String(sort.band) + "|" + String(frequency) + "|" + String(subchannel);
    return {
        band: sort.band,
        frequency: frequency,
        subchannel: subchannel,
        key: key
    };
}

// Game: ATS and ETS2 | File: LocalRadioNG.exe, cities-ats.js, cities-ets2.js | Parameters: station, area
// The overlay shows the city and state in ATS and a localized place name in ETS2.
function getOverlayLowerLineLocation(station, area) {
    if (!station) {
        return "";
    }
    return g_game === "ats"
        ? getAtsOverlayLocation(station, area || {})
        : getEts2OverlayLocation(station, area, g_current_country);
}

// Game: ATS and ETS2 | Interface LocalRadioMain.getOverlayMetadata(), localradio:metadata
var radioSongTitle = "";
var radioNowPlaying = window.LocalRadioNowPlaying && window.LocalRadioNowPlaying.create(function (title) {
    radioSongTitle = title;
    var element = document.getElementById("current-song-title");
    if (element) {
        element.textContent = title;
        element.title = title;
        element.hidden = !title;
    }
    if (radioState.audio.radioAudioSession)
        reportRadioStreamTiming(radioState.audio.radioAudioSession, "title-changed", title ? 1 : 0);
    publishRadioOverlayMetadata(false);
});

// The embedded player asks for the title on each playback heartbeat.
function getCurrentSongTitle() {
    return getOverlayPlayback() ? radioSongTitle : "";
}

// Only report the active audio element. The station picker may already have advanced while it loads.
function getOverlayPlayback() {
    var session = radioState.audio.radioAudioSession;
    return session && session.active && session.phase === "playing" && session.player &&
        !session.player.paused && session.player === document.getElementById("player") ? session : null;
}

// Keep the selected session's station while tuning, buffering or reporting a stream failure.
function getOverlayStationSession() {
    var session = radioState.audio.radioAudioSession;
    return session && session.url === g_current_url && session.country === g_current_country &&
        (session.active || session.phase === "failed") ? session : null;
}

// Match the tune command to the selected catalogue entry through loading and stream retries.
function getOverlayStationSelection(station, country) {
    const selection = radioState.overlay.manualStationSelection;
    return selection && selection.game === g_game && selection.station === station &&
        selection.country === country ? selection.revision : 0;
}

// Let the bridge report world changes with the station selected at the new location.
function getOverlayWorldRevision() {
    return radioState.telemetry.overlayWorldRevision;
}

// The player builds a station snapshot so the overlay can show its logo, location and signal.
function getRadioOverlayMetadata() {
    const gap = receptionGapDisplay();
    if (gap) return {
        game:g_game, overlayMode:"station", stationKey:null, noSignal:true,
        station:gap.name, stationDisplayName:gap.name, titleText:gap.name, band:gap.band,
        logo:gap.logo, signal:0, signalAvailable:false, songTitle:"", playbackSession:""
    };
    var playing = getOverlayPlayback();
    var session = playing || getOverlayStationSession();
    var station = session ? session.station : currentStationRecord();
    var countryKey = session ? session.country : g_current_country;
    var area =
        (typeof country_properties !== "undefined" &&
            country_properties &&
            country_properties[countryKey]) ||
        {};
    var signal =
        station && getStoredStationReception(countryKey, station);
    var ats = g_game === "ats";
    var hd = getOverlayHdChannel(station);
    var band = null;
    if (ats && station) {
        if (isWxStation(station)) {
            band = "WX";
        } else if (hd) {
            band = "HD";
        } else if (String(station.band || "").toUpperCase() === "AM") {
            band = "AM";
        } else {
            var tune = getStationTuneInfo(station);
            if (tune) {
                band = tune.band === 2 ? "AM" : "FM";
            }
        }
    }
    var frequency = getStationOverlayFrequency(station);
    // NOAA frequencies keep three decimals and appear once in the station title or details.
    var frequencyText =
        frequency === null
            ? ""
            : band === "WX"
              ? frequency.toFixed(3)
              : String(frequency);
    var additionalFrequency =
        frequency !== null &&
        !stationNameContainsOverlayFrequency(station, frequency)
            ? frequencyText
            : "";
    var country = getOverlayAreaLabel(
        area.country || area.country_name || area.name_country || ""
    );
    var name = station && station.name != null ? String(station.name) : "";
    var city = station
        ? ats
            ? String(station.city || area.name || area.name_english || "")
            : getEts2OverlayLocation(station, area, countryKey)
        : "";
    var location = ats ? getOverlayLowerLineLocation(station, area) : city;
    var callsign =
        station && station.callsign != null
            ? String(station.callsign).trim()
            : "";
    var format = getStationFormat(station);
    var formatLabel = getStationFormatLabel(station, format);
    var logo = station && station.logo;
    var stationIndex = stationSourceIndex(station, countryKey);
    return {
        game: g_game,
        overlayMode: "station",
        frequencyOverlay: false,
        stationKey:
            stationIndex >= 0
                ? countryKey + ":" + stationIndex
                : null,
        station: name,
        branding: name,
        stationDisplayName: getLocalizedOverlayStationName(station, name),
        songTitle: playing ? radioSongTitle : "",
        // Overlay animation follows the active playback session, not the state message sequence.
        playbackSession: playing ? String(playing.id) : "",
        titleText: name,
        middleText: formatLabel,
        lowerText: [location, additionalFrequency, callsign]
            .filter(Boolean)
            .join(" · "),
        locationText: location,
        additionalFrequencyText: additionalFrequency,
        callsign: callsign,
        frequency: frequency,
        frequencyText: frequencyText,
        frequencyUnit:
            ats && frequency !== null ? (band === "AM" ? "kHz" : "MHz") : "",
        tunedFrequency: null,
        band: band,
        subchannel: hd,
        hdChannel: hd,
        isHd: hd > 0,
        hdBadgeText: hd ? "HD" + hd : "",
        signalTheme:
            band === "WX"
                ? "wx-dark-blue"
                : hd
                  ? "hd-orange"
                  : "analog-red-yellow-green",
        signalAvailable: !!(signal && signal.available),
        format: format,
        formatLabel: formatLabel,
        logo: stationListLogoUrl(station),
        logoPath: logo ? String(logo) : "",
        city: city,
        state: station ? getOverlayStateCode(station, area) : "",
        country: country,
        countryNative: country,
        countryEnglish: getOverlayLocalizedText(
            country,
            getOverlayAreaLabel(area.country_english || area.countryEnglish)
        ).english,
        stationEnglish: station
            ? getOverlayLocalizedText(
                  name,
                  station.name_english || station.nameEnglish
              ).english
            : "",
        signal: stationSignalLevel(signal),
        noSignal: !g_radio_world_ready || !(signal && signal.available)
    };
}

function publishRadioOverlayMetadata(force) {
    if (
        typeof window === "undefined" ||
        typeof window.dispatchEvent !== "function"
    ) {
        return;
    }
    var metadata = getRadioOverlayMetadata();
    metadata.worldRevision = getOverlayWorldRevision();
    var signature = JSON.stringify(metadata);
    if (!force && signature === radioState.overlay.lastOverlaySignature) {
        return;
    }
    radioState.overlay.lastOverlaySignature = signature;
    try {
        window.dispatchEvent(
            new CustomEvent("localradio:metadata", { detail: metadata })
        );
    } catch (e) {}
}

function normalizeRadioLanguage(language) {
    if (typeof language !== "string") {
        return "";
    }
    var tag = language.trim().replace(/_/g, "-");
    if (!/^[a-z]{2,3}(?:-[a-z0-9]{2,8})*$/i.test(tag)) {
        return "";
    }
    try {
        return Intl.getCanonicalLocales(tag)[0];
    } catch (e) {
        return tag;
    }
}

function fallbackRadioLanguage(tag) {
    try {
        var locale = new Intl.Locale(tag).maximize();
        if (locale.language === "en") {
            return "en-GB";
        }
        if (locale.language === "eo") {
            return "eo-XX";
        }
        var base = new Intl.Locale(
            locale.language + "-" + locale.script
        ).maximize();
        var hasScript =
            base.language === "zh" ||
            (base.language === "sr" && base.script === "Latn");
        return (
            base.language +
            (hasScript ? "-" + base.script : "") +
            "-" +
            base.region
        );
    } catch (e) {
        return "en-GB";
    }
}

function requestRadioLanguage(tag) {
    return Promise.resolve(
        $.ajax({
            url: "lang/" + tag + ".json",
            dataType: "json",
            cache: false,
            timeout: 5000
        })
    ).then(
        function (data) {
            return data &&
                data.web &&
                typeof data.web === "object" &&
                !Array.isArray(data.web)
                ? data
                : null;
        },
        function () {
            return null;
        }
    );
}

// Game: ATS and ETS2 | File: lang/<locale>.json | Parameters: web, key, label
// The interface renders labels as text and keeps the live city and distance fields in place.
function renderRadioLanguageLabel(key, label) {
    if (!/^[a-zA-Z][a-zA-Z0-9_-]*$/.test(key) || typeof label !== "string") {
        return;
    }
    var elements = $(".lang-" + key);
    if (key === "closest-city") {
        var placeholders =
            /(<span class=['"](?:nearestCity|distance)['"]><\/span>)/g;
        var markup = label
            .split(placeholders)
            .map(function (part, index) {
                if (index % 2 === 0) {
                    return escapeRadioHtml(part);
                }
                return part.indexOf("nearestCity") !== -1
                    ? '<span class="nearestCity"></span>'
                    : '<span class="distance"></span>';
            })
            .join("");
        elements.html(markup);
    } else {
        elements.text(
            key === "author" ? label.replace(/<!--[^<]*?-->/g, "") : label
        );
    }
}

// Game: ATS and ETS2 | File: lang/<locale>.json | Parameters: web, playback, rtl, ets2-overlay
// The player translates the interface and overlay and uses English for missing labels.
function refreshLanguage() {
    var language = g_language;
    var tag = normalizeRadioLanguage(language) || "en-GB";
    var request = ++radioState.language.languageRequest;
    var fallback = radioState.language.defaultTranslationRequest;
    if (!fallback) {
        fallback = radioState.language.defaultTranslationRequest =
            requestRadioLanguage("en-GB").then(function (data) {
                if (!data) {
                    radioState.language.defaultTranslationRequest = null;
                }
                return data;
            });
    }
    var selected =
        tag === "en-GB"
            ? fallback
            : requestRadioLanguage(tag).then(function (data) {
                  if (data) {
                      return data;
                  }
                  var alternate = fallbackRadioLanguage(tag);
                  return alternate === tag
                      ? null
                      : alternate === "en-GB"
                        ? fallback
                        : requestRadioLanguage(alternate);
              });

    // The newest language request determines which labels are shown.
    return Promise.all([fallback, selected]).then(function (files) {
        var english = files[0];
        var localized = files[1];
        if (
            request !== radioState.language.languageRequest ||
            language !== g_language ||
            (!english && !localized)
        ) {
            return;
        }
        var active = localized || english;
        g_translation = {
            ...active,
            web: { ...(english && english.web), ...active.web },
            playback: { ...(english && english.playback), ...active.playback }
        };
        radioState.language.translationLanguage = language;

        Object.keys(g_translation.web).forEach(function (key) {
            renderRadioLanguageLabel(key, g_translation.web[key]);
        });
        $("html").attr("dir", active.rtl ? "rtl" : "ltr");
        [
            ["style-rtl", "bootstrap-rtl.css"],
            ["style-fa-rtl", "font-awesome-rtl.css"]
        ].forEach(function (style) {
            var existing = $("#" + style[0]);
            if (!active.rtl) {
                existing.remove();
            } else if (!existing.length) {
                $("<link />", {
                    id: style[0],
                    rel: "stylesheet",
                    href: "lib/css/" + style[1]
                }).appendTo("head");
            }
        });
        renderRadioStatus();
        if (radioState.audio.gap) showReceptionGap();
        publishRadioOverlayMetadata(true);
    });
}

// Game: ATS and ETS2 | File: lang/<locale>.json | Parameters: playback, key, values
// The player inserts live signal, band and noise values into the translated reception message.
function setRadioStatus(key, values) {
    radioState.language.radioStatus = { key: key, values: values || {} };
    renderRadioStatus();
}

function renderRadioStatus() {
    if (
        !radioState.language.radioStatus ||
        !g_translation ||
        !g_translation.playback
    ) {
        return;
    }
    var template = g_translation.playback[radioState.language.radioStatus.key];
    if (typeof template !== "string") {
        return;
    }
    $(".whitenoise-volume").text(
        template.replace(/\{(\w+)\}/g, function (match, key) {
            var value = radioState.language.radioStatus.values[key];
            return value == null ? match : String(value);
        })
    );
}

// Game: ATS and ETS2 | File: LocalRadioNG.exe | Parameters: /station/<name>/<signal>/?<logo>
// The host sends the station name, signal and logo to update the desktop display.
function notifyStationSelection() {
    var chosenStation = currentStationRecord();
    if (!chosenStation) {
        return;
    }

    if (controlRemote) {
        return;
    }
    var key = radioStationIdentity(chosenStation, g_current_country);
    if (key === radioState.audio.lastStationNotificationKey) {
        return;
    }
    radioState.audio.lastStationNotificationKey = key;
    traceRadioAudio("station-notified");
    $.get(
        g_api +
            "/station/" +
            encodeURIComponent(chosenStation.name) +
            "/" +
            stationSignalLevel(
                getStoredStationReception(g_current_country, chosenStation)
            ) +
            "/?" +
            getFullLogoUrl(chosenStation.logo)
    );
}

function getOverlayLocalizedText(nativeValue, englishValue) {
    var primary = String(nativeValue || "");
    var english = String(englishValue || "");
    var nonLatin =
        /[\u0370-\u052F\u0590-\u08FF\u0900-\u0FFF\u3040-\u30FF\u3400-\u9FFF\uAC00-\uD7AF]/.test(
            primary
        );
    return {
        primary: primary,
        english: nonLatin && english !== primary ? english : ""
    };
}

// ATS and ETS2 | Reception

function calculateReception(whitenoise) {
    var noise = Math.pow(parseFloat(whitenoise), 2) - 0.15;
    if (noise < 0.05) {
        return "5";
    }
    if (noise < 0.2) {
        return "4";
    }
    if (noise < 0.35) {
        return "3";
    }
    if (noise < 0.5) {
        return "2";
    }
    return noise < 0.75 ? "1" : "0";
}

function parseStationRadius(value) {
    var factor = finiteRadioNumber(value);
    return factor > 0 ? factor : null;
}

function hdRangeFactor(station) {
    return g_game === "ats" && isHdSubchannel(station)
        ? radioState.hd.rangeFactor
        : 1;
}

function validDirectionArray(values) {
    if (!Array.isArray(values) || [8, 16, 32].indexOf(values.length) < 0) {
        return false;
    }
    for (var i = 0; i < values.length; i++) {
        if (
            typeof values[i] !== "number" ||
            !isFinite(values[i]) ||
            values[i] <= 0
        ) {
            return false;
        }
    }
    return true;
}

function validCoverageRings(raw) {
    if (!raw || Array.isArray(raw) || typeof raw !== "object") {
        return false;
    }
    var a = raw.local;
    var b = raw.distant;
    var c = raw.fringe;
    if (
        !validDirectionArray(a) ||
        !validDirectionArray(b) ||
        !validDirectionArray(c) ||
        a.length !== b.length ||
        b.length !== c.length
    ) {
        return false;
    }
    for (var i = 0; i < a.length; i++) {
        if (!(a[i] < b[i] && b[i] < c[i])) {
            return false;
        }
    }
    return true;
}

// Game: ATS and ETS2 | File: stations-america.js, stations-europe.js | Parameters: coverage, tower, radius
// The player caches validated coverage, tower and radius data for reception calculations.
function receptionProfile(station) {
    var cached =
        radioState.reception.receptionProfileCache &&
        radioState.reception.receptionProfileCache.get(station);
    var input = station.coverage;
    if (
        cached &&
        cached.rawCoverage === input &&
        cached.rawTower === station.tower &&
        cached.rawRadius === station.radius
    ) {
        return cached;
    }
    var result = {
        rings: null,
        coverage: null,
        rawCoverage: input,
        rawTower: station.tower,
        rawRadius: station.radius,
        tower: parseTowerCoordinates(station.tower),
        radius: parseStationRadius(station.radius)
    };
    if (validCoverageRings(input)) {
        result.rings = input;
    } else if (Array.isArray(input) && validDirectionArray(input)) {
        result.coverage = input;
    } else if (
        input &&
        !Array.isArray(input) &&
        typeof input === "object" &&
        !("local" in input || "distant" in input || "fringe" in input)
    ) {
        var keys = ["n", "ne", "e", "se", "s", "sw", "w", "nw"];
        var hasDirection = keys.some(function (key) {
            return Object.prototype.hasOwnProperty.call(input, key);
        });
        var values = keys.map(function (key) {
            var value = input[key];
            if (value === undefined) {
                return 1;
            }
            return typeof value === "number" || typeof value === "string"
                ? finiteRadioNumber(value)
                : null;
        });
        if (hasDirection && validDirectionArray(values)) {
            result.coverage = values;
        }
    }
    if (radioState.reception.receptionProfileCache) {
        radioState.reception.receptionProfileCache.set(station, result);
    }
    return result;
}

function getStationReceptionMethod(profile) {
    if (profile.rings || profile.coverage) {
        return "coverage";
    }
    if (g_game === "ats" && profile.tower && profile.radius !== null) {
        return "tower-radius";
    }
    return "city";
}

// Game: ATS and ETS2 | File: stations-america.js, stations-europe.js
// Parameters: coverage (clockwise from north), dx, dz
// The player interpolates a range multiplier from the coverage contour for the truck's bearing.
function directionalFactor(values, dx, dz) {
    if (!values || (dx === 0 && dz === 0)) {
        return 1;
    }
    var theta = Math.atan2(dx, -dz);
    if (theta < 0) {
        theta += Math.PI * 2;
    }
    var position = (theta * values.length) / (Math.PI * 2);
    var sector = Math.floor(position) % values.length;
    var fraction = position - Math.floor(position);
    var smooth = (1 - Math.cos(Math.PI * fraction)) / 2;
    return (
        values[sector] +
        (values[(sector + 1) % values.length] - values[sector]) * smooth
    );
}

function parseTowerCoordinates(tower) {
    if (typeof tower !== "string") {
        return null;
    }
    var parts = tower.split(";").map(finiteRadioNumber);
    if (parts.length !== 3 || parts.includes(null)) {
        return null;
    }
    return { x: parts[0], y: parts[1], z: parts[2] };
}

// Game: ATS and ETS2 | File: cities-ats.js, cities-ets2.js | Parameters: country, gameName
// The player indexes coordinates by market and city name to find reception anchors quickly.
function ensureCityAnchorIndex() {
    var rows = getRadioCityRows();
    if (
        radioState.reception.cityAnchorSource === rows &&
        radioState.reception.cityAnchorLength === rows.length
    ) {
        return;
    }
    radioState.reception.cityAnchorIndex = Object.create(null);
    for (var i = 0; i < rows.length; i++) {
        var row = rows[i];
        var market = String(row.country || "").toLowerCase();
        var gameCity = String(row.gameName || "").toLowerCase();
        if (market) {
            (
                radioState.reception.cityAnchorIndex[market] ||
                (radioState.reception.cityAnchorIndex[market] = [])
            ).push(i);
        }
        if (gameCity && gameCity !== market) {
            (
                radioState.reception.cityAnchorIndex[gameCity] ||
                (radioState.reception.cityAnchorIndex[gameCity] = [])
            ).push(i);
        }
    }
    radioState.reception.cityAnchorSource = rows;
    radioState.reception.cityAnchorLength = rows.length;
}

function getStationAnchors(station, sourceCountry, tower, diagnostic) {
    if (tower) {
        return [{ x: tower.x, z: tower.z, country: sourceCountry }];
    }
    ensureCityAnchorIndex();
    var rows = radioState.reception.cityAnchorSource;
    var keys =
        Array.isArray(station.cities) && station.cities.length
            ? station.cities
            : null;
    var anchors = [];
    var used = Object.create(null);
    if (keys) {
        for (var k = 0; k < keys.length; k++) {
            var key = typeof keys[k] === "string" ? keys[k].toLowerCase() : "";
            var indexes = radioState.reception.cityAnchorIndex[key];
            if (!indexes) {
                if (diagnostic) {
                    diagnostic.issues.push("unknown-city-anchor");
                }
                continue;
            }
            for (var j = 0; j < indexes.length; j++) {
                if (used[indexes[j]]) {
                    continue;
                }
                used[indexes[j]] = true;
                anchors.push(rows[indexes[j]]);
            }
        }
    }
    if (anchors.length) {
        return anchors;
    }
    if (keys && diagnostic) {
        diagnostic.issues.push("using-source-market-anchor");
    }
    var marketIndexes =
        radioState.reception.cityAnchorIndex[
            String(sourceCountry).toLowerCase()
        ] || [];
    return marketIndexes.map(function (index) {
        return rows[index];
    });
}

// Game: ATS and ETS2 | File: config.js, stations-america.js, stations-europe.js
// Parameters: radius, coverage, tower, boosters, cities, relative_whitenoise, relative_radius
// Keep one programme identity and use its strongest in-range transmitter or market signal.
function getStationReception(station, sourceCountry, x, z, diagnostic) {
    if (!station || !String(station.url||"").trim() && !isRadioSeparator(station)) {
        if (diagnostic) {
            diagnostic.issues.push("missing-stream");
        }
        return {
            available: false,
            whitenoise: Infinity,
            earlyAvailable: false,
            preloadAvailable: false,
            preloadEarlyAvailable: false
        };
    }
    if (sourceCountry === "global") {
        if (diagnostic) {
            diagnostic.method = "global";
        }
        return {
            available: true,
            whitenoise: 0,
            earlyAvailable: true,
            earlyNoise: 0,
            preloadAvailable: true,
            preloadEarlyAvailable: true,
            preloadNoise: 0
        };
    }
    if (isEts2LegacyStation(station)) {
        var area = radioState.reception.ets2LegacyAreas[sourceCountry];

        var limit = station.relative_radius;
        var available =
            !!area &&
            (limit === undefined ||
                area.distance / limit < g_skinConfig.radius);
        var preloadArea = radioState.reception.ets2LegacyPreloadAreas[sourceCountry];
        var preloadEarlyAvailable =
            !!preloadArea &&
            (limit === undefined ||
                preloadArea.distance / limit <
                    g_skinConfig.radius * radioState.preload.earlyRadiusFactor);
        if (diagnostic) {
            diagnostic.method = "ets2-legacy-area";
            diagnostic.anchorType = "area";
            diagnostic.anchor = area
                ? {
                      market: sourceCountry,
                      distance: area.distance,
                      whitenoise: area.whitenoise,
                      inRange: available
                  }
                : null;
        }
        return {
            available: available,
            whitenoise: area ? area.whitenoise : Infinity,
            earlyAvailable: false,
            preloadAvailable: available,
            preloadEarlyAvailable: available || preloadEarlyAvailable,
            preloadNoise: available ? area.whitenoise :
                preloadEarlyAvailable ? preloadArea.whitenoise : Infinity
        };
    }
    var profile = receptionProfile(station);
    var method = getStationReceptionMethod(profile);
    var tower = g_game === "ats" && method !== "city" ? profile.tower : null;
    var anchors = getStationAnchors(station, sourceCountry, tower, diagnostic);
    var boosterAnchors = g_game === "ats" && Array.isArray(station.boosters)
        ? LRReception.boosterAnchors(station, sourceCountry) : [];
    if (boosterAnchors.length) anchors = anchors.concat(boosterAnchors);
    var hdFactor = hdRangeFactor(station);
    var best = Infinity;
    var early = Infinity;
    var physicalAvailable = false;
    if (diagnostic) {
        diagnostic.method = method;
        diagnostic.anchorType = tower || boosterAnchors.length ? "tower" : "city";
        if (profile.rawCoverage != null && method !== "coverage") {
            diagnostic.issues.push("invalid-coverage");
        }
        if (profile.rawRadius != null && profile.radius === null) {
            diagnostic.issues.push("invalid-radius");
        }
        if (g_game === "ats") {
            if (profile.rawTower != null && !profile.tower) {
                diagnostic.issues.push("invalid-tower");
            }
            if (profile.tower && !tower) {
                diagnostic.issues.push("tower-without-valid-radius");
            }
            if (!tower && method === "coverage") {
                diagnostic.issues.push("coverage-uses-city-anchor");
            }
        }
        if (!anchors.length) {
            diagnostic.issues.push("no-market-anchor");
        }
        if (method !== "coverage") {
            diagnostic.fallback =
                method === "city"
                    ? "no-valid-coverage-or-tower-range"
                    : "no-valid-coverage";
        }
    }
    var am = g_game === "ats" && isAmStation(station);
    var hd = g_game === "ats" && isHdSubchannel(station);
    var atsFm = g_game === "ats" && !am && !hd;
    for (var i = 0; i < anchors.length; i++) {
        var a = anchors[i];
        var site = a.booster || station;
        var siteProfile = a.booster ? receptionProfile(site) : profile;
        var key = String(a.country || sourceCountry).toLowerCase();
        var c =
            country_properties[key] || country_properties[sourceCountry] || {};
        var s =
            a.gameName &&
            typeof city_properties !== "undefined" &&
            city_properties
                ? city_properties[a.gameName] || {}
                : {};
        var cityRadiusFactor = a.__lrNormalized
            ? a.__lrRadiusFactor
            : (c.relative_radius || 1) * (s.relative_radius || 1);
        var baseRadius = g_skinConfig.radius * (siteProfile.radius ?? 1) * cityRadiusFactor;
        if (!(baseRadius > 0) || !isFinite(baseRadius)) {
            if (diagnostic) {
                diagnostic.issues.push("invalid-base-radius");
            }
            continue;
        }
        var dx = Number(x) - Number(a.x);
        var dz = Number(z) - Number(a.z);
        var distance = Math.hypot(dx, dz);
        var outerRadius;
        var noise;
        if (siteProfile.rings) {
            var rings = siteProfile.rings;
            var localRadius =
                baseRadius * directionalFactor(rings.local, dx, dz);
            var distantRadius =
                baseRadius * directionalFactor(rings.distant, dx, dz);
            outerRadius = baseRadius * directionalFactor(rings.fringe, dx, dz);
            noise = am
                ? LRReception.amContourNoise(distance, outerRadius, localRadius, distantRadius)
                : LRReception.contourNoise(distance, localRadius, distantRadius, outerRadius, atsFm);
        } else {
            outerRadius =
                baseRadius * directionalFactor(siteProfile.coverage, dx, dz);
            noise = am ? LRReception.amContourNoise(distance, outerRadius) : distance / outerRadius;
        }

        noise *= stationNoiseFactor(site.relative_whitenoise == null ? station : site, a, s);
        var receptionRadius = outerRadius * hdFactor;
        if (hd)
            noise = LRReception.digitalNoise(distance, receptionRadius);
        if (
            !isFinite(noise) ||
            !isFinite(receptionRadius) ||
            !(receptionRadius > 0)
        ) {
            if (diagnostic) {
                diagnostic.issues.push("invalid-anchor-calculation");
            }
            continue;
        }
        var inRange = distance < receptionRadius;
        if (inRange) {
            physicalAvailable = true;
        }
        if (distance < receptionRadius * radioState.preload.earlyRadiusFactor) {
            early = Math.min(early, noise);
        }
        if (inRange || g_show_all) {
            best = Math.min(best, noise);
        }
        if (
            diagnostic &&
            (!diagnostic.anchor ||
                (inRange && !diagnostic.anchor.inRange) ||
                (inRange === diagnostic.anchor.inRange &&
                    noise < diagnostic.anchor.whitenoise))
        ) {
            diagnostic.anchor = {
                city: a.gameName || null,
                market: key,
                x: Number(a.x),
                z: Number(a.z),
                distance: distance,
                radius: receptionRadius,
                inRange: inRange,
                whitenoise: noise
            };
        }
    }
    return {
        available: physicalAvailable,
        whitenoise: best,
        earlyAvailable: early !== Infinity,
        earlyNoise: early,
        preloadAvailable: physicalAvailable,
        exactTransmitter: !!tower || boosterAnchors.length > 0,
        preloadEarlyAvailable: early !== Infinity,
        preloadNoise: early
    };
}

// Game: ATS and ETS2 | Parameters: x, z
// The player recalculates station signals at the truck's position and applies interference.
function buildStationReceptions(x, z) {
    radioState.reception.stationReceptions = {};
    radioState.reception.stationReceptionSources = {};
    for (var country in stations) {
        if (
            !Object.prototype.hasOwnProperty.call(stations, country) ||
            !Array.isArray(stations[country])
        ) {
            continue;
        }
        var source = stations[country].slice();
        radioState.reception.stationReceptionSources[country] = source;
        var receptions = [];
        for (var i = 0; i < source.length; i++) {
            receptions[i] = getStationReception(source[i], country, x, z);
        }
        radioState.reception.stationReceptions[country] = receptions;
    }
    applyFmCochannelInterference(Date.now());
    noteFavouriteReceptionBuild(x, z);
}

function fmTransmitterIdentity(station, country, index, tower) {
    // The FM programme, numbered boosters and HD programmes share one RF carrier.
    var call = String(station.callsign || "")
        .trim()
        .toUpperCase()
        .replace(/(?:-?HD\d+)\b/g, "")
        .replace(/-(?:FM\d*|HD)$/, "")
        .trim();
    if (!call && g_game !== "ats") {
        var match = String(station.name || "")
            .toUpperCase()
            .match(/\b([KW][A-Z]{2,3})(?:-FM)?(?:-HD\d+)?\b/);
        if (match) {
            call = match[1];
        }
    }
    if (call) {
        return "call:" + call;
    }
    if (tower) {
        return "tower:" + tower.x + "|" + tower.z;
    }
    if (g_game === "ats") {
        return null;
    }
    var name = String(station.name || "")
        .toUpperCase()
        .replace(/-HD\d+\b/g, "")
        .trim();
    return name
        ? "name:" + country + "|" + name
        : "entry:" + country + "|" + index;
}

// Game: ATS and ETS2 | File: stations-america.js, stations-europe.js | Parameters: frequency, callsign, tower
// The player adjusts overlapping signals on the same FM frequency to model interference.
function applyFmCochannelInterference(now) {
    if (!g_radio_world_ready) {
        radioState.fm.cochannel = {};
        return;
    }
    var groups = {};
    var next = {};
    for (var country in radioState.reception.stationReceptions) {
        if (
            !Object.prototype.hasOwnProperty.call(
                radioState.reception.stationReceptions,
                country
            ) ||
            country === "global"
        ) {
            continue;
        }
        var list = stations[country] || [];
        var signals = radioState.reception.stationReceptions[country];
        for (var i = 0; i < signals.length; i++) {
            var signal = signals[i];
            var station = list[i];
            if (
                !station ||
                !signal ||
                !signal.available ||
                !isFinite(signal.whitenoise)
            ) {
                continue;
            }

            var explicitFrequency = null;
            var tower = null;
            if (g_game === "ats") {
                explicitFrequency = getStationOverlayFrequency(station);
                if (explicitFrequency === null) {
                    continue;
                }
                var profile = receptionProfile(station);
                if (signal.exactTransmitter) {
                    tower = profile.tower;
                }
                if (!tower && !(profile.rings || profile.coverage)) {
                    continue;
                }
            }
            if (isEts2LegacyStation(station)) {
                continue;
            }
            var tune = getStationDisplaySortInfo(station);
            if (
                tune.band !== 0 ||
                !isFinite(tune.frequency) ||
                (g_game === "ats" && explicitFrequency !== tune.frequency)
            ) {
                continue;
            }
            var id = fmTransmitterIdentity(station, country, i, tower);
            if (!id) {
                continue;
            }
            var key = String(Math.round(tune.frequency * 1000));
            var group = groups[key] || (groups[key] = {});
            var source =
                group[id] || (group[id] = { strength: 0, entries: [] });
            var raw = Math.max(0, Number(signal.whitenoise));
            signal.rawWhitenoise = raw;
            source.strength = Math.max(
                source.strength,
                Math.max(0.001, 1 - Math.min(1, raw))
            );
            source.entries.push(signal);
        }
    }
    for (var frequency in groups) {
        var sources = groups[frequency];
        var ids = Object.keys(sources);
        var strongest = ids[0];
        var runnerUp = 0;
        ids.slice(1).forEach(function (id) {
            var strength = sources[id].strength;
            var lead = sources[strongest].strength;
            if (strength > lead) {
                strongest = id;
                runnerUp = lead;
            } else {
                runnerUp = Math.max(runnerUp, strength);
            }
        });
        var old = radioState.fm.cochannel[frequency];

        var state = old || {
            winner: strongest,
            pending: null,
            since: now,
            at: now,
            levels: {}
        };
        if (!sources[state.winner]) {
            state.winner = strongest;
            state.pending = null;
        }
        if (
            strongest !== state.winner &&
            sources[strongest].strength > sources[state.winner].strength + 0.1
        ) {
            if (state.pending !== strongest) {
                state.pending = strongest;
                state.since = now;
            }
            if (now - state.since >= 3000) {
                state.winner = strongest;
                state.pending = null;
            }
        } else {
            state.pending = null;
        }
        var alpha =
            1 - Math.exp(-Math.max(0, Math.min(5000, now - state.at)) / 900);
        var levels = {};
        ids.forEach(function (id) {
            var source = sources[id];
            var rival =
                id === strongest ? runnerUp : sources[strongest].strength;

            var ratio = rival / source.strength;

            var pressure = rival
                ? Math.max(0, Math.min(1, (ratio - 0.35) / 0.65))
                : 0;
            if (id !== state.winner && rival) {
                pressure = Math.min(1, pressure + 0.08);
            }
            var previous = state.levels[id];
            var level = !rival
                ? 0
                : previous === undefined
                  ? pressure
                  : previous + alpha * (pressure - previous);
            levels[id] = level;
            source.entries.forEach(function (signal) {
                signal.cochannelInterference = level;
                signal.whitenoise = Math.max(
                    signal.rawWhitenoise,
                    signal.rawWhitenoise +
                        (0.98 - Math.min(0.98, signal.rawWhitenoise)) * level
                );
            });
        });
        state.levels = levels;
        state.at = now;
        next[frequency] = state;
    }
    radioState.fm.cochannel = next;
}

// Game: ATS and ETS2 | Parameters: country, index, station
// The player reuses cached reception when the market and index still point to the same station.
function getIndexedStationReception(country, index, station) {
    if (
        !station ||
        !radioState.favourites.receptionBuild ||
        radioState.favourites.receptionBuild.catalogue !== stations
    ) {
        return null;
    }
    var source = radioState.reception.stationReceptionSources[country];
    var entries = stations[country];
    return source &&
        source[index] === station &&
        entries &&
        entries[index] === station
        ? radioState.reception.stationReceptions[country][index]
        : null;
}

function getStoredStationReception(country, station) {
    return getIndexedStationReception(
        country,
        stationSourceIndex(station, country),
        station
    );
}

function stationSignalLevel(signal) {
    return g_radio_world_ready && signal && signal.available
        ? Number(calculateReception(signal.whitenoise))
        : 0;
}

function isReceptionAllowed(signal) {
    return window.LRSettingsPlayer?.receptionAllowed?.(signal) !== false;
}

function stationNoiseFactor(station, anchor, legacyCity) {
    var raw = station && station.relative_whitenoise;
    var present =
        raw !== undefined && raw !== null && String(raw).trim() !== "";
    if (!present && g_game === "ets2") {
        raw = anchor.__lrNormalized
            ? anchor.__lrNoiseFactor
            : legacyCity.relative_whitenoise;
    }
    var value = Number(raw);
    return isFinite(value) && value > 0 ? value : 1;
}

// ATS and ETS2 | Playback and audio effects

// A gap is a receiver state, never a fake station. The separate looping player
// uses the bundled noise tracks and survives only until programme audio starts.
function receptionGapDisplay() {
    const gap = radioState.audio.gap;
    if (!gap || !g_radio_world_ready || controlRemote) return null;
    const message = window.__LR_ENGINE?.noReception ||
        (/^de\b/i.test(g_language) ? "Kein Sender empfangbar" :
            g_translation?.playback?.["no-reception"] || "No station in range");
    return {name:message, band:g_game==="ats"?gap.band:"", logo:"/lib/img/no-reception.svg",
        paused:g_reception_user_paused, stationSelection:gap.stationSelection};
}

function showReceptionGap() {
    const info = receptionGapDisplay();
    if (!info) return;
    $(".current-station").text(info.name);
    $(".current-station-country").text(info.band);
    $(".current-station-image").attr("src",info.logo);
    $(".current-station-flag").removeAttr("src");
    $(".music-controller-favourite > button").css("color","#ffffff");
    setRadioStatus("no-reception");
    togglePlayVisual(!info.paused);
    publishRadioOverlayMetadata(false);
}

function stopGapAudio(fadeMs) {
    const audio = radioState.audio;
    const player = audio.gapPlayer;
    if (!player) return;
    audio.gapPlayer = null;
    $(player).stop(true,false);
    function release() {
        if (audio.gapFade === player) audio.gapFade = null;
        player._localRadioDisposed = true;
        disposeAudioPlayer(player);
    }
    if (!fadeMs || player.paused) { release(); return; }
    audio.gapFade = player;
    $(player).animate({volume:0},fadeMs,"linear",release);
}

function resetReceptionGap() {
    const audio = radioState.audio;
    audio.gap = null;
    stopGapAudio(0);
    if (audio.gapFade) {
        $(audio.gapFade).stop(true,false);
        audio.gapFade._localRadioDisposed = true;
        disposeAudioPlayer(audio.gapFade);
        audio.gapFade = null;
    }
}

function updateGapAudio() {
    const audio = radioState.audio;
    if (!audio.gap || !g_radio_world_ready || g_reception_user_paused ||
            controlRemote || !isReceptionNoiseEnabled()) {
        stopGapAudio(0);
        return;
    }
    const am = audio.gap.band === "AM";
    let player = audio.gapPlayer;
    if (!player) {
        player = audio.gapPlayer = document.createElement("audio");
        player.src = am ? "lib/audio/am_whitestatic.mp3" : "lib/audio/whitestatic.mp3";
        player.loop = true;
        player.volume = 0;
        player.muted = false;
        player._gapLevel = LRReception.analogueMix(1,am ? "AM" : "FM").noise;
        player.onerror = () => {
            if (audio.gapPlayer !== player || player._gapError) return;
            player._gapError=true;
            reportReceiverEvent("static-error",am ? 2 : 1);
        };
    }
    // A blocked autoplay attempt may be retried by a user gesture, never by a tight loop.
    if (player.paused) {
        try { player.play()?.catch(player.onerror); } catch (_) { player.onerror(); }
    }
    const level = Number(g_volume) * player._gapLevel;
    $(player).stop(true,false).animate({volume:level},180,"linear");
}

// Use only the current telemetry sample, even in Show All mode. An out-of-range
// preload, a section heading or a disabled band must not end a reception gap.
function firstStationInRange(band, matchesBand) {
    let best = null, order = 0;
    for (const country of Object.keys(radioState.reception.stationReceptions)) {
        const list = stations[country];
        if (!Array.isArray(list) || country === "global") continue;
        for (let i=0; i<list.length; i++) {
            const station = list[i], signal = getIndexedStationReception(country,i,station);
            if (!signal?.available || !String(station?.url||"").trim() ||
                (matchesBand && !matchesBand(station)) ||
                !isReceptionAllowed(signal) || !isStationAllowed(station,country)) continue;
            const candidate = {station,country,sourceIndex:i,url:station.url,volume:signal.whitenoise,
                order:order++,sort:getStationDisplaySortInfo(station)};
            candidate.onBand = !!matchesBand || (band==="AM" ? candidate.sort.band===2 : candidate.sort.band===0);
            if (!best || (candidate.onBand !== best.onBand ? candidate.onBand :
                compareStationDisplayEntries(candidate,best)<0)) best = candidate;
        }
    }
    return best;
}

function applyStationModeNoSignal() {
    const audio = radioState.audio;
    if (!g_radio_world_ready || controlRemote || audio.gap) return;
    const previous = currentStationRecord();
    const band = g_game==="ats" && previous && isAmStation(previous) ? "AM" : "FM";
    // A heading is intentionally silent, but it is not an explicit user pause.
    if (isRadioSeparator(previous)) g_reception_user_paused = false;
    reportReceiverEvent("signal-lost",band==="AM"?2:1, audio.radioAudioSession);
    cancelRadioAudioSession("unavailable",false);
    finishRetiredRadioAudio();
    stopTransitionNoise();
    stopFmFades(false);
    stopAmFades(false);
    stopHdDropouts();
    const player = document.getElementById("player");
    const noise = document.getElementById("whitenoise");
    if (noise) { $(noise).stop(true,false); noise.volume=0; noise.pause(); }
    if (player) { player.volume=0; player.muted=true; player.pause(); }
    audio.stationSwitching = false;
    audio.radioAudioSession = null;
    audio.lastStationNotificationKey = "";
    audio.receptionResumeRequested = !g_reception_user_paused;
    audio.gap = {band};
    g_current_station=null;
    g_current_country=null;
    g_current_station_index=-1;
    g_current_url="";
    g_programme_loading=false;
    radioState.favourites.lastPreferredReception=null;
    updateGapAudio();
    showReceptionGap();
}

function recoverReception(manualSelection = false) {
    const gap = radioState.audio.gap;
    if (!gap || g_reception_user_paused || !g_radio_world_ready || controlRemote) return false;
    const choice = getReceivableFavouriteEntries()[0] || firstStationInRange(gap.band);
    if (!choice) return false;
    setRadioStation(choice.url,choice.country,choice.volume,choice.station,{manualSelection});
    return !radioState.audio.gap;
}

// Game: ATS and ETS2 | File: LocalRadioNG.exe, remote-control.js
// Parameters: url, country, volume, station, options.manualOffline, options.manualSelection
// The player tunes the selected station and can reuse an open stream with the same URL.
function setRadioStation(url, country, volume, station, options) {
    // Bind the label and station metadata to the same catalogue entry as the selected stream URL.
    var nextStation = station && station.url === url ? station : findStationRecord(country, url);
    currentStationRecord();
    var nextIndex = stationSourceIndex(nextStation, country);
    var manualOffline =
        !g_radio_world_ready &&
        !controlRemote &&
        options &&
        options.manualOffline === true &&
        g_show_all &&
        !radioState.telemetry.waitingForSources &&
        radioStationCatalogueLoaded() &&
        nextStation &&
        nextIndex >= 0 &&
        Array.isArray(stations[country]) &&
        stations[country][nextIndex] === nextStation &&
        (String(nextStation.url || "").trim() !== "" || isRadioSeparator(nextStation)) &&
        g_stations.some(function (entry) {
            return (
                entry.country === country &&
                entry.sourceIndex === nextIndex &&
                entry.station === nextStation
            );
        });
    if (!g_radio_world_ready && !manualOffline) {
        return;
    }
    if (!nextStation || !isStationAllowed(nextStation, country)) {
        return;
    }
    if (manualOffline) {
        radioState.telemetry.offlineManualActive = true;
        volume = 0;
    }
    var chosenSignal = getStoredStationReception(country, nextStation);
    if (!manualOffline) {
        if (!chosenSignal || !chosenSignal.available) {
            return;
        }
        // Manual tuning, favourites and automatic recovery share the same gate.
        if (nextStation.url && !isReceptionAllowed(chosenSignal)) {
            return;
        }
        volume = chosenSignal.whitenoise;
    }
    // Audio recovery can call this function too. Record an overlay event only for a deliberate retune.
    if (!isCurrentStationEntry(nextStation, country, nextIndex)) {
        radioState.overlay.manualStationSelection = options?.manualSelection === true ? {
            game: g_game,
            country,
            station: nextStation,
            revision: ++radioState.overlay.manualStationRevision
        } : null;
    }
    radioState.audio.resumeRadioAfterWorldReload = false;
    radioState.audio.receptionResumeRequested = false;
    const returning = !!radioState.audio.gap;
    radioState.audio.gap = null;

    if (isRadioSeparator(nextStation)) {
        // Catalogue headings have a display identity, but no programme or tuning audio.
        if (conn && conn.open && !(options && (options.fromToggle || options.fromRemote))) {
            conn.send(JSON.stringify({
                type: controlRemote ? "station" : "url",
                url: url,
                country: country,
                volume: volume,
                stationIndex: nextIndex,
                stationName: nextStation.name,
                manualSelection: options?.manualSelection === true
            }));
        }
        cancelRadioAudioSession("separator",false);
        finishRetiredRadioAudio();
        stopTransitionNoise();
        stopFmFades(false);
        stopAmFades(false);
        stopHdDropouts();
        const player=document.getElementById("player");
        const noise=document.getElementById("whitenoise");
        for(const audio of [player,noise])if(audio){audio.volume=0;audio.pause();}
        radioState.audio.stationSwitching=false;
        g_reception_user_paused=true;
        resetReceptionGap();
        g_current_url=url;
        g_current_country=country;
        g_current_station=nextStation;
        g_current_station_index=nextIndex;
        refreshStations();
        scrollToStation();
        togglePlayVisual(false);
        publishRadioOverlayMetadata(true);
        notifyStationSelection();
        return;
    }

    var activePlayer = document.getElementById("player");
    var tuningNoise = document.getElementById("whitenoise");

    if (
        !controlRemote &&
        isRadioStreamReusable(url, activePlayer) &&
        nextIndex >= 0
    ) {
        var sameSession = radioState.audio.radioAudioSession;
        var sameIdentity =
            sameSession.key === radioStationIdentity(nextStation, country);
        sameSession.station = nextStation;
        sameSession.country = country;
        sameSession.key = radioStationIdentity(nextStation, country);
        sameSession.reception = Number(volume) || 0;
        g_current_station = nextStation;
        g_current_station_index = nextIndex;
        g_current_country = country;
        if (
            !sameIdentity &&
            (radioState.audio.loadingReception || g_game === "ets2")
        ) {
            $(activePlayer).stop(true, false);
            if (g_game === "ets2") {
                stopFmFades(false);
            }
            stopTransitionNoise(
                g_game === "ets2" ? false : isAmStation(nextStation)
            );
            if (sameSession.phase === "playing") {
                radioState.audio.stationSwitching = false;
                if (g_game === "ets2") {
                    radioState.audio.whitenoise = isReceptionNoiseEnabled();
                }
            } else {
                startLoadingReceptionNoise(nextStation, volume);
            }
        }

        if (
            !sameIdentity &&
            conn != null &&
            conn.open &&
            !(options && options.fromToggle)
        ) {
            conn.send(
                JSON.stringify({
                    type: "url",
                    url: url,
                    country: country,
                    stationIndex: nextIndex,
                    stationName: nextStation.name
                })
            );
        }
        setWhitenoise(volume);
        refreshStations();
        scrollToStation();
        publishRadioOverlayMetadata(!sameIdentity);
        notifyStationSelection();
        return;
    }

    var preloadedStream =
        !controlRemote && !manualOffline && isPreloadUrl(url) ? takePreloadedStream(url) : null;
    if (!controlRemote) {
        releasePreloadsForPlayback(url);
    }

    var requestSession = !controlRemote
        ? beginRadioAudioSession(nextStation, country, url, volume)
        : null;
    radioState.audio.stationSwitching = true;

    stopHdDropouts();
    stopFmFades(false);
    stopAmFades(false);

    if (returning && requestSession) {
        requestSession.fromGap = true;
        reportReceiverEvent("signal-found",stationSignalLevel(chosenSignal),requestSession);
    } else startTransitionNoise(nextStation, url, volume);

    g_current_url = url;
    g_current_country = country;
    g_current_station = nextStation;
    g_current_station_index = nextIndex;
    publishRadioOverlayMetadata(true);

    if (
        conn != null &&
        conn.open &&
        !controlRemote &&
        !(options && options.fromToggle)
    ) {
        conn.send(
            JSON.stringify({
                type: "url",
                url: url,
                country: country,
                stationIndex: nextIndex,
                stationName: nextStation.name
            })
        );
    }

    if (controlRemote) {
        conn.send(
            JSON.stringify({
                type: "station",
                url: url,
                country: country,
                volume: volume,
                stationIndex: nextIndex,
                stationName: nextStation.name,
                manualSelection: options?.manualSelection === true
            })
        );

        radioState.audio.stationSwitching = false;
    } else {
        radioState.audio.whitenoise = false;
        if (
            tuningNoise &&
            (!radioState.audio.loadingReception ||
                radioState.audio.loadingReception.am)
        ) {
            tuningNoise.volume = 0;
        }

        var player = prepareRadioProgrammePlayer(requestSession);
        if (preloadedStream) {
            activatePreloadedStream(
                preloadedStream,
                function (preloadedPlayer) {
                    if (!isCurrentRadioAudioSession(requestSession)) {
                        return;
                    }
                    if (
                        attachRadioAudioSession(requestSession, preloadedPlayer)
                    ) {
                        requestSession.onPlaying();
                    }
                },
                function (fallbackPlayer) {
                    if (isCurrentRadioAudioSession(requestSession)) {
                        loadStreamNormally(url, fallbackPlayer);
                    }
                }
            );
        } else {
            loadStreamNormally(url, player);
        }
    }

    refreshStations();
    scrollToStation();
    togglePlayVisual(true);

    notifyStationSelection();
}

// Game: ATS and ETS2 | File: config.js | Parameters: volume, whitenoise
// The mixer adjusts programme audio and reception noise to match the station's band and signal.
function setWhitenoise(volume) {
    if (!isRadioAudioAllowed() || radioState.audio.gap || isRadioSeparator(g_current_station)) {
        return;
    }
    if (isFailedReceptionActive()) {
        continueFailedReceptionNoise();
        return;
    }
    if (
        radioState.audio.radioAudioSession &&
        !radioState.audio.radioAudioSession.active
    ) {
        var stoppedPlayer = document.getElementById("player");
        var stoppedNoise = document.getElementById("whitenoise");
        if (stoppedPlayer) {
            stoppedPlayer.volume = 0;
        }
        if (stoppedNoise) {
            stoppedNoise.volume = 0;
        }
        if (g_am_whitenoise_player) {
            g_am_whitenoise_player.volume = 0;
        }
        return;
    }

    if (!g_radio_world_ready) {
        stopHdDropouts();
        stopFmFades(false);
        stopAmFades(false);
        stopAmWhitenoise();
        var offlineNoise = document.getElementById("whitenoise");
        if (offlineNoise) {
            offlineNoise.volume = 0;
            try {
                offlineNoise.pause();
            } catch (e) {}
        }
        var offlinePlayer = document.getElementById("player");
        if (offlinePlayer) {
            offlinePlayer.muted = false;
            if (!radioState.audio.stationSwitching) {
                offlinePlayer.volume = Number(g_volume);
            }
        }
        setRadioStatus("manual-stream");
        return;
    }
    var station = currentStationRecord();
    var fm = document.getElementById("whitenoise");
    var player = document.getElementById("player");
    var programVolume = Number(g_volume);
    var audioLevels = getReceptionAudioLevels(station, volume);

    if (!station && (!g_current_url || g_current_country == null)) {
        stopHdDropouts();
        stopFmFades(false);
        stopAmFades(false);
        stopAmWhitenoise();
        if (fm) {
            fm.volume = 0;
        }
        if (player) {
            player.muted = false;
        }
        setRadioStatus("noise", { noise: "0.00" });
        return;
    }
    if (
        radioState.audio.radioAudioSession &&
        radioState.audio.radioAudioSession.phase === "playing" &&
        radioTuningOutstanding()
    ) {
        if (player) {
            player.muted = false;
            player.volume = audioLevels.program;
        }
        var fading =
            radioState.audio.tuningHandoff &&
            radioState.audio.tuningHandoff.stage === "fading";
        if (!fading) {
            var audible =
                radioState.audio.switchNoiseAudible ||
                (radioState.am.switchNoiseActive &&
                    radioState.am.switchStartedAt !== null);
            if (fm) {
                fm.volume = !audible && !audioLevels.am ? audioLevels.noise : 0;
            }
            if (g_am_whitenoise_player) {
                g_am_whitenoise_player.volume =
                    !audible && audioLevels.am ? audioLevels.noise : 0;
            }
        }
        return;
    }
    if (radioState.audio.stationSwitching) {
        if (radioState.audio.loadingReception) {
            updateLoadingReceptionNoise(volume);
        } else if (fm) {
            fm.volume = 0;
        }
        return;
    }

    if (g_game === "ets2") {
        setEts2ReceptionAudio(audioLevels, player, fm, programVolume);
        return;
    }

    if (g_game === "ats" && isHdSubchannel(station)) {
        setHdReceptionAudio(station, volume, player, fm, programVolume);
        return;
    }
    if (g_game === "ats" && isAmStation(station)) {
        setAmReceptionAudio(volume, player, fm, audioLevels, programVolume);
        return;
    }

    stopAmFades(false);
    stopAmWhitenoise();
    stopHdDropouts();
    if (player) {
        player.muted = false;
    }
    if (radioState.audio.whitenoise) {
        var level = audioLevels.noise;
        if (fm) {
            fm.volume = level;
            if (fm.paused) {
                try {
                    var q = fm.play();
                    if (q && q.catch) {
                        q.catch(function () {});
                    }
                } catch (e) {}
            }
        }
        radioState.fm.baseVolumeFactor = programVolume>0 ? audioLevels.program/programVolume : 0;
        if (player && !radioState.fm.fadeActive) {
            player.volume = audioLevels.program;
        }
        updateFmFades(volume);
        setRadioStatus("analogue-level", {
            band: isWxStation(station) ? "WX" : "FM",
            noise: level.toFixed(2),
            level: calculateReception(volume)
        });
    } else {
        if (fm) {
            fm.volume = 0;
        }
        stopFmFades(false);
        if (player) {
            player.volume = programVolume;
        }
    }
}

// Game: ATS and ETS2 | File: LocalRadioNG.exe, remote-control.js
// Parameters: fromRemote, type = togglePlay
// The player pauses or resumes the station and updates the playback controls.
function togglePlay(fromRemote) {
    if (!isRadioAudioAllowed() || isRadioSeparator(currentStationRecord())) {
        return;
    }
    fromRemote = fromRemote === true;
    if (controlRemote) {
        if (!fromRemote) {
            conn.send(JSON.stringify({ type: "togglePlay" }));
        }
        togglePlayVisual(
            $("#stopPlayback").attr("src") !== "lib/img/stop-button.png"
        );
        return;
    }
    if (radioState.audio.gap) {
        g_reception_user_paused = !g_reception_user_paused;
        radioState.audio.receptionResumeRequested = !g_reception_user_paused;
        if (g_reception_user_paused || !recoverReception()) {
            updateGapAudio();
            showReceptionGap();
        }
        if (!fromRemote && conn?.open) conn.send(JSON.stringify({type:"togglePlay"}));
        return;
    }
    var player = document.getElementById("player");
    var session = radioState.audio.radioAudioSession;
    var playing =
        radioState.audio.receptionResumeRequested || isFailedReceptionActive() ||
        (session
            ? session.active &&
              ["loading", "playing", "buffering"].indexOf(session.phase) !== -1
            : player && !player.paused);
    if (playing) {
        radioState.audio.receptionResumeRequested = false;
        cancelRadioAudioSession("paused", false);
        stopTransitionNoise();
        finishRetiredRadioAudio();
        stopFmFades(false);
        stopAmFades(false);
        stopHdDropouts();
        radioState.audio.stationSwitching = false;
        if (player) {
            player.volume = 0;
            try {
                player.pause();
            } catch (e) {}
        }
        togglePlayVisual(false);
    } else {
        var station = currentStationRecord();
        if (station) {
            setRadioStation(
                station.url,
                g_current_country,
                session ? currentRadioReception(session) : 0,
                station,
                { manualOffline: !g_radio_world_ready, fromToggle: true }
            );
        }
    }
    if (!fromRemote && conn !== null && conn.open) {
        conn.send(JSON.stringify({ type: "togglePlay" }));
    }
}

function togglePlayVisual(showPause) {
    if (showPause) {
        $("#stopPlayback").attr("src", "lib/img/stop-button.png");
        $("#stopPlaybackMobile").removeClass("fa-play").addClass("fa-pause");
    } else {
        $("#stopPlayback").attr("src", "lib/img/play-button2.png");
        $("#stopPlaybackMobile").removeClass("fa-pause").addClass("fa-play");
    }
}

function nextStation(amount) {
    try {
        if (!g_radio_world_ready && !isOfflineManualPlaybackAllowed()) {
            return;
        }
        var step = Number(amount);
        if (!Number.isInteger(step) || step === 0) {
            return;
        }
        const gap = radioState.audio.gap;
        if (gap) {
            if (g_game === "ats" && Math.abs(step)%2) {
                gap.band = gap.band==="FM" ? "AM" : "FM";
                gap.stationSelection = ++radioState.overlay.manualStationRevision;
                stopGapAudio(0);
                reportReceiverEvent("gap-band",gap.band==="AM"?2:1);
            }
            if (!recoverReception(true)) { updateGapAudio(); showReceptionGap(); }
            return;
        }
        if (!g_stations.length) return;
        var index = -1;
        for (var i = 0; i < g_stations.length; i++) {
            var entry = g_stations[i];
            if (
                isCurrentStationEntry(
                    entry.station,
                    entry.country,
                    entry.sourceIndex
                )
            ) {
                index = i;
                break;
            }
        }

        var length = g_stations.length;
        var target = index === -1 ? (step > 0 ? step - 1 : step) : index + step;
        target = ((target % length) + length) % length;
        var chosen = g_stations[target];
        setRadioStation(
            chosen.url,
            chosen.country,
            chosen.volume,
            chosen.station,
            { manualOffline: !g_radio_world_ready, manualSelection: true }
        );
    } catch (ex) {
        console.log(ex);
    }
}

function readVolume(value, fallback) {
    var number = finiteRadioNumber(value);
    return number === null ? fallback : Math.max(0, Math.min(1, number));
}

function volumeChange(amount) {
    var step = parseInt(amount, 10);
    if (!Number.isFinite(step)) {
        return;
    }
    var control = $("#volumeControl");
    var current = Number(control.val());
    if (!Number.isFinite(current)) {
        current = g_volume * 100;
    }
    control.val(
        Math.max(0, Math.min(100, current + (current / 50 + 0.1) * step))
    );
    updateVolume();
}

function updateVolume() {
    var volume = readVolume(
        parseInt($("#volumeControl").val(), 10) / 100,
        g_volume
    );
    if (controlRemote) {
        conn.send(
            JSON.stringify({
                type: "volume",
                volume: volume
            })
        );
    } else {
        g_volume = volume;
        localStorage.setItem("volume", g_volume);
        if (radioState.audio.gap) { updateGapAudio(); return; }
        const bed=radioState.audio.gapPlayer;
        if (bed) { $(bed).stop(true,false); bed.volume=Number(g_volume)*bed._gapLevel; }
        var session = radioState.audio.radioAudioSession;
        // A volume change during a crossfade supersedes both previous targets.
        if (radioState.audio.gapFade) {
            resetReceptionGap();
            if (session?.active && session.player && session.phase==="playing") {
                $(session.player).stop(true,false);
                finishStationSwitch(currentRadioReception(session));
            }
        }
        if (
            session &&
            session.active &&
            radioState.audio.loadingReception &&
            radioState.audio.loadingReception.stage === "handoff" &&
            !radioTuningOutstanding()
        ) {
            $(session.player).stop(true, false);
            releaseRadioTuningBurst(0);
            finishStationSwitch(currentRadioReception(session));
        }
        if (radioState.audio.loadingReception) {
            updateLoadingReceptionNoise(
                radioState.audio.loadingReception.reception
            );
            var tuningLevel = getRadioTuningVolume();
            if (radioState.am.switchNoiseActive && g_am_switch_player) {
                $(g_am_switch_player).stop(true, false);
                g_am_switch_player.volume = tuningLevel;
            }
            if (radioState.audio.switchNoiseAudible) {
                var tuningPlayer = document.getElementById("switchStation");
                if (tuningPlayer) {
                    $(tuningPlayer).stop(true, false);
                    tuningPlayer.volume = tuningLevel;
                }
            }
        }
        var station = currentStationRecord();
        var signal =
            station && getStoredStationReception(g_current_country, station);
        if (isOfflineManualPlaybackAllowed()) {
            var manualPlayer = document.getElementById("player");
            if (manualPlayer) {
                manualPlayer.volume = Number(g_volume);
            }
        } else if (
            signal &&
            signal.available &&
            g_radio_world_ready &&
            !radioState.audio.stationSwitching
        ) {
            setWhitenoise(signal.whitenoise);
        }
    }
}

function scrollToStation() {
    var chosen = $(".thumbnail-selected").first();
    if (!chosen.length || !chosen.offset()) {
        return;
    }
    $("html, body")
        .stop(true, false)
        .animate({ scrollTop: chosen.offset().top - 300 }, 500);
}

function updatePlayerMovement(x, z) {
    if (!isFinite(x) || !isFinite(z)) {
        return;
    }
    if (radioState.telemetry.lastTruckX === null) {
        radioState.telemetry.playerMoving = false;
    } else {
        var step = Math.hypot(
            x - radioState.telemetry.lastTruckX,
            z - radioState.telemetry.lastTruckZ
        );
        const relocated = step >= 2500;
        radioState.telemetry.playerMoving = step >= 1 && !relocated;
        if (relocated) {
            // Portals and fast travel can move the truck without an SDK unload event.
            radioState.telemetry.worldReloadPending = true;
            stopFmFades(false);
            stopAmFades(false);
            stopHdDropouts();
        }
    }
    radioState.telemetry.lastTruckX = x;
    radioState.telemetry.lastTruckZ = z;
}

// Game: ATS and ETS2 | Parameters: level
// The player uses FM signal strength to choose the timing and depth of simulated volume dips.
function getFmFadeSettings(level) {
    switch (level) {
        case 3:
            return {
                minDelay: 10000,
                maxDelay: 20000,
                minDuration: 250,
                maxDuration: 600,
                minVolumeFactor: 0.82,
                maxVolumeFactor: 0.95
            };
        case 2:
            return {
                minDelay: 4000,
                maxDelay: 9000,
                minDuration: 280,
                maxDuration: 740,
                minVolumeFactor: 0.70,
                maxVolumeFactor: 0.90
            };
        case 1:
            return {
                minDelay: 2000,
                maxDelay: 5000,
                minDuration: 300,
                maxDuration: 930,
                minVolumeFactor: 0.48,
                maxVolumeFactor: 0.78
            };
        case 0:
            return {
                minDelay: 800,
                maxDelay: 2500,
                minDuration: 380,
                maxDuration: 1200,
                minVolumeFactor: 0.20,
                maxVolumeFactor: 0.56
            };
    }
    return null;
}

function stopFmFades(restoreVolume) {
    if (typeof restoreVolume === "undefined") {
        restoreVolume = true;
    }
    clearTimeout(radioState.fm.fadeTimer);
    clearTimeout(radioState.fm.restoreTimer);
    radioState.fm.fadeTimer = null;
    radioState.fm.restoreTimer = null;
    radioState.fm.fadeActive = false;
    radioState.fm.fadeLevel = 5;
    radioState.fm.fadeSettings = null;
    var player = document.getElementById("player");

    if (player && restoreVolume && !radioState.audio.stationSwitching) {
        $("#player").stop(true, false);
        player.volume = Number(g_volume) * radioState.fm.baseVolumeFactor;
    }
}

function scheduleNextFmFade() {
    if (
        !radioState.fm.fadeSettings ||
        radioState.fm.fadeTimer !== null ||
        radioState.fm.restoreTimer !== null
    ) {
        return;
    }
    var player = document.getElementById("player");
    if (!player) {
        return;
    }
    var settings = radioState.fm.fadeSettings;
    var delay =
        settings.minDelay +
        Math.random() * (settings.maxDelay - settings.minDelay);
    if (
        radioState.telemetry.playerMoving &&
        radioState.fm.receptionChange >= 0.02
    ) {
        delay *= 0.75;
    }
    if (radioState.fm.fadeLevel <= 2 && radioState.telemetry.playerMoving) {
        // Make weak stretches audible on short ATS roads while keeping individual dips brief.
        delay = Math.max(settings.maxDuration, LRReception.atsFadeDelay(delay, radioState.telemetry.atsMapScale));
    }
    radioState.fm.fadeTimer = setTimeout(function () {
        radioState.fm.fadeTimer = null;
        var station = currentStationRecord();
        if (isHdSubchannel(station) || !radioState.fm.fadeSettings) {
            stopFmFades();
            return;
        }
        if (
            player.paused ||
            !radioState.audio.whitenoise ||
            radioState.audio.stationSwitching
        ) {
            scheduleNextFmFade();
            return;
        }
        settings = radioState.fm.fadeSettings;
        var volumeFactor =
            settings.minVolumeFactor +
            Math.random() *
                (settings.maxVolumeFactor - settings.minVolumeFactor);
        var targetVolume =
            Number(g_volume) * radioState.fm.baseVolumeFactor * volumeFactor;
        var duration =
            settings.minDuration +
            Math.random() * (settings.maxDuration - settings.minDuration);
        radioState.fm.fadeActive = true;
        $("#player").stop(true, false).animate(
            {
                volume: targetVolume
            },
            180,
            "swing"
        );
        radioState.fm.restoreTimer = setTimeout(function () {
            radioState.fm.restoreTimer = null;
            $("#player")
                .stop(true, false)
                .animate(
                    {
                        volume:
                            Number(g_volume) * radioState.fm.baseVolumeFactor
                    },
                    300,
                    "swing",
                    function () {
                        radioState.fm.fadeActive = false;
                        scheduleNextFmFade();
                    }
                );
        }, duration);
    }, delay);
}

function updateFmFades(reception) {
    reception = Number(reception);
    if (!isFinite(reception)) {
        reception = 0;
    }
    radioState.fm.receptionChange = Math.abs(
        reception - radioState.fm.lastReception
    );
    radioState.fm.lastReception = reception;
    var level = Number(calculateReception(reception));
    if (level >= 4 || !radioState.telemetry.playerMoving) {
        stopFmFades(true);
        return;
    }
    if (radioState.fm.fadeLevel !== level) {
        clearTimeout(radioState.fm.fadeTimer);
        clearTimeout(radioState.fm.restoreTimer);
        radioState.fm.fadeTimer = radioState.fm.restoreTimer = null;
        radioState.fm.fadeActive = false;
        var player = document.getElementById("player");
        if (player && !radioState.audio.stationSwitching) {
            player.volume = Number(g_volume) * radioState.fm.baseVolumeFactor;
        }
    }
    radioState.fm.fadeLevel = level;
    radioState.fm.fadeSettings = getFmFadeSettings(level);
    scheduleNextFmFade();
}

function setPlayerCrossOriginForUrl(player, url) {
    if (!player) {
        return;
    }
    var value = String(url || "");
    if (
        value.startsWith("https://atsradio.herokuapp.com/index.php?ats=") ||
        value.startsWith("https://cors-anywhere.herokuapp.com")
    ) {
        player.crossOrigin = "anonymous";
    } else {
        player.removeAttribute("crossorigin");
    }
}

// Game: ATS and ETS2 | File: config.js | Parameters: whitenoise, transition-whitenoise
// The mixer scales tuning noise to the user's volume when reception and band settings allow it.
function getRadioTuningVolume() {
    if (
        !g_radio_world_ready ||
        controlRemote ||
        !isReceptionNoiseEnabled() ||
        g_skinConfig["transition-whitenoise"] === false
    ) {
        return 0;
    }
    var session = radioState.audio.radioAudioSession;
    var station =
        session && session.active ? session.station : currentStationRecord();
    if (!station || (g_game !== "ets2" && g_game !== "ats")) return 0;
    return readVolume(g_volume, 0) * (g_game === "ets2" ? 1 : radioState.audio.tuningSoundGain);
}

function radioTuningOutstanding() {
    return (
        !!(
            radioState.audio.tuningHandoff &&
            radioState.audio.tuningHandoff.generation ===
                radioState.audio.switchNoiseGeneration
        ) ||
        radioState.audio.switchNoisePending ||
        radioState.audio.switchNoiseAudible ||
        radioState.am.switchNoiseActive
    );
}

function duckReceptionForTuning(duration) {
    var state = radioState.audio.loadingReception;
    if (state && state.noise) {
        $(state.noise)
            .stop(true, false)
            .animate({ volume: 0 }, duration, "linear");
    }
}

function releaseRadioTuningBurst(duration) {
    var state = radioState.audio.tuningHandoff;
    if (
        !state &&
        !radioState.audio.switchNoisePending &&
        !radioState.audio.switchNoiseAudible &&
        !radioState.am.switchNoiseActive
    ) {
        finishRadioTuningBurst(duration);
        return;
    }
    if (!state || state.generation !== radioState.audio.switchNoiseGeneration) {
        state = {
            generation: radioState.audio.switchNoiseGeneration,
            requestedAt: Date.now(),
            timer: null,
            stage: "waiting"
        };
        radioState.audio.tuningHandoff = state;
    }
    if (state.stage === "fading") {
        return;
    }
    var startedAt = radioState.am.switchNoiseActive
        ? radioState.am.switchStartedAt
        : radioState.audio.switchNoiseAudible
          ? radioState.audio.switchNoiseStartedAt
          : null;
    var pending =
        radioState.am.switchNoiseActive || radioState.audio.switchNoisePending;
    var delay =
        startedAt !== null
            ? Math.max(
                  0,
                  radioState.audio.tuningMinAudibleMs - (Date.now() - startedAt)
              )
            : pending
              ? Math.max(
                    0,
                    radioState.audio.tuningStartGraceMs -
                        (Date.now() - state.requestedAt)
                )
              : 0;
    if (getRadioTuningVolume() <= 0) {
        delay = 0;
    }
    clearTimeout(state.timer);
    if (delay > 0) {
        state.timer = setTimeout(function () {
            if (
                state === radioState.audio.tuningHandoff &&
                state.generation === radioState.audio.switchNoiseGeneration
            ) {
                releaseRadioTuningBurst(duration);
            }
        }, delay);
        return;
    }
    state.stage = "fading";
    finishRadioTuningBurst(duration);
    var reception = radioState.audio.loadingReception;
    if (reception && reception.noise) {
        var levels = getReceptionAudioLevels(
            reception.station,
            reception.reception
        );
        $(reception.noise)
            .stop(true, false)
            .animate({ volume: levels.noise }, duration, "linear");
    }
    state.timer = setTimeout(
        function () {
            if (
                state !== radioState.audio.tuningHandoff ||
                state.generation !== radioState.audio.switchNoiseGeneration
            ) {
                return;
            }
            radioState.audio.tuningHandoff = null;
            var session = radioState.audio.radioAudioSession;
            if (
                isCurrentRadioAudioSession(session) &&
                session.phase === "playing"
            ) {
                finishStationSwitch(currentRadioReception(session));
            }
        },
        Math.max(0, duration)
    );
}

function getReceptionAudioLevels(station, reception) {
    const volume = Math.max(0, Math.min(1, Number(g_volume) || 0));
    const legacy = g_game === "ets2";
    const analog = !!station && (legacy || (g_game === "ats" && !isHdSubchannel(station)));
    if (!analog || !isReceptionNoiseEnabled()) {
        return { noise: 0, program: volume, am: false, analog };
    }
    // NOAA WX uses VHF FM. Share the FM hiss and mix throughout tuning and playback.
    // Only the live receiver adds motion-dependent fades on top of these gains.
    const am = !legacy && isAmStation(station);
    const mix = LRReception.analogueMix(reception, legacy ? "legacy" : am ? "AM" : "FM");
    return { noise: volume * mix.noise, program: volume * mix.program, am, analog };
}

function radioStationIdentity(station, country) {
    return (
        String(g_game) +
        ":" +
        String(country) +
        ":" +
        stationSourceIndex(station, country)
    );
}

function isCurrentRadioAudioSession(session, player) {
    return !!(
        session &&
        session === radioState.audio.radioAudioSession &&
        session.active &&
        session.url === g_current_url &&
        (!player ||
            (player === session.player &&
                player === document.getElementById("player")))
    );
}

function isRadioStreamReusable(url, player) {
    var session = radioState.audio.radioAudioSession;
    return !!(
        session &&
        session.active &&
        session.url === url &&
        session.player === player &&
        player === document.getElementById("player") &&
        ["loading", "buffering", "playing"].indexOf(session.phase) !== -1
    );
}

function finishRetiredRadioAudio() {
    var retired = radioState.audio.retiredRadioAudio;
    radioState.audio.retiredRadioAudio = null;
    if (!retired) {
        return;
    }
    clearTimeout(retired.timer);
    $(retired.player).stop(true, false);
    retired.player.volume = 0;
    try {
        retired.player.pause();
        retired.player.removeAttribute("src");
        retired.player.load();
    } catch (e) {}
    if (retired.hls) {
        try {
            retired.hls.destroy();
        } catch (e) {}
    }
}

function cancelRadioAudioSession(reason, retainProgramme) {
    if (reason !== "superseded" || radioState.audio.radioAudioSession?.fromGap ||
        radioState.audio.gapFade) resetReceptionGap();
    var session = radioState.audio.radioAudioSession;
    if (radioState.audio.pendingPreloadCancel) {
        var cancel = radioState.audio.pendingPreloadCancel;
        radioState.audio.pendingPreloadCancel = null;
        cancel();
    }
    if (!session) {
        return;
    }
    g_programme_loading = false;
    if (reason === "paused") {
        g_reception_user_paused = true;
        if (session.phase !== "paused") reportRadioStreamTiming(session, "paused");
        if (session.player) session.player.__lrNativeFailure = false;
    }
    if (reason === "failed" && session.player) {
        session.player.__lrNativeFailure = true;
    }
    session.active = false;
    session.phase = reason || "cancelled";
    if (radioNowPlaying) radioNowPlaying.stop();
    clearTimeout(session.timeout);
    if (session.cleanup) {
        session.cleanup();
    }
    session.cleanup = null;
    if (!retainProgramme && session.player) {
        $(session.player).stop(true, false);
        session.player.volume = 0;
        try {
            session.player.pause();
        } catch (e) {}
        try {
            session.player.removeAttribute("src");
            session.player.load();
        } catch (e) {}
        if (session.hls) {
            try {
                session.hls.destroy();
            } catch (e) {}
            if (radioState.audio.hls === session.hls) {
                radioState.audio.hls = null;
            }
        }
        var receptionNoise = document.getElementById("whitenoise");
        if (receptionNoise) {
            $(receptionNoise).stop(true, false);
            receptionNoise.volume = 0;
            try {
                receptionNoise.pause();
            } catch (e) {}
        }
        stopAmWhitenoise();
    }
    traceRadioAudio(reason || "cancelled");
}

// Game: ATS and ETS2 | Parameters: station, country, url, reception
// The player gives each station change its own session to track stream loading and playback.
function beginRadioAudioSession(station, country, url, reception) {
    cancelRadioAudioSession("superseded", true);
    finishRetiredRadioAudio();
    var session = {
        id: ++radioState.audio.radioAudioSequence,
        requestedAt: performance.now(),
        game: g_game,
        active: true,
        phase: "loading",
        key: radioStationIdentity(station, country),
        station: station,
        country: country,
        url: url,
        reception: Number(reception) || 0,
        player: null,
        hls: null,
        cleanup: null,
        timeout: null
    };
    radioState.audio.radioAudioSession = session;
    reportRadioStreamTiming(session, "selected");
    g_programme_loading = true;
    g_reception_user_paused = false;
    traceRadioAudio("station-selected", { reception: session.reception });
    return session;
}

function prepareRadioProgrammePlayer(session) {
    var oldPlayer = document.getElementById("player");
    if (!oldPlayer || !oldPlayer.parentNode) {
        return oldPlayer;
    }
    var player = oldPlayer.cloneNode(false);
    player.removeAttribute("src");
    player.removeAttribute("autoplay");
    player.autoplay = false;
    player.preload = "auto";
    player.muted = false;
    player.volume = 0;
    oldPlayer.parentNode.replaceChild(player, oldPlayer);
    var oldHls = radioState.audio.hls;
    radioState.audio.hls = null;
    session.player = player;
    radioState.audio.retiredRadioAudio = {
        player: oldPlayer,
        hls: oldHls,
        timer: null
    };
    if (!oldPlayer.paused && oldPlayer.volume > 0) {
        $(oldPlayer).stop(true, false).animate({ volume: 0 }, 180, "linear");
        radioState.audio.retiredRadioAudio.timer = setTimeout(
            finishRetiredRadioAudio,
            180
        );
    } else {
        finishRetiredRadioAudio();
    }
    return player;
}

function currentRadioReception(session) {
    if (!session || !g_radio_world_ready) {
        return 0;
    }
    var signal = getStoredStationReception(session.country, session.station);
    session.reception = signal && signal.available ? signal.whitenoise : 1;
    return session.reception;
}

function armRadioAudioDeadline(session) {
    clearTimeout(session.timeout);
    session.timeout = setTimeout(function () {
        if (
            isCurrentRadioAudioSession(session) &&
            session.phase !== "playing"
        ) {
            failRadioAudioSession(session, "timeout");
        }
    }, radioState.audio.streamStartTimeout);
}

function failRadioAudioSession(session, reason, http) {
    if (!isCurrentRadioAudioSession(session)) {
        return;
    }
    const phase = reason === "timeout" ? "loading-timeout" : reason === "play-rejected" ? "play-rejected" : "error";
    reportRadioStreamTiming(session, phase, session.player?.error?.code, http);
    traceRadioAudio("stream-error", { reason: reason });
    finishRetiredRadioAudio();
    cancelRadioAudioSession("failed", false);
    stopTransitionNoise();
    stopFmFades(false);
    stopAmFades(false);
    stopHdDropouts();
    radioState.audio.stationSwitching = false;
    var keepReception = isFailedReceptionActive();
    if (keepReception) continueFailedReceptionNoise();
    togglePlayVisual(keepReception);
    publishRadioOverlayMetadata(true);
}

function isFailedReceptionActive() {
    var session = radioState.audio.radioAudioSession;
    if (!session || session.phase !== "failed" || !g_radio_world_ready ||
        g_reception_user_paused || controlRemote || session.url !== g_current_url ||
        session.country !== g_current_country ||
        !isReceptionNoiseEnabled() || !getReceptionAudioLevels(session.station, 1).analog) return false;
    var reception = getStoredStationReception(session.country, session.station);
    return !!(reception && reception.available && isStationAllowed(session.station, session.country));
}

// A failed online programme behaves like lost audio reception until the driver pauses or retunes.
function continueFailedReceptionNoise() {
    var station = radioState.audio.radioAudioSession.station;
    if (radioState.audio.loadingReception?.station === station) updateLoadingReceptionNoise(1);
    else startLoadingReceptionNoise(station, 1);
}

function attachRadioAudioSession(session, player) {
    if (
        !session ||
        !session.active ||
        session !== radioState.audio.radioAudioSession
    ) {
        return false;
    }
    if (session.cleanup) {
        session.cleanup();
    }
    session.player = player;
    player.__lrNativeFailure = false;
    function playing() {
        if (!isCurrentRadioAudioSession(session, player)) {
            traceRadioAudio("stale-playing-ignored");
            return;
        }
        if (session.phase === "playing") {
            return;
        }
        session.phase = "playing";
        if (!session.startedAt) {
            session.startedAt = Date.now();
            reportRadioStreamTiming(session,"playing");
        } else {
            reportRadioStreamTiming(session,"resumed");
        }
        g_programme_loading = false;
        g_reception_user_paused = false;
        clearTimeout(session.timeout);
        traceRadioAudio("stream-ready", {
            reception: currentRadioReception(session)
        });
        handoffStartedStream(session, player);
        if (radioNowPlaying) radioNowPlaying.start(session.url, player, session.station?.name,
            !!session.hls, session.hlsMetadata);
        publishRadioOverlayMetadata(true);
    }
    function waiting(event) {
        if (!isCurrentRadioAudioSession(session, player)) {
            return;
        }
        if (event && event.type === "stalled" && player.readyState >= 3) {
            traceRadioAudio("network-stalled-with-buffer");
            return;
        }
        if (session.phase !== "playing") {
            return;
        }
        session.phase = "buffering";
        reportRadioStreamTiming(session, event?.type === "stalled" ? "stalled" : "waiting");
        // Keep the title lookup attached to this player through a short buffer stall.
        g_programme_loading = true;
        g_reception_user_paused = false;
        $(player).stop(true, false);
        player.volume = 0;
        stopFmFades(false);
        stopAmFades(false);
        stopHdDropouts();
        radioState.audio.stationSwitching = true;
        startLoadingReceptionNoise(
            session.station,
            currentRadioReception(session)
        );
        armRadioAudioDeadline(session);
        traceRadioAudio("buffering");
    }
    function error() {
        if (isCurrentRadioAudioSession(session, player)) failRadioAudioSession(session, "media");
    }
    function ended() {
        if (isCurrentRadioAudioSession(session, player)) failRadioAudioSession(session, "ended");
    }
    function paused() {
        if (
            !isCurrentRadioAudioSession(session, player) ||
            ["playing", "buffering"].indexOf(session.phase) === -1
        ) {
            return;
        }
        cancelRadioAudioSession("paused", false);
        stopTransitionNoise();
        stopFmFades(false);
        stopAmFades(false);
        stopHdDropouts();
        radioState.audio.stationSwitching = false;
        togglePlayVisual(false);
    }
    player.addEventListener("playing", playing);
    player.addEventListener("waiting", waiting);
    player.addEventListener("stalled", waiting);
    player.addEventListener("error", error);
    player.addEventListener("ended", ended);
    player.addEventListener("pause", paused);
    session.onPlaying = playing;
    session.cleanup = function () {
        player.removeEventListener("playing", playing);
        player.removeEventListener("waiting", waiting);
        player.removeEventListener("stalled", waiting);
        player.removeEventListener("error", error);
        player.removeEventListener("ended", ended);
        player.removeEventListener("pause", paused);
    };
    return true;
}

function requestRadioProgrammePlayback(session, player) {
    if (!isCurrentRadioAudioSession(session, player) || session.playRequested) {
        return;
    }
    session.playRequested = true;
    traceRadioAudio("stream-load-started");
    try {
        var promise = player.play();
        if (promise && promise.then) {
            promise
                .then(function () {
                    if (
                        isCurrentRadioAudioSession(session, player) &&
                        session.phase === "loading" &&
                        player.readyState >= 3 &&
                        !player.paused
                    ) {
                        session.onPlaying();
                    }
                })
                .catch(function (error) {
                    if (isCurrentRadioAudioSession(session, player)) {
                        failRadioAudioSession(
                            session,
                            (error && error.name) || "play-rejected"
                        );
                    }
                });
        }
    } catch (error) {
        failRadioAudioSession(session, "play-exception");
    }
}

function finishRadioTuningBurst(duration) {
    clearTuningTimers();
    radioState.audio.switchNoiseActiveGeneration = -1;
    radioState.audio.switchNoisePending = false;
    radioState.am.switchNoiseActive = false;
    var fm = document.getElementById("switchStation");
    if (fm && radioState.audio.switchNoisePlayListener) {
        fm.removeEventListener(
            "playing",
            radioState.audio.switchNoisePlayListener
        );
    }
    radioState.audio.switchNoisePlayListener = null;
    if (g_am_switch_player && radioState.am.switchPlayListener) {
        g_am_switch_player.removeEventListener(
            "playing",
            radioState.am.switchPlayListener
        );
    }
    radioState.am.switchPlayListener = null;
    var generation = radioState.audio.switchNoiseGeneration;
    [fm, g_am_switch_player].forEach(function (noise) {
        if (!noise) {
            return;
        }
        $(noise)
            .stop(true, false)
            .animate({ volume: 0 }, duration, "linear", function () {
                if (generation !== radioState.audio.switchNoiseGeneration) {
                    return;
                }
                try {
                    noise.pause();
                } catch (e) {}
            });
    });
    radioState.audio.switchNoiseAudible = false;
}

function restoreLoadingReceptionNoise(duration) {
    var state = radioState.audio.loadingReception;
    if (
        !state ||
        state.stage !== "loading" ||
        state.generation !== radioState.audio.switchNoiseGeneration
    ) {
        return;
    }
    var levels = getReceptionAudioLevels(state.station, state.reception);
    state.target = levels.noise;
    state.applied = levels.noise;
    $(state.noise)
        .stop(true, false)
        .animate({ volume: levels.noise }, duration, "linear");
}

function stopLoadingReceptionNoise() {
    var state = radioState.audio.loadingReception;
    radioState.audio.loadingReception = null;
    if (!state) {
        return;
    }
    clearTimeout(state.retry);
    if (state.noise) {
        $(state.noise).stop(true, false);
        state.noise.volume = 0;
    }
}

function updateLoadingReceptionNoise(reception) {
    var state = radioState.audio.loadingReception;
    if (
        !state ||
        state.generation !== radioState.audio.switchNoiseGeneration ||
        state.stage !== "loading"
    ) {
        return;
    }
    if (isFinite(Number(reception))) {
        state.reception = Number(reception);
    }
    var levels = getReceptionAudioLevels(state.station, state.reception);
    var changed =
        state.target === undefined ||
        Math.abs(state.target - levels.noise) > 0.000001;
    state.target = levels.noise;
    var burstActive = state.am
        ? radioState.am.switchNoiseActive &&
          radioState.am.switchStartedAt !== null
        : radioState.audio.switchNoiseAudible;
    var target = burstActive ? 0 : levels.noise;
    if (state.applied !== target) {
        state.applied = target;
        $(state.noise)
            .stop(true, false)
            .animate({ volume: target }, 90, "linear");
    }

    if (target > 0 && state.noise.paused && state.attempts < 3) {
        state.attempts++;
        try {
            var playback = state.noise.play();
            if (playback && playback.catch) {
                playback.catch(function () {
                    if (
                        state !== radioState.audio.loadingReception ||
                        state.stage !== "loading" ||
                        state.attempts >= 3
                    ) {
                        return;
                    }
                    clearTimeout(state.retry);
                    state.retry = setTimeout(function () {
                        if (state === radioState.audio.loadingReception) {
                            updateLoadingReceptionNoise(state.reception);
                        }
                    }, 250);
                });
            }
        } catch (error) {}
    }
    if (changed) {
        traceRadioAudio("reception-noise-updated", {
            reception: state.reception,
            noise: levels.noise
        });
    }
}

function startLoadingReceptionNoise(station, reception) {
    if (
        !g_radio_world_ready ||
        controlRemote ||
        !station ||
        !getReceptionAudioLevels(station, reception).analog ||
        !isReceptionNoiseEnabled()
    ) {
        return;
    }
    var am = g_game === "ats" && isAmStation(station);
    var noise = am
        ? ensureAmWhitenoisePlayer()
        : document.getElementById("whitenoise");
    if (!noise) {
        return;
    }
    var previous = radioState.audio.loadingReception;
    if (previous && previous.noise !== noise) {
        stopLoadingReceptionNoise();
    }
    radioState.audio.loadingReception = {
        generation: radioState.audio.switchNoiseGeneration,
        station: station,
        am: am,
        reception: Number(reception) || 0,
        noise: noise,
        stage: "loading",
        attempts: 0,
        retry: null
    };
    noise.loop = true;
    noise.muted = false;
    updateLoadingReceptionNoise(radioState.audio.loadingReception.reception);
}

function handoffLoadingReceptionNoise(reception, duration) {
    var state = radioState.audio.loadingReception;
    if (!state || state.generation !== radioState.audio.switchNoiseGeneration) {
        return;
    }
    state.stage = "handoff";
    if (radioTuningOutstanding()) {
        return;
    }
    clearTimeout(state.retry);
    state.reception = isFinite(Number(reception))
        ? Number(reception)
        : state.reception;
    var levels = getReceptionAudioLevels(state.station, state.reception);
    state.target = levels.noise;
    $(state.noise)
        .stop(true, false)
        .animate({ volume: levels.noise }, duration, "linear");
}

function stopTransitionNoise(keepAmNoise) {
    if (radioState.audio.tuningHandoff) {
        clearTimeout(radioState.audio.tuningHandoff.timer);
    }
    radioState.audio.tuningHandoff = null;
    stopLoadingReceptionNoise();
    radioState.audio.switchNoiseGeneration++;
    radioState.am.switchStartedAt = null;
    clearTuningTimers();
    radioState.audio.switchNoisePending = false;
    radioState.audio.switchNoiseAudible = false;
    radioState.audio.switchNoiseStartedAt = 0;
    radioState.audio.switchNoiseActiveGeneration = -1;
    radioState.am.switchNoiseActive = false;

    var player = document.getElementById("switchStation");
    if (player && radioState.audio.switchNoisePlayListener) {
        player.removeEventListener(
            "playing",
            radioState.audio.switchNoisePlayListener
        );
    }
    radioState.audio.switchNoisePlayListener = null;
    silenceTuningPlayer(player);
    stopAmSwitchPlayer();
    stopAmWhitenoise(keepAmNoise === true);
}

function clearTuningTimers() {
    clearTimeout(radioState.audio.switchNoiseTimer);
    clearTimeout(radioState.audio.switchNoiseStartTimer);
    clearTimeout(radioState.am.switchWaitTimer);
    radioState.audio.switchNoiseTimer =
        radioState.audio.switchNoiseStartTimer =
        radioState.am.switchWaitTimer =
            null;
}

function rewindWhenReady(player) {
    try {
        if (player.readyState > 0) {
            player.currentTime = 0;
        }
    } catch (e) {}
}

function disposeAudioPlayer(player) {
    try {
        player.pause();
    } catch (e) {}
    try {
        player.removeAttribute("src");
        player.load();
    } catch (e) {}
    if (player.parentNode) {
        player.parentNode.removeChild(player);
    }
}

function silenceTuningPlayer(player) {
    if (!player) {
        return;
    }
    $(player).stop(true, false);
    player.volume = 0;
    try {
        player.pause();
    } catch (e) {}
    rewindWhenReady(player);
}

function fadeOutFmTransitionNoise(generation, duration) {
    if (generation !== radioState.audio.switchNoiseGeneration) {
        return;
    }
    clearTimeout(radioState.audio.switchNoiseTimer);
    radioState.audio.switchNoiseTimer = null;
    radioState.audio.switchNoisePending =
        radioState.audio.switchNoiseAudible = false;
    var player = document.getElementById("switchStation");
    if (!player) {
        return;
    }
    restoreLoadingReceptionNoise(duration);
    $(player)
        .stop(true, false)
        .animate({ volume: 0 }, duration, "linear", function () {
            if (generation !== radioState.audio.switchNoiseGeneration) {
                return;
            }
            silenceTuningPlayer(player);
            radioState.audio.switchNoiseStartedAt = 0;
            if (radioState.audio.loadingReception) {
                updateLoadingReceptionNoise(
                    radioState.audio.loadingReception.reception
                );
            }
        });
}

function handoffStartedStream(session, player) {
    if (
        !isRadioAudioAllowed() ||
        !isCurrentRadioAudioSession(session, player)
    ) {
        return;
    }
    var volume = currentRadioReception(session);
    var levels = !g_radio_world_ready
        ? { program: Number(g_volume), noise: 0 }
        : getReceptionAudioLevels(session.station, volume);
    const fromGap = session.fromGap && !!radioState.audio.gapPlayer;
    var duration = fromGap ? 1400 : radioState.audio.streamFadeInDuration;
    // Do not fade on selection. A slow stream may take several seconds to become audible.
    if (fromGap) stopGapAudio(duration);
    session.fromGap = false;
    handoffLoadingReceptionNoise(volume, duration);
    releaseRadioTuningBurst(duration);
    player.muted = false;
    $(player)
        .stop(true, false)
        .animate({ volume: levels.program }, duration, "linear", function () {
            if (
                !isCurrentRadioAudioSession(session, player) ||
                session.phase !== "playing"
            ) {
                return;
            }
            if (!session.audibleReported) {
                session.audibleReported = true;
                reportRadioStreamTiming(session,"audible-eligible");
            }
            finishStationSwitch(currentRadioReception(session));
        });
    traceRadioAudio("programme-fade-started", levels);
}

function startTransitionNoise(station, url, reception) {
    if (
        controlRemote ||
        !g_radio_world_ready ||
        !station
    ) {
        stopTransitionNoise();
        return;
    }
    // WX stays on its own dial band and shares the FM tuning recording.
    var am = g_game === "ats" && isAmStation(station);
    stopTransitionNoise(am);
    if (!url) {
        return;
    }
    startLoadingReceptionNoise(station, reception);
    if (
        (g_game === "ats" && isHdSubchannel(station)) ||
        getRadioTuningVolume() <= 0
    ) {
        return;
    }
    if (am) {
        startAmTransitionNoise(reception);
    } else {
        startFmTransitionNoise(reception);
    }
}

function startFmTransitionNoise(reception) {
    var player = document.getElementById("switchStation");
    if (!player || !player.getAttribute("src")) {
        return;
    }
    var generation = radioState.audio.switchNoiseGeneration;
    radioState.audio.switchNoiseActiveGeneration = generation;
    radioState.audio.switchNoisePending = true;
    player.muted = false;
    player.volume = 0;
    player.preload = "auto";
    rewindWhenReady(player);

    function isPending() {
        return (
            radioState.audio.switchNoisePending &&
            generation === radioState.audio.switchNoiseGeneration &&
            generation === radioState.audio.switchNoiseActiveGeneration
        );
    }
    function playing() {
        if (player.paused || !isPending()) {
            return;
        }
        radioState.audio.switchNoisePending = false;
        radioState.audio.switchNoiseAudible = true;
        radioState.audio.switchNoiseStartedAt = Date.now();
        clearTimeout(radioState.audio.switchNoiseStartTimer);
        radioState.audio.switchNoiseStartTimer = null;
        player.removeEventListener("playing", playing);
        radioState.audio.switchNoisePlayListener = null;
        updateLoadingReceptionNoise(reception);
        duckReceptionForTuning(radioState.audio.switchNoiseFadeIn);
        $(player)
            .stop(true, false)
            .animate(
                { volume: getRadioTuningVolume() },
                radioState.audio.switchNoiseFadeIn,
                "linear"
            );
        radioState.audio.switchNoiseTimer = setTimeout(function () {
            fadeOutFmTransitionNoise(
                generation,
                radioState.audio.switchNoiseTimeoutFade
            );
        }, radioState.audio.switchNoiseMaxDuration);
    }
    function play() {
        if (!isPending()) {
            return;
        }
        try {
            var promise = player.play();
            if (promise && promise.then) {
                promise.then(playing).catch(function () {});
            }
        } catch (e) {}
    }
    radioState.audio.switchNoisePlayListener = playing;
    player.addEventListener("playing", playing);
    radioState.audio.switchNoiseStartTimer = setTimeout(function () {
        radioState.audio.switchNoiseStartTimer = null;
        play();
    }, 90);
    play();
}

function finishStationSwitch(volume) {
    var session = radioState.audio.radioAudioSession;
    if (!isCurrentRadioAudioSession(session) || session.phase !== "playing") {
        return;
    }
    radioState.audio.whitenoise = isReceptionNoiseEnabled();
    radioState.audio.stationSwitching = false;
    if (radioTuningOutstanding()) {
        setWhitenoise(volume);
        return;
    }
    if (radioState.audio.loadingReception) {
        if (radioState.audio.loadingReception.noise) {
            $(radioState.audio.loadingReception.noise).stop(true, false);
        }
        clearTimeout(radioState.audio.loadingReception.retry);
        radioState.audio.loadingReception = null;
    }
    setWhitenoise(volume);
    preloadStations();
    traceRadioAudio("programme-playing");
}

// Game: ATS and ETS2 | Parameters: url, player | Interface Hls.js
// The player opens the selected stream directly or uses its HLS player for a supported playlist.
function loadStreamNormally(url, player) {
    var session = radioState.audio.radioAudioSession;
    player = player || document.getElementById("player");
    if (
        !isRadioAudioAllowed() ||
        !player ||
        !session ||
        session.url !== url ||
        !attachRadioAudioSession(session, player)
    ) {
        return;
    }
    player.muted = false;
    player.volume = 0;
    armRadioAudioDeadline(session);
    setPlayerCrossOriginForUrl(player, url);
    var cleanUrl = String(url).split(/[?#]/)[0].toLowerCase();
    if (
        /\.m3u8$/.test(cleanUrl) &&
        typeof Hls === "function" &&
        (typeof Hls.isSupported !== "function" || Hls.isSupported())
    ) {
        var hls;
        try {
            hls = new Hls();
            session.hls = hls;
            radioState.audio.hls = hls;
            session.hlsMetadata = window.LocalRadioNowPlaying?.captureHlsMetadata?.(hls, Hls.Events);
            hls.on(Hls.Events.MEDIA_ATTACHED, function () {
                if (
                    !isCurrentRadioAudioSession(session, player) ||
                    session.hls !== hls ||
                    session.hlsSourceLoaded
                ) {
                    return;
                }
                session.hlsSourceLoaded = true;
                hls.loadSource(url);
                requestRadioProgrammePlayback(session, player);
            });
            if (Hls.Events.ERROR) {
                hls.on(Hls.Events.ERROR, function (event, data) {
                    if (!isCurrentRadioAudioSession(session, player)) {
                        return;
                    }
                    if (data && data.fatal) {
                        failRadioAudioSession(session, "hls-fatal", data.response?.code);
                    } else {
                        if (data?.response?.code >= 400) reportRadioStreamTiming(session, "error", null, data.response.code);
                        traceRadioAudio("hls-nonfatal");
                    }
                });
            }
            hls.attachMedia(player);
        } catch (error) {
            failRadioAudioSession(session, "hls-start");
        }
    } else {
        try {
            player.src = url;
            player.load();
            requestRadioProgrammePlayback(session, player);
        } catch (error) {
            failRadioAudioSession(session, "media-start");
        }
    }
}

// ATS and ETS2 | Diagnostics

function reportReceiverEvent(phase,code,session) {
    if (!window.__LR_ENGINE) return;
    reportRadioStreamTiming(session || {requestedAt:performance.now()},phase,code);
}

// File IDs are fixed in StreamDiagnostic. Ignore arbitrary file names and exception messages.
function reportCatalogueEvent(phase, file, http, count, elapsedMs) {
    if (!window.__LR_ENGINE) return;
    window.dispatchEvent(new CustomEvent("localradio-stream-timing", {detail:{
        phase, file, http, count, game:g_game, elapsedMs: Math.max(0,elapsedMs)
    }}));
}

// The bridge accepts only structured fields. No live title or vehicle position is sent.
function reportRadioStreamTiming(session, phase, code, http) {
    if (!window.__LR_ENGINE) return;
    const game=session.game||g_game, media=session.player;
    if (session.station && session.stationRef===undefined) {
        session.stationRef=LRReception.reference(game,session.country,session.station);
        session.sourceIndex=stationSourceIndex(session.station,session.country);
    }
    window.dispatchEvent(new CustomEvent("localradio-stream-timing", { detail: {
        game, stationRef:session.stationRef, index:session.sourceIndex,
        ready:media?.readyState, network:media?.networkState,
        requestId: session.id, phase: phase, elapsedMs: performance.now() - session.requestedAt,
        code: Number.isInteger(code) ? code : null, http: Number.isInteger(http) ? http : null
    }}));
}

// Game: ATS and ETS2 | Interface LocalRadioMain.getAudioEnvironment()
// The diagnostics report audio state and the browser environment to help trace playback issues.
function getRadioAudioEnvironment() {
    function media(node) {
        return node
            ? {
                  volume: Number(node.volume),
                  muted: !!node.muted,
                  paused: !!node.paused,
                  readyState: Number(node.readyState),
                  errorCode: node.error ? node.error.code : null
              }
            : null;
    }
    return {
        revision: "2026-10-31-tuning-bridge-fix",
        nativeBridge: !!window.__LR_ENGINE,
        webView: !!(window.chrome && window.chrome.webview),
        visibility:
            typeof document.visibilityState === "string"
                ? document.visibilityState
                : "unknown",
        programmeLoading: g_programme_loading,
        userPaused: g_reception_user_paused,
        session: radioState.audio.radioAudioSession
            ? radioState.audio.radioAudioSession.phase
            : "none",
        tuningVolume: getRadioTuningVolume(),
        programme: media(document.getElementById("player")),
        fmTuning: media(document.getElementById("switchStation")),
        amTuning: media(g_am_switch_player),
        fmReception: media(document.getElementById("whitenoise")),
        amReception: media(g_am_whitenoise_player)
    };
}

function traceRadioAudio(event, detail) {
    if (!radioState.audio.audioDiagnostics) {
        return;
    }
    var session = radioState.audio.radioAudioSession;
    var entry = {
        time: Date.now(),
        event: event,
        request: session ? session.id : null,
        stationKey: session ? session.key : null,
        detail: detail || null
    };
    radioState.audio.audioDiagnosticEvents.push(entry);
    if (radioState.audio.audioDiagnosticEvents.length > 100) {
        radioState.audio.audioDiagnosticEvents.shift();
    }
    if (typeof console !== "undefined" && console.debug) {
        console.debug("Local Radio audio", entry);
    }
}

function setRadioAudioDiagnostics(enabled) {
    radioState.audio.audioDiagnostics = enabled === true;
    radioState.audio.audioDiagnosticEvents = [];
    return radioState.audio.audioDiagnostics;
}

function getRadioAudioDiagnostics() {
    return radioState.audio.audioDiagnosticEvents.slice();
}

function getRadioReceptionDiagnostics() {
    if (!radioState.audio.audioDiagnostics) {
        return null;
    }
    var station = currentStationRecord();
    var build = radioState.favourites.receptionBuild;
    var signal =
        station && getStoredStationReception(g_current_country, station);
    var hasPosition =
        g_radio_world_ready &&
        build &&
        build.game === g_game &&
        build.catalogue === stations;
    var fields = [
        "band",
        "frequency",
        "callsign",
        "tower",
        "radius",
        "coverage",
        "cities",
        "relative_whitenoise"
    ];
    var detail = {
        game: g_game,
        worldReady: g_radio_world_ready,
        position: hasPosition ? { x: build.x, z: build.z } : null,
        playerCity: hasPosition ? build.city || null : null,
        playerMarket: hasPosition ? build.market || null : null,
        station: station
            ? {
                  name: station.name,
                  callsign: station.callsign || null,
                  frequency: getStationOverlayFrequency(station),
                  market: g_current_country
              }
            : null,
        parameters: {},
        method: null,
        anchorType: null,
        anchor: null,
        fallback: null,
        issues: [],
        available: !!(g_radio_world_ready && signal && signal.available),
        rawWhitenoise: null,
        effectiveWhitenoise:
            signal && isFinite(signal.whitenoise) ? signal.whitenoise : null,
        cochannelInterference: (signal && signal.cochannelInterference) || 0,
        displayedLevel: stationSignalLevel(signal)
    };
    if (!station) {
        detail.issues.push("no-station-selected");
    }
    if (!hasPosition) {
        detail.issues.push("no-live-position");
    }
    if (station) {
        fields.forEach(function (field) {
            detail.parameters[field] = Object.prototype.hasOwnProperty.call(
                station,
                field
            );
        });
    }
    if (station && hasPosition) {
        var tune = getStationTuneInfo(station);
        detail.station.band = getRadioOverlayMetadata().band;
        detail.station.sortFrequency = tune ? tune.frequency : null;
        if (
            station.frequency != null &&
            (detail.station.frequency === null ||
                !tune ||
                tune.frequency !== detail.station.frequency)
        ) {
            detail.issues.push("invalid-frequency-for-band");
        }
        var physical = getStationReception(
            station,
            g_current_country,
            build.x,
            build.z,
            detail
        );
        detail.rawWhitenoise = isFinite(physical.whitenoise)
            ? physical.whitenoise
            : null;
        if (!signal) {
            detail.issues.push("no-reception-for-current-catalogue-entry");
        }
    }
    return detail;
}

function favouriteExclusionDetails(station, area) {
    var filters = currentRadioFilters();
    var entries = filters.excludedStations || filters.blockedStations || [];
    if (!Array.isArray(entries)) {
        return null;
    }
    for (var i = 0; i < entries.length; i++) {
        if (!radioExclusionMatches(entries[i], station, area)) {
            continue;
        }
        var item = entries[i];
        return {
            index: i,
            kind:
                typeof item === "string"
                    ? item === String(station.url || "")
                        ? "url"
                        : item === station.name
                          ? "name"
                          : "area-and-name"
                    : item.url && String(item.url) === String(station.url || "")
                      ? "url-object"
                      : "name-object"
        };
    }
    return null;
}

function favouriteDiagnosticCopy(value) {
    return JSON.parse(
        JSON.stringify(value, function (key, item) {
            return typeof item === "number" && !isFinite(item)
                ? String(item)
                : item;
        })
    );
}

function traceFavouriteSnapshot(stage, data, sequence) {
    if (!radioState.favourites.diagnostics.enabled) {
        return;
    }
    var areas = Object.create(null);
    if (data && typeof data === "object" && !Array.isArray(data)) {
        Object.keys(data).forEach(function (area) {
            var value = data[area];
            if (typeof value === "string") {
                areas[area] = value;
            } else if (Array.isArray(value)) {
                areas[area] = value.slice();
            }
        });
    }
    radioState.favourites.diagnostics.snapshots.push({
        time: Date.now(),
        stage: stage,
        sequence: sequence,
        areas: favouriteDiagnosticCopy(areas)
    });
    if (radioState.favourites.diagnostics.snapshots.length > 20) {
        radioState.favourites.diagnostics.snapshots.shift();
    }
}

function noteFavouriteReceptionBuild(x, z) {
    radioState.favourites.receptionBuild = {
        time: Date.now(),
        game: g_game,
        x: Number(x),
        z: Number(z),
        catalogue: stations,
        receptions: radioState.reception.stationReceptions,
        sources: radioState.reception.stationReceptionSources
    };
}

function setFavouriteDiagnostics(enabled) {
    radioState.favourites.diagnostics = {
        enabled: enabled === true,
        snapshots: [],
        evaluations: [],
        cycles: []
    };
    if (radioState.favourites.diagnostics.enabled) {
        traceFavouriteSnapshot("known-client-snapshot", g_favourites);
    }
    return radioState.favourites.diagnostics.enabled;
}

function getFavouriteDiagnostics() {
    var build = radioState.favourites.receptionBuild;
    return favouriteDiagnosticCopy({
        enabled: radioState.favourites.diagnostics.enabled,
        game: g_game,
        remoteController: !!controlRemote,
        worldReady: g_radio_world_ready,
        receptionBuild: build
            ? {
                  time: build.time,
                  ageMs: Date.now() - build.time,
                  game: build.game,
                  x: build.x,
                  z: build.z,
                  currentCatalogue: build.catalogue === stations,
                  currentReceptions:
                      build.receptions ===
                      radioState.reception.stationReceptions
              }
            : null,
        snapshots: radioState.favourites.diagnostics.snapshots,
        evaluations: radioState.favourites.diagnostics.evaluations,
        cycles: radioState.favourites.diagnostics.cycles
    });
}

function traceFavouriteCycle(choices, selected, reason) {
    if (!radioState.favourites.diagnostics.enabled) {
        return;
    }
    function identity(entry) {
        return {
            area: entry.country,
            index: entry.sourceIndex,
            name: entry.station.name
        };
    }
    radioState.favourites.diagnostics.cycles.push({
        time: Date.now(),
        reason: reason,
        current: { area: g_current_country, index: g_current_station_index },
        ring: choices.map(identity),
        selected: selected ? identity(selected) : null
    });
    if (radioState.favourites.diagnostics.cycles.length > 50) {
        radioState.favourites.diagnostics.cycles.shift();
    }
}

// ATS | Overlay locations, city data and station types

function getAtsOverlayLocation(station, area) {
    if (!station) {
        return "";
    }
    var city = String(
        station.city || area.name || area.name_english || ""
    ).trim();
    var state = getOverlayStateCode(station, area);
    var location = city;
    var cityState = /,\s*([A-Z]{2})$/i.exec(city);
    if (cityState) {
        state = cityState[1].toUpperCase();
        location = city.slice(0, cityState.index) + ", " + state;
    } else if (city && state) {
        location += ", " + state;
    } else if (!city) {
        location = state;
    }
    return location;
}

function getOverlayStateCode(station, area) {
    if (g_game !== "ats") {
        return "";
    }
    var candidates = [station && station.state, area && area.code];
    for (var i = 0; i < candidates.length; i++) {
        var value = candidates[i];
        if (value === null || value === undefined) {
            continue;
        }
        var match = /^(?:us[-_])?([a-z]{2})$/i.exec(String(value).trim());
        if (match) {
            return match[1].toUpperCase();
        }
    }
    return "";
}

function radioCityMultiplier(value) {
    var number = finiteRadioNumber(value);
    return number !== null && number > 0 ? number : 1;
}

// Game: ATS and ETS2 | File: cities-ats.js, cities-ets2.js
// Parameters: country_properties, cities, x, y, z, relative_radius, relative_whitenoise
// The player normalizes ATS city coordinates and reception factors and returns ETS2 rows as supplied.
function getRadioCityRows() {
    var originalRows =
        typeof cities !== "undefined" && Array.isArray(cities) ? cities : null;
    if (g_game !== "ats") {
        return originalRows || [];
    }

    var areas =
        typeof country_properties !== "undefined" &&
        country_properties &&
        typeof country_properties === "object"
            ? country_properties
            : null;
    var extra =
        typeof city_properties !== "undefined" &&
        city_properties &&
        typeof city_properties === "object"
            ? city_properties
            : null;
    if (!areas) {
        return [];
    }

    var staleRows = !!(
        (radioState.telemetry.waitingForSources &&
            radioState.telemetry.previousCities &&
            originalRows === radioState.telemetry.previousCities) ||
        (radioState.reception.radioCityData &&
            radioState.reception.radioCityData.staleRows &&
            radioState.reception.radioCityData.areas === areas &&
            radioState.reception.radioCityData.originalRows === originalRows)
    );
    if (
        radioState.reception.radioCityData &&
        radioState.reception.radioCityData.areas === areas &&
        radioState.reception.radioCityData.originalRows === originalRows &&
        radioState.reception.radioCityData.extra === extra &&
        radioState.reception.radioCityData.staleRows === staleRows
    ) {
        return radioState.reception.radioCityData.rows;
    }

    var result = [];
    var primaryKeys = Object.create(null);
    var cityKeys = Object.keys(areas);
    var warningCount = 0;

    function warn(message) {
        if (
            warningCount++ < 12 &&
            typeof console !== "undefined" &&
            console.warn
        ) {
            console.warn("Local Radio cities-ats.js: " + message);
        }
    }

    for (var c = 0; c < cityKeys.length; c++) {
        var sourceKey = cityKeys[c];
        var area = areas[sourceKey];
        if (!area || typeof area !== "object") {
            continue;
        }
        var hasCoordinates =
            area.x !== undefined ||
            area.y !== undefined ||
            area.z !== undefined;
        if (!hasCoordinates) {
            continue;
        }
        var x = finiteRadioNumber(area.x);
        var y = finiteRadioNumber(area.y);
        var z = finiteRadioNumber(area.z);
        if (x === null || y === null || z === null) {
            warn(
                'Invalid combined XYZ for "' +
                    sourceKey +
                    '"; using a valid legacy row if available.'
            );
            continue;
        }
        var oldSettings = (extra && extra[sourceKey]) || {};
        var cityRadius =
            area.relative_radius !== undefined
                ? 1
                : radioCityMultiplier(oldSettings.relative_radius);
        var cityNoise =
            area.relative_whitenoise !== undefined
                ? radioCityMultiplier(area.relative_whitenoise)
                : radioCityMultiplier(oldSettings.relative_whitenoise);
        result.push({
            country: sourceKey,
            gameName: sourceKey,
            realName: area.name || sourceKey,
            x: x,
            y: y,
            z: z,
            __lrNormalized: true,
            __lrRadiusFactor:
                radioCityMultiplier(area.relative_radius) * cityRadius,
            __lrNoiseFactor: cityNoise
        });
        primaryKeys[String(sourceKey).toLowerCase()] = true;
    }

    if (originalRows && !staleRows) {
        var seen = Object.create(null);
        for (var i = 0; i < originalRows.length; i++) {
            var old = originalRows[i];
            if (!old || typeof old !== "object") {
                continue;
            }
            var market = String(old.country || "").trim();
            var gameCity = String(old.gameName || "").trim();
            if (
                !market ||
                !Object.prototype.hasOwnProperty.call(areas, market)
            ) {
                warn("Unmapped legacy city / radio market at row " + i + ".");
                continue;
            }
            if (
                primaryKeys[market.toLowerCase()] &&
                gameCity.toLowerCase() === market.toLowerCase()
            ) {
                continue;
            }
            var lx = finiteRadioNumber(old.x);
            var ly = finiteRadioNumber(old.y);
            var lz = finiteRadioNumber(old.z);
            if (lx === null || ly === null || lz === null) {
                warn(
                    'Invalid XYZ for legacy city "' +
                        (gameCity || market) +
                        '"; skipped.'
                );
                continue;
            }
            var identity =
                market.toLowerCase() +
                "|" +
                gameCity.toLowerCase() +
                "|" +
                lx +
                "|" +
                ly +
                "|" +
                lz;
            if (seen[identity]) {
                warn(
                    'Duplicate legacy city anchor "' +
                        (gameCity || market) +
                        '"; skipped.'
                );
                continue;
            }
            seen[identity] = true;
            var props = (extra && extra[gameCity]) || {};
            result.push({
                country: market,
                gameName: gameCity,
                realName: old.realName || old.name || gameCity,
                x: lx,
                y: ly,
                z: lz,
                __lrNormalized: true,
                __lrRadiusFactor:
                    radioCityMultiplier(areas[market].relative_radius) *
                    radioCityMultiplier(props.relative_radius),
                __lrNoiseFactor: radioCityMultiplier(props.relative_whitenoise)
            });
        }
    }
    if (!result.length && cityKeys.length) {
        warn(
            "No valid city anchors found; check XYZ fields and the legacy cities list."
        );
    }
    if (warningCount > 12 && typeof console !== "undefined" && console.warn) {
        console.warn(
            "Local Radio cities-ats.js: " +
                (warningCount - 12) +
                " further city-data warnings suppressed."
        );
    }
    radioState.reception.radioCityData = {
        areas: areas,
        originalRows: originalRows,
        extra: extra,
        staleRows: staleRows,
        rows: result
    };
    return result;
}

// Use the same NOAA Weather Radio classification as the ATS filters and dial shortcuts.
function isWxStation(station) {
    return g_game === "ats" && !!station &&
        window.LRPolicy?.atsBand(station, false) === "WX";
}

function isAmStation(station) {
    if (!station || !station.name || isHdSubchannel(station)) {
        return false;
    }
    // Audio and reception follow the same recorded band as the tuning shortcut.
    const recordedBand = window.LRPolicy?.atsBand(station, false);
    if (recordedBand) return recordedBand === "AM";
    var band = String(station.band || "")
        .trim()
        .toUpperCase();
    if (band === "AM") {
        return true;
    }
    if (band === "FM" || band === "HD" || band === "WX" || band === "DAB") {
        return false;
    }

    var name = String(station.name);
    var tokens = name.match(/\d{2,4}(?:[.,]\d+)?/g) || [];

    for (var i = 0; i < tokens.length; i++) {
        var fmToken = String(tokens[i]).replace(",", ".");
        var fm = Number(fmToken);
        if (fm >= 87.5 && fm <= 108.5 && fmToken.indexOf(".") !== -1) {
            return false;
        }
    }

    for (var j = 0; j < tokens.length; j++) {
        var am = Number(String(tokens[j]).replace(",", "."));
        if (am >= 530 && am <= 1710) {
            return true;
        }
    }

    return false;
}

// ATS | AM reception and tuning

// Game: ATS | File: index.html | Parameters: file, #whitenoise
// The player looks beside the FM noise file for AM audio and falls back to the bundled audio folder.
function getAmAudioSource(file) {
    var fm = document.getElementById("whitenoise");
    var child = fm && fm.querySelector("source");
    var source =
        fm && (fm.getAttribute("src") || (child && child.getAttribute("src")));
    if (!source || source === "about:blank") {
        return "lib/audio/" + file;
    }
    var clean = source.split(/[?#]/, 1)[0];
    return (
        clean.slice(0, clean.lastIndexOf("/") + 1) +
        file +
        source.slice(clean.length)
    );
}

function createAmAudioPlayer(id, file, failed, ready) {
    var player = document.createElement("audio");
    player.id = id;
    player.preload = "auto";
    player.loop = true;
    player.autoplay = false;
    player.playsInline = true;
    player.volume = 0;
    player.style.display = "none";
    player.addEventListener("error", function () {
        if (!player._localRadioDisposed) {
            failed(player);
        }
    });
    function confirm() {
        if (!player._localRadioDisposed) {
            ready();
        }
    }
    player.addEventListener("canplay", confirm);
    player.addEventListener("playing", confirm);
    player.src = getAmAudioSource(file);
    document.body.appendChild(player);
    try {
        player.load();
    } catch (e) {}
    return player;
}

function disposeAmAudioPlayer(player) {
    if (!player) {
        return;
    }
    player._localRadioDisposed = true;
    disposeAudioPlayer(player);
}

function ensureAmWhitenoisePlayer() {
    var player = g_am_whitenoise_player;
    if (player && !radioState.am.whitenoiseFailed && !player.error) {
        return player;
    }
    if (!document.body) {
        return null;
    }
    disposeAmAudioPlayer(player);
    radioState.am.whitenoiseFailed = false;
    g_am_whitenoise_player = createAmAudioPlayer(
        "amWhitenoise",
        "am_whitestatic.mp3",
        function () {
            radioState.am.whitenoiseFailed = true;
        },
        function () {
            radioState.am.whitenoiseFailed = false;
        }
    );
    return g_am_whitenoise_player;
}

function ensureAmSwitchPlayer() {
    var player = g_am_switch_player;
    if (player && !radioState.am.switchFailed && !player.error) {
        return player;
    }
    if (!document.body) {
        return null;
    }
    disposeAmAudioPlayer(player);
    radioState.am.switchFailed = false;
    var fallback = false;
    g_am_switch_player = createAmAudioPlayer(
        "amRadioSwitch",
        "am_radio_switch.mp3",
        function (node) {
            if (!fallback) {
                fallback = true;
                try {
                    node.src = getAmAudioSource("am_whitestatic.mp3");
                    node.load();
                    return;
                } catch (e) {}
            }
            radioState.am.switchFailed = true;
        },
        function () {
            radioState.am.switchFailed = false;
        }
    );
    return g_am_switch_player;
}

function detachAmPlayingListener(player) {
    if (player && radioState.am.switchPlayListener) {
        player.removeEventListener("playing", radioState.am.switchPlayListener);
    }
    radioState.am.switchPlayListener = null;
}

function stopAmSwitchPlayer() {
    detachAmPlayingListener(g_am_switch_player);
    silenceTuningPlayer(g_am_switch_player);
}

function startAmTransitionNoise(reception) {
    var player = ensureAmSwitchPlayer();
    if (!player) {
        return;
    }
    var generation = radioState.audio.switchNoiseGeneration;
    var retries = 0;
    radioState.am.switchNoiseActive = true;

    function isPending() {
        return (
            generation === radioState.audio.switchNoiseGeneration &&
            radioState.am.switchNoiseActive &&
            radioState.am.switchStartedAt === null
        );
    }
    function playing() {
        if (player.paused || !isPending()) {
            return;
        }
        radioState.am.switchStartedAt = Date.now();
        radioState.am.switchFailed = false;
        detachAmPlayingListener(player);
        clearTuningTimers();
        updateLoadingReceptionNoise(reception);
        duckReceptionForTuning(radioState.am.switchFadeIn);
        if (g_am_whitenoise_player && !g_am_whitenoise_player.paused) {
            $(g_am_whitenoise_player)
                .stop(true, false)
                .animate({ volume: 0 }, radioState.am.switchFadeIn, "linear");
        }
        $(player)
            .stop(true, false)
            .animate(
                { volume: getRadioTuningVolume() },
                radioState.am.switchFadeIn,
                "linear"
            );
        radioState.audio.switchNoiseTimer = setTimeout(function () {
            if (generation !== radioState.audio.switchNoiseGeneration) {
                return;
            }
            radioState.audio.switchNoiseTimer = null;
            radioState.am.switchNoiseActive = false;
            restoreLoadingReceptionNoise(radioState.am.switchFadeOut);
            $(player)
                .stop(true, false)
                .animate(
                    { volume: 0 },
                    radioState.am.switchFadeOut,
                    "linear",
                    function () {
                        if (
                            generation ===
                            radioState.audio.switchNoiseGeneration
                        ) {
                            silenceTuningPlayer(player);
                        }
                    }
                );
        }, radioState.am.switchNoiseDuration);
    }
    function retry() {
        if (!isPending() || retries++ >= radioState.am.noiseRetryLimit) {
            return;
        }
        radioState.audio.switchNoiseStartTimer = setTimeout(function () {
            radioState.audio.switchNoiseStartTimer = null;
            play();
        }, radioState.am.noiseRetryDelay);
    }
    function play() {
        if (!isPending()) {
            return;
        }
        if (radioState.am.switchFailed || player.error) {
            detachAmPlayingListener(player);
            player = ensureAmSwitchPlayer();
            if (!player) {
                return;
            }
            radioState.am.switchPlayListener = playing;
            player.addEventListener("playing", playing);
        }
        rewindWhenReady(player);
        randomizeAmWhitenoisePosition(player);
        player.muted = false;
        player.volume = 0;
        try {
            var promise = player.play();
            if (promise && promise.then) {
                promise.then(playing).catch(retry);
            } else {
                playing();
            }
        } catch (e) {
            retry();
        }
    }
    radioState.am.switchWaitTimer = setTimeout(function () {
        if (!isPending()) {
            return;
        }
        clearTuningTimers();
        stopAmSwitchPlayer();
        radioState.am.switchNoiseActive = false;
        updateLoadingReceptionNoise(reception);
        if (!radioState.audio.stationSwitching) {
            finishStationSwitch(Number(reception) || 0);
        }
    }, 2000);
    radioState.am.switchPlayListener = playing;
    player.addEventListener("playing", playing);
    play();
}

function randomizeAmWhitenoisePosition(player) {
    if (!player) {
        return;
    }

    var generation = radioState.audio.switchNoiseGeneration;
    function seekRandomly() {
        if (
            player._localRadioDisposed ||
            generation !== radioState.audio.switchNoiseGeneration
        ) {
            return;
        }
        if (isFinite(player.duration) && player.duration > 2) {
            try {
                player.currentTime = Math.random() * (player.duration - 1);
            } catch (e) {}
        }
    }

    if (player.readyState >= 1) {
        seekRandomly();
    } else {
        player.addEventListener("loadedmetadata", seekRandomly, { once: true });
    }
}

function stopAmWhitenoise(keepPlaying) {
    var player = g_am_whitenoise_player;
    if (!player) {
        return;
    }

    $(player).stop(true, false);
    player.volume = 0;

    if (keepPlaying === true && !player.paused && !player.error) {
        return;
    }

    try {
        player.pause();
    } catch (e) {}
}

// Game: ATS | Parameters: volume, programVolume
// The mixer blends AM static and programme audio to reflect the current reception strength.
function setAmReceptionAudio(volume, player, fm, audioLevels, programVolume) {
    stopHdDropouts();
    stopFmFades(false);
    if (player) {
        player.muted = false;
    }
    if (fm) {
        fm.volume = 0;
        try {
            fm.pause();
        } catch (e) {}
    }
    var am = ensureAmWhitenoisePlayer();
    if (radioState.audio.whitenoise && am && !radioState.am.whitenoiseFailed) {
        radioState.am.programVolume = audioLevels.program;
        radioState.am.noiseVolume = audioLevels.noise;
        if (!radioState.am.switchNoiseActive && !radioState.am.fadeActive) {
            am.volume = radioState.am.noiseVolume;
        }
        if (am.paused) {
            randomizeAmWhitenoisePosition(am);
            try {
                var p = am.play();
                if (p && p.catch) {
                    p.catch(function () {});
                }
            } catch (e) {}
        }
        if (player && !radioState.am.fadeActive) {
            player.volume = radioState.am.programVolume;
        }
        updateAmFades(volume);
        setRadioStatus("analogue-level", {
            band: "AM",
            noise: radioState.am.noiseVolume.toFixed(2),
            level: calculateReception(volume)
        });
    } else {
        stopAmFades(false);
        stopAmWhitenoise();
        if (player) {
            player.volume = programVolume;
        }
    }
}

function getAmFadeSettings(level) {
    // Keep audible AM modulation, with gentler dips and less static boost
    // while the station is still readable. Deep fades belong at the fringe.
    switch (level) {
        case 3:
            return [12000, 22000, 350, 900, 0.88, 0.97, 1.02, 1.08];
        case 2:
            return [6000, 12000, 550, 1300, 0.80, 0.94, 1.04, 1.10];
        case 1:
            return [4000, 9200, 800, 1900, 0.55, 0.80, 1.08, 1.18];
        case 0:
            return [2200, 5400, 1000, 2500, 0.24, 0.53, 1.12, 1.24];
    }
    return null;
}

function stopAmFades(restore) {
    clearTimeout(radioState.am.fadeTimer);
    clearTimeout(radioState.am.restoreTimer);
    radioState.am.fadeTimer = radioState.am.restoreTimer = null;
    radioState.am.fadeActive = false;
    radioState.am.fadeLevel = 5;
    radioState.am.fadeSettings = null;
    if (
        restore !== false &&
        !radioState.audio.stationSwitching &&
        g_game === "ats" &&
        isAmStation(currentStationRecord())
    ) {
        var player = document.getElementById("player");
        if (player) {
            $(player).stop(true, false);
            player.volume = radioState.am.programVolume;
        }
        if (g_am_whitenoise_player && !radioState.am.switchNoiseActive) {
            $(g_am_whitenoise_player).stop(true, false);
            g_am_whitenoise_player.volume = radioState.am.noiseVolume;
        }
    }
}

function scheduleNextAmFade() {
    if (
        !radioState.am.fadeSettings ||
        radioState.am.fadeTimer !== null ||
        radioState.am.restoreTimer !== null
    ) {
        return;
    }
    var s = radioState.am.fadeSettings;
    var delay = s[0] + Math.random() * (s[1] - s[0]);
    if (radioState.am.fadeLevel <= 2 && radioState.telemetry.playerMoving) {
        delay = Math.max(s[3], LRReception.atsFadeDelay(delay, radioState.telemetry.atsMapScale));
    }
    radioState.am.fadeTimer = setTimeout(
        function () {
            radioState.am.fadeTimer = null;
            var p = document.getElementById("player");
            var n = g_am_whitenoise_player;
            if (
                g_game !== "ats" ||
                !isAmStation(currentStationRecord()) ||
                !radioState.am.fadeSettings
            ) {
                return;
            }
            if (
                !p ||
                p.paused ||
                radioState.audio.stationSwitching ||
                !radioState.audio.whitenoise ||
                radioState.am.switchNoiseActive
            ) {
                scheduleNextAmFade();
                return;
            }
            s = radioState.am.fadeSettings;
            var between = function (a, b) {
                return a + Math.random() * (b - a);
            };
            radioState.am.fadeActive = true;
            $(p)
                .stop(true, false)
                .animate(
                    {
                        volume:
                            radioState.am.programVolume * between(s[4], s[5])
                    },
                    180
                );
            if (n && !radioState.am.whitenoiseFailed) {
                $(n)
                    .stop(true, false)
                    .animate(
                        {
                            volume: Math.min(
                                Number(g_volume),
                                radioState.am.noiseVolume * between(s[6], s[7])
                            )
                        },
                        180
                    );
            }
            radioState.am.restoreTimer = setTimeout(
                function () {
                    radioState.am.restoreTimer = null;
                    if (
                        radioState.audio.stationSwitching ||
                        g_game !== "ats" ||
                        !isAmStation(currentStationRecord())
                    ) {
                        radioState.am.fadeActive = false;
                        return;
                    }
                    $(p)
                        .stop(true, false)
                        .animate({ volume: radioState.am.programVolume }, 320);
                    if (n && !radioState.am.whitenoiseFailed) {
                        $(n)
                            .stop(true, false)
                            .animate(
                                { volume: radioState.am.noiseVolume },
                                320
                            );
                    }
                    radioState.am.fadeActive = false;
                    scheduleNextAmFade();
                },
                between(s[2], s[3])
            );
        },
        delay
    );
}

function updateAmFades(reception) {
    var level = Number(calculateReception(reception));
    if (level >= 4) {
        stopAmFades(true);
        return;
    }
    if (level !== radioState.am.fadeLevel) {
        stopAmFades(true);
        radioState.am.fadeLevel = level;
    }
    radioState.am.fadeSettings = getAmFadeSettings(level);
    scheduleNextAmFade();
}

// ATS | HD reception

// Game: ATS | File: stations-america.js | Parameters: station.name
// The player reads the HD suffix to identify subchannels that use separate range and dropout rules.
function getHdSubchannelNumber(station) {
    return isWxStation(station) ? 0 : LRReception.channel(station);
}

function getOverlayHdChannel(station) {
    if (g_game !== "ats") {
        return 0;
    }
    var channel = getHdSubchannelNumber(station);
    return channel >= 2 && channel <= 4 ? channel : 0;
}

function isHdSubchannel(station) {
    return getHdSubchannelNumber(station) >= 2;
}

function setHdReceptionAudio(station, volume, player, fm, programVolume) {
    stopFmFades(false);
    stopAmFades(false);
    stopAmWhitenoise();
    if (fm) {
        fm.volume = 0;
    }
    if (player) {
        player.volume = programVolume;
    }
    var hdSignal = getStoredStationReception(g_current_country, station);
    if (hdSignal && !hdSignal.available && !g_show_all) {
        stopHdDropouts();
        if (player) {
            player.muted = true;
        }
        setRadioStatus("digital-signal-lost", { band: "HD" });
        return;
    }
    if (player && radioState.hd.restoreTimer === null) {
        player.muted = false;
    }
    updateHdDropouts(volume);
    setRadioStatus("digital-level", {
        band: "HD",
        noise: Number(volume).toFixed(2)
    });
}

function stopHdDropouts() {
    var active =
        radioState.hd.dropoutTimer !== null ||
        radioState.hd.restoreTimer !== null ||
        radioState.hd.dropoutSettings !== null;
    clearTimeout(radioState.hd.dropoutTimer);
    clearTimeout(radioState.hd.restoreTimer);
    radioState.hd.dropoutTimer = null;
    radioState.hd.dropoutWait = null;
    radioState.hd.restoreTimer = null;
    radioState.hd.dropoutSettings = null;
    var player = document.getElementById("player");
    if (player && active) {
        player.muted = false;
    }
}

function scheduleNextHdDropout(previousWait) {
    if (
        !radioState.hd.dropoutSettings ||
        radioState.hd.dropoutTimer !== null ||
        radioState.hd.restoreTimer !== null
    ) {
        return;
    }
    var player = document.getElementById("player");
    if (!player) {
        return;
    }
    var settings = radioState.hd.dropoutSettings;
    const now = performance.now();
    const variation = previousWait?.variation ?? Math.random();
    const elapsed = previousWait ? Math.min(1, (now - previousWait.started) / previousWait.duration) : 0;
    const delay = settings.minDelay + variation * (settings.maxDelay - settings.minDelay);
    radioState.hd.dropoutWait = {started: now - elapsed * delay, duration: delay, variation};
    radioState.hd.dropoutTimer = setTimeout(function () {
        radioState.hd.dropoutTimer = null;
        radioState.hd.dropoutWait = null;
        var station = currentStationRecord();
        if (!isHdSubchannel(station) || !radioState.hd.dropoutSettings) {
            stopHdDropouts();
            return;
        }
        if (player.paused) {
            scheduleNextHdDropout();
            return;
        }
        settings = radioState.hd.dropoutSettings;
        var duration =
            settings.minDuration +
            Math.random() * (settings.maxDuration - settings.minDuration);
        player.muted = true;
        radioState.hd.restoreTimer = setTimeout(function () {
            radioState.hd.restoreTimer = null;
            player.muted = false;
            scheduleNextHdDropout();
        }, duration);
    }, delay * (1 - elapsed));
}

// Game: ATS | Parameters: reception
// The player updates the simulated HD interruptions as the station's reception changes.
function updateHdDropouts(reception) {
    const hd = radioState.hd;
    const settings = LRReception.dropouts(Number(reception), radioState.telemetry.atsMapScale);
    if (!settings) {
        stopHdDropouts();
        return;
    }
    const previous = hd.dropoutSettings;
    hd.dropoutSettings = settings;
    let previousWait;
    // Keep progress when the truck enters a different scale or reception changes within the same bar.
    if (hd.dropoutTimer !== null &&
        (previous.minDelay !== settings.minDelay || previous.maxDelay !== settings.maxDelay)) {
        previousWait = hd.dropoutWait;
        clearTimeout(hd.dropoutTimer);
        hd.dropoutTimer = null;
    }
    scheduleNextHdDropout(previousWait);
}

// ATS and ETS2 | Stream preloading

function preloadStreamProvider(url) {
    const destinations = preloadRuleCandidates(url);
    return ["streamtheworld.com", "amperwave.net"].find(domain =>
        destinations.some(candidate => candidate.host === domain || candidate.host.endsWith("." + domain))) || "";
}

function isStreamTheWorldUrl(url) {
    return preloadStreamProvider(url) === "streamtheworld.com";
}

function parsePreloadUrl(value) {
    if (
        typeof value !== "string" ||
        !/^https?:\/\/[^/?#@\s\\]+(?:[/?#]|$)/i.test(value)
    ) {
        return null;
    }
    try {
        var url = new URL(value);
        return url.username || url.password ? null : url;
    } catch (e) {
        return null;
    }
}

// Game: ATS and ETS2 | File: stations-america.js, stations-europe.js | Parameters: url
// The player collects the connection URL and embedded HTTP destinations for preload matching.
function preloadRuleCandidates(url) {
    var pending = [url];
    var seen = new Set();
    var candidates = [];
    for (var i = 0; i < pending.length; i++) {
        var value = pending[i];
        var parsed = parsePreloadUrl(value);
        if (!parsed || seen.has(value)) {
            continue;
        }
        seen.add(value);
        candidates.push({
            url: value.toLowerCase(),
            host: parsed.hostname.toLowerCase(),
            path: parsed.pathname.toLowerCase()
        });

        if (!parsed.search) {
            continue;
        }
        for (var part of parsed.search.slice(1).split("&")) {
            if (pending.length >= 24) {
                break;
            }
            var target = part.slice(part.indexOf("=") + 1);
            for (var depth = 0; depth < 3; depth++) {
                if (/^https?:\/\//i.test(target)) {
                    pending.push(target);
                    break;
                }
                try {
                    var decoded = decodeURIComponent(target);
                    if (decoded === target) {
                        break;
                    }
                    target = decoded;
                } catch (e) {
                    break;
                }
            }
        }
    }
    return candidates;
}

function matchesPreloadPattern(value, parts) {
    if (parts.length === 1) {
        return value === parts[0];
    }
    var last = parts.length - 1;
    var end = value.length - parts[last].length;
    var offset = parts[0].length;
    if (
        end < offset ||
        !value.startsWith(parts[0]) ||
        !value.endsWith(parts[last])
    ) {
        return false;
    }
    for (var i = 1; i < last; i++) {
        var position = value.indexOf(parts[i], offset);
        if (position === -1 || position + parts[i].length > end) {
            return false;
        }
        offset = position + parts[i].length;
    }
    return true;
}

// Game: ATS and ETS2 | File: stations-america.js, stations-europe.js | Parameters: url, g_preload_url_rules
// The player matches stream URLs against preload rules and leaves HLS playlists for direct playback.
function isPreloadUrl(url) {
    if (
        typeof url !== "string" ||
        !Array.isArray(g_preload_url_rules) ||
        !g_preload_url_rules.length
    ) {
        return false;
    }
    var decoded = url;
    for (var depth = 0; depth < 4; depth++) {
        if (decoded.toLowerCase().includes(".m3u8")) {
            return false;
        }
        try {
            var next = decodeURIComponent(decoded);
            if (decoded === next) {
                break;
            }
            decoded = next;
        } catch (e) {
            break;
        }
    }

    var candidates = preloadRuleCandidates(url);
    return g_preload_url_rules.some(function (rule) {
        var pattern = typeof rule === "string" ? rule.trim().toLowerCase() : "";
        if (!pattern) {
            return false;
        }
        if (pattern.startsWith(".")) {
            return candidates.some(function (candidate) {
                return candidate.path.endsWith(pattern);
            });
        }

        var field = pattern.includes("://")
            ? "url"
            : pattern.startsWith("/")
              ? "path"
              : "host";
        var parts = pattern.split("*");
        return candidates.some(function (candidate) {
            return matchesPreloadPattern(candidate[field], parts);
        });
    });
}

function preloadOrigin(url) {
    var parsed = parsePreloadUrl(url);
    return parsed ? parsed.origin : "";
}

function sharesPreloadOrigin(url, otherUrl) {
    if (preloadOrigin(url) !== preloadOrigin(otherUrl)) return false;
    // A shared relay can serve both known providers. Give each its own slot,
    // while keeping the existing connection limits for other relay traffic.
    const provider = preloadStreamProvider(url);
    const otherProvider = preloadStreamProvider(otherUrl);
    return !provider || !otherProvider || provider === otherProvider;
}

function canPreloadOrigin(url) {
    var origin = preloadOrigin(url);
    var streamTheWorld = isStreamTheWorldUrl(url);
    if (
        !origin ||
        sharesPreloadOrigin(url, g_current_url) ||
        (streamTheWorld && isStreamTheWorldUrl(g_current_url))
    ) {
        return false;
    }
    var limit = origin.startsWith("http:") ? 1 : 2;
    var used = 0;
    for (var warmUrl of Object.keys(radioState.preload.pool)) {
        if (streamTheWorld && isStreamTheWorldUrl(warmUrl)) {
            return false;
        }
        if (sharesPreloadOrigin(url, warmUrl) && ++used >= limit) {
            return false;
        }
    }
    return true;
}

function removeConflictingPreloads(url) {
    var origin = preloadOrigin(url);
    if (!origin) {
        return;
    }
    var streamTheWorld = isStreamTheWorldUrl(url);
    Object.keys(radioState.preload.pool).forEach(function (warmUrl) {
        if (
            sharesPreloadOrigin(url, warmUrl) ||
            (streamTheWorld && isStreamTheWorldUrl(warmUrl))
        ) {
            removePreloadedStream(warmUrl);
        }
    });
}

function releasePreloadsForPlayback(url) {
    clearTimeout(radioState.preload.fillTimer);
    radioState.preload.fillTimer = null;
    removeConflictingPreloads(url);
}

function countPreloadedPlayers() {
    return Object.keys(radioState.preload.pool).length;
}

function removePreloadedStream(url, stopAudio) {
    var preload = radioState.preload.pool[url];
    if (!preload) {
        return;
    }
    delete radioState.preload.pool[url];
    if (stopAudio !== false) {
        disposeAudioPlayer(preload.audio);
    }
}

function createPreloadedStream(url) {
    if (
        !url ||
        url === g_current_url ||
        radioState.preload.pool[url] ||
        countPreloadedPlayers() >= radioState.preload.limit ||
        !canPreloadOrigin(url)
    ) {
        return false;
    }
    var now = Date.now();
    if (
        now - (radioState.preload.lastAttempt[url] || 0) <
        radioState.preload.cooldown
    ) {
        return false;
    }

    var original = document.getElementById("player");
    var audio = original
        ? original.cloneNode(false)
        : document.createElement("audio");
    audio.removeAttribute("id");
    audio.removeAttribute("src");
    audio.style.display = "none";
    audio.muted = true;
    audio.volume = 0;
    audio.preload = "auto";
    audio.autoplay = false;
    audio.playsInline = true;
    setPlayerCrossOriginForUrl(audio, url);
    audio.src = url;

    var preload = {
        audio: audio,
        playing: false,
        failed: false,
        lastNeeded: now,
        createdAt: now
    };
    radioState.preload.pool[url] = preload;
    function fail() {
        preload.failed = true;
        radioState.preload.lastAttempt[url] = Date.now();
    }
    audio.addEventListener("playing", function () {
        preload.playing = true;
    });
    audio.addEventListener("waiting", function () {
        preload.playing = false;
    });
    audio.addEventListener("stalled", function () {
        if (audio.readyState < 3) {
            preload.playing = false;
        }
    });
    audio.addEventListener("error", fail);
    document.body.appendChild(audio);
    try {
        audio.load();
        var play = audio.play();
        if (play && play.catch) {
            play.catch(fail);
        }
    } catch (e) {
        fail();
    }
    return true;
}

function isPreloadReady(preload) {
    return !!(
        preload &&
        !preload.failed &&
        preload.audio &&
        preload.playing === true &&
        !preload.audio.paused &&
        preload.audio.readyState >= 2
    );
}

// Game: ATS and ETS2 | File: config.js, stations-america.js, stations-europe.js
// Parameters: preload.enabled, preload.limit, preload.early-radius-factor, url
// The player prepares eligible nearby streams in favourite and signal order for faster tuning.
function preloadStations() {
    if (
        !g_radio_world_ready ||
        controlRemote ||
        !isPreloadEnabled() ||
        radioState.preload.limit === 0
    ) {
        clearPreloadPool();
        return;
    }
    if (radioState.audio.stationSwitching) {
        return;
    }
    var now = Date.now();
    var choices = [];
    Object.keys(radioState.reception.stationReceptions).forEach(
        function (country) {
            var list = stations[country] || [];
            list.forEach(function (station, index) {
                var signal = getIndexedStationReception(
                    country,
                    index,
                    station
                );
                if (
                    !signal ||
                    !signal.preloadEarlyAvailable ||
                    !isReceptionAllowed(signal) ||
                    station.url === g_current_url ||
                    !isPreloadUrl(station.url) ||
                    !isStationAllowed(station, country)
                ) {
                    return;
                }
                choices.push({
                    url: station.url,
                    volume: signal.preloadNoise,
                    early: !signal.preloadAvailable,
                    favourite: isFavouriteStation(country, station)
                });
            });
        }
    );
    choices.sort(function (a, b) {
        return (
            Number(b.favourite) - Number(a.favourite) ||
            Number(a.early) - Number(b.early) ||
            a.volume - b.volume
        );
    });
    var distinct = new Set(
        choices.map(function (choice) {
            return choice.url;
        })
    );
    var preferred;
    if (!isStreamTheWorldUrl(g_current_url)) {
        var streamTheWorld = Array.from(distinct).filter(isStreamTheWorldUrl);
        preferred =
            streamTheWorld.find(function (url) {
                return (
                    radioState.preload.pool[url] &&
                    !radioState.preload.pool[url].failed
                );
            }) ||
            streamTheWorld.find(function (url) {
                return (
                    now - (radioState.preload.lastAttempt[url] || 0) >=
                    radioState.preload.cooldown
                );
            });
    }
    var urls = Array.from(distinct).filter(function (url) {
        return !isStreamTheWorldUrl(url);
    });
    if (preferred) {
        urls.unshift(preferred);
    }
    urls = urls.slice(0, radioState.preload.limit);
    var desired = new Set(urls);
    Object.keys(radioState.preload.pool).forEach(function (url) {
        var warm = radioState.preload.pool[url];
        if (
            warm.failed ||
            (now - warm.createdAt >= radioState.preload.readyTimeout &&
                !isPreloadReady(warm))
        ) {
            radioState.preload.lastAttempt[url] = now;
            removePreloadedStream(url);
        } else if (desired.has(url)) {
            warm.lastNeeded = now;
        } else if (
            now - warm.lastNeeded >= radioState.preload.gracePeriod ||
            countPreloadedPlayers() >= radioState.preload.limit
        ) {
            removePreloadedStream(url);
        }
    });

    if (now - radioState.preload.lastStart < radioState.preload.startInterval) {
        return;
    }
    if (
        preferred &&
        !radioState.preload.pool[preferred] &&
        !sharesPreloadOrigin(preferred, g_current_url)
    ) {
        removeConflictingPreloads(preferred);
    }

    for (
        var i = 0;
        i < urls.length && countPreloadedPlayers() < radioState.preload.limit;
        i++
    ) {
        if (createPreloadedStream(urls[i])) {
            radioState.preload.lastStart = now;
            if (i + 1 < urls.length && radioState.preload.fillTimer === null) {
                radioState.preload.fillTimer = setTimeout(function () {
                    radioState.preload.fillTimer = null;
                    preloadStations();
                }, radioState.preload.startInterval);
            }
            break;
        }
    }
}

function takePreloadedStream(url) {
    var preload = radioState.preload.pool[url];
    var ready = isPreloadReady(preload);
    removePreloadedStream(url, !ready);
    return ready ? preload : null;
}

// Game: ATS and ETS2 | Parameters: preload, onReady, onFallback
// The player adopts a ready preload or opens a new connection to complete the station change.
function activatePreloadedStream(preload, onReady, onFallback) {
    var owner = radioState.audio.radioAudioSession;
    var oldPlayer = document.getElementById("player");
    var player = preload && preload.audio;
    if (!player || !oldPlayer || !oldPlayer.parentNode) {
        if (player) {
            disposeAudioPlayer(player);
        }
        if (isCurrentRadioAudioSession(owner)) {
            onFallback(oldPlayer);
        }
        return;
    }

    var finished = false;
    var timeout;
    function cleanup() {
        if (finished) {
            return false;
        }
        finished = true;
        clearTimeout(timeout);
        if (radioState.audio.pendingPreloadCancel === cancel) {
            radioState.audio.pendingPreloadCancel = null;
        }
        player.removeEventListener("playing", ready);
        player.removeEventListener("canplay", ready);
        return true;
    }
    function cancel() {
        if (!cleanup()) {
            return;
        }
        disposeAudioPlayer(player);
        traceRadioAudio("stale-preload-discarded");
    }
    function fallback() {
        if (!cleanup()) {
            return;
        }
        disposeAudioPlayer(player);
        if (isCurrentRadioAudioSession(owner, oldPlayer)) {
            onFallback(oldPlayer);
        }
    }
    function ready() {
        if (finished || !isPreloadReady(preload)) {
            return;
        }
        if (
            !isCurrentRadioAudioSession(owner, oldPlayer) ||
            !oldPlayer.parentNode
        ) {
            cancel();
            return;
        }
        cleanup();
        if (radioState.audio.hls) {
            try {
                radioState.audio.hls.stopLoad();
            } catch (e) {}
            try {
                radioState.audio.hls.destroy();
            } catch (e) {}
            radioState.audio.hls = null;
        }

        $(oldPlayer).stop(true, false);
        var style = oldPlayer.getAttribute("style");
        if (style === null) {
            player.removeAttribute("style");
        } else {
            player.setAttribute("style", style);
        }
        player.id = "player";
        oldPlayer.parentNode.replaceChild(player, oldPlayer);
        disposeAudioPlayer(oldPlayer);
        onReady(player);
    }
    radioState.audio.pendingPreloadCancel = cancel;
    player.muted = false;
    player.volume = 0;
    if (isPreloadReady(preload)) {
        ready();
        return;
    }
    player.addEventListener("playing", ready);
    player.addEventListener("canplay", ready);
    timeout = setTimeout(fallback, radioState.preload.activationTimeout);
    try {
        var play = player.play();
        if (play && play.catch) {
            play.catch(fallback);
        }
    } catch (e) {
        fallback();
    }
}

function clearPreloadPool() {
    clearTimeout(radioState.preload.fillTimer);
    radioState.preload.fillTimer = null;
    Object.keys(radioState.preload.pool).forEach(function (url) {
        removePreloadedStream(url);
    });
}

// ETS2 | Reception and DAB+

// Game: ETS2 | File: stations-europe.js
// The player selects the strongest legacy market and prefers its first receivable favourite.
function getEts2LegacyAreaChoice() {
    var best = null;
    var areas = Object.keys(radioState.reception.ets2LegacyAreas);
    for (var a = 0; a < areas.length; a++) {
        var country = areas[a];
        var list =
            (typeof stations !== "undefined" &&
                stations &&
                stations[country]) ||
            [];
        var names = getFavouriteNames(country);
        var chosen = null;
        var rank = Infinity;
        for (var i = 0; i < list.length; i++) {
            var station = list[i];
            var signal = getIndexedStationReception(country, i, station);
            if (
                !station?.url || !isEts2LegacyStation(station) ||
                !signal ||
                !signal.available ||
                !isReceptionAllowed(signal) ||
                !isStationAllowed(station, country)
            ) {
                continue;
            }
            var index = names.indexOf(station.name);
            var nextRank = index < 0 ? Infinity : index;
            if (!chosen || nextRank < rank) {
                rank = nextRank;
                chosen = {
                    station: station,
                    country: country,
                    sourceIndex: i,
                    url: station.url,
                    volume: signal.whitenoise
                };
            }
        }
        if (chosen && (!best || chosen.volume <= best.volume)) {
            best = chosen;
        }
    }
    return best;
}

// Game: ETS2 | File: stations-europe.js | Parameters: band, dab
// The player reads the declared band to choose between band-specific and legacy reception.
function getEts2ExplicitBand(station) {
    if (!station) {
        return null;
    }
    var band = String(station.band == null ? "" : station.band)
        .trim()
        .toLowerCase();
    if (band === "dab" || band === "dab+") {
        return "dab";
    }
    if (band === "fm" || band === "am") {
        return band;
    }
    return station.dab === true ? "dab" : null;
}

function isEts2LegacyStation(station) {
    return (
        g_game === "ets2" && !!station && getEts2ExplicitBand(station) === null
    );
}

function isEts2DabStation(station) {
    return g_game === "ets2" && getEts2ExplicitBand(station) === "dab";
}

// The ETS2 mixer uses signal strength to add static and fade very weak reception.
function setEts2ReceptionAudio(levels, player, fm, programVolume) {
    stopHdDropouts();
    stopFmFades(false);
    stopAmFades(false);
    stopAmWhitenoise();
    var legacyLevel = levels.noise;
    if (player) {
        player.muted = false;
    }
    if (radioState.audio.whitenoise) {
        if (fm) {
            fm.volume = legacyLevel;
            if (fm.paused) {
                try {
                    var legacyPlay = fm.play();
                    if (legacyPlay && legacyPlay.catch) {
                        legacyPlay.catch(function () {});
                    }
                } catch (e) {}
            }
        }
        // Preserve the 4.1.0-style fluctuations without ever boosting a weak
        // signal above the programme level heard at the same point on the map.
        var legacyProgram = levels.program;
        if (player && legacyLevel > 0.5 * programVolume) {
            player.volume = Math.min(player.volume, levels.program);
            legacyProgram = Math.max(0, Math.min(levels.program,
                player.volume + ((Math.random() - 0.45) * levels.program) / 2));
            $(player)
                .stop(true, false)
                .animate({ volume: legacyProgram }, 1000, "swing");
        } else if (player) {
            $(player).stop(true, false);
            player.volume = legacyProgram;
        }
        setRadioStatus("legacy-level", {
            noise: legacyLevel.toFixed(2),
            programme: legacyProgram.toFixed(2)
        });
    } else {
        if (fm) {
            fm.volume = 0;
        }
        if (player) {
            $(player).stop(true, false);
            player.volume = programVolume;
        }
    }
}

// ETS2 | Overlay locations

function getEts2OverlayMarketLabel(value, areaKey) {
    var label = String(value || "").trim();
    if (
        String(areaKey || "").toLowerCase() === "spain-madrid" &&
        /^(?:España|Spain)\s*\[Madrid\]$/i.test(label)
    ) {
        return "Madrid";
    }
    return getOverlayAreaLabel(label);
}

function ets2OverlayHasNonLatinLetters(value) {
    return Array.from(String(value || "")).some(function (character) {
        return /\p{L}/u.test(character) && !/\p{Script=Latin}/u.test(character);
    });
}

// Game: ETS2 | File: LocalRadioNG.exe | Parameters: g_language
// The overlay uses the selected language and writing system to choose readable place names.
function getEts2OverlayLocale() {
    var raw = normalizeRadioLanguage(g_language) || "en-GB";
    if (
        radioState.overlay.ets2OverlayLocaleCache &&
        radioState.overlay.ets2OverlayLocaleCache.raw === raw
    ) {
        return radioState.overlay.ets2OverlayLocaleCache;
    }
    var tag = "en-GB";
    var language = "en";
    var script = "Latn";
    try {
        var locale = new Intl.Locale(raw);
        tag = locale.baseName;
        language = locale.language;
        script = locale.maximize().script || "Latn";
    } catch (e) {
        var match = /^([a-z]{2,3})(?:-([a-z]{4}))?(?:-[a-z0-9]{2,8})*$/i.exec(
            raw
        );
        if (match && typeof Intl !== "undefined") {
            language = match[1].toLowerCase();
            tag = raw;
            var scripts = {
                el: "Grek",
                ru: "Cyrl",
                uk: "Cyrl",
                bg: "Cyrl",
                be: "Cyrl",
                mk: "Cyrl",
                sr: "Cyrl",
                ar: "Arab",
                fa: "Arab",
                ur: "Arab",
                he: "Hebr",
                iw: "Hebr",
                ka: "Geor",
                hy: "Armn",
                zh: "Hans",
                ja: "Jpan",
                ko: "Kore",
                hi: "Deva",
                th: "Thai",
                bn: "Beng",
                ne: "Deva",
                ta: "Taml",
                te: "Telu",
                am: "Ethi",
                mn: "Cyrl",
                kk: "Cyrl",
                ky: "Cyrl"
            };
            script = match[2]
                ? match[2][0].toUpperCase() + match[2].slice(1).toLowerCase()
                : scripts[language] || "Latn";
        }
    }

    var composite = {
        Jpan: ["Hani", "Hira", "Kana"],
        Kore: ["Hang", "Hani"],
        Hans: ["Hani"],
        Hant: ["Hani"],
        Hanb: ["Hani", "Bopo"],
        Hrkt: ["Hira", "Kana"]
    };
    var members = composite[script] || [script];
    var matcher = null;
    try {
        matcher = new RegExp(
            members
                .map(function (member) {
                    return "\\p{Script_Extensions=" + member + "}";
                })
                .join("|"),
            "u"
        );
    } catch (e) {}
    var displayNames = null;
    var englishNames = null;
    try {
        displayNames = new Intl.DisplayNames([tag], {
            type: "region",
            fallback: "none"
        });
        englishNames = new Intl.DisplayNames(["en"], {
            type: "region",
            fallback: "none"
        });
    } catch (e) {}
    radioState.overlay.ets2OverlayLocaleCache = {
        raw: raw,
        tag: tag,
        language: language,
        script: script,
        matcher: matcher,
        displayNames: displayNames,
        englishNames: englishNames
    };
    return radioState.overlay.ets2OverlayLocaleCache;
}

function ets2OverlayMatchesLocaleScript(value, locale) {
    var letters = Array.from(String(value || "")).filter(function (character) {
        return /\p{L}/u.test(character) && !/\p{Script=Latin}/u.test(character);
    });
    return (
        letters.length > 0 &&
        !!locale.matcher &&
        letters.every(function (character) {
            return locale.matcher.test(character);
        })
    );
}

function getEts2OverlayTranslation(translations, locale) {
    if (!translations || typeof translations !== "object") {
        return "";
    }
    var keys = [
        locale.tag,
        locale.language + "-" + locale.script,
        locale.language
    ];
    var own = Object.keys(translations);
    for (var i = 0; i < keys.length; i++) {
        var key = own.find(function (candidate) {
            return (
                candidate.replace(/_/g, "-").toLowerCase() ===
                keys[i].toLowerCase()
            );
        });
        if (
            key !== undefined &&
            typeof translations[key] === "string" &&
            translations[key].trim()
        ) {
            return translations[key].trim();
        }
    }
    return "";
}

function getEts2OverlayCountryTranslation(english, area, locale) {
    var code = String(area.code || "")
        .trim()
        .toUpperCase();
    if (!/^[A-Z]{2}$/.test(code) || !locale.displayNames) {
        return "";
    }
    var isCountry = false;
    try {
        var countryEnglish =
            locale.englishNames && locale.englishNames.of(code);
        if (
            countryEnglish &&
            String(english || "").toLowerCase() === countryEnglish.toLowerCase()
        ) {
            isCountry = true;
        }
        return isCountry ? locale.displayNames.of(code) || "" : "";
    } catch (e) {
        return "";
    }
}

function formatOverlayLocalizedLabel(primary, candidates, locale) {
    if (
        !ets2OverlayHasNonLatinLetters(primary) ||
        ets2OverlayMatchesLocaleScript(primary, locale)
    ) {
        return primary;
    }
    for (var i = 0; i < candidates.length; i++) {
        var addition = String(candidates[i] || "").trim();
        if (
            !addition ||
            !/\p{L}/u.test(addition) ||
            addition.toLowerCase() === primary.toLowerCase()
        ) {
            continue;
        }
        if (
            ets2OverlayHasNonLatinLetters(addition) &&
            !ets2OverlayMatchesLocaleScript(addition, locale)
        ) {
            continue;
        }
        if (
            primary
                .toLowerCase()
                .indexOf("(" + addition.toLowerCase() + ")") !== -1
        ) {
            return primary;
        }

        if (/\([^()]*\p{Script=Latin}[^()]*\)\s*$/u.test(primary)) {
            return primary;
        }
        return primary + " (" + addition + ")";
    }
    return primary;
}

// Station names use the same language and script preferences as place names.
function getLocalizedOverlayStationName(station, name) {
    if (!station || !ets2OverlayHasNonLatinLetters(name)) return name;
    var locale = getEts2OverlayLocale();
    if (ets2OverlayMatchesLocaleScript(name, locale)) return name;
    return formatOverlayLocalizedLabel(name, [
        getEts2OverlayTranslation(station.name_translations || station.nameTranslations, locale),
        station.name_latin || station.nameLatin,
        station.name_english || station.nameEnglish
    ], locale);
}

// Game: ETS2 | File: stations-europe.js, cities-ets2.js, lang/<locale>.json
// Parameters: city, city_translations, city_latin, city_english, country_properties, ets2-overlay.cities
// The overlay adds a translation or Latin spelling when a native place name uses a different script.
function getEts2OverlayLocation(station, area, areaKey) {
    if (!station) {
        return "";
    }
    area = area || {};
    var nativeArea = getEts2OverlayMarketLabel(area.name, areaKey);
    var latinArea = getEts2OverlayMarketLabel(
        area.name_english || area.nameEnglish,
        areaKey
    );
    var explicitCity = String(station.city || "").trim();
    var sameArea =
        !explicitCity ||
        explicitCity === nativeArea ||
        explicitCity === String(area.name || "").trim();
    var primary = sameArea
        ? nativeArea || explicitCity || latinArea
        : explicitCity;
    if (!ets2OverlayHasNonLatinLetters(primary)) {
        return primary;
    }
    var locale = getEts2OverlayLocale();
    var cityLatin = explicitCity
        ? station.city_latin || station.cityLatin || ""
        : "";
    var cityEnglish = explicitCity
        ? station.city_english || station.cityEnglish || ""
        : "";
    var stationTranslation = explicitCity
        ? getEts2OverlayTranslation(
              station.city_translations || station.cityTranslations,
              locale
          )
        : "";
    var areaTranslation = sameArea
        ? getEts2OverlayTranslation(
              area.name_translations || area.nameTranslations,
              locale
          )
        : "";
    var places =
        radioState.language.translationLanguage === g_language &&
        g_translation &&
        g_translation["ets2-overlay"];
    var exonym =
        places &&
        places.cities &&
        Object.prototype.hasOwnProperty.call(places.cities, primary)
            ? places.cities[primary]
            : "";
    var countryTranslation = sameArea
        ? getEts2OverlayCountryTranslation(latinArea, area, locale)
        : "";
    var alternatives = [
            stationTranslation,
            areaTranslation,
            exonym,
            countryTranslation,
            cityLatin,
            cityEnglish,
            sameArea ? latinArea : ""
    ];
    var supplied = alternatives.find(value => typeof value === "string" && /\p{Script=Latin}/u.test(value) && !ets2OverlayHasNonLatinLetters(value));
    // Use catalogue spellings for any script and a computed spelling when a supported script has no alias.
    return window.LRPolicy ? LRPolicy.placeLabel(primary, supplied) : formatOverlayLocalizedLabel(primary, alternatives, locale);
}

// ATS and ETS2 | Browser integration

installRadioWorldAudioGuard();

$(document)
    .off("click.localRadioToggleShowAll")
    .on(
        "click.localRadioToggleShowAll",
        "#toggleShowAll, #showAll, .toggle-show-all, .lang-show-all, [data-action='toggle-show-all']",
        function (event) {
            event.preventDefault();
            toggleShowAll();
        }
    );

$(document).ready(bindLegacyShowAllButton);

$(document)
    .off("ajaxSuccess.localRadioOfflineStations")
    .on(
        "ajaxSuccess.localRadioOfflineStations",
        function (event, xhr, options) {
            if (
                !g_show_all ||
                radioState.telemetry.waitingForSources ||
                !options ||
                options.dataType !== "script" ||
                typeof g_skinConfig === "undefined" ||
                !g_skinConfig ||
                !g_skinConfig[g_game]
            ) {
                return;
            }
            var expected = String(g_skinConfig[g_game].stations || "");
            var requested = String(options.url || "");
            if (expected && requested.indexOf(expected) !== -1) {
                refreshOfflineShowAllCatalogue();
            }
        }
    );

$(window)
    .off("scroll.localRadioShowAll")
    .on("scroll.localRadioShowAll", function () {
        if (
            !g_show_all ||
            radioState.catalogue.showAllRenderedCount >= g_stations.length
        ) {
            return;
        }
        if (
            $(window).scrollTop() + $(window).height() >=
            $(document).height() - 1000
        ) {
            scheduleShowAllChunkRender();
        }
    });

Object.assign(window.LocalRadioMain || (window.LocalRadioMain = {}), {
    applySettings: applyLocalRadioSettings,
    getOverlayMetadata: getRadioOverlayMetadata,
    isStationAllowed: isStationAllowed,
    getAudioEnvironment: getRadioAudioEnvironment,
    setAudioDiagnostics: setRadioAudioDiagnostics,
    getAudioDiagnostics: getRadioAudioDiagnostics,
    getReceptionDiagnostics: getRadioReceptionDiagnostics,
    setFavouriteDiagnostics: setFavouriteDiagnostics,
    getFavouriteDiagnostics: getFavouriteDiagnostics,
    inspectFavourites: function () {
        getReceivableFavouriteEntries();
        return getFavouriteDiagnostics();
    },
    goToBestReception: goToBestReceptionStation
});

window.addEventListener("localradio:settings-changed", function (event) {
    if (event.detail) {
        applyLocalRadioSettings(event.detail);
    }
});
