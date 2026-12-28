/*
 * Default tuning, reception and catalogue settings for Local Radio NG.
 * See custom.example.js for adding stations through the custom configuration.
 */

var g_skinConfig = {
    // Radio settings
    "radio": {
        "mode": "station", // ATS radio mode: station or frequency
        "remember-frequency": false, // Remember the last ATS frequency
        "hd-range-factor": 0.75, // HD2–HD4 range compared with FM
        "frequency-switch-threshold": 0.05, // Required signal improvement before switching
        "frequency-minimum-hold-ms": 2500 // Minimum time between station switches
    },

    // Reception settings
    "radius": 7500, // Default reception radius
    "threshold": {
        "ets2": 0.15,
        "ats": 0.15
    },
    "whitenoise": true, // Enable reception noise
    "transition-whitenoise": true, // Enable noise during station changes

    // Stream preloading in ATS and ETS2
    "preload": {
        "enabled": true, // Preload nearby streams
        "limit": 20, // Maximum number of preloaded streams
        "early-radius-factor": 1.20 // Start preloading before entering reception range
    },

    "peerJSkey": "damhc79361fhto6r",
    "url-prefix": "https://localradio.koenvh.nl/",

    // Game data files
    "ets2": {
        "map": "https://localradio.koenvh.nl/cities/cities-ets2.js",
        "stations": "https://localradio.koenvh.nl/stations/stations-europe.js"
    },
    "ats": {
        "map": "https://localradio.koenvh.nl/cities/cities-ats.js",
        "stations": "https://localradio.koenvh.nl/stations/stations-america.js"
    }
};
