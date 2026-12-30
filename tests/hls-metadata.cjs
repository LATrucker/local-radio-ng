"use strict";
const assert = require("node:assert/strict");
const {EventEmitter} = require("node:events");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");

const window = { location: new URL("http://127.0.0.1:8331/") };
vm.runInNewContext(fs.readFileSync(path.join(__dirname,"../web/lib/js/radio-now-playing.js"),"utf8"), {
    window, URL, TextDecoder, Uint8Array, ArrayBuffer, clearTimeout,
    fetch() { assert.fail("HLS metadata uses the existing playback connection"); }
});
const api = window.LocalRadioNowPlaying;
const titles = [];
const player = new EventTarget();
const track = Object.assign(new EventTarget(), {kind:"metadata", mode:"hidden", cues:[]});
player.textTracks = Object.assign([track], {addEventListener() {}, removeEventListener() {}});
player.currentTime = 0;
const hls = new EventEmitter();
const events = {FRAG_CHANGED:"fragChanged", FRAG_BUFFERED:"fragBuffered", FRAG_PARSING_METADATA:"parsingMetadata"};
const metadata = api.captureHlsMetadata(hls, events);
const nowPlaying = api.create(title => titles.push(title));
const url = "https://radio.invalid/master.m3u8";
const fragment = title => hls.emit(events.FRAG_CHANGED, events.FRAG_CHANGED, {frag:{title}});
const programme = (title, artist, marker) => `title=${JSON.stringify(title)},artist=${JSON.stringify(artist)},url=${JSON.stringify(`song_spot="${marker}" length="00:03:00"`)}`;

// Buffered titles are available at startup. Future buffered fragments must wait for the playhead.
const initialTitle = programme('First, "Live"', "Zoë and Band", "M");
hls.emit(events.FRAG_BUFFERED, events.FRAG_BUFFERED, {frag:{title:initialTitle, start:0, duration:5}});
hls.emit(events.FRAG_BUFFERED, events.FRAG_BUFFERED, {frag:{title:programme("Next", "Band", "M"), start:5, duration:5}});
nowPlaying.start(url, player, "Test Radio", true, metadata);
assert.deepEqual(titles, ['Zoë and Band – First, "Live"']);
fragment(initialTitle);
track.cues.push({startTime:0,value:{key:"TIT2",data:"Old ID3 title"}});
fragment(programme("Promotional announcement", "station123", "T"));
assert.equal(titles.at(-1), "");
fragment(programme("Second track", "", "F"));
assert.equal(titles.at(-1), "Second track");

// Ordinary media-segment labels fall back to timed ID3 cues, including artist and title frames.
track.cues.push({startTime:8,value:{key:"TIT2",data:"ID3 track"}}, {startTime:8,value:{key:"TPE1",data:"ID3 artist"}});
player.currentTime = 8;
fragment("ordinary segment label");
assert.equal(titles.at(-1), "ID3 artist – ID3 track");
track.cues.push({startTime:12,value:{key:"TIT2",data:"Future title"}});
track.dispatchEvent(new Event("cuechange"));
assert.equal(titles.at(-1), "ID3 artist – ID3 track");
nowPlaying.stop();
assert.equal(titles.at(-1), "");
const count = titles.length;
fragment(programme("Stale track", "Stale artist", "M"));
assert.equal(titles.length, count);
console.log("OK HLS EXTINF fields, promotion suppression, ID3 fallback and playback-session cleanup");
