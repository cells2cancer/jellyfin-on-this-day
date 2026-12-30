// Signs in to the test server in a real browser and takes pictures of the home screen with the On This Day row.
// Usage: node screenshot.mjs expected.json.session output-folder
import fs from 'node:fs';
import { chromium } from 'playwright';

const session = JSON.parse(fs.readFileSync(process.argv[2], 'utf8'));
const out = process.argv[3];
const prefix = process.env.OTD_SHOT_PREFIX || '';
const withKefinTweaks = process.env.OTD_WITH_KEFINTWEAKS === '1';
fs.mkdirSync(out, { recursive: true });

const log = [];
const browser = await chromium.launch();

async function shoot(name, viewport) {
    const context = await browser.newContext({ viewport, deviceScaleFactor: 1 });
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
            containerAttrs: Array.from(container.attributes).map(a => a.name + '=' + a.value.slice(0, 40)),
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
        const facts = await page.evaluate(() => {
            const section = document.querySelector('.onThisDaySection');
            const sections = Array.from(document.querySelectorAll('.homeSectionsContainer > *'));
            return {
                rows: Array.from(section.querySelectorAll('.onThisDayRow')).map(row =>
                    (row.querySelector('.sectionTitle')?.textContent || '') + ': ' + row.querySelectorAll('.card').length + ' cards'),
                cards: section.querySelectorAll('.card').length,
                position: sections.indexOf(section),
                sectionCount: sections.length,
                firstCard: section.querySelector('.card')?.innerText,
                otherSectionTitles: sections.filter(s => s !== section).map(s => s.querySelector('.sectionTitle')?.textContent).filter(Boolean)
            };
        });
        log.push(`[${name}] ${JSON.stringify(facts)}`);
    }
    if (name.endsWith('home-desktop')) {
        // A picture of what is on screen when the home page opens, for the README.
        try {
            await page.setViewportSize({ width: 1440, height: 1180 });
            await page.evaluate(() => window.scrollTo(0, 0));
            await page.mouse.move(720, 1170);
            await page.waitForTimeout(2500);
            await page.screenshot({ path: `${out}/${name}-view.png` });
        } catch (error) {
            log.push(`[${name}] could not take the README picture: ${error.message}`);
        }
    }

    if (name === 'home-desktop' && !withKefinTweaks && rowShown) {
        // The collection, opened by clicking a row's title.
        try {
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
        } catch (error) {
            log.push(`[collection] could not open the collection: ${error.message}`);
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
                max: document.querySelector('#MaxRowItems')?.value
            }));
            log.push(`[settings] ${JSON.stringify(settings)}`);

            // Save once, unchanged, and make sure the page and the server are both still happy.
            await page.locator('#OnThisDayConfigForm button[type="submit"]').click();
            await page.waitForTimeout(4000);
            const after = await page.evaluate(() => document.querySelector('#OtdTodaySummary')?.innerText);
            log.push(`[settings] after save: ${after}`);
        } catch (error) {
            log.push(`[settings] could not show the settings page: ${error.message}`);
            await page.screenshot({ path: `${out}/settings-problem.png`, fullPage: true }).catch(() => {});
        }
    }

    await context.close();
    return rowShown;
}

const desktop = await shoot(prefix + 'home-desktop', { width: 1440, height: 900 });
const phone = withKefinTweaks ? true : await shoot(prefix + 'home-phone', { width: 390, height: 844 });
await browser.close();
fs.writeFileSync(`${out}/${prefix}console.txt`, log.join('\n') + '\n');
console.log(log.filter(line => !/\[(debug|log|info)\]/.test(line)).join('\n'));
if (!desktop || !phone) {
    process.exit(1);
}
