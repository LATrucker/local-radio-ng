// RadioFormats serves ATS and ETS2 in the browser and via require() in Node.js.
// The shared radio-formats.json supplies the current IDs, labels and valid combinations.
// Store verified formats as [categoryId, genreId] or [categoryId].

(function (root, factory) {
    "use strict";
    var api = factory(root);
    if (typeof module === "object" && module.exports) {
        module.exports = api;
    }
    if (root) {
        root.RadioFormats = api;
    }
})(typeof globalThis !== "undefined" ? globalThis : this, function (root) {
    "use strict";

    var scriptSource =
        (root &&
            root.document &&
            root.document.currentScript &&
            root.document.currentScript.src) ||
        "";
    var activeCatalog = null;
    var categoryById = Object.create(null);
    var genreById = Object.create(null);
    var categoryAliases = Object.create(null);
    var gameById = Object.create(null);
    var genreAliases = Object.create(null);
    var pendingLoad = null;
    var pendingUrl = null;
    var currentUrl = null;

    function has(obj, key) {
        return !!obj && Object.prototype.hasOwnProperty.call(obj, key);
    }

    // Parameters value
    // Description Alias lookup normalizes case, accents, apostrophes and punctuation for an exact match.
    function keyOf(value) {
        if (typeof value !== "string") {
            return "";
        }
        var result = value.trim().toLowerCase();
        if (typeof result.normalize === "function") {
            result = result.normalize("NFKD").replace(/[\u0300-\u036f]/g, "");
        }
        return result
            .replace(/[\u2018\u2019\u02bc'`\u00b4]/g, "")
            .replace(/&/g, " and ")
            .replace(/[^a-z0-9]+/g, "_")
            .replace(/^_+|_+$/g, "");
    }

    // The loader clones the supplied catalog before freezing its data.
    function clone(value) {
        return JSON.parse(JSON.stringify(value));
    }

    // Copy JSON fields while retaining the default object prototype.
    function copyCatalogRecord(record) {
        var result = {};
        Object.keys(record).forEach(function (key) {
            if (key !== "__proto__") {
                result[key] = record[key];
            }
        });
        return result;
    }

    // All callers share one immutable copy of the validated catalog.
    function freezeDeep(value) {
        if (!value || typeof value !== "object" || Object.isFrozen(value)) {
            return value;
        }
        Object.keys(value).forEach(function (key) {
            freezeDeep(value[key]);
        });
        return Object.freeze(value);
    }

    // Parameters table, label, id, kind, errors
    // Description The catalog indexes each alternative spelling and reports clashes between format IDs.
    function addAlias(table, label, id, kind, errors) {
        var key = keyOf(label);
        if (!key) {
            errors.push("Empty " + kind + " alias for " + id);
        } else if (has(table, key) && table[key] !== id) {
            errors.push(
                "Ambiguous " +
                    kind +
                    ' alias "' +
                    label +
                    '": ' +
                    table[key] +
                    " / " +
                    id
            );
        } else {
            table[key] = id;
        }
    }

    // Parameters data
    // Description The catalog checks its definitions and references before building the format lookup tables.
    function compile(data) {
        var errors = [];
        var cats = Object.create(null);
        var games = Object.create(null);
        var genres = Object.create(null);
        var catAliases = Object.create(null);
        var genAliases = Object.create(null);

        if (
            !data ||
            typeof data !== "object" ||
            Array.isArray(data) ||
            data.schemaVersion !== 1 ||
            !Array.isArray(data.categories) ||
            !Array.isArray(data.genres)
        ) {
            throw new Error(
                "Unsupported radio-formats.json structure (expected schemaVersion 1)"
            );
        }
        data.categories.forEach(function (c) {
            if (
                !c ||
                !/^[a-z][a-z0-9_]*$/.test(c.id || "") ||
                typeof c.label !== "string" ||
                !Array.isArray(c.genres) ||
                has(cats, c.id)
            ) {
                errors.push("Invalid or duplicate category: " + (c && c.id));
                return;
            }
            cats[c.id] = c;
            addAlias(catAliases, c.id, c.id, "category", errors);
            addAlias(catAliases, c.label, c.id, "category", errors);
            if (c.label_de) {
                addAlias(catAliases, c.label_de, c.id, "category", errors);
            }
            (c.aliases || []).forEach(function (alias) {
                addAlias(catAliases, alias, c.id, "category", errors);
            });
        });
        data.genres.forEach(function (g) {
            if (
                !g ||
                !/^[a-z][a-z0-9_]*$/.test(g.id || "") ||
                typeof g.label !== "string" ||
                !has(cats, g.category) ||
                has(genres, g.id)
            ) {
                errors.push("Invalid or duplicate genre: " + (g && g.id));
                return;
            }
            genres[g.id] = g;
            // English and German labels share the same IDs in the alias index.
            if (
                g.label_de !== undefined &&
                (typeof g.label_de !== "string" || !g.label_de.trim())
            ) {
                errors.push("Invalid German genre label: " + g.id);
            }
            addAlias(genAliases, g.id, g.id, "genre", errors);
            addAlias(genAliases, g.label, g.id, "genre", errors);
            if (g.label_de) {
                addAlias(genAliases, g.label_de, g.id, "genre", errors);
            }
            if (g.longLabel) {
                addAlias(genAliases, g.longLabel, g.id, "genre", errors);
            }
            (g.aliases || []).forEach(function (alias) {
                addAlias(genAliases, alias, g.id, "genre", errors);
            });
        });
        data.categories.forEach(function (c) {
            if (!has(cats, c.id)) {
                return;
            }
            var seen = Object.create(null);
            c.genres.forEach(function (genreId) {
                if (
                    !has(genres, genreId) ||
                    genres[genreId].category !== c.id ||
                    seen[genreId]
                ) {
                    errors.push(
                        "Invalid or duplicate category/genre pair: " +
                            c.id +
                            "/" +
                            genreId
                    );
                }
                seen[genreId] = true;
            });
            // A genre keeps its native category when it is offered under another category.
            // Only configured categories may serve as broad programme genres.
            var extras = Object.create(null);
            (c.additionalGenres || []).forEach(function (genreId) {
                if (
                    (!has(cats, genreId) && !has(genres, genreId)) ||
                    has(extras, genreId) ||
                    seen[genreId]
                ) {
                    errors.push(
                        "Invalid or duplicate additional genre: " +
                            c.id +
                            "/" +
                            genreId
                    );
                }
                extras[genreId] = true;
            });
        });
        // Game profiles control settings and editor choices for one shared format catalog.
        if (
            !data.games ||
            typeof data.games !== "object" ||
            Array.isArray(data.games)
        ) {
            errors.push("Missing games section for ATS and ETS2");
        } else {
            ["ats", "ets2"].forEach(function (game) {
                var profile = data.games[game];
                if (
                    !profile ||
                    !Array.isArray(profile.categoryIds) ||
                    typeof profile.genreFilters !== "boolean" ||
                    typeof profile.individualStationExclusions !== "boolean" ||
                    typeof profile.allowSharedCategoriesInEditor !==
                        "boolean" ||
                    typeof profile.formatDisplay !== "boolean" ||
                    typeof profile.usesSharedCatalog !== "boolean"
                ) {
                    errors.push("Invalid game profile: " + game);
                    return;
                }
                var seen = Object.create(null);
                profile.categoryIds.forEach(function (id) {
                    if (!has(cats, id) || has(seen, id)) {
                        errors.push(
                            "Invalid or duplicate game category: " +
                                game +
                                "/" +
                                id
                        );
                    }
                    seen[id] = true;
                });
                games[game] = profile;
            });
            if (games.ets2 && games.ets2.genreFilters) {
                errors.push("ETS2 must not enable category/genre blocking");
            }
            if (games.ats && !games.ats.genreFilters) {
                errors.push(
                    "ATS category/genre blocking must remain available"
                );
            }
        }
        // A shared genre still belongs to one native category.
        data.genres.forEach(function (g) {
            if (g && has(genres, g.id) && cats[g.category].genres.indexOf(g.id) === -1) {
                errors.push("Genre missing from owning category: " + g.category + "/" + g.id);
            }
        });
        if (errors.length) {
            throw new Error(
                "Invalid radio format catalog:\n- " + errors.join("\n- ")
            );
        }
        return {
            categories: cats,
            genres: genres,
            games: games,
            categoryAliases: catAliases,
            genreAliases: genAliases
        };
    }

    // Parameters input
    // Description Callers can check a candidate catalog and see its errors before installing it.
    function validateCatalog(input) {
        try {
            compile(input);
            return { valid: true, errors: [] };
        } catch (error) {
            return { valid: false, errors: [String(error.message || error)] };
        }
    }

    // Parameters input
    // Description The player installs a validated, read-only copy so all lookups use the same definitions.
    function setCatalog(input) {
        var data = clone(input);
        var index = compile(data);
        activeCatalog = freezeDeep(data);
        categoryById = index.categories;
        genreById = index.genres;
        gameById = index.games;
        // Installing a catalog directly clears the source URL for subsequent loads.
        currentUrl = null;
        categoryAliases = index.categoryAliases;
        genreAliases = index.genreAliases;
        return activeCatalog;
    }

    // Description The loader finds the catalog beside this script so both files can move together.
    function defaultUrl() {
        if (scriptSource && typeof URL !== "undefined") {
            return new URL("./radio-formats.json", scriptSource).toString();
        }
        return "lib/js/radio-formats.json";
    }

    // Parameters url or options.url, options.force, options.fetchImpl
    // Description The loader fetches and caches the validated catalog for repeated lookups.
    function load(options) {
        if (typeof options === "string") {
            options = { url: options };
        }
        options = options || {};
        var url = options.url || defaultUrl();
        if (
            !options.force &&
            activeCatalog &&
            (currentUrl === url || (!currentUrl && !options.url))
        ) {
            return Promise.resolve(activeCatalog);
        }
        if (!options.force && pendingLoad && pendingUrl === url) {
            return pendingLoad;
        }
        var fetcher = options.fetchImpl || (root && root.fetch);
        if (typeof fetcher !== "function") {
            return Promise.reject(
                new Error(
                    "Fetch API unavailable: supply fetchImpl or use setCatalog()"
                )
            );
        }
        var request = Promise.resolve()
            .then(function () {
                return fetcher.call(root, url, { cache: "no-cache" });
            })
            .then(function (response) {
                if (!response || !response.ok) {
                    throw new Error(
                        "HTTP error loading radio formats: " +
                            (response && response.status != null
                                ? response.status
                                : "no response")
                    );
                }
                return response.json();
            })
            .then(function (data) {
                var installed = setCatalog(data);
                currentUrl = url;
                return installed;
            });
        pendingLoad = request;
        pendingUrl = url;
        request.then(
            function () {
                if (pendingLoad === request) {
                    pendingLoad = null;
                    pendingUrl = null;
                }
            },
            function () {
                if (pendingLoad === request) {
                    pendingLoad = null;
                    pendingUrl = null;
                }
            }
        );
        return request;
    }

    // Callers can read the validated catalog when they need its full configuration.
    function getCatalog() {
        return activeCatalog;
    }
    // The interface checks whether the catalog is ready before offering format choices.
    function isReady() {
        return !!activeCatalog;
    }
    // Parameters value
    // Description Category aliases resolve to a single ID so filters accept older names.
    function normalizeCategory(value) {
        return categoryAliases[keyOf(value)] || null;
    }
    // Parameters value
    // Description Current genre IDs and labels use the same lookup.
    function normalizeGenre(value) {
        return genreAliases[keyOf(value)] || null;
    }

    // The interface gets the German category label when it is available and requested.
    function categoryLabel(c, locale) {
        return (
            (locale &&
                String(locale).toLowerCase().indexOf("de") === 0 &&
                c.label_de) ||
            c.label
        );
    }

    // Genres use the German label when available and fall back to the original term.
    function genreLabel(g, locale, longLabel) {
        var german = locale && String(locale).toLowerCase().indexOf("de") === 0;
        if (german) {
            return (
                (longLabel && g.longLabel_de) ||
                g.label_de ||
                (longLabel && g.longLabel) ||
                g.label
            );
        }
        return (longLabel && g.longLabel) || g.label;
    }

    // Parameters game
    // Description The interface reads the game profile to decide which catalog settings it can offer.
    function getGameProfile(game) {
        var id = typeof game === "string" ? game.toLowerCase().trim() : "";
        return has(gameById, id) ? gameById[id] : null;
    }

    // Parameters game, options.purpose, options.locale
    // Description The interface lists the categories allowed for the selected game and screen.
    function getCategoriesForGame(game, options) {
        options = options || {};
        var profile = getGameProfile(game);
        if (!profile) {
            return [];
        }
        var ids = profile.categoryIds.slice();
        if (
            options.purpose === "editor" &&
            profile.allowSharedCategoriesInEditor
        ) {
            ids = activeCatalog.categories.map(function (category) {
                return category.id;
            });
        }
        return ids
            .map(function (id) {
                return getCategory(id, options.locale);
            })
            .filter(Boolean);
    }

    // Parameters game, category, options.purpose, options.locale
    // Description The interface lists selectable genres within a category visible on the chosen game screen.
    function getGenresForGame(game, category, options) {
        options = options || {};
        var visible = getCategoriesForGame(game, options);
        var id = normalizeCategory(category);
        if (
            !id ||
            !visible.some(function (item) {
                return item.id === id;
            })
        ) {
            return [];
        }
        return getGenres(id, options.locale);
    }

    // Parameters game
    // Description Settings reads the game profile to decide whether to show genre filters.
    function isGenreFilteringEnabled(game) {
        var profile = getGameProfile(game);
        return !!(profile && profile.genreFilters);
    }

    // Existing callers can still request the complete list of shared categories.
    function getCategories(locale) {
        if (!activeCatalog) {
            return [];
        }
        return activeCatalog.categories.map(function (c) {
            return {
                id: c.id,
                label: categoryLabel(c, locale),
                genreCount: selectableGenreCount(c),
                sharedGenres: (c.additionalGenres || []).length > 0
            };
        });
    }

    // Parameters value, locale
    // Description The interface gets one category's local label and genre count from its ID or alias.
    function getCategory(value, locale) {
        var id = normalizeCategory(value);
        var c = id && categoryById[id];
        if (!c) {
            return null;
        }
        return {
            id: id,
            label: categoryLabel(c, locale),
            genreCount: selectableGenreCount(c),
            sharedGenres: (c.additionalGenres || []).length > 0
        };
    }

    // The picker counts the genres it can offer for a category.
    function selectableGenreCount(category) {
        return category.genres.length + (category.additionalGenres || []).length;
    }

    // Only the native genres and explicitly listed shared pairs are valid.
    function isAllowedPair(categoryId, genreId) {
        var category = categoryById[categoryId];
        return !!category && (!genreId ||
            category.genres.indexOf(genreId) !== -1 ||
            (category.additionalGenres || []).indexOf(genreId) !== -1);
    }

    // Parameters value, category, locale
    // Description The interface resolves a genre's canonical ID and label for the selected language and category.
    function getGenre(value, category, locale) {
        var canonicalCategory = category && normalizeCategory(category);
        var id = normalizeGenre(value);
        if (!id && canonicalCategory) {
            var broad = normalizeCategory(value);
            if (broad && isAllowedPair(canonicalCategory, broad)) {
                id = broad;
            }
        }
        if (!id) {
            return null;
        }
        var g = genreById[id];
        if (canonicalCategory && !isAllowedPair(canonicalCategory, id)) {
            return null;
        }
        if (g) {
            var german =
                locale && String(locale).toLowerCase().indexOf("de") === 0;
            return {
                id: g.id,
                label: genreLabel(g, locale, false),
                longLabel: genreLabel(g, locale, true),
                sourceCategory: g.category,
                description:
                    (german && g.description_de) || g.description || "",
                specialist: false
            };
        }
        var broadCategory = categoryById[id];
        return broadCategory
            ? {
                  id: id,
                  label: categoryLabel(broadCategory, locale),
                  longLabel: broadCategory.label,
                  sourceCategory: id
              }
            : null;
    }

    // Parameters category, locale
    // Description The editor gets the selectable genres for the category it is displaying.
    function getGenres(category, locale) {
        var id = normalizeCategory(category);
        var c = id && categoryById[id];
        if (!c) {
            return [];
        }
        var ids = c.genres.concat(c.additionalGenres || []);
        return ids
            .map(function (genreId) {
                return getGenre(genreId, id, locale);
            })
            .filter(Boolean)
            .sort(function (a, b) {
                return a.label.localeCompare(b.label, "en");
            });
    }

    // Parameters input, options (inferCategoryFromGenre)
    // Description Stored arrays, objects and known labels become canonical IDs for filters and display.
    function normalizeFormat(input, options) {
        options = options || {};
        if (!activeCatalog || input == null || input === "") {
            return null;
        }
        var items;
        if (Array.isArray(input)) {
            if (input.length < 1 || input.length > 2) {
                return null;
            }
            items = input;
        } else if (typeof input === "string") {
            var direct = normalizeCategory(input);
            if (direct) {
                return [direct];
            }
            var knownGenre = normalizeGenre(input);
            if (knownGenre && options.inferCategoryFromGenre !== false) {
                var owningCategory = genreById[knownGenre].category;
                // New selections check a standalone genre against the category's selectable combinations.
                return isAllowedPair(owningCategory, knownGenre)
                    ? [owningCategory, knownGenre]
                    : null;
            }
            return null;
        } else if (typeof input === "object" && !Array.isArray(input)) {
            if (!has(input, "category")) {
                return null;
            }
            items = has(input, "genre")
                ? [input.category, input.genre]
                : [input.category];
        } else {
            return null;
        }

        var category = normalizeCategory(items[0]);
        if (!category) {
            return null;
        }
        if (items.length === 1) {
            return [category];
        }
        if (typeof items[1] !== "string" || !items[1].trim()) {
            return null;
        }
        var genre = normalizeGenre(items[1]);
        if (!genre) {
            // A broad category can serve as a genre when the catalogue lists the pair.
            var broad = normalizeCategory(items[1]);
            if (broad && isAllowedPair(category, broad)) {
                genre = broad;
            }
        }
        return genre && isAllowedPair(category, genre)
            ? [category, genre]
            : null;
    }

    // Parameters input, options (allowMissing, strictCanonical)
    // Description Validation reports missing or invalid values and shows when a saved format needs migration.
    function validateFormat(input, options) {
        options = options || {};
        if (!activeCatalog) {
            return {
                valid: false,
                assigned: false,
                format: null,
                errors: ["catalog_not_loaded"]
            };
        }
        var missing = input === undefined;
        if (missing) {
            return {
                valid: options.allowMissing !== false,
                assigned: false,
                format: null,
                errors: options.allowMissing === false ? ["missing_format"] : []
            };
        }
        var canonical = normalizeFormat(input, {
            inferCategoryFromGenre: !options.strictCanonical
        });
        if (!canonical) {
            return {
                valid: false,
                assigned: false,
                format: null,
                errors: ["invalid_category_genre_combination_or_shape"]
            };
        }
        if (
            options.strictCanonical &&
            (!Array.isArray(input) ||
                JSON.stringify(input) !== JSON.stringify(canonical))
        ) {
            return {
                valid: false,
                assigned: true,
                format: canonical,
                errors: ["non_canonical_format"]
            };
        }
        return {
            valid: true,
            assigned: true,
            format: canonical,
            errors: [],
            migrated: JSON.stringify(input) !== JSON.stringify(canonical)
        };
    }

    // Parameters input, options (locale, longLabel, includeCategory)
    // Description The interface chooses the short label or full radio term for a stored format.
    function formatLabel(input, options) {
        options = options || {};
        var format = normalizeFormat(input);
        if (!format) {
            return "";
        }
        var c = categoryById[format[0]];
        if (format.length === 1) {
            return categoryLabel(c, options.locale);
        }
        var g = getGenre(format[1], format[0], options.locale);
        if (!g) {
            return "";
        }
        var label = options.longLabel ? g.longLabel : g.label;
        return options.includeCategory
            ? categoryLabel(c, options.locale) + " · " + label
            : label;
    }

    // Normalize only the declared format field and preserve other station metadata.
    function migrateStation(station) {
        if (!station || typeof station !== "object" || Array.isArray(station)) {
            return { station: station, changed: false, warnings: ["invalid_station"] };
        }
        var output = copyCatalogRecord(station);
        if (!has(station, "format")) {
            return { station: output, changed: false, warnings: [] };
        }
        var format = normalizeFormat(station.format);
        if (!format) {
            return { station: output, changed: false, warnings: ["invalid_format_preserved"] };
        }
        var changed = JSON.stringify(station.format) !== JSON.stringify(format);
        if (changed) {
            output.format = format;
        }
        return { station: output, changed: changed, warnings: [] };
    }

    // Parameters stations
    // Description Migration updates stored formats while keeping the original flat or market-grouped list.
    function migrateStations(stations) {
        // Migration supports the market maps in stations-america.js and stations-europe.js as well as flat lists.
        if (!stations || typeof stations !== "object") {
            throw new TypeError(
                "migrateStations requires a station array or city-to-stations map"
            );
        }
        var warnings = [];
        var modified = 0;
        function migrateList(list, city) {
            return list.map(function (station, index) {
                var result = migrateStation(station);
                if (result.changed) {
                    modified++;
                }
                result.warnings.forEach(function (code) {
                    var item = { index: index, code: code };
                    if (city !== null) {
                        item.city = city;
                    }
                    warnings.push(item);
                });
                return result.station;
            });
        }
        if (Array.isArray(stations)) {
            return {
                stations: migrateList(stations, null),
                changed: modified,
                warnings: warnings
            };
        }
        var output = {};
        Object.keys(stations).forEach(function (city) {
            if (city === "__proto__") {
                warnings.push({ city: city, code: "reserved_market_key" });
                return;
            }
            if (Array.isArray(stations[city])) {
                output[city] = migrateList(stations[city], city);
            } else {
                // Migration copies additional market metadata as supplied.
                output[city] = stations[city];
                warnings.push({
                    city: city,
                    code: "non_station_list_preserved"
                });
            }
        });
        return { stations: output, changed: modified, warnings: warnings };
    }

    // Filter lists keep the first occurrence of each ID to preserve their order.
    function unique(values) {
        return Array.from(new Set(values));
    }
    // Game ATS | Parameters array, kind, warnings
    // Description ATS filter migration maps saved names to current IDs and reports entries it cannot resolve.
    function normalizedIds(array, kind, warnings) {
        if (array == null) {
            return [];
        }
        if (!Array.isArray(array)) {
            warnings.push("invalid_" + kind + "_list");
            return [];
        }
        return unique(
            array
                .map(function (value) {
                    var id =
                        kind === "category"
                            ? normalizeCategory(value)
                            : normalizeGenre(value);
                    // Filter lists can include category IDs that double as programme genres.
                    if (!id && kind === "genre") {
                        id = categoryById[keyOf(value)] && keyOf(value);
                    }
                    if (!id) {
                        warnings.push(
                            "unmapped_" + kind + ": " + String(value)
                        );
                    }
                    return id;
                })
                .filter(Boolean)
        );
    }

    // Parameters input, options (game, expandCategories, stripLegacy)
    // Description ATS migration updates saved filter IDs and can expand disabled categories to their own genres.
    function migrateFilterSettings(input, options) {
        options = options || {};
        var warnings = [];
        if (!activeCatalog) {
            return {
                settings: input,
                changed: false,
                warnings: ["catalog_not_loaded"]
            };
        }
        if (!input || typeof input !== "object" || Array.isArray(input)) {
            return {
                settings: input,
                changed: false,
                warnings: ["invalid_settings"]
            };
        }
        // ETS2 returns the saved filters so they remain available when switching back to ATS.
        if (options.game && !isGenreFilteringEnabled(options.game)) {
            return {
                settings: copyCatalogRecord(input),
                changed: false,
                warnings: ["genre_filters_not_supported_for_game"]
            };
        }
        var result = copyCatalogRecord(input);
        var cats = normalizedIds(
            input.disabledCategories ||
                input.blockedCategories ||
                input.excludedCategories,
            "category",
            warnings
        );
        var genres = normalizedIds(
            input.disabledGenres || input.blockedGenres || input.excludedGenres,
            "genre",
            warnings
        );
        if (options.expandCategories !== false) {
            cats.forEach(function (id) {
                // Expanding a category adds only its own genres, so shared genres remain available elsewhere.
                genres = genres.concat(categoryById[id].genres);
            });
        }
        if (
            has(input, "disabledCategories") ||
            has(input, "blockedCategories") ||
            has(input, "excludedCategories")
        ) {
            result.disabledCategories = cats;
        }
        if (
            has(input, "disabledGenres") ||
            has(input, "blockedGenres") ||
            has(input, "excludedGenres") ||
            (options.expandCategories !== false && cats.length)
        ) {
            result.disabledGenres = unique(genres);
        }
        // The caller can request a clean export that drops the old field names.
        if (options.stripLegacy) {
            [
                "blockedCategories",
                "excludedCategories",
                "blockedGenres",
                "excludedGenres"
            ].forEach(function (key) {
                delete result[key];
            });
        }
        return {
            settings: result,
            changed: JSON.stringify(input) !== JSON.stringify(result),
            warnings: warnings
        };
    }

    // Filter lookups use array entries, set membership or a map's own keys.
    function contains(collection, id) {
        if (id == null || !collection) {
            return false;
        }
        if (Array.isArray(collection)) {
            return collection.indexOf(id) !== -1;
        }
        if (collection instanceof Set) {
            return collection.has(id);
        }
        if (typeof collection === "object") {
            return has(collection, id) && !!collection[id];
        }
        return false;
    }

    // Parameters station, options (game, excludedStations, favorites, disabledCategories, disabledGenres)
    // Description The filter checks station exclusions first and lets ATS favourites bypass format filters.
    function isStationAllowed(station, options) {
        options = options || {};
        if (!station || typeof station !== "object") {
            return false;
        }
        var id =
            options.stationId !== undefined
                ? options.stationId
                : station.id || station.callsign || station.url || null;
        if (
            options.isExcluded === true ||
            contains(options.excludedStations, id)
        ) {
            return false;
        }
        if (!isGenreFilteringEnabled(options.game || "ats")) {
            return true;
        }
        if (options.isFavorite === true || contains(options.favorites, id)) {
            return true;
        }
        var format = normalizeFormat(station.format);
        // Stations with unknown formats stay available unless explicitly excluded.
        if (!format) {
            return true;
        }
        var cats =
            options.disabledCategories || options.blockedCategories || [];
        var genres = options.disabledGenres || options.blockedGenres || [];
        var isBlocked = function (items, id, normalizer) {
            if (!items) {
                return false;
            }
            if (items instanceof Set || Array.isArray(items)) {
                return Array.from(items).some(function (value) {
                    return normalizer(value) === id;
                });
            }
            return Object.keys(items).some(function (value) {
                return items[value] && normalizer(value) === id;
            });
        };
        if (isBlocked(cats, format[0], normalizeCategory)) {
            return false;
        }
        if (
            format.length > 1 &&
            isBlocked(genres, format[1], function (value) {
                return normalizeGenre(value) || normalizeCategory(value);
            })
        ) {
            return false;
        }
        return true;
    }

    // Parameters query, options (game, category, purpose, locale, limit)
    // Description The picker searches format labels and aliases within the requested game, screen or category.
    function search(query, options) {
        options = options || {};
        var needle = keyOf(query);
        if (!needle || !activeCatalog) {
            return [];
        }
        var limit = Math.max(1, Math.min(500, Number(options.limit) || 50));
        var categoryFilter = options.category
            ? normalizeCategory(options.category)
            : null;
        if (options.category && !categoryFilter) {
            return [];
        }
        // An explicit game narrows search results to the categories available in its picker.
        var allowedCategories = null;
        if (options.game) {
            allowedCategories = getCategoriesForGame(options.game, options).map(
                function (category) {
                    return category.id;
                }
            );
            if (
                categoryFilter &&
                allowedCategories.indexOf(categoryFilter) === -1
            ) {
                return [];
            }
        }
        var matches = [];
        activeCatalog.categories.forEach(function (c) {
            if (categoryFilter && categoryFilter !== c.id) {
                return;
            }
            if (allowedCategories && allowedCategories.indexOf(c.id) === -1) {
                return;
            }
            var tokens = [c.id, c.label, c.label_de].concat(c.aliases || []);
            if (
                tokens.some(function (x) {
                    return keyOf(x).indexOf(needle) !== -1;
                })
            ) {
                matches.push({
                    type: "category",
                    id: c.id,
                    label: categoryLabel(c, options.locale)
                });
            }
        });
        (categoryFilter
            ? getGenres(categoryFilter, options.locale)
            : activeCatalog.genres.map(function (g) {
                  return getGenre(g.id, null, options.locale);
              })
        ).forEach(function (g) {
            var original = genreById[g.id];
            // The search index includes English and German labels for every interface language.
            var tokens = [
                g.id,
                g.label,
                g.longLabel,
                original && original.label,
                original && original.label_de,
                original && original.longLabel,
                original && original.longLabel_de
            ].concat((original && original.aliases) || []);
            if (
                allowedCategories &&
                allowedCategories.indexOf(
                    categoryFilter || g.sourceCategory
                ) === -1
            ) {
                return;
            }
            if (
                tokens.some(function (x) {
                    return keyOf(x).indexOf(needle) !== -1;
                })
            ) {
                matches.push({
                    type: "genre",
                    id: g.id,
                    label: g.label,
                    category: categoryFilter || g.sourceCategory
                });
            }
        });
        return matches.slice(0, limit);
    }

    return Object.freeze({
        version: "1.14.0",
        load: load,
        setCatalog: setCatalog,
        validateCatalog: validateCatalog,
        getCatalog: getCatalog,
        isReady: isReady,
        getGameProfile: getGameProfile,
        getCategoriesForGame: getCategoriesForGame,
        getGenresForGame: getGenresForGame,
        isGenreFilteringEnabled: isGenreFilteringEnabled,
        getCategories: getCategories,
        getCategory: getCategory,
        getGenres: getGenres,
        getGenre: getGenre,
        normalizeCategory: normalizeCategory,
        normalizeGenre: normalizeGenre,
        normalizeFormat: normalizeFormat,
        validateFormat: validateFormat,
        formatLabel: formatLabel,
        isAllowedPair: isAllowedPair,
        migrateStation: migrateStation,
        migrateStations: migrateStations,
        migrateFilterSettings: migrateFilterSettings,
        isStationAllowed: isStationAllowed,
        search: search
    });
});
