/*
 * Versionist — shows the edition of each movie next to its title in jellyfin-web.
 * Injected into index.html by the plugin. Works on the DOM only (no dependency on
 * jellyfin-web internals other than the global ApiClient), so it survives web updates.
 */
(function () {
    'use strict';

    if (window.__versionist) {
        return;
    }
    window.__versionist = true;

    var BATCH_DELAY = 80;
    var cache = new Map();        // itemId -> edition object | null
    var pending = new Set();      // itemIds waiting for a request
    var batchTimer = null;
    var scanTimer = null;
    var isAdmin = null;           // null = unknown yet
    var currentLang = null;
    var buttonPending = null;     // item id whose admin button is being added

    // ---------- UI strings (labels of editions come from the server) ----------
    var STRINGS = {
        en: { button: 'Edition', title: 'Movie edition', automatic: 'Automatic', none: 'No edition', custom: 'Custom text…', text: 'Text', color: 'Colour', defaultColor: 'Default colour', save: 'Save', cancel: 'Cancel', detected: 'Detected', manual: 'Set manually', error: 'Could not save the edition.' },
        fr: { button: 'Version', title: 'Version du film', automatic: 'Automatique', none: 'Aucune version', custom: 'Texte libre…', text: 'Texte', color: 'Couleur', defaultColor: 'Couleur par défaut', save: 'Enregistrer', cancel: 'Annuler', detected: 'Détectée', manual: 'Définie manuellement', error: 'Impossible d’enregistrer la version.' },
        de: { button: 'Fassung', title: 'Filmfassung', automatic: 'Automatisch', none: 'Keine Fassung', custom: 'Eigener Text…', text: 'Text', color: 'Farbe', defaultColor: 'Standardfarbe', save: 'Speichern', cancel: 'Abbrechen', detected: 'Erkannt', manual: 'Manuell festgelegt', error: 'Die Fassung konnte nicht gespeichert werden.' },
        es: { button: 'Versión', title: 'Versión de la película', automatic: 'Automática', none: 'Sin versión', custom: 'Texto libre…', text: 'Texto', color: 'Color', defaultColor: 'Color predeterminado', save: 'Guardar', cancel: 'Cancelar', detected: 'Detectada', manual: 'Definida manualmente', error: 'No se pudo guardar la versión.' },
        it: { button: 'Versione', title: 'Versione del film', automatic: 'Automatica', none: 'Nessuna versione', custom: 'Testo libero…', text: 'Testo', color: 'Colore', defaultColor: 'Colore predefinito', save: 'Salva', cancel: 'Annulla', detected: 'Rilevata', manual: 'Impostata manualmente', error: 'Impossibile salvare la versione.' },
        pt: { button: 'Versão', title: 'Versão do filme', automatic: 'Automática', none: 'Sem versão', custom: 'Texto livre…', text: 'Texto', color: 'Cor', defaultColor: 'Cor predefinida', save: 'Guardar', cancel: 'Cancelar', detected: 'Detetada', manual: 'Definida manualmente', error: 'Não foi possível guardar a versão.' },
        'pt-br': { save: 'Salvar', detected: 'Detectada', error: 'Não foi possível salvar a versão.', defaultColor: 'Cor padrão' },
        nl: { button: 'Versie', title: 'Filmversie', automatic: 'Automatisch', none: 'Geen versie', custom: 'Eigen tekst…', text: 'Tekst', color: 'Kleur', defaultColor: 'Standaardkleur', save: 'Opslaan', cancel: 'Annuleren', detected: 'Gedetecteerd', manual: 'Handmatig ingesteld', error: 'De versie kon niet worden opgeslagen.' }
    };

    function lang() {
        return (document.documentElement.getAttribute('lang') || navigator.language || 'en').toLowerCase();
    }

    function t(key) {
        var l = lang();
        var base = l.split('-')[0];
        return (STRINGS[l] && STRINGS[l][key]) || (STRINGS[base] && STRINGS[base][key]) || STRINGS.en[key];
    }

    // ---------- API ----------
    function api() {
        var client = window.ApiClient;
        return client && client.accessToken && client.accessToken() ? client : null;
    }

    function url(path, params) {
        var client = api();
        var base = client.serverAddress ? client.serverAddress() : '';
        var query = params ? '?' + new URLSearchParams(params).toString() : '';
        return base.replace(/\/$/, '') + '/' + path + query;
    }

    function request(method, path, params, body) {
        var client = api();
        if (!client) {
            return Promise.reject(new Error('not signed in'));
        }
        var headers = { Authorization: 'MediaBrowser Token="' + client.accessToken() + '"' };
        if (body !== undefined) {
            headers['Content-Type'] = 'application/json';
        }
        return fetch(url(path, params), {
            method: method,
            headers: headers,
            body: body === undefined ? undefined : JSON.stringify(body)
        }).then(function (r) {
            if (!r.ok) {
                throw new Error('HTTP ' + r.status);
            }
            return r.status === 204 ? null : r.json();
        });
    }

    function checkAdmin() {
        if (isAdmin !== null || !api()) {
            return;
        }
        isAdmin = false;
        request('GET', 'Users/Me').then(function (user) {
            isAdmin = !!(user && user.Policy && user.Policy.IsAdministrator);
            if (isAdmin) {
                scheduleScan();
            }
        }).catch(function () {
            isAdmin = null;
        });
    }

    // ---------- batching ----------
    function want(id) {
        if (!cache.has(id)) {
            pending.add(id);
            if (!batchTimer) {
                batchTimer = setTimeout(flush, BATCH_DELAY);
            }
        }
    }

    function flush() {
        batchTimer = null;
        if (!api() || pending.size === 0) {
            return;
        }
        var ids = Array.from(pending).slice(0, 200);
        ids.forEach(function (id) { pending.delete(id); });
        request('GET', 'Versionist/Items', { ids: ids.join(','), lang: lang() }).then(function (result) {
            ids.forEach(function (id) {
                cache.set(id, (result && (result[id] || result[id.toLowerCase()])) || null);
            });
            scan();
        }).catch(function () {
            // Leave them uncached: the next scan retries.
        });
        if (pending.size > 0) {
            batchTimer = setTimeout(flush, BATCH_DELAY);
        }
    }

    // ---------- rendering ----------
    function makeLabel(edition, tag, className) {
        var el = document.createElement(tag);
        el.className = className;
        el.textContent = edition.Label;
        el.style.color = edition.Color;
        el.title = edition.Label;
        el.setAttribute('data-versionist-key', edition.Key);
        return el;
    }

    // Keeps exactly one label in `container` for `id`; returns true when handled.
    function render(host, id, edition, create) {
        var existing = host.querySelector(':scope > .versionist-label, :scope .versionist-label');
        var stamp = edition ? id + '|' + edition.Key + '|' + edition.Label + '|' + edition.Color : id + '|';
        if (host.getAttribute('data-versionist') === stamp && (existing || !edition)) {
            return;
        }
        if (existing) {
            existing.remove();
        }
        host.setAttribute('data-versionist', stamp);
        if (edition) {
            create(edition);
        }
    }

    function processCard(card) {
        var id = card.getAttribute('data-id');
        var type = card.getAttribute('data-type');
        if (!id || (type && type !== 'Movie')) {
            return;
        }
        if (!cache.has(id)) {
            want(id);
            return;
        }
        var footer = card.querySelector('.cardFooter') || card;
        var first = footer.querySelector('.cardText-first') || footer.querySelector('.cardText');
        if (!first) {
            return;
        }
        render(footer, id, cache.get(id), function (edition) {
            var line = makeLabel(edition, 'div', 'cardText versionist-label versionist-card');
            if (first.classList.contains('cardTextCentered')) {
                line.classList.add('cardTextCentered');
            }
            first.insertAdjacentElement('afterend', line);
        });
    }

    function processListItem(item) {
        var id = item.getAttribute('data-id');
        var type = item.getAttribute('data-type');
        if (!id || (type && type !== 'Movie')) {
            return;
        }
        if (!cache.has(id)) {
            want(id);
            return;
        }
        var text = item.querySelector('.listItemBodyText');
        if (!text) {
            return;
        }
        render(text, id, cache.get(id), function (edition) {
            text.appendChild(makeLabel(edition, 'span', 'versionist-label versionist-inline'));
        });
    }

    function detailItemId() {
        var hash = window.location.hash || '';
        var q = hash.indexOf('?');
        if (!/details/i.test(hash) || q < 0) {
            return null;
        }
        return new URLSearchParams(hash.substring(q + 1)).get('id');
    }

    function processDetail() {
        var id = detailItemId();
        if (!id) {
            return;
        }
        var page = document.querySelector('.itemDetailPage:not(.hide)') || document;
        var container = page.querySelector('.nameContainer');
        if (!container) {
            return;
        }
        if (!cache.has(id)) {
            want(id);
            return;
        }
        var title = container.querySelector('.itemName.parentNameLast') || container.querySelector('h1.itemName') || container.querySelector('.itemName');
        if (title) {
            render(title, id, cache.get(id), function (edition) {
                title.appendChild(makeLabel(edition, 'span', 'versionist-label versionist-detail'));
            });
        }
        if (isAdmin) {
            addAdminButton(page, id);
        }
    }

    function addAdminButton(page, id) {
        var buttons = page.querySelector('.mainDetailButtons');
        if (!buttons) {
            return;
        }
        var existing = buttons.querySelector('.btnVersionist');
        if (existing) {
            if (existing.getAttribute('data-id') === id) {
                return;
            }
            existing.remove();
        }
        if (buttonPending === id) {
            return;
        }
        buttonPending = id;
        // Only for movies: the server answers 404 for anything else.
        request('GET', 'Versionist/Items/' + id, { lang: lang() }).then(function () {
            buttonPending = null;
            if (buttons.querySelector('.btnVersionist') || detailItemId() !== id) {
                return;
            }
            var button = document.createElement('button');
            button.setAttribute('is', 'emby-button');
            button.type = 'button';
            button.className = 'button-flat detailButton btnVersionist';
            button.setAttribute('data-id', id);
            button.title = t('button');
            button.innerHTML = '<div class="detailButton-content"><span class="material-icons detailButton-icon edit" aria-hidden="true"></span></div>';
            button.addEventListener('click', function () { openDialog(id); });
            buttons.appendChild(button);
        }).catch(function () { /* not a movie: keep buttonPending so we do not ask again */ });
    }

    // ---------- player ----------
    // The player does not show the item id in the page, so the item being played is taken from
    // the web app's own requests: PlaybackInfo (as soon as playback is prepared) and the
    // "playback started" report, which also carries the media source, i.e. the exact version.
    var playing = null;          // { itemId, sourceId }
    var playingInfo = new Map(); // itemId -> Versionist/Items/{id} result | null (not a movie)

    function normId(id) {
        return (id || '').toString().replace(/-/g, '').toLowerCase();
    }

    function setPlaying(itemId, sourceId) {
        itemId = normId(itemId);
        if (!/^[0-9a-f]{32}$/.test(itemId)) {
            return;
        }
        sourceId = normId(sourceId) || null;
        if (playing && playing.itemId === itemId && (!sourceId || playing.sourceId === sourceId)) {
            return;
        }
        playing = { itemId: itemId, sourceId: sourceId };
        scheduleScan();
    }

    function readBody(body) {
        if (typeof body !== 'string') {
            return null;
        }
        try {
            return JSON.parse(body);
        } catch (e) {
            return null;
        }
    }

    function inspectRequest(method, address, body) {
        var u = (address || '').toString();
        var m = /\/Items\/([0-9a-fA-F-]{32,36})\/PlaybackInfo/.exec(u);
        if (m) {
            var data = readBody(body) || {};
            var q = /[?&]MediaSourceId=([0-9a-fA-F-]+)/i.exec(u);
            setPlaying(m[1], data.MediaSourceId || (q && q[1]));
            return;
        }
        if (/\/Sessions\/Playing\/Stopped/i.test(u)) {
            playing = null;
            scheduleScan();
            return;
        }
        if (/\/Sessions\/Playing(\?|$)/i.test(u) && /post/i.test(method || '')) {
            var report = readBody(body);
            if (report && report.ItemId) {
                setPlaying(report.ItemId, report.MediaSourceId);
            }
        }
    }

    (function watchRequests() {
        if (window.fetch) {
            var originalFetch = window.fetch;
            window.fetch = function (input, init) {
                try {
                    var address = typeof input === 'string' ? input : (input && input.url);
                    inspectRequest((init && init.method) || (input && input.method) || 'GET', address, init && init.body);
                } catch (e) { /* never break the app */ }
                return originalFetch.apply(this, arguments);
            };
        }
        var open = XMLHttpRequest.prototype.open;
        var send = XMLHttpRequest.prototype.send;
        XMLHttpRequest.prototype.open = function (method, address) {
            this.__versionist = { method: method, address: address };
            return open.apply(this, arguments);
        };
        XMLHttpRequest.prototype.send = function (body) {
            try {
                if (this.__versionist) {
                    inspectRequest(this.__versionist.method, this.__versionist.address, body);
                }
            } catch (e) { /* never break the app */ }
            return send.apply(this, arguments);
        };
    })();

    function playingEdition() {
        if (!playing) {
            return undefined;
        }
        var id = playing.itemId;
        if (!playingInfo.has(id)) {
            playingInfo.set(id, undefined);
            request('GET', 'Versionist/Items/' + id, { lang: lang() }).then(function (info) {
                playingInfo.set(id, info);
                scheduleScan();
            }).catch(function () {
                playingInfo.set(id, null);
            });
            return undefined;
        }
        var info = playingInfo.get(id);
        if (!info) {
            return info === null ? null : undefined;
        }
        var source = playing.sourceId && (info.Sources || []).filter(function (s) { return normId(s.Id) === playing.sourceId; })[0];
        return (source ? source.Edition : info.Edition) || null;
    }

    function processPlayer() {
        // Nothing tracked as playing: remove stale labels; still loading: wait.
        var edition = playing ? playingEdition() : null;
        if (edition === undefined) {
            return;
        }
        var key = playing ? playing.itemId + (playing.sourceId ? '-' + playing.sourceId : '') : 'none';

        // Video player: title shown in the top bar of the on-screen display.
        document.querySelectorAll('.videoOsd-appBar').forEach(function (bar) {
            var title = bar.querySelector('.MuiTypography-root');
            if (title && title.textContent.trim()) {
                render(title, key, edition, function (e) {
                    title.appendChild(makeLabel(e, 'span', 'versionist-label versionist-osd'));
                });
            }
        });

        // "Now playing" bar at the bottom of the other pages.
        document.querySelectorAll('.nowPlayingBar:not(.hide) .nowPlayingBarText').forEach(function (text) {
            var line = text.firstElementChild || text;
            render(line, key, edition, function (e) {
                line.appendChild(makeLabel(e, 'span', 'versionist-label versionist-inline'));
            });
        });
    }

    function scan() {
        scanTimer = null;
        if (!api()) {
            return;
        }
        checkAdmin();
        if (currentLang !== lang()) {
            currentLang = lang();
            cache.clear();
            playingInfo.clear();
        }
        document.querySelectorAll('.card[data-id]').forEach(processCard);
        document.querySelectorAll('.listItem[data-id]').forEach(processListItem);
        processDetail();
        processPlayer();
    }

    function scheduleScan() {
        if (!scanTimer) {
            scanTimer = setTimeout(scan, 50);
        }
    }

    function invalidate(id) {
        cache.delete(id);
        playingInfo.delete(normId(id));
        document.querySelectorAll('[data-versionist^="' + id + '|"]').forEach(function (el) {
            el.removeAttribute('data-versionist');
            var label = el.querySelector('.versionist-label');
            if (label) {
                label.remove();
            }
        });
        scheduleScan();
    }

    // ---------- administrator dialog ----------
    function el(tag, className, text) {
        var e = document.createElement(tag);
        if (className) {
            e.className = className;
        }
        if (text !== undefined) {
            e.textContent = text;
        }
        return e;
    }

    function openDialog(id) {
        Promise.all([
            request('GET', 'Versionist/Items/' + id, { lang: lang() }),
            request('GET', 'Versionist/Editions', { lang: lang() })
        ]).then(function (results) {
            showDialog(id, results[0], results[1]);
        }).catch(function () {
            alert(t('error'));
        });
    }

    function showDialog(id, item, editions) {
        var overlay = el('div', 'versionist-overlay');
        var dialog = el('div', 'versionist-dialog');
        dialog.setAttribute('role', 'dialog');
        dialog.setAttribute('aria-modal', 'true');
        dialog.appendChild(el('h2', 'versionist-dialog-title', t('title')));

        var rows = item.Sources.map(function (source) {
            var row = el('div', 'versionist-row');
            if (item.Sources.length > 1 || source.FileName) {
                row.appendChild(el('div', 'versionist-file', source.FileName || source.Name || source.Id));
            }

            var current = el('div', 'versionist-current');
            if (source.Edition) {
                current.appendChild(document.createTextNode((source.ManualKey ? t('manual') : t('detected')) + ': '));
                current.appendChild(makeLabel(source.Edition, 'span', 'versionist-label versionist-inline'));
            }
            row.appendChild(current);

            var select = el('select', 'versionist-select');
            function option(value, label, color) {
                var o = el('option', null, label);
                o.value = value;
                if (color) {
                    o.style.color = color;
                }
                select.appendChild(o);
            }
            option('', t('automatic'));
            option('none', t('none'));
            editions.Types.forEach(function (type) { option(type.Key, type.Label, type.Color); });
            option('custom', t('custom'));
            select.value = source.ManualKey || '';
            if (select.value !== (source.ManualKey || '')) {
                select.value = '';
            }
            row.appendChild(select);

            var text = el('input', 'versionist-text');
            text.type = 'text';
            text.maxLength = 60;
            text.placeholder = t('text');
            text.value = source.ManualText || '';
            row.appendChild(text);

            var colorLine = el('label', 'versionist-colorline');
            var useColor = el('input');
            useColor.type = 'checkbox';
            useColor.checked = !!source.ManualColor;
            var color = el('input', 'versionist-color');
            color.type = 'color';
            colorLine.appendChild(useColor);
            colorLine.appendChild(document.createTextNode(' ' + t('color') + ' '));
            colorLine.appendChild(color);
            row.appendChild(colorLine);

            function defaultColor() {
                if (select.value === 'custom') {
                    return editions.CustomColor;
                }
                var type = editions.Types.filter(function (x) { return x.Key === select.value; })[0];
                return type ? type.Color : (source.Edition ? source.Edition.Color : editions.CustomColor);
            }

            function refresh() {
                text.style.display = select.value === 'custom' ? '' : 'none';
                colorLine.style.display = select.value && select.value !== 'none' ? '' : 'none';
                if (!useColor.checked) {
                    color.value = defaultColor();
                }
                color.disabled = !useColor.checked;
            }
            color.value = source.ManualColor || defaultColor();
            select.addEventListener('change', refresh);
            useColor.addEventListener('change', refresh);
            refresh();

            dialog.appendChild(row);
            return { source: source, select: select, text: text, useColor: useColor, color: color };
        });

        var actions = el('div', 'versionist-actions');
        var cancel = el('button', 'raised button-cancel emby-button', t('cancel'));
        cancel.type = 'button';
        var save = el('button', 'raised button-submit emby-button', t('save'));
        save.type = 'button';
        actions.appendChild(cancel);
        actions.appendChild(save);
        dialog.appendChild(actions);
        overlay.appendChild(dialog);
        document.body.appendChild(overlay);

        function close() {
            overlay.remove();
            document.removeEventListener('keydown', onKey, true);
        }
        function onKey(e) {
            if (e.key === 'Escape') {
                e.stopPropagation();
                close();
            }
        }
        document.addEventListener('keydown', onKey, true);
        overlay.addEventListener('click', function (e) { if (e.target === overlay) { close(); } });
        cancel.addEventListener('click', close);
        save.addEventListener('click', function () {
            save.disabled = true;
            Promise.all(rows.map(function (r) {
                var path = 'Versionist/Items/' + id + '/Sources/' + encodeURIComponent(r.source.Id);
                if (!r.select.value) {
                    return r.source.ManualKey ? request('DELETE', path) : null;
                }
                if (r.select.value === 'custom' && !r.text.value.trim()) {
                    return null;
                }
                return request('POST', path, null, {
                    Key: r.select.value,
                    Text: r.select.value === 'custom' ? r.text.value.trim() : null,
                    Color: r.useColor.checked ? r.color.value : null
                });
            })).then(function () {
                close();
                invalidate(id);
                item.Sources.forEach(function (s) { invalidate(s.Id); });
                var button = document.querySelector('.btnVersionist');
                if (button) {
                    button.remove();
                }
            }).catch(function () {
                save.disabled = false;
                alert(t('error'));
            });
        });
        if (rows.length) {
            rows[0].select.focus();
        }
    }

    // ---------- start ----------
    var observer = new MutationObserver(scheduleScan);
    function start() {
        observer.observe(document.body, { childList: true, subtree: true });
        new MutationObserver(scheduleScan).observe(document.documentElement, { attributes: true, attributeFilter: ['lang'] });
        window.addEventListener('hashchange', scheduleScan);
        scheduleScan();
    }

    if (document.body) {
        start();
    } else {
        document.addEventListener('DOMContentLoaded', start);
    }
})();
