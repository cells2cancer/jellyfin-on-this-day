// On This Day: draws a row on the web client's home screen with what came out on today's date in past years.
// It only adds its own row. It doesn't change or hide anything else on the page.
(function () {
    'use strict';

    if (window.__onThisDayRow) {
        return;
    }
    window.__onThisDayRow = true;

    const SECTION_CLASS = 'onThisDaySection';
    // When rows are separate, this is their order on the page.
    const ROWS = [
        { key: 'tv', label: 'TV Shows' },
        { key: 'movies', label: 'Movies' },
        { key: 'home', label: 'Home Videos' }
    ];
    const KEEP_FOR_MS = 5 * 60 * 1000;
    const IDS_PER_REQUEST = 40;

    let scheduled = false;
    let cache = null;
    let loading = null;

    function addStyles() {
        if (document.getElementById('onThisDayStyles')) {
            return;
        }

        const style = document.createElement('style');
        style.id = 'onThisDayStyles';
        // Line the first card up with the row title, the same way Jellyfin's own rows do.
        style.textContent = '.onThisDayItems{display:flex}'
            + '.onThisDayItems>.card>.cardBox{margin-left:0;margin-right:1.2em}'
            + '[dir="rtl"] .onThisDayItems>.card>.cardBox{margin-right:0;margin-left:1.2em}'
            + '.onThisDayContain{background-size:contain!important;background-repeat:no-repeat;background-position:center;background-color:#000}';
        document.head.appendChild(style);
    }

    function escapeHtml(text) {
        const div = document.createElement('div');
        div.textContent = text == null ? '' : String(text);
        return div.innerHTML.replace(/"/g, '&quot;').replace(/'/g, '&#39;');
    }

    function plainId(id) {
        return String(id || '').replace(/-/g, '').toLowerCase();
    }

    function findHomeContainer() {
        const containers = document.querySelectorAll('.homeSectionsContainer');
        for (const container of containers) {
            // Pages that aren't on screen stay in the document; only use the one being shown.
            if (container.offsetParent !== null) {
                return container;
            }
        }

        return null;
    }

    function findMyMediaSection(container) {
        for (const child of container.children) {
            if (child.classList.contains(SECTION_CLASS)) {
                continue;
            }

            if (child.querySelector('.homeLibraryButtonContainer, .card[data-type="CollectionFolder"], .card[data-type="UserView"]')) {
                return child;
            }
        }

        return null;
    }

    function placeSection(container, section) {
        const myMedia = findMyMediaSection(container);
        if (myMedia) {
            if (myMedia.nextElementSibling !== section) {
                myMedia.after(section);
            }
        } else if (container.firstElementChild !== section) {
            container.prepend(section);
        }
    }

    function imageUrl(apiClient, itemId, type, tag) {
        return apiClient.getScaledImageUrl(itemId, { type: type, maxWidth: 520, tag: tag });
    }

    // Wide cards: use a wide picture when there is one, and fit a tall one inside the frame without cropping it.
    function pictureFor(item, apiClient) {
        const tags = item.ImageTags || {};
        const backdrops = item.BackdropImageTags || [];
        const ownStill = item.Type === 'Episode' || item.Type === 'Video' || item.Type === 'MusicVideo';

        if (ownStill && tags.Primary) {
            const tall = item.PrimaryImageAspectRatio && item.PrimaryImageAspectRatio < 1.2;
            return { url: imageUrl(apiClient, item.Id, 'Primary', tags.Primary), contain: !!tall };
        }

        if (tags.Thumb) {
            return { url: imageUrl(apiClient, item.Id, 'Thumb', tags.Thumb), contain: false };
        }

        if (backdrops.length) {
            return { url: imageUrl(apiClient, item.Id, 'Backdrop', backdrops[0]), contain: false };
        }

        if (item.ParentThumbItemId && item.ParentThumbImageTag) {
            return { url: imageUrl(apiClient, item.ParentThumbItemId, 'Thumb', item.ParentThumbImageTag), contain: false };
        }

        if (item.ParentBackdropItemId && item.ParentBackdropImageTags && item.ParentBackdropImageTags.length) {
            return { url: imageUrl(apiClient, item.ParentBackdropItemId, 'Backdrop', item.ParentBackdropImageTags[0]), contain: false };
        }

        if (tags.Primary) {
            return { url: imageUrl(apiClient, item.Id, 'Primary', tags.Primary), contain: true };
        }

        if (item.SeriesId && item.SeriesPrimaryImageTag) {
            return { url: imageUrl(apiClient, item.SeriesId, 'Primary', item.SeriesPrimaryImageTag), contain: true };
        }

        return null;
    }

    function linesFor(item, entry) {
        let first = item.Name || '';
        let second;

        if (item.Type === 'Episode') {
            first = item.SeriesName || item.Name || '';
            let number = '';
            if (item.ParentIndexNumber != null && item.IndexNumber != null) {
                number = 'S' + item.ParentIndexNumber + ':E' + item.IndexNumber + ' - ';
            }
            second = number + (item.Name || '');
        } else if (item.Type === 'Series') {
            second = 'First aired';
        } else if (item.Type === 'Movie' && entry.Kind !== 'HomeVideo') {
            second = 'Movie';
        } else if (item.Type === 'MusicVideo') {
            second = 'Music video';
        } else {
            second = 'Home video';
        }

        return [first, second, entry.Label + ' \u00B7 ' + entry.Year];
    }

    function iconFor(item) {
        if (item.Type === 'Episode' || item.Type === 'Series') {
            return 'tv';
        }

        return item.Type === 'Movie' ? 'movie' : 'videocam';
    }

    function cardHtml(pair, apiClient) {
        const item = pair.item;
        const lines = linesFor(item, pair.entry);
        const picture = pictureFor(item, apiClient);
        const href = '#/details?id=' + item.Id + '&serverId=' + apiClient.serverId();
        const played = item.UserData && item.UserData.Played;

        let image = '<a class="cardImageContainer coveredImage cardContent'
            + (picture ? (picture.contain ? ' onThisDayContain' : '') : ' defaultCardBackground defaultCardBackground1')
            + '" href="' + href + '" title="' + escapeHtml(lines[0]) + '"'
            + (picture ? ' style="background-image:url(\'' + picture.url + '\')"' : '')
            + '>';
        if (!picture) {
            image += '<span class="cardImageIcon material-icons ' + iconFor(item) + '" aria-hidden="true"></span>';
        }
        if (played) {
            image += '<div class="cardIndicators"><div class="playedIndicator indicator">'
                + '<span class="material-icons indicatorIcon check" aria-hidden="true"></span></div></div>';
        }
        image += '</a>';

        return '<div class="card overflowBackdropCard card-hoverable" data-id="' + item.Id + '">'
            + '<div class="cardBox cardBox-bottompadded">'
            + '<div class="cardScalable">'
            + '<div class="cardPadder cardPadder-overflowBackdrop"></div>'
            + image
            + '</div>'
            + '<div class="cardText cardTextCentered cardText-first"><bdi>' + escapeHtml(lines[0]) + '</bdi></div>'
            + '<div class="cardText cardTextCentered cardText-secondary"><bdi>' + escapeHtml(lines[1]) + '</bdi></div>'
            + '<div class="cardText cardTextCentered cardText-secondary"><bdi>' + escapeHtml(lines[2]) + '</bdi></div>'
            + '</div></div>';
    }

    async function fetchRow(apiClient) {
        const today = await apiClient.getJSON(apiClient.getUrl('OnThisDay/Today'));
        if (!today || !today.Enabled || !today.Items || !today.Items.length) {
            return { today: today, pairs: [] };
        }

        // Ask Jellyfin for the items as this user, so only what they may see comes back.
        const found = new Map();
        for (let start = 0; start < today.Items.length; start += IDS_PER_REQUEST) {
            const ids = today.Items.slice(start, start + IDS_PER_REQUEST).map(entry => entry.Id);
            const result = await apiClient.getItems(apiClient.getCurrentUserId(), {
                Ids: ids.join(','),
                Fields: 'PrimaryImageAspectRatio',
                EnableImageTypes: 'Primary,Backdrop,Thumb',
                ImageTypeLimit: 1
            });
            for (const item of (result && result.Items) || []) {
                found.set(plainId(item.Id), item);
            }
        }

        const pairs = [];
        for (const entry of today.Items) {
            const item = found.get(plainId(entry.Id));
            if (item) {
                pairs.push({ item: item, entry: entry });
            }
        }

        return { today: today, pairs: pairs };
    }

    function load(apiClient) {
        const key = apiClient.serverId() + ':' + apiClient.getCurrentUserId() + ':' + new Date().toDateString();
        if (cache && cache.key === key && Date.now() - cache.at < KEEP_FOR_MS) {
            return Promise.resolve(cache.row);
        }

        if (loading && loading.key === key) {
            return loading.promise;
        }

        const promise = fetchRow(apiClient).then(row => {
            cache = { key: key, at: Date.now(), row: row };
            loading = null;
            return row;
        }, err => {
            loading = null;
            throw err;
        });
        loading = { key: key, promise: promise };
        return promise;
    }

    function rowHtml(title, pairs, today, apiClient, isTv) {
        const safeTitle = escapeHtml(title);
        let html = '<div class="verticalSection onThisDayRow">'
            + '<div class="sectionTitleContainer sectionTitleContainer-cards padded-left">';
        if (today.CollectionId && !isTv) {
            html += '<a is="emby-linkbutton" href="#/details?id=' + today.CollectionId + '&serverId=' + apiClient.serverId()
                + '" class="more button-flat button-flat-mini sectionTitleTextButton">'
                + '<h2 class="sectionTitle sectionTitle-cards">' + safeTitle + '</h2>'
                + '<span class="material-icons chevron_right" aria-hidden="true"></span></a>';
        } else {
            html += '<h2 class="sectionTitle sectionTitle-cards">' + safeTitle + '</h2>';
        }
        html += '</div>';

        // Not "itemsContainer": the home screen calls pause() and resume() on those, which only its own rows have.
        html += '<div is="emby-scroller" class="padded-top-focusscale padded-bottom-focusscale" data-centerfocus="true">'
            + '<div class="scrollSlider focuscontainer-x onThisDayItems">'
            + pairs.map(pair => cardHtml(pair, apiClient)).join('')
            + '</div></div></div>';
        return html;
    }

    function fillSection(section, row, apiClient) {
        if (!row.pairs.length) {
            // Nothing today. The hidden placeholder stays so the page isn't asked again and again.
            return;
        }

        const today = row.today;
        const isTv = document.documentElement.classList.contains('layout-tv');
        let groups;
        if (today.SeparateRows) {
            // One row each for TV shows, movies and home videos; a kind with nothing today gets no row.
            groups = ROWS.map(kind => ({
                title: today.Title + ' \u00B7 ' + kind.label,
                pairs: row.pairs.filter(pair => (pair.entry.Row || 'home') === kind.key)
            })).filter(group => group.pairs.length);
        } else {
            groups = [{ title: today.Title + ' \u00B7 ' + today.DateLabel, pairs: row.pairs }];
        }

        section.innerHTML = groups.map(group => rowHtml(group.title, group.pairs, today, apiClient, isTv)).join('');
        section.classList.remove('hide');
    }

    function render() {
        scheduled = false;
        const apiClient = window.ApiClient;
        const container = findHomeContainer();
        if (!apiClient || !container || !apiClient.getCurrentUserId || !apiClient.getCurrentUserId()) {
            return;
        }

        // Home rows load one by one, so keep the row in place as they appear.
        const existing = container.querySelector(':scope > .' + SECTION_CLASS);
        if (existing) {
            placeSection(container, existing);
            return;
        }

        addStyles();

        // Add the holder right away (hidden) so later page changes don't add it twice. The rows go inside it.
        const section = document.createElement('div');
        section.className = 'hide ' + SECTION_CLASS;
        placeSection(container, section);

        load(apiClient).then(row => {
            if (section.isConnected) {
                fillSection(section, row, apiClient);
            }
        }).catch(err => {
            // Leave the hidden placeholder; the next time the home screen is opened it tries again.
            console.warn('On This Day: could not load the row', err);
        });
    }

    function schedule() {
        if (!scheduled) {
            scheduled = true;
            setTimeout(render, 250);
        }
    }

    // The home screen is rebuilt every time it is shown, so watch for it.
    new MutationObserver(schedule).observe(document.body, { childList: true, subtree: true });
    schedule();
})();
