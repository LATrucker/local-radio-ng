// Peer controls for ATS and ETS2 use main.js for playback and favourite changes.

var id = null;
var peer = null;
var conn = null;
var connectedPeerID = null;
var controlRemote = false;
var favouriteRemotePending = Object.create(null);
var favouriteRemoteSerial = 0;

function remoteFavouriteText(key) {
    if (key === "disconnected") {
        var custom =
            typeof g_translation !== "undefined" &&
            g_translation.web &&
            g_translation.web["favourite-disconnected"];
        if (custom) {
            return custom;
        }
        return typeof g_language === "string" && /^de/i.test(g_language)
            ? "Verbindung unterbrochen."
            : "Connection interrupted.";
    }
    return typeof favouriteText === "function"
        ? favouriteText(key)
        : key === "remoteUnsupported"
          ? "Multiple favourites or remote mutation not supported."
          : "Favourite could not be saved.";
}

function remoteFavouriteSend(channel, message) {
    if (!channel || !channel.open) {
        return false;
    }
    try {
        channel.send(JSON.stringify(message));
        return true;
    } catch (ignore) {
        return false;
    }
}

function remoteFavouriteLost(channel) {
    Object.keys(favouriteRemotePending).forEach(function (requestId) {
        var item = favouriteRemotePending[requestId];
        if (item.channel === channel) {
            delete favouriteRemotePending[requestId];
            clearTimeout(item.timer);
            item.callback(false, null, "disconnected");
        }
    });
    // The player stays in remote mode while reporting a lost connection.
    if (conn === channel) {
        showFavouriteNotice(remoteFavouriteText("disconnected"));
    }
}

// Parameters channel
// Description The peer listens for messages and connection loss on the active channel.
function bindRemoteChannel(channel) {
    channel.favouriteRequests = Object.create(null);
    channel.favouriteRequestCount = 0;
    channel.on("data", function (data) {
        if (conn === channel) {
            receiveCommand(data, channel);
        }
    });
    channel.on("close", function () {
        remoteFavouriteLost(channel);
    });
    channel.on("error", function () {
        remoteFavouriteLost(channel);
    });
}

// Parameters message, callback
// Description The controller tracks each request by ID so its callback receives a reply or timeout.
function favouriteRemoteRequest(message, callback) {
    var channel = conn;
    if (!channel || !channel.open) {
        callback(false, null, "disconnected");
        return;
    }
    var requestId =
        "fav-" +
        id +
        "-" +
        Date.now().toString(36) +
        "-" +
        ++favouriteRemoteSerial;
    message.requestId = requestId;
    message.version = 2;
    var timer = setTimeout(function () {
        var item = favouriteRemotePending[requestId];
        if (!item) {
            return;
        }
        delete favouriteRemotePending[requestId];
        // A timeout reports an unconfirmed outcome to the caller.
        item.callback(false, null, "unconfirmed");
    }, 15000);
    favouriteRemotePending[requestId] = {
        channel: channel,
        timer: timer,
        callback: callback
    };
    if (!remoteFavouriteSend(channel, message)) {
        clearTimeout(timer);
        delete favouriteRemotePending[requestId];
        callback(false, null, "disconnected");
    }
}

function requestRemoteFavourite(kind, callback) {
    favouriteRemoteRequest({ type: "favouritesRead", kind: kind }, callback);
}

function requestRemoteFavouriteMutation(action, country, name, callback) {
    favouriteRemoteRequest(
        { type: "favourite", action: action, country: country, name: name },
        callback
    );
}

function requestRemoteGoToFavourite() {
    favouriteRemoteRequest(
        { type: "goToFavourite" },
        function (ok, result, error) {
            if (!ok) {
                showFavouriteNotice(remoteFavouriteText(error));
            } else if (!result || !result.available) {
                showFavouriteNotice(favouriteText("unavailable"));
            }
        }
    );
}

// Parameters type = bestReception
// Description The remote controller asks the playback host to tune its strongest available station.
function requestRemoteBestReception() {
    favouriteRemoteRequest(
        { type: "bestReception" },
        function (ok, result, error) {
            // The controller stays quiet when the host finds no station.
            if (!ok) {
                showFavouriteNotice(remoteFavouriteText(error));
            }
        }
    );
}

// Parameters response (type, requestId, version), channel
// Description The host handles favourite and tuning requests once and reuses saved replies for repeats.
function handleFavouriteRemote(response, channel) {
    if (response.type === "favouritesResult") {
        if (typeof response.requestId !== "string") {
            return true;
        }
        var pending = favouriteRemotePending[response.requestId];
        if (pending && pending.channel === channel) {
            delete favouriteRemotePending[response.requestId];
            clearTimeout(pending.timer);
            pending.callback(
                response.ok === true,
                response.data,
                typeof response.error === "string" ? response.error : undefined
            );
        }
        return true;
    }
    if (response.type === "favouritesChanged") {
        if (controlRemote && response.version === 2) {
            refreshFavourites();
        }
        return true;
    }
    if (
        [
            "favouritesRead",
            "favourite",
            "goToFavourite",
            "bestReception"
        ].indexOf(response.type) < 0
    ) {
        return false;
    }
    if (controlRemote) {
        return true;
    } // Never echo mutations from the controller side.
    if (
        response.version !== 2 ||
        typeof response.requestId !== "string" ||
        !response.requestId ||
        response.requestId.length > 180
    ) {
        return true;
    } // Legacy messages cannot mutate.
    var key = response.requestId;
    // The host compares protocol strings to identify repeated requests.
    var fields = [
        response.type,
        response.kind,
        response.action,
        response.country,
        response.name
    ];
    var signature = JSON.stringify(
        fields.map(function (field) {
            return typeof field === "string" ? field : null;
        })
    );
    var previous = channel.favouriteRequests[key];
    if (previous) {
        if (previous.signature === signature && previous.result) {
            remoteFavouriteSend(channel, previous.result);
        }
        return true; // Pending or repeated delivery: exactly one invocation.
    }
    // Completed request IDs stay cached so repeated packets can reuse the reply.
    if (channel.favouriteRequestCount >= 4096) {
        remoteFavouriteSend(channel, {
            type: "favouritesResult",
            requestId: key,
            ok: false,
            error: "unconfirmed"
        });
        return true;
    }
    var entry = { signature: signature, result: null };
    channel.favouriteRequests[key] = entry;
    channel.favouriteRequestCount++;
    function reply(ok, data, error) {
        entry.result = {
            type: "favouritesResult",
            version: 2,
            requestId: key,
            ok: ok,
            data: data,
            error: error
        };
        remoteFavouriteSend(channel, entry.result);
    }
    if (response.type === "favouritesRead") {
        if (response.kind !== "snapshot" && response.kind !== "capabilities") {
            reply(false, null, "remoteUnsupported");
            return true;
        }
        $.ajax({
            url:
                g_api +
                "/favourite/" +
                (response.kind === "capabilities" ? "capabilities" : "?game=" + g_game),
            dataType: "json",
            cache: false,
            timeout: 10000
        })
            .done(function (data) {
                reply(true, data);
            })
            .fail(function (xhr) {
                reply(
                    false,
                    null,
                    xhr && xhr.status === 0
                        ? "disconnected"
                        : response.kind === "capabilities"
                          ? "remoteUnsupported"
                          : "saveFailed"
                );
            });
    } else if (response.type === "favourite") {
        if (response.action !== "add" && response.action !== "remove") {
            reply(false, null, "remoteUnsupported");
            return true;
        }
        changeFavouriteStation(
            response.action,
            response.country,
            response.name,
            function (result) {
                reply(result.ok, result, result.error);
            },
            { remote: true }
        );
    } else if (response.type === "bestReception") {
        reply(true, { available: goToBestReceptionStation() !== false });
    } else {
        // The host uses its live favourites so rapid tuning requests stay in order.
        reply(true, { available: goToFavouriteStation() !== false });
    }
    return true;
}

// Parameters response (country, stationIndex, stationName, url)
// Description The controller checks the name at the market index or matches a unique name or stream URL.
function remoteStationIdentity(response) {
    if (
        !response ||
        typeof response.country !== "string" ||
        typeof stations === "undefined" ||
        !stations ||
        !Object.prototype.hasOwnProperty.call(stations, response.country)
    ) {
        return null;
    }
    var list = stations[response.country];
    if (!Array.isArray(list)) {
        return null;
    }
    if (
        typeof response.stationName === "string" &&
        Number.isInteger(response.stationIndex) &&
        response.stationIndex >= 0 &&
        response.stationIndex < list.length &&
        list[response.stationIndex] &&
        list[response.stationIndex].name === response.stationName
    ) {
        return {
            station: list[response.stationIndex],
            index: response.stationIndex
        };
    }
    if (typeof response.stationName === "string") {
        var matches = list.filter(function (s) {
            return s && s.name === response.stationName;
        });
        if (matches.length === 1) {
            return { station: matches[0], index: list.indexOf(matches[0]) };
        }
        return null;
    }
    // Legacy peers may identify a station by a stream URL unique in its market.
    if (typeof response.url !== "string" || !response.url) {
        return null;
    }
    var indexes = [];
    list.forEach(function (s, i) {
        if (s && s.url === response.url) {
            indexes.push(i);
        }
    });
    return indexes.length === 1
        ? { station: list[indexes[0]], index: indexes[0] }
        : null;
}

// Parameters data, channel
// Description The controller reads an active peer's message and applies station, volume or playback changes.
function receiveCommand(data, channel) {
    channel = channel || conn;
    if (!channel || channel !== conn) {
        return;
    }
    var response;
    try {
        response = typeof data === "string" ? JSON.parse(data) : data;
    } catch (ignore) {
        return;
    }
    if (!response || typeof response !== "object" || Array.isArray(response)) {
        return;
    }
    if (handleFavouriteRemote(response, channel)) {
        return;
    }
    if (response.type === "connect") {
        $(".remote").show();
        connectedPeerID = response.id;
        var current = currentStationRecord();
        remoteFavouriteSend(channel, {
            type: "url",
            url: g_current_url,
            country: g_current_country,
            stationIndex: g_current_station_index,
            stationName: current && current.name
        });
        remoteFavouriteSend(channel, { type: "volume", volume: g_volume });
    } else if (response.type === "station" && !controlRemote) {
        var chosen = remoteStationIdentity(response);
        if (chosen) {
            setRadioStation(
                chosen.station.url,
                response.country,
                response.volume,
                chosen.station,
                { manualSelection: response.manualSelection === true }
            );
        }
    } else if (response.type === "url" && controlRemote) {
        var identity = remoteStationIdentity(response);
        if (!identity) {
            g_current_station = null;
            g_current_station_index = -1;
            return;
        }
        g_current_url = identity.station.url;
        g_current_country = response.country;
        g_current_station = identity.station;
        g_current_station_index = identity.index;
        refreshStations();
        togglePlayVisual(!isRadioSeparator(identity.station));
    } else if (response.type === "volume") {
        var volume = finiteRadioNumber(response.volume);
        if (volume !== null && volume >= 0 && volume <= 1) {
            g_volume = volume;
            $("#volumeControl").val(g_volume * 100);
        }
    } else if (response.type === "togglePlay") {
        togglePlay(true);
    }
}

function initPeer() {
    peer = new Peer("localradio" + id);
    $(".peer-id").text(id);
    peer.on("connection", function (incoming) {
        if (conn && conn.open) {
            incoming.close();
            return;
        }
        conn = incoming;
        controlRemote = false;
        bindRemoteChannel(incoming);
    });
    peer.on("disconnected", function () {
        if (conn) {
            remoteFavouriteLost(conn);
        }
    });
    peer.on("error", function () {
        if (conn) {
            remoteFavouriteLost(conn);
        }
    });
}

// Parameters peerID
// Description The local player connects to the selected host so it can control playback on that device.
function connect(peerID) {
    if (conn && conn.open) {
        return;
    }
    if (peerID === "666") {
        $("*").css({
            "font-family": '"Comic Sans MS", fantasy, serif',
            "color": "blue",
            "background-color": "red"
        });
    }
    var outgoing = peer.connect("localradio" + peerID);
    conn = outgoing;
    bindRemoteChannel(outgoing);
    outgoing.on("open", function () {
        controlRemote = true;
        connectedPeerID = peerID;
        g_favourite_capabilities = null;
        remoteFavouriteSend(outgoing, { type: "connect", id: id });
        refreshFavourites();
        setTimeout(function () {
            $("#player").attr("src", "about:blank");
            $("#whitenoise").attr("src", "about:blank");
            $("#switchStation").attr("src", "about:blank");
        }, 1000);
        g_volume = 0;
        $("#snackbar")
            .html("<i class='fa fa-plug'></i> Successfully connected")
            .addClass("show");
        setTimeout(function () {
            $("#snackbar").removeClass("show");
        }, 3000);
    });
}
$(document).ready(function () {
    id = Math.floor(Math.random() * 90000) + 10000;
    initPeer();
});
$(window).on("unload", function () {
    localStorage.setItem("volume", g_volume);
});
$("#connectModal").on("shown.bs.modal", function () {
    $("#connectText").val("").focus();
});
$("#connectText").keypress(function (e) {
    if (e.which === 13) {
        connect($("#connectText").val());
        $("#connectModal").modal("hide");
    }
});
