const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");

const source = fs.readFileSync(path.join(__dirname, "../web/lib/js/reception-model.js"), "utf8") + "\n" + fs.readFileSync(path.join(__dirname, "../web/lib/js/main.js"), "utf8");
const config = fs.readFileSync(path.join(__dirname, "../web/config.js"), "utf8");
const nearUrl = "http://listen.livestreamingservice.com/current-channel.aac";
const earlyUrl = "https://listen.181fm.com/181-next_128k.mp3";
const dabUrl = "https://regional.181.fm/direct";
const distantUrl = "https://regional.181.fm/far-away";
const excludedUrl = "https://listen.181fm.com/blocked";
const hlsUrl = "https://listen.181fm.com/playlist.m3u8";
const relay = "http://relay.invalid";
const emmaUrl = relay + "/amperwave/index.php?q=https://live.amperwave.net/direct/audacy-kswdfmaac-imc";
const movinUrl = relay + "/index.php?u=https://playerservices.streamtheworld.com/api/livestream-redirect/KQMVFMAAC_SC";

function setup(game) {
    // Replace browser boundaries so the real reception and preload logic runs without network or audio.
    const opened = new Map();
    const body = {
        appendChild(player) { player.parentNode = this; },
        removeChild(player) {
            assert.equal(player.parentNode, this);
            player.parentNode = null;
        }
    };
    const element = {
        off() { return this; },
        on() { return this; },
        ready() { return this; },
        text() { return this; }
    };
    const context = vm.createContext({
        URL, console, controlRemote: false,
        setTimeout() { return 1; },
        clearTimeout() {},
        window: { addEventListener() {} },
        $() { return element; },
        document: {
            body,
            addEventListener() {},
            getElementById() { return null; },
            createElement(tag) {
                assert.equal(tag, "audio");
                const player = Object.assign(new EventTarget(), {
                    style: {}, paused: true, readyState: 0,
                    removeAttribute(name) { delete player[name]; },
                    load() {},
                    play() {
                        assert.equal(player.muted, true, "background playback is silent");
                        opened.set(player.src, player);
                        player.paused = false;
                        player.readyState = 4;
                        player.dispatchEvent(new Event("playing"));
                        return Promise.resolve();
                    },
                    pause() { player.paused = true; }
                });
                return player;
            }
        }
    });
    const run = script => vm.runInContext(script, context);
    run(config);
    run(source);
    context.g_game = game;
    context.g_radio_world_ready = true;
    context.g_skinConfig.radius = 100;
    context.g_skinConfig.radio.filters = { excludedStations: [excludedUrl] };
    context.stations = {
        near: [{ name: "Near", url: nearUrl }, { name: "Blocked", url: excludedUrl }, { name: "HLS", url: hlsUrl }],
        early: [
            { name: "Early", url: earlyUrl },
            { name: "Outside custom radius", url: excludedUrl + "/radius", relative_radius: 0.8, radius: 0.8 }
        ],
        digital: [{ name: "DAB", url: dabUrl, band: "dab" }],
        distant: [{ name: "Far", url: distantUrl }]
    };
    context.country_properties = { near: {}, early: {}, digital: {}, distant: {} };
    context.cities = [
        { country: "near", gameName: "Near", x: 50, y: 0, z: 0 },
        { country: "early", gameName: "Early", x: 110, y: 0, z: 0 },
        { country: "digital", gameName: "Digital", x: 75, y: 0, z: 0 },
        { country: "distant", gameName: "Distant", x: 180, y: 0, z: 0 }
    ];
    run(`
        identifyTelemetryGame = () => null;
        selectServerGameOnLiveTelemetry = () => {};
        updateRadioWorldState = () => g_radio_world_ready;
        publishRadioOverlayMetadata = () => {};
        setRadioStation = () => {};
        refreshStations = preloadStations;
    `);
    run(`refresh({ TruckValues: { Positioning: { HeadPositionInWorldSpace: { X: 0, Y: 0, Z: 0 } } } });`);
    return { context, run, opened };
}

const urlTest = setup("ets2").context.isPreloadUrl;
for (const url of [
    nearUrl, earlyUrl, dabUrl,
    "https://181.fm/stream",
    "https://181fm.com/stream",
    "https://listen.livestreamingservice.com:8443/path/other_channel?quality=high",
    "https://proxy.invalid/audio?target=" + encodeURIComponent(earlyUrl),
    "https://example.streamtheworld.com/redirect",
    "https://audio2.amperwave.net/live",
    emmaUrl, movinUrl,
]) {
    assert.equal(urlTest(url), true, url);
}
for (const url of [
    hlsUrl, "https://proxy.invalid/audio?target=" + encodeURIComponent(hlsUrl),
    "https://181.fm.unrelated.invalid/audio",
    "https://www.not181fm.com/stream",
    "https://listen.livestreamingservice.com.unrelated.invalid/audio",
    "https://another.livestreamingservice.com/audio",
    "https://unrelated.invalid/181.fm/181-channel.aac",
    "ftp://listen.livestreamingservice.com/channel",
    "https://live.amperwave.net.unrelated.invalid/audio",
]) {
    assert.equal(urlTest(url), false, url);
}

{
    const { context } = setup("ats");
    assert.equal(context.isStreamTheWorldUrl(relay + "/streamtheworld.com/audio"), false);
    assert.equal(context.createPreloadedStream(movinUrl), true);
    assert.equal(context.createPreloadedStream(emmaUrl), true);
    assert.equal(context.createPreloadedStream(emmaUrl.replace("kswd", "another")), false);
    assert.equal(context.createPreloadedStream(relay + "/unclassified"), false);
    assert.ok(context.takePreloadedStream(movinUrl));
    context.g_current_url=movinUrl;
    context.releasePreloadsForPlayback(movinUrl);
    assert.ok(context.takePreloadedStream(emmaUrl), "A different provider on the same relay stays ready");
    assert.equal(context.canPreloadOrigin(emmaUrl), true);
    assert.equal(context.canPreloadOrigin(movinUrl.replace("KQMV", "KABC")), false);
}

for (const game of ["ats", "ets2"]) {
    const { context, run, opened } = setup(game);
    const signal = (area, index = 0) => context.getIndexedStationReception(area, index, context.stations[area][index]);
    assert(signal("near").available && signal("near").preloadAvailable);
    assert(signal("digital").available && signal("digital").preloadAvailable);
    assert(!signal("early").available && signal("early").preloadEarlyAvailable);
    assert(!signal("early", 1).preloadEarlyAvailable);
    assert(!signal("distant").preloadEarlyAvailable);

    for (let i = 0; i < 3; i++) {
        run("radioState.preload.lastStart = 0; preloadStations();");
    }
    assert.deepEqual([...opened.keys()], [nearUrl, dabUrl, earlyUrl], game);
    const ready = context.takePreloadedStream(nearUrl);
    assert.equal(ready.audio, opened.get(nearUrl));
    assert.equal(ready.audio.paused, false);
    context.disposeAudioPlayer(ready.audio);

    context.controlRemote = true;
    run("preloadStations();");
    assert.equal(run("countPreloadedPlayers()"), 0);
    assert(opened.get(dabUrl).paused);
    context.controlRemote = false;

    context.g_skinConfig.preload.enabled = false;
    run("radioState.preload.lastStart = 0; preloadStations();");
    assert.equal(run("countPreloadedPlayers()"), 0);
    context.g_skinConfig.preload.enabled = true;
    context.g_radio_world_ready = false;
    run("preloadStations();");
    assert.equal(run("countPreloadedPlayers()"), 0);
}

console.log("OK provider domain matching and HLS fallback");
console.log("OK ATS and ETS2 reception, early preloading, ready stream reuse, and remote and offline guards");
