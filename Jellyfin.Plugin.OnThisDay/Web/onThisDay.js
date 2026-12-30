// On This Day: draws rows on the web client's home screen with what came out on today's date in past years.
// It only adds its own rows. It doesn't change or hide anything else on the page.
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

    // Where the rows go. The server sends the choice from the settings page; this is used until it arrives.
    const AFTER_CONTINUE_WATCHING = 'AfterContinueWatching';
    const AFTER_MY_MEDIA = 'AfterMyMedia';
    const AT_TOP = 'Top';
    // KefinTweaks draws its own home rows and marks each with a data-section-id. These are its names for the two we follow.
    const KEFIN_CONTINUE_WATCHING = ['continueWatching', 'continueWatchingAndNextUp'];
    const KEFIN_MY_MEDIA = ['my-media', 'my-media-small'];

    let scheduled = false;
    let cache = null;
    let loading = null;
    let position = AFTER_CONTINUE_WATCHING;

    function addStyles() {
        if (document.getElementById('onThisDayStyles')) {
            return;
        }

        const style = document.createElement('style');
        style.id = 'onThisDayStyles';
        // Line the first card up with the row title, the same way Jellyfin's own rows do.
        style.textContent = '.onThisDayItems{display:flex}'
            // The row scrolls sideways without showing a scrollbar; the arrows above it (or a swipe) move it.
            + '.onThisDayRow{position:relative}'
            + '.onThisDayScroller{overflow-x:auto;overflow-y:hidden;scrollbar-width:none;-ms-overflow-style:none;overscroll-behavior-x:contain}'
            + '.onThisDayScroller::-webkit-scrollbar{display:none;width:0;height:0}'
            // The arrows sit at the top right of the row, level with its title. Jellyfin only loads its own styles
            // for arrows once one of its rows shows some, which may be never, so ours bring the same ones along.
            + '.onThisDayArrows{position:absolute;top:0;right:0;z-index:1;display:flex;align-items:center;justify-content:center;min-width:104px;min-height:24px;padding-top:.85em}'
            + '[dir="rtl"] .onThisDayArrows{right:auto;left:0}'
            + '.onThisDayArrows>button>.material-icons{min-width:24px;min-height:24px;display:block}'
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

    function isMyMedia(child) {
        return !!child.querySelector('.homeLibraryButtonContainer, .homeLibraryButton, .card[data-type="CollectionFolder"], .card[data-type="UserView"]');
    }

    // Jellyfin's own Continue Watching row: a plain heading over a row that follows video playback.
    // (Next Up follows video playback too, but its heading sits inside a title container.)
    function isContinueWatching(child) {
        return !!child.querySelector(':scope > h2.sectionTitle')
            && !!child.querySelector('.itemsContainer[data-monitor="videoplayback,markplayed"]');
    }

    function orderOf(element) {
        return element.style.order || getComputedStyle(element).order;
    }

    // The row ours goes straight after, or none when ours goes first.
    function findAnchor(container, where) {
        const found = { kefinTweaks: false, anchor: null, lowestOrder: null };
        let kefinContinue = null;
        let kefinMyMedia = null;
        let ownContinue = null;
        let ownMyMedia = null;

        for (const child of container.children) {
            if (child.classList.contains(SECTION_CLASS)) {
                continue;
            }

            const kefinId = child.getAttribute('data-section-id');
            if (kefinId) {
                found.kefinTweaks = true;
                const order = parseInt(orderOf(child), 10);
                if (!isNaN(order) && (found.lowestOrder === null || order < found.lowestOrder)) {
                    found.lowestOrder = order;
                }

                if (!kefinContinue && KEFIN_CONTINUE_WATCHING.indexOf(kefinId) !== -1) {
                    kefinContinue = child;
                } else if (!kefinMyMedia && KEFIN_MY_MEDIA.indexOf(kefinId) !== -1) {
                    kefinMyMedia = child;
                }
            } else if (!ownContinue && isContinueWatching(child)) {
                ownContinue = child;
            } else if (!ownMyMedia && isMyMedia(child)) {
                ownMyMedia = child;
            }
        }

        if (where !== AT_TOP) {
            // With KefinTweaks, Jellyfin's own rows are still in the page but hidden, so only its rows count.
            const continueWatching = found.kefinTweaks ? kefinContinue : ownContinue;
            const myMedia = found.kefinTweaks ? kefinMyMedia : ownMyMedia;
            found.anchor = (where === AFTER_MY_MEDIA ? null : continueWatching) || myMedia;
        }

        return found;
    }

    function placeSection(container, section) {
        const found = findAnchor(container, position);

        // KefinTweaks lays the home screen out by number ("order") rather than by where a row sits in the page.
        // Taking the same number as the row we follow, and sitting right after it, puts ours directly below it.
        let order = '';
        if (found.kefinTweaks) {
            if (found.anchor) {
                order = orderOf(found.anchor);
            } else if (found.lowestOrder !== null) {
                order = String(found.lowestOrder - 1);
            }
        }
        if (section.style.order !== order) {
            section.style.order = order;
        }

        if (found.anchor) {
            if (found.anchor.nextElementSibling !== section) {
                found.anchor.after(section);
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

    function arrowHtml(direction, title) {
        return '<button type="button" data-ripple="false" data-direction="' + direction + '" title="' + title + '"'
            + ' class="emby-scrollbuttons-button paper-icon-button-light hide">'
            + '<span class="material-icons chevron_' + direction + '" aria-hidden="true"></span></button>';
    }

    // layout: "tv", "mobile" or "desktop", the three ways the web client lays itself out.
    function rowHtml(title, pairs, today, apiClient, layout) {
        const safeTitle = escapeHtml(title);
        let html = '<div class="verticalSection onThisDayRow' + (layout === 'tv' ? '' : ' emby-scroller-container') + '">'
            + '<div class="sectionTitleContainer sectionTitleContainer-cards padded-left">';
        if (today.CollectionId && layout !== 'tv') {
            html += '<a is="emby-linkbutton" href="#/details?id=' + today.CollectionId + '&serverId=' + apiClient.serverId()
                + '" class="more button-flat button-flat-mini sectionTitleTextButton">'
                + '<h2 class="sectionTitle sectionTitle-cards">' + safeTitle + '</h2>'
                + '<span class="material-icons chevron_right" aria-hidden="true"></span></a>';
        } else {
            html += '<h2 class="sectionTitle sectionTitle-cards">' + safeTitle + '</h2>';
        }
        html += '</div>';

        const cards = '<div class="scrollSlider focuscontainer-x onThisDayItems">'
            + pairs.map(pair => cardHtml(pair, apiClient)).join('')
            + '</div>';

        if (layout === 'tv') {
            // On a TV, Jellyfin's own scroller follows the remote as it moves from card to card.
            // Not "itemsContainer": the home screen calls pause() and resume() on those, which only its own rows have.
            return html + '<div is="emby-scroller" class="padded-top-focusscale padded-bottom-focusscale" data-centerfocus="true">'
                + cards + '</div></div>';
        }

        // Everywhere else the row is its own: left and right arrows on a computer, a swipe on a phone, never a scrollbar.
        // Jellyfin's scroller is not used here because it swaps its arrows for a scrollbar whenever the browser reports
        // no mouse (a touch screen, a remote-desktop session, a computer with no mouse plugged in).
        if (layout === 'desktop') {
            html += '<div class="emby-scrollbuttons padded-right onThisDayArrows">'
                + arrowHtml('left', 'Previous') + arrowHtml('right', 'Next') + '</div>';
        }

        return html + '<div class="emby-scroller onThisDayScroller padded-top-focusscale padded-bottom-focusscale">'
            + cards + '</div></div>';
    }

    // Makes a row's two arrows work: each click moves by as many whole cards as fit across the row.
    function setUpArrows(row) {
        const scroller = row.querySelector('.onThisDayScroller');
        const buttons = row.querySelectorAll('.onThisDayArrows > button');
        if (!scroller || buttons.length !== 2) {
            return;
        }

        const left = buttons[0];
        const right = buttons[1];

        function update() {
            const furthest = scroller.scrollWidth - scroller.clientWidth;
            // Nothing (or next to nothing) to scroll: no arrows, the same as Jellyfin's own rows.
            const fits = furthest <= 20;
            left.classList.toggle('hide', fits);
            right.classList.toggle('hide', fits);

            // In right-to-left languages the row starts at the right, and scrollLeft counts down from zero.
            const rightToLeft = getComputedStyle(scroller).direction === 'rtl';
            const at = scroller.scrollLeft;
            left.disabled = rightToLeft ? -at >= furthest - 1 : at <= 1;
            right.disabled = rightToLeft ? at >= -1 : at >= furthest - 1;
        }

        function move(direction) {
            const cards = scroller.querySelectorAll('.card');
            const style = getComputedStyle(scroller);
            const room = scroller.clientWidth - (parseFloat(style.paddingLeft) || 0) - (parseFloat(style.paddingRight) || 0);
            const cardWidth = cards.length > 1
                ? Math.abs(cards[1].getBoundingClientRect().left - cards[0].getBoundingClientRect().left)
                : room;
            const distance = cardWidth > 0 && room > cardWidth ? Math.floor(room / cardWidth) * cardWidth : room;
            try {
                scroller.scrollBy({ left: direction * distance, behavior: 'smooth' });
            } catch (err) {
                scroller.scrollLeft += direction * distance;
            }
        }

        left.addEventListener('click', () => move(-1));
        right.addEventListener('click', () => move(1));
        scroller.addEventListener('scroll', update, { passive: true });
        if (window.ResizeObserver) {
            new ResizeObserver(update).observe(scroller);
        }
        update();
    }

    function fillSection(section, row, apiClient) {
        if (!row.pairs.length) {
            // Nothing today. The hidden placeholder stays so the page isn't asked again and again.
            return;
        }

        const today = row.today;
        const root = document.documentElement.classList;
        const layout = root.contains('layout-tv') ? 'tv' : (root.contains('layout-mobile') ? 'mobile' : 'desktop');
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

        section.innerHTML = groups.map(group => rowHtml(group.title, group.pairs, today, apiClient, layout)).join('');
        section.classList.remove('hide');
        for (const rowElement of section.querySelectorAll('.onThisDayRow')) {
            setUpArrows(rowElement);
        }
    }

    function render() {
        scheduled = false;
        const apiClient = window.ApiClient;
        const container = findHomeContainer();
        if (!apiClient || !container || !apiClient.getCurrentUserId || !apiClient.getCurrentUserId()) {
            return;
        }

        // Home rows load one by one, so keep ours in place as they appear.
        const existing = container.querySelector(':scope > .' + SECTION_CLASS);
        if (existing) {
            placeSection(container, existing);
            return;
        }

        addStyles();

        // Add the holder right away (hidden) so later page changes don't add it twice. The rows go inside it.
        if (cache && cache.row.today && cache.row.today.Position) {
            position = cache.row.today.Position;
        }

        const section = document.createElement('div');
        section.className = 'hide ' + SECTION_CLASS;
        placeSection(container, section);

        load(apiClient).then(row => {
            if (row.today && row.today.Position) {
                position = row.today.Position;
            }

            if (section.isConnected) {
                placeSection(container, section);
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
