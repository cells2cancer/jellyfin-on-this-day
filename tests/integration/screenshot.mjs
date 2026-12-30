// Signs in to the test server in a real browser and takes pictures of the home screen with the On This Day row.
// Usage: node screenshot.mjs expected.json.session output-folder
import fs from 'node:fs';
import { chromium } from 'playwright';

const session = JSON.parse(fs.readFileSync(process.argv[2], 'utf8'));
const out = process.argv[3];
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
    let rowShown = true;
    try {
        await page.waitForSelector('.onThisDaySection:not(.hide) .card', { timeout: 60000 });
    } catch (error) {
        rowShown = false;
        log.push(`[${name}] the On This Day row did not appear: ${error.message}`);
    }
    await page.waitForTimeout(4000);
    await page.screenshot({ path: `${out}/${name}.png`, fullPage: true });
    if (rowShown) {
        const row = page.locator('.onThisDaySection').first();
        await row.scrollIntoViewIfNeeded();
        await row.screenshot({ path: `${out}/${name}-row.png` });
        const facts = await page.evaluate(() => {
            const section = document.querySelector('.onThisDaySection');
            const sections = Array.from(document.querySelectorAll('.homeSectionsContainer > *'));
            return {
                title: section.querySelector('.sectionTitle')?.textContent,
                cards: section.querySelectorAll('.card').length,
                position: sections.indexOf(section),
                sectionCount: sections.length,
                firstCard: section.querySelector('.card')?.innerText,
                otherSectionTitles: sections.filter(s => s !== section).map(s => s.querySelector('.sectionTitle')?.textContent).filter(Boolean)
            };
        });
        log.push(`[${name}] ${JSON.stringify(facts)}`);
    }
    if (name === 'home-desktop') {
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

const desktop = await shoot('home-desktop', { width: 1440, height: 900 });
const phone = await shoot('home-phone', { width: 390, height: 844 });
await browser.close();
fs.writeFileSync(`${out}/console.txt`, log.join('\n') + '\n');
console.log(log.join('\n'));
if (!desktop || !phone) {
    process.exit(1);
}
