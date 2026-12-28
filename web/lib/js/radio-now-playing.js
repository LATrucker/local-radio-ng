(function (root) {
    "use strict";

    const pollInterval = 15000;
    const firstRetry = 5000;
    const staleAfter = 65000;

    function clean(value) {
        return typeof value === "string" ? value.replace(/[\x00-\x1f\x7f]+/g, " ").replace(/\s+/g, " ").trim() : "";
    }

    function isPlaceholder(value) {
        return /^(?:[-–—]+|unknown|n\/a|hi-fi internet stream|advertisement|commercial break|ad break)$/i.test(value);
    }

    function displayTitle(value, station) {
        const title = clean(value);
        if (!title || isPlaceholder(title) || title.toLowerCase() === clean(station).toLowerCase()) return "";
        return Array.from(title).slice(0, 300).join("");
    }

    function cueValue(cue) {
        // Hls.js supplies decoded ID3 frames in DataCue.value or a JSON WebVTT cue.
        if (cue.value && typeof cue.value === "object") return cue.value;
        if (!cue.text) return null;
        try { return JSON.parse(cue.text); }
        catch { return null; }
    }

    function stationLabel(value) {
        return clean(value).toLowerCase().replace(/\b\d{2,3}\.\d+\b|\bhd\s*\d\b/gi, "").replace(/[^\p{L}\p{N}]+/gu, "");
    }

    function privateMetadata(frame) {
        if (frame.key !== "PRIV" || frame.info !== "amperwave.metadata" || !(frame.data instanceof ArrayBuffer) ||
            frame.data.byteLength > 4096) return null;
        try { return JSON.parse(new TextDecoder().decode(frame.data)); }
        catch { return null; }
    }

    function titleAt(tracks, openingFrames, position) {
        const groups = new Map();
        function add(time, frame) {
            let group = groups.get(time);
            if (!group) {
                group = { title: "", artist: "", station: "", spot: "", contentGroup: "", structured: null, titlePresent: false };
                groups.set(time, group);
            }
            if (frame.key === "TIT2") {
                group.title = clean(frame.data);
                group.titlePresent = true;
            } else if (frame.key === "TPE1") {
                group.artist = clean(frame.data);
            } else if (frame.key === "TRSN") {
                group.station = clean(frame.data);
            } else if (frame.key === "TIT1" && /\s[-–—]\s/.test(clean(frame.data))) {
                // Some encoders put the complete artist-title string in this content-group frame.
                group.contentGroup = clean(frame.data);
            } else if (frame.key === "WXXX" || frame.key === "TXXX") {
                const spot = /(?:^|\b)song_spot\s*=\s*["']([^"']+)["']/i.exec(clean(frame.data));
                if (spot) group.spot = spot[1].toUpperCase();
            } else if (frame.key === "PRIV") {
                group.structured = privateMetadata(frame) || group.structured;
            }
        }
        if (position <= 90) for (const frame of openingFrames) add(0, frame);
        let adBreak = false;
        for (const track of tracks) {
            const cues = track.cues;
            if (!cues) continue;
            for (let index = cues.length - 1; index >= 0; index--) {
                const cue = cues[index];
                if (cue.startTime > position) continue;
                if (position - cue.startTime > 90) break;
                const frame = cueValue(cue);
                if (!frame) continue;
                if (frame.key === "X-AD-DURATION-MS") {
                    const duration = Number(frame.data) / 1000;
                    if (duration > 0 && position < cue.startTime + duration) adBreak = true;
                    continue;
                }
                add(cue.startTime, frame);
            }
        }
        if (adBreak) return "";
        let newest = -Infinity, latest;
        for (const [time, group] of groups) {
            if (time <= newest || !(group.titlePresent || group.spot || group.contentGroup || group.structured)) continue;
            newest = time;
            latest = group;
        }
        if (!latest) return undefined;
        if ((latest.spot && !["M", "F"].includes(latest.spot)) ||
            /^(?:ad|advertisement|commercial)$/i.test(clean(latest.structured?.type))) return "";
        const title = latest.title || clean(latest.structured?.title) || latest.contentGroup;
        if (!title || isPlaceholder(title) || (latest.station && stationLabel(title) === stationLabel(latest.station))) return "";
        const artist = latest.artist || clean(latest.structured?.artist);
        return artist && !isPlaceholder(artist) && title.toLowerCase() !== artist.toLowerCase() && title !== latest.contentGroup
            ? artist + " – " + title : title;
    }

    function watchMetadata(player, publish, openingFrames) {
        const trackList = player.textTracks;
        if (!trackList) return () => {};
        const tracks = new Set();
        function update() {
            // Some encoders make a cue very short. Keep the latest announced title until the next
            // metadata change, while ignoring any cues for segments still ahead of the playhead.
            const value = titleAt(tracks, openingFrames || [], player.currentTime);
            if (value !== undefined) publish(value);
        }
        function add(track) {
            if (!track || track.kind !== "metadata" || tracks.has(track)) return;
            tracks.add(track);
            if (track.mode === "disabled") track.mode = "hidden";
            track.addEventListener("cuechange", update);
        }
        function added(event) {
            add(event.track);
            update();
        }
        function removed(event) {
            if (tracks.delete(event.track)) event.track.removeEventListener("cuechange", update);
        }
        // Read cues at the playback position, so buffered HLS segments cannot advance the title early.
        for (const track of Array.from(trackList)) add(track);
        trackList.addEventListener("addtrack", added);
        trackList.addEventListener("removetrack", removed);
        player.addEventListener("timeupdate", update);
        update();
        return () => {
            trackList.removeEventListener("addtrack", added);
            trackList.removeEventListener("removetrack", removed);
            player.removeEventListener("timeupdate", update);
            for (const track of tracks) track.removeEventListener("cuechange", update);
        };
    }

    function readOpeningId3(bytes) {
        const frames = [];
        if (!(bytes instanceof Uint8Array) || bytes.length > 65536) return frames;
        const ascii = new TextDecoder("windows-1252");
        function sizeAt(offset, shift) {
            return bytes.subarray(offset, offset+4).reduce((size, byte) => size * (1 << shift) + byte, 0);
        }
        function text(data) {
            const coding = ["windows-1252", "utf-16", "utf-16be", "utf-8"][data[0]];
            return coding ? new TextDecoder(coding).decode(data.subarray(1)).replace(/\0+$/, "") : "";
        }
        for (let tag = 0; tag + 10 <= bytes.length && ascii.decode(bytes.subarray(tag,tag+3)) === "ID3";) {
            const version = bytes[tag+3];
            const end = tag + 10 + sizeAt(tag+6,7);
            if (end > bytes.length || end < tag+10) break;
            // Text tracks still handle other ID3 versions, unsynchronised tags and extended headers.
            if ((version === 3 || version === 4) && bytes[tag+5] === 0) {
                for (let start=tag+10; start+10<=end;) {
                    const key = ascii.decode(bytes.subarray(start,start+4));
                    const next = start+10+sizeAt(start+4,version===4?7:8);
                    if (!/^[A-Z0-9]{4}$/.test(key) || next>end || next===start+10) break;
                    if (bytes[start+8]===0 && bytes[start+9]===0) {
                        const payload=bytes.subarray(start+10,next);
                        if (/^(?:TIT[12]|TPE1|TRSN|TXXX|WXXX)$/.test(key)) frames.push({key,data:text(payload)});
                        else if (key==="PRIV") {
                            const separator=payload.indexOf(0);
                            if (separator>=0 && ascii.decode(payload.subarray(0,separator))==="amperwave.metadata")
                                frames.push({key,info:"amperwave.metadata",data:payload.slice(separator+1).buffer});
                        }
                    }
                    start=next;
                }
            }
            tag=end;
        }
        return frames;
    }

    function captureOpeningHlsMetadata(hls, event, session) {
        session.openingMetadata = [];
        hls.on(event, (_event, data) => {
            // Chromium drops Hls.js text cues stamped exactly zero. Read that first event before
            // playback and leave all later cues to Hls.js and the player's clock.
            for (const sample of data.samples || []) {
                if (sample.pts === 0 && !session.openingMetadata.length)
                    session.openingMetadata.push(...readOpeningId3(sample.data));
            }
        });
    }

    function create(onTitle) {
        let active = null;

        function stop() {
            if (!active) return;
            const previous = active;
            active = null;
            clearTimeout(previous.timer);
            previous.request?.abort();
            previous.cleanup?.();
            if (previous.title) onTitle("");
        }

        function start(url, player, stationName, hls, openingMetadata) {
            let stream;
            try { stream = new URL(url || "", root.location.href); }
            catch { stop(); return; }
            if (!url || !/^https?:$/.test(stream.protocol)) { stop(); return; }
            stream.hash = "";
            if (active && active.url === stream.href && active.player === player && active.station === stationName) return;
            stop();

            const session = { url: stream.href, player, station: stationName, title: "", confirmedAt: 0, misses: 0 };
            active = session;
            function publish(value) {
                if (active !== session) return;
                const title = displayTitle(value, stationName);
                if (title) session.confirmedAt = Date.now();
                if (session.title === title) return;
                session.title = title;
                onTitle(title);
            }

            if (hls || /\.m3u8$/i.test(stream.pathname)) {
                if (player) session.cleanup = watchMetadata(player, publish, openingMetadata);
                return;
            }
            if (stream.origin === root.location.origin) return;

            async function poll() {
                try {
                    session.request = new AbortController();
                    const response = await fetch("/native-radio/v1/now-playing", {
                        method: "POST",
                        headers: { "X-LocalRadio-Now-Playing": "1", "Content-Type": "text/plain;charset=UTF-8" },
                        body: session.url,
                        signal: session.request.signal
                    });
                    if (active !== session) return;
                    if ([403, 404, 405].includes(response.status)) { stop(); return; }
                    if (!response.ok) return;
                    const result = await response.json();
                    const title = displayTitle(result.title, stationName);
                    if (title) { session.misses=0; publish(title); }
                } catch {
                    // A missed probe should not blank an otherwise valid current title.
                } finally {
                    session.request = null;
                    if (active === session) {
                        if (session.title && Date.now() - session.confirmedAt >= staleAfter) publish("");
                        // Retry early while tuning, then back off if the broadcaster sends no metadata.
                        const interval = session.title ? pollInterval : Math.min(pollInterval, firstRetry * 2 ** Math.min(session.misses, 2));
                        if (!session.title) session.misses++;
                        session.timer = setTimeout(poll, interval);
                    }
                }
            }

            poll();
        }

        return { start, stop };
    }

    root.LocalRadioNowPlaying = { create, captureOpeningHlsMetadata };
})(window);
