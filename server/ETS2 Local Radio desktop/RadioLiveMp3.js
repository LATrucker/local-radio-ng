(() => {
    'use strict';
    const engine = window.__LR_ENGINE;
    const type = 'audio/mpeg';
    if (engine?.client !== 'native' || !engine.mp3Hosts || !window.MediaSource?.isTypeSupported(type)) return;
    const providers = new RegExp(engine.mp3Hosts, 'i');
    const stalledStreamDelay = 4000;
    const streamProbeTimeout = 7000;

    function streamAddress(url) {
        try {
            const address = new URL(url, location.href);
            if (!/^https?:$/.test(address.protocol) || address.username || address.password ||
                address.origin === location.origin || /\.(?:m3u8?|pls)$/i.test(address.pathname)) return null;
            return address;
        } catch { return null; }
    }

    function useBuffer(url) {
        try {
            const address = new URL(url);
            return providers.test(address.hostname) && !/\.(?:m3u8?|pls)$/i.test(address.pathname);
        } catch {
            return false;
        }
    }

    function waitFor(target, name, signal, start) {
        return new Promise((resolve, reject) => {
            const finish = (error) => {
                target.removeEventListener(name, complete);
                target.removeEventListener('error', failed);
                signal.removeEventListener('abort', stopped);
                if (error) reject(error);
                else resolve();
            };
            const complete = () => finish();
            const failed = () => finish(new Error('MediaSource operation failed'));
            const stopped = () => finish(new DOMException('Playback ended', 'AbortError'));
            if (signal.aborted) { stopped(); return; }
            target.addEventListener(name, complete, {once: true});
            target.addEventListener('error', failed, {once: true});
            signal.addEventListener('abort', stopped, {once: true});
            try { start(); }
            catch (error) { finish(error); }
        });
    }

    function isMp3Response(response) {
        const mime = response.headers.get('Content-Type')?.split(';', 1)[0].trim().toLowerCase();
        return response.ok && response.body && ['audio/mpeg', 'audio/mp3', 'audio/x-mpeg', 'audio/mpeg3'].includes(mime);
    }

    function bufferedType(response) {
        const interval = response.headers.get('icy-metaint');
        if (interval && interval.trim() !== '0') return null;
        if (isMp3Response(response)) return type;
        const mime = response.headers.get('Content-Type')?.split(';', 1)[0].trim().toLowerCase();
        return response.ok && response.body && ['audio/aac', 'audio/aacp', 'audio/x-aac'].includes(mime) &&
            MediaSource.isTypeSupported('audio/aac') ? 'audio/aac' : null;
    }

    async function openMp3(url, signal) {
        const browserUrl = new URL(url);
        // SR's public redirect lacks CORS headers. Its public edge carries the same MP3 mount.
        if (browserUrl.hostname === 'live1.sr.se' && /-mp3-/.test(browserUrl.pathname))
            browserUrl.hostname = 'edge1.sr.se';

        if (signal.aborted) throw new DOMException('Playback ended', 'AbortError');
        const deadline = new AbortController();
        const timer = setTimeout(() => deadline.abort(), 5000);
        const cancel = () => deadline.abort();
        signal.addEventListener('abort', cancel, {once: true});
        let browserAccepted = false;
        try {
            const response = await fetch(browserUrl, {credentials: 'omit', signal: deadline.signal});
            if (isMp3Response(response)) {
                browserAccepted = true;
                return {response, transport: 'WebView'};
            }
            if (response.body) await response.body.cancel();
        } catch (error) {
            if (signal.aborted) throw error;
        } finally {
            clearTimeout(timer);
            if (!browserAccepted) signal.removeEventListener('abort', cancel);
        }

        const response = await fetch('/native-radio/v1/live-mp3', {
            method: 'POST',
            headers: {'Content-Type': 'application/json', 'X-LocalRadio-Native': engine.token},
            body: JSON.stringify({epoch: engine.epoch, url}),
            signal
        });
        if (isMp3Response(response)) return {response, transport: 'Loopback'};
        if (response.body) await response.body.cancel();
        throw new Error('MP3 relay returned HTTP ' + response.status);
    }

    async function playBuffered(url, player, session, direct, opened = null) {
        const owner = new AbortController();
        const signal = owner.signal;
        const isCurrent = () => !signal.aborted && isCurrentRadioAudioSession(session, player);
        const previousCleanup = session.cleanup;
        let objectUrl;
        let reader;
        session.cleanup = () => {
            owner.abort();
            if (opened) opened.cancel();
            if (reader) reader.cancel().catch(() => {});
            if (objectUrl) URL.revokeObjectURL(objectUrl);
            previousCleanup?.();
        };

        // Preserve the usual tuning, play/pause and reception-volume lifecycle.
        player.muted = false;
        player.volume = 0;
        armRadioAudioDeadline(session);
        try {
            const {response, transport} = opened || await openMp3(url, signal);
            if (!isCurrent()) return;

            reader = response.body.getReader();
            const source = new MediaSource();
            objectUrl = URL.createObjectURL(source);
            await waitFor(source, 'sourceopen', signal, () => { player.src = objectUrl; });
            const buffer = source.addSourceBuffer(opened ? opened.mime : type);
            traceRadioAudio(opened ? 'stream-buffer-recovery' : 'mp3-buffer-active', {reason: transport});

            while (isCurrent()) {
                const end = buffer.buffered.length ? buffer.buffered.end(buffer.buffered.length - 1) : 0;
                if (end - player.currentTime > 8) {
                    await new Promise(resolve => setTimeout(resolve, 200));
                    continue;
                }
                if (buffer.buffered.length && player.currentTime - buffer.buffered.start(0) > 20) {
                    await waitFor(buffer, 'updateend', signal, () => buffer.remove(0, player.currentTime - 10));
                }
                const chunk = await reader.read();
                if (chunk.done) {
                    if (!player.readyState) throw new Error('MP3 stream ended before playback');
                    if (source.readyState === 'open') source.endOfStream();
                    break;
                }
                await waitFor(buffer, 'updateend', signal, () => buffer.appendBuffer(chunk.value));
                if (!session.playRequested && buffer.buffered.length && isCurrent())
                    requestRadioProgrammePlayback(session, player);
            }
        } catch {
            if (!isCurrent()) return;
            if (session.playRequested) {
                failRadioAudioSession(session, 'mp3-buffer');
                return;
            }
            traceRadioAudio('mp3-buffer-fallback');
            session.cleanup();
            session.cleanup = null;
            session.playRequested = false;
            direct(url, player);
        }
    }

    // Let the normal media element start immediately. If it stays in loading, try a separate
    // CORS-readable audio connection and switch only after checking the response and codec.
    function watchDirectStartup(url, address, player, session, direct) {
        const probe = new AbortController();
        const previousCleanup = session.cleanup;
        let transferred = false;
        const stillLoading = () => isCurrentRadioAudioSession(session, player) && session.phase === 'loading';
        const stopProbe = () => { clearTimeout(timer); if (!transferred) probe.abort(); };
        const stopWatching = () => {
            player.removeEventListener('playing', stopWatching);
            stopProbe();
        };
        const timer = setTimeout(async () => {
            if (!stillLoading()) return;
            const deadline = setTimeout(() => probe.abort(), streamProbeTimeout);
            let response;
            try {
                response = await fetch(address, {credentials: 'omit', cache: 'no-store', signal: probe.signal});
                const mime = bufferedType(response);
                if (!mime || probe.signal.aborted || !stillLoading()) return;

                // Replacing the element prevents a rejected play promise from the old URL
                // from cancelling the recovered playback session.
                transferred = true;
                const replacement = prepareRadioProgrammePlayer(session);
                if (replacement === player || !attachRadioAudioSession(session, replacement)) {
                    transferred = false;
                    return;
                }
                session.playRequested = false;
                if (typeof reportRadioStreamTiming === 'function') reportRadioStreamTiming(session, 'media-recovery');
                void playBuffered(url, replacement, session, direct, {
                    response, mime, transport: 'WebView', cancel: () => probe.abort()
                });
            } catch {
                // The original media connection keeps running if the probe fails or CORS is restricted.
            } finally {
                clearTimeout(deadline);
                if (!transferred) probe.abort();
            }
        }, stalledStreamDelay);
        player.addEventListener('playing', stopWatching, {once: true});
        session.cleanup = () => { stopWatching(); previousCleanup?.(); };
    }

    document.addEventListener('DOMContentLoaded', () => {
        if (typeof loadStreamNormally !== 'function') return;
        const direct = loadStreamNormally;
        window.loadStreamNormally = (url, audio) => {
            const player = audio || document.getElementById('player');
            const session = radioState.audio.radioAudioSession;
            if (!isRadioAudioAllowed() || !player || !session || session.url !== url) {
                direct(url, audio);
                return;
            }
            if (useBuffer(url) && attachRadioAudioSession(session, player)) {
                void playBuffered(url, player, session, direct);
                return;
            }
            direct(url, audio);
            const address = streamAddress(url);
            if (address && isCurrentRadioAudioSession(session, player) && session.phase === 'loading')
                watchDirectStartup(url, address, player, session, direct);
        };
    }, {once: true});
})();
