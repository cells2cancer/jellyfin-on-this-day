// Signs in to the test server in a real browser, checks where the On This Day rows sit and that their arrows work,
// and takes pictures of the home screen.
// Usage: node screenshot.mjs expected.json.session output-folder
import fs from 'node:fs';
import { chromium, devices } from 'playwright';

const session = JSON.parse(fs.readFileSync(process.argv[2], 'utf8'));
const out = process.argv[3];
const prefix = process.env.OTD_SHOT_PREFIX || '';
const withKefinTweaks = process.env.OTD_WITH_KEFINTWEAKS === '1';
fs.mkdirSync(out, { recursive: true });

const log = [];
const results = [];
// Playwright hides scrollbars unless told not to, and whether a row shows one is part of what is checked here.
const browser = await chromium.launch({ ignoreDefaultArgs: ['--hide-scrollbars'] });

function check(name, condition, message) {
    results.push({ name, ok: !!condition, message });
    log.push(`[${name}] CHECK ${condition ? 'ok  ' : 'FAIL'} ${message}`);
}

// A browser that says it has no mouse: a touch screen, a remote-desktop session, a computer with no mouse plugged in.
// Jellyfin's own rows then show a scrollbar instead of arrows.
function pretendThereIsNoMouse() {
    const real = window.matchMedia.bind(window);
    window.matchMedia = query => {
        if (/pointer:\s*fine/.test(query)) {
            return {
                matches: false, media: query, onchange: null,
                addListener() {}, removeListener() {}, addEventListener() {}, removeEventListener() {},
                dispatchEvent() { return false; }
            };
        }
        return real(query);
    };
}

// What is on the home screen, top to bottom, and how each On This Day row is built.
function readHomeScreen() {
    const container = Array.from(document.querySelectorAll('.homeSectionsContainer')).find(c => c.offsetParent !== null);
    const holder = container && container.querySelector(':scope > .onThisDaySection');
    if (!container || !holder) {
        return null;
    }

    const shown = Array.from(container.children)
        .filter(child => child.getBoundingClientRect().height > 0)
        .sort((a, b) => a.getBoundingClientRect().top - b.getBoundingClientRect().top);
    const titleOf = element => (element.querySelector('.sectionTitle')?.textContent || '').trim();
    const at = shown.indexOf(holder);

    // A row shows a scrollbar when it scrolls sideways by itself, has more than fits, and doesn't hide the bar.
    // (The second half matters where the browser only draws scrollbars while they are being used.)
    const scrollbarShowing = scroller => {
        const style = getComputedStyle(scroller);
        return scroller.offsetHeight - scroller.clientHeight > 0
            || (['auto', 'scroll'].includes(style.overflowX) && style.scrollbarWidth !== 'none' && scroller.scrollWidth > scroller.clientWidth + 1);
    };
    const otherRows = shown.filter(child => child !== holder);
    return {
        topToBottom: shown.map(child => child === holder ? '[On This Day]' : titleOf(child)).slice(0, 8),
        above: at > 0 ? titleOf(shown[at - 1]) : '(nothing)',
        below: at >= 0 && at < shown.length - 1 ? titleOf(shown[at + 1]) : '(nothing)',
        rows: Array.from(holder.querySelectorAll('.onThisDayRow')).map(row => {
            const scroller = row.querySelector('.onThisDayScroller, .emby-scroller');
            const arrows = Array.from(row.querySelectorAll('.emby-scrollbuttons-button'));
            const holderOfArrows = row.querySelector('.onThisDayArrows');
            const title = row.querySelector('.sectionTitle');
            return {
                title: titleOf(row),
                cards: row.querySelectorAll('.card').length,
                more: scroller.scrollWidth - scroller.clientWidth,
                arrowsShown: arrows.filter(button => button.getBoundingClientRect().width > 0).length,
                // Top right of the row, level with the title, the way Jellyfin's own arrows sit.
                arrowsInPlace: !holderOfArrows || (getComputedStyle(holderOfArrows).position === 'absolute'
                    && arrows[0].getBoundingClientRect().left > row.getBoundingClientRect().width * 0.75
                    && Math.abs(arrows[0].getBoundingClientRect().top - title.getBoundingClientRect().top) < 30
                    && arrows[0].getBoundingClientRect().bottom < scroller.querySelector('.card').getBoundingClientRect().top + 5),
                leftOff: arrows.length ? arrows[0].disabled : null,
                rightOff: arrows.length ? arrows[arrows.length - 1].disabled : null,
                scrollbar: scrollbarShowing(scroller),
                at: Math.round(scroller.scrollLeft)
            };
        }),
        // Jellyfin's (or KefinTweaks') own rows, for comparison.
        othersWithArrows: otherRows.filter(child => Array.from(child.querySelectorAll('.emby-scrollbuttons-button')).some(b => b.getBoundingClientRect().width > 0)).map(titleOf),
        othersWithScrollbar: otherRows.filter(child => Array.from(child.querySelectorAll('.emby-scroller')).some(scrollbarShowing)).map(titleOf)
    };
}

async function shoot(name, viewport, options = {}) {
    // A real phone says so, and Jellyfin switches to its phone layout; a narrow window on a computer does not.
    const context = await browser.newContext(options.phone ? { ...devices['Pixel 7'] } : { viewport, deviceScaleFactor: 1 });
    if (options.noMouse) {
        await context.addInitScript(pretendThereIsNoMouse);
    }
    const page = await context.newPage();
    page.on('console', message => log.push(`[${name}] [${message.type()}] ${message.text()}`));
    page.on('pageerror', error => log.push(`[${name}] [pageerror] ${error.message}`));

    await page.goto(session.base + '/web/', { waitUntil: 'domcontentloaded' });
    await page.waitForSelector('#loginPage', { timeout: 90000 });
    await page.waitForTimeout(1500);
    if (await page.locator('.manualLoginForm.hide').count()) {
        await page.locator('.btnManual').click();
    }
    await page.locator('#txtManualName').fill(session.user);
    await page.locator('#txtManualPassword').fill(session.password);
    await page.locator('.manualLoginForm button[type="submit"]').click();

    await page.waitForSelector('.homeSectionsContainer', { timeout: 90000 });
    if (withKefinTweaks) {
        // KefinTweaks draws its own rows, each marked with data-section-id.
        try {
            await page.waitForSelector('.homeSectionsContainer [data-section-id]', { timeout: 120000 });
            await page.waitForTimeout(8000);
            log.push(`[${name}] KefinTweaks has drawn its rows`);
        } catch (error) {
            log.push(`[${name}] KefinTweaks rows did not appear: ${error.message}`);
        }
    }
    let rowShown = true;
    try {
        await page.waitForSelector('.onThisDaySection:not(.hide) .card', { timeout: 60000 });
    } catch (error) {
        rowShown = false;
        log.push(`[${name}] the On This Day row did not appear: ${error.message}`);
    }
    check(name, rowShown, 'the On This Day rows are on the home screen');
    await page.waitForTimeout(4000);
    await page.screenshot({ path: `${out}/${name}.png`, fullPage: true });
    const layout = await page.evaluate(() => {
        const container = Array.from(document.querySelectorAll('.homeSectionsContainer')).find(c => c.offsetParent !== null);
        if (!container) {
            return { container: false, scriptTag: !!document.querySelector('script[data-plugin="OnThisDay"]'), scriptRan: !!window.__onThisDayRow };
        }
        return {
            container: true,
            scriptTag: !!document.querySelector('script[data-plugin="OnThisDay"]'),
            scriptRan: !!window.__onThisDayRow,
            layoutClasses: document.documentElement.className,
            finePointer: window.matchMedia('(pointer: fine)').matches,
            children: Array.from(container.children).map(child => {
                const style = getComputedStyle(child);
                const box = child.getBoundingClientRect();
                return [
                    (child.className || '').toString().slice(0, 60),
                    child.dataset.sectionId || '',
                    'order=' + style.order,
                    'display=' + style.display,
                    'h=' + Math.round(box.height),
                    'y=' + Math.round(box.top + window.scrollY),
                    (child.querySelector('.sectionTitle')?.textContent || '').slice(0, 40)
                ].join(' | ');
            })
        };
    });
    log.push(`[${name}] layout ${JSON.stringify(layout, null, 1)}`);

    if (rowShown) {
        const row = page.locator('.onThisDaySection').first();
        await row.scrollIntoViewIfNeeded();
        await row.screenshot({ path: `${out}/${name}-row.png` });

        const home = await page.evaluate(readHomeScreen);
        log.push(`[${name}] home ${JSON.stringify(home)}`);
        check(name, home && /^Continue Watching/.test(home.above),
            `the rows come straight after Continue Watching (above them: "${home?.above}"; top to bottom: ${home?.topToBottom.join(' > ')})`);
        check(name, home && home.rows.every(r => !r.scrollbar), 'no On This Day row shows a scrollbar');

        const long = home ? home.rows.findIndex(r => r.more > 20) : -1;
        if (options.phone) {
            check(name, layout.layoutClasses.includes('layout-mobile'), `Jellyfin is using its phone layout (${layout.layoutClasses})`);
            check(name, home && home.rows.every(r => r.arrowsShown === 0), 'on a phone the rows have no arrows (they are swiped)');
            const swiped = await page.evaluate(() => {
                const scrollers = Array.from(document.querySelectorAll('.onThisDaySection .onThisDayScroller'));
                const scroller = scrollers.find(s => s.scrollWidth - s.clientWidth > 20);
                if (!scroller) {
                    return null;
                }
                scroller.scrollLeft = 150;
                return scroller.scrollLeft;
            });
            check(name, swiped === 150, `on a phone a row with more titles than fit can be moved sideways (moved to ${swiped})`);
        } else if (long === -1) {
            check(name, false, 'a row long enough to need arrows was expected');
        } else {
            const before = home.rows[long];
            check(name, before.arrowsShown === 2 && before.leftOff === true && before.rightOff === false,
                `"${before.title}" has both arrows, with the left one off at the start (${JSON.stringify(before)})`);
            check(name, before.arrowsInPlace === true, 'the arrows sit at the top right of the row, level with its title');
            check(name, home.rows.filter(r => r.more <= 20).every(r => r.arrowsShown === 0), 'rows that fit on screen have no arrows');

            const longRow = page.locator('.onThisDaySection .onThisDayRow').nth(long);
            await longRow.locator('.emby-scrollbuttons-button[data-direction="right"]').click();
            await page.waitForTimeout(1500);
            const afterRight = (await page.evaluate(readHomeScreen)).rows[long];
            check(name, afterRight.at > 0 && afterRight.leftOff === false,
                `the right arrow moves the row along (now at ${afterRight.at} of ${before.more}) and turns the left arrow on`);
            // Keep going right until the end is reached.
            for (let i = 0; i < 12 && !(await page.evaluate(readHomeScreen)).rows[long].rightOff; i++) {
                await longRow.locator('.emby-scrollbuttons-button[data-direction="right"]').click();
                await page.waitForTimeout(900);
            }
            const atEnd = (await page.evaluate(readHomeScreen)).rows[long];
            // The row's length is read again: it shifts by a few pixels when the page gains or loses its own scrollbar.
            check(name, atEnd.rightOff === true && atEnd.leftOff === false && Math.abs(atEnd.at - atEnd.more) <= 2,
                `at the far end the right arrow turns off (at ${atEnd.at} of ${atEnd.more}, right arrow off: ${atEnd.rightOff})`);
            for (let i = 0; i < 12 && !(await page.evaluate(readHomeScreen)).rows[long].leftOff; i++) {
                await longRow.locator('.emby-scrollbuttons-button[data-direction="left"]').click();
                await page.waitForTimeout(900);
            }
            const backAtStart = (await page.evaluate(readHomeScreen)).rows[long];
            check(name, backAtStart.at === 0 && backAtStart.leftOff === true, `the left arrow goes back to the start (at ${backAtStart.at})`);
        }

        if (options.noMouse) {
            // Not a pass or fail of the plugin: this records what Jellyfin's own rows do in a browser with no mouse.
            log.push(`[${name}] NOTE with no mouse, other rows with arrows: ${JSON.stringify(home?.othersWithArrows)}; other rows with a scrollbar: ${JSON.stringify(home?.othersWithScrollbar)}`);
        }
    }

    if (name.endsWith('home-desktop') || name.endsWith('home-nomouse')) {
        // A picture of what is on screen when the home page opens, for the README.
        try {
            await page.setViewportSize({ width: 1440, height: 1700 });
            await page.evaluate(() => window.scrollTo(0, 0));
            await page.mouse.move(720, 1690);
            await page.waitForTimeout(2500);
            await page.screenshot({ path: `${out}/${name}-view.png` });
        } catch (error) {
            log.push(`[${name}] could not take the README picture: ${error.message}`);
        }
    }

    if (name === 'home-desktop' && !withKefinTweaks && rowShown) {
        // The collection, opened by clicking a row's title.
        try {
            await page.setViewportSize({ width: 1440, height: 1180 });
            await page.locator('.onThisDaySection a.sectionTitleTextButton').first().click();
            await page.waitForFunction(() => location.hash.includes('details'), null, { timeout: 30000 });
            await page.waitForSelector('.itemDetailPage:not(.hide) .card', { timeout: 60000 });
            await page.evaluate(() => window.scrollTo(0, 0));
            await page.mouse.move(720, 1170);
            await page.waitForTimeout(6000);
            await page.screenshot({ path: `${out}/collection.png` });
            await page.screenshot({ path: `${out}/collection-full.png`, fullPage: true });
            const collection = await page.evaluate(() => {
                const detail = document.querySelector('.itemDetailPage:not(.hide)');
                return {
                    name: detail.querySelector('.itemName, h1')?.textContent,
                    overview: detail.querySelector('.overview')?.textContent?.slice(0, 200),
                    groups: Array.from(detail.querySelectorAll('.verticalSection, .collectionItems')).map(group =>
                        (group.querySelector('.sectionTitle')?.textContent || '').trim() + ': ' + group.querySelectorAll('.card').length).filter(text => !text.startsWith(':'))
                };
            });
            log.push(`[collection] ${JSON.stringify(collection)}`);
            check(name, /On This Day/.test(collection.name || ''), `a row's title opens the collection ("${collection.name}")`);
        } catch (error) {
            log.push(`[collection] could not open the collection: ${error.message}`);
            check(name, false, 'a row\'s title opens the collection');
            await page.screenshot({ path: `${out}/collection-problem.png` }).catch(() => {});
        }
        await page.setViewportSize({ width: 1440, height: 900 });
    }

    if (name === 'home-desktop' && !withKefinTweaks) {
        // The settings page, as an admin sees it in the dashboard.
        try {
            await page.goto(session.base + '/web/#/configurationpage?name=' + encodeURIComponent('On This Day'));
            await page.waitForSelector('#OnThisDayConfigPage #OtdTodaySummary strong', { timeout: 60000 });
            await page.waitForTimeout(1500);
            await page.screenshot({ path: `${out}/settings.png`, fullPage: true });
            const settings = await page.evaluate(() => ({
                summary: document.querySelector('#OtdTodaySummary')?.innerText,
                listed: document.querySelector('#OtdTodayList')?.innerText.split('\n').length,
                libraries: Array.from(document.querySelectorAll('.otdLibrary')).map(select => select.getAttribute('label') + '=' + select.value),
                ticked: Array.from(document.querySelectorAll('#OnThisDayConfigForm input[type=checkbox]')).map(box => box.id + '=' + box.checked),
                title: document.querySelector('#Title')?.value,
                order: document.querySelector('#NewestFirst')?.value,
                place: document.querySelector('#RowPosition')?.value,
                max: document.querySelector('#MaxRowItems')?.value
            }));
            log.push(`[settings] ${JSON.stringify(settings)}`);
            check(name, settings.place === 'AfterContinueWatching', `the settings page shows where the rows go (${settings.place})`);

            // Save once, unchanged, and make sure the page and the server are both still happy.
            await page.locator('#OnThisDayConfigForm button[type="submit"]').click();
            await page.waitForTimeout(4000);
            const after = await page.evaluate(() => document.querySelector('#OtdTodaySummary')?.innerText);
            log.push(`[settings] after save: ${after}`);
            check(name, /Today is/.test(after || ''), 'saving the settings page works');
        } catch (error) {
            log.push(`[settings] could not show the settings page: ${error.message}`);
            check(name, false, 'the settings page opens');
            await page.screenshot({ path: `${out}/settings-problem.png`, fullPage: true }).catch(() => {});
        }
    }

    await context.close();
}

await shoot(prefix + 'home-desktop', { width: 1440, height: 900 });
await shoot(prefix + 'home-nomouse', { width: 1440, height: 900 }, { noMouse: true });
if (!withKefinTweaks) {
    await shoot(prefix + 'home-phone', { width: 390, height: 844 }, { phone: true });
}
await browser.close();

const failed = results.filter(result => !result.ok);
log.push(`${results.length - failed.length} of ${results.length} browser checks passed`);
fs.writeFileSync(`${out}/${prefix}console.txt`, log.join('\n') + '\n');
console.log(log.filter(line => !/\[(debug|log|info)\]/.test(line)).join('\n'));
if (failed.length) {
    process.exit(1);
}
