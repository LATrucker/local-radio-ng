// Shared by the map receiver and the live player. See docs/Reception.md for
// calibration, units and the distinction between an HD subchannel and HD1.
var LRReception = (function () {
    "use strict";
    const fallback = 0.75;
    function channel(station) {
        if (!station) return 0;
        const field = station.hdSubchannel ?? station.subchannel ?? station.hd;
        const explicit = /^(?:HD[ -]?)?([1-4])$/i.exec(String(field ?? "").trim());
        const match = explicit || /\bHD[ -]?([1-4])\b/i.exec(station.name || "");
        return match && Number(match[1]) > 1 ? Number(match[1]) : 0;
    }
    function range(config) {
        const value = Number(config?.radio?.["hd-range-factor"]);
        return value > 0 && value <= 1 ? value : fallback;
    }
    // Normalise to the usable digital radius. A digital service holds full
    // audio level until it loses lock. Even at the edge it has no analogue hiss.
    function digitalNoise(distance, radius) {
        return Math.min(Math.sqrt(0.90)-1e-6, distance / radius);
    }

    // Boosters are additional reception sites for the same programme and stream.
    function boosterAnchors(station, country) {
        if (!Array.isArray(station.boosters)) return [];
        const anchors = [];
        for (const booster of station.boosters) {
            if (typeof booster?.tower !== "string") continue;
            const parts = booster.tower.split(";");
            if (parts.length !== 3 || parts.some(part => part.trim() === "")) continue;
            const [x,y,z] = parts.map(Number);
            const radius = typeof booster.radius === "number" || typeof booster.radius === "string"
                ? Number(booster.radius) : NaN;
            if (![x,y,z,radius].every(Number.isFinite) || radius <= 0) continue;
            const callsign = typeof booster.callsign === "string" ? booster.callsign.trim() : "";
            anchors.push({x,y,z,country,exactTransmitter:true,realName:callsign || "Transmitter",booster});
        }
        return anchors;
    }

    // Keep the existing approximate ring geometry for AM stations that lack
    // separate directional contours. The map uses these same radius factors.
    const amLegacyContours = Object.freeze({local:Math.sqrt(0.35), distant:Math.sqrt(0.65)});

    function amContourNoise(distance, fringeRadius,
                            localRadius = fringeRadius * amLegacyContours.local,
                            distantRadius = fringeRadius * amLegacyContours.distant) {
        // Contour distances vary by bearing. In each direction the Local to
        // Distant (purple) band holds three bars until its outer edge.
        const distantMetric = 0.515;
        if (distance <= localRadius) return Math.sqrt(0.35) * distance / localRadius;
        if (distance <= distantRadius) {
            const fraction = (distance-localRadius)/(distantRadius-localRadius);
            return Math.sqrt(0.35+(distantMetric-0.35)*fraction);
        }

        // One bar begins halfway from purple to blue. Reserve zero bars for
        // the outermost 4% of that span. Keep the mix smooth to the blue edge.
        const fraction = (distance-distantRadius)/(fringeRadius-distantRadius);
        if (fraction <= 0.50) return Math.sqrt(distantMetric+(0.65-distantMetric)*(fraction/0.50));
        if (fraction <= 0.96) return Math.sqrt(0.65+0.25*((fraction-0.50)/0.46));
        return Math.sqrt(0.90+0.10*((fraction-0.96)/0.04));
    }

    const localNoise = Math.sqrt(0.20);
    const fmDistantNoise = Math.sqrt(0.50);
    const legacyDistantNoise = Math.sqrt(0.65);
    function interpolateContour(value, local, distant, fringe, localValue, distantValue, fringeValue) {
        if (value <= local) return localValue * value / local;
        if (value <= distant) return localValue + (distantValue-localValue)*(value-local)/(distant-local);
        return distantValue + (fringeValue-distantValue)*(value-distant)/(fringe-distant);
    }
    function contourNoise(distance, local, distant, fringe, atsFm) {
        // The middle FM contour still provides usable audio. Reserve the weakest signal for the fringe.
        return interpolateContour(distance,local,distant,fringe,localNoise,atsFm ? fmDistantNoise : legacyDistantNoise,1);
    }
    function contourDistance(noise, local, distant, fringe, atsFm) {
        return interpolateContour(noise,localNoise,atsFm ? fmDistantNoise : legacyDistantNoise,1,local,distant,fringe);
    }

    // ATS advances through the landscape faster than the equivalent drive. Compress only the wait.
    function atsFadeDelay(delay, localScale) {
        const scale = Number.isFinite(localScale) && localScale >= 1 ? localScale : 20;
        return delay / Math.sqrt(scale);
    }
    // Milliseconds. The fractions refer to the digital coverage contour.
    // These are receiver simulation parameters, not measured outage statistics.
    const interruptions = [
        [0.68, 65000, 115000, 110, 270],
        [0.80, 20000,  41000, 250, 650],
        [0.89,  6500,  15000, 500, 1400],
        [0.95,  1450,   4100, 1050, 2900]
    ];
    function dropouts(value, localScale) {
        if (!Number.isFinite(value) || value <= interruptions[0][0]) return null;
        const b = interruptions.findIndex(row => row[0] >= value);
        const i = b < 0 ? interruptions.length - 1 : b;
        const left = interruptions[i-1], right = interruptions[i];
        const fraction = Math.min(1, (value-left[0])/(right[0]-left[0]));
        const at = k => left[k] + (right[k]-left[k])*fraction;
        const minDuration = at(3), maxDuration = at(4);
        // The compressed map makes the truck cross weak reception sooner. Apply
        // a moderated scale to the wait and retain real-time decoder mute durations.
        const minDelay = Math.max(atsFadeDelay(at(1),localScale), 750, maxDuration/2);
        const maxDelay = Math.max(atsFadeDelay(at(2),localScale), minDelay+500);
        return {minDelay,maxDelay,minDuration,maxDuration};
    }
    // The meter uses squared reception values, with two bars starting at
    // 0.50, one at 0.65 and zero at 0.90. Interpolate the programme-to-static
    // target in dB. The weak-signal targets are simulation choices, not RF data.
    // See docs/Reception.md for reference receiver and noise measurements.
    const fmTargets = [[0.20,50], [0.35,36], [0.50,20], [0.65,12],
                       [0.775,3], [0.85,-9], [0.90,-30]];
    const amTargets = [[0,40], [0.20,26], [0.35,18], [0.50,12],
                       [0.575,8], [0.65,3], [0.775,-9], [0.90,-30]];
    const legacyTargets = [[0.20,50], [0.35,30], [0.44,20], [0.50,3],
                           [0.575,-4], [0.65,-10], [0.775,-20], [0.90,-30]];
    const referenceLUFS = -16;
    function analogueMix(reception, band) {
        const r = Math.max(0, Math.min(1, Number(reception) || 0));
        const metric = r*r;
        // Smoothly connect the ETS2 profile to the common two-bar mix.
        if (band==="legacy") {
            if (metric<=0.44) return {program:1,noise:Math.max(0,metric-0.15)};
            if (metric<0.50) {
                const end=calibratedMix(0.50,"legacy");
                const t=(metric-0.44)/0.06;
                return {program:1+t*(end.program-1), noise:0.29+t*(end.noise-0.29)};
            }
        }
        return calibratedMix(metric,band);
    }

    function calibratedMix(metric, band) {
        const am = band==="AM";
        const knots = am ? amTargets : band==="legacy" ? legacyTargets : fmTargets;
        const noiseLUFS = am ? -19.6 : -16.4;
        const ceiling = am ? 0.83 : 0.85;
        if (metric>=1) return {program:0, noise:ceiling};

        if (!am && metric<0.20) return {program:1,noise:0};

        let target = -30;
        for (let i=1;i<knots.length;i++) {
            const a=knots[i-1], b=knots[i];
            if (metric>b[0]) continue;
            const t=(metric-a[0])/(b[0]-a[0]);
            target=a[1]+(b[1]-a[1])*t;
            break;
        }
        // Compensate for the two different recording levels. Normalisation
        // keeps both gains bounded at every master volume, including mute.
        const ratio = Math.pow(10,(referenceLUFS-noiseLUFS-target)/20);
        const program = 1/Math.hypot(1,ratio/ceiling);
        const noise = ratio*program;
        // At zero bars hold static, tapering the remaining programme to silence.
        return {program:program*Math.min(1,(1-metric)/0.10),noise};
    }

    // Match the compiled public catalogue without sending station text,
    // a user's custom URL or a temporary access token to the log endpoint.
    function reference(game, country, station) {
        const source=[game,country,station.name,String(station.url).split(/[?#]/)[0]].join("\n");
        let n=2166136261;
        for (let i=0;i<source.length;i++) n=Math.imul(n^source.charCodeAt(i),16777619);
        return n>>>0;
    }

    return {channel,range,digitalNoise,boosterAnchors,amContourNoise,amLegacyContours,contourNoise,contourDistance,
        fmDistantNoise,atsFadeDelay,dropouts,analogueMix,reference};
})();
