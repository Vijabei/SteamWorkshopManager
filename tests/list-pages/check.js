// Daily check of the two browser-side list collectors against a live Steam
// profile list: the app's (CollectScript in WorkshopListPages.cs) and the
// Tampermonkey script of softknight.de (steamcmd-generator,
// downloads/collection-downloader.user.js). Both follow the same rules
// (steamcmd-generator: docs/steam-list-pages.md); when Steam changes its
// list pages, both fail here on the same day.
//
//   node tests/list-pages/check.js <path to collection-downloader.user.js>
//
// Nothing is sent to softknight.de: the userscript's request is caught and
// only its mod list is counted.
// Exit 0: both collected every item Steam counts, or Steam refused (warning).
// Exit 1: a collector missed items or failed.
'use strict';
const fs = require('fs');
const path = require('path');
const { chromium } = require('playwright');

// The author from issue #13, filtered to Garry's Mod: several pages at 30
const LIST = 'https://steamcommunity.com/id/Mikethemic/myworkshopfiles/?appid=4000';

function csharpConst(source, name) {
    const m = source.match(new RegExp(`public const string ${name} = @"([\\s\\S]*?)";\\n`));
    if (!m) throw new Error(`${name} not found in WorkshopListPages.cs`);
    return m[1].replace(/""/g, '"');
}

(async () => {
    const userscript = fs.readFileSync(process.argv[2], 'utf8');
    const app = fs.readFileSync(path.join(__dirname, '../../WorkshopListPages.cs'), 'utf8');
    const collect = csharpConst(app, 'CollectScript');
    const totalScript = csharpConst(app, 'TotalScript');

    const browser = await chromium.launch();
    const page = await browser.newPage();
    let failures = 0;
    const check = (ok, what) => { console.log((ok ? 'ok    ' : 'FAIL  ') + what); if (!ok) failures++; };

    const response = await page.goto(LIST, { waitUntil: 'domcontentloaded' });
    if (!response.ok()) {
        console.log(`::warning::Steam answered the list with ${response.status()}; no verdict today.`);
        await browser.close();
        return;
    }
    const total = Number(await page.evaluate(totalScript));
    check(total > 30, `the list counts ${total} items, more than one page`);

    // The app's collector, as the built-in browser runs it
    await page.evaluate(() => {
        window.__msgs = [];
        window.chrome = window.chrome || {};
        window.chrome.webview = { postMessage: m => window.__msgs.push(m) };
    });
    await page.evaluate(s => { setTimeout(() => (0, eval)(s), 0); }, collect);
    await page.waitForFunction(() => window.__msgs.length > 0, null, { timeout: 300000 });
    const result = JSON.parse(await page.evaluate(() => window.__msgs[0]));
    if (!result.ok && /status 429/.test(result.error || '')) {
        console.log('::warning::Steam refused a page (429); no verdict today.');
        await browser.close();
        return;
    }
    check(result.ok, `app collector finished${result.ok ? '' : ': ' + result.error}`);
    check(result.ok && new Set(result.ids).size === total, `app collector: ${result.ok ? new Set(result.ids).size : 0} of ${total} items`);
    check(result.ok && result.owner.length > 0, `app collector: author name "${result.owner || ''}"`);

    // The Tampermonkey script, with its request to the website caught
    await page.goto(LIST, { waitUntil: 'domcontentloaded' });
    await page.evaluate(() => {
        window.__post = null;
        window.confirm = () => true;
        window.GM_xmlhttpRequest = o => { if (o.method === 'POST') window.__post = o.data; };
        window.GM_setValue = () => {};
        window.GM_getValue = () => null;
    });
    await page.evaluate(userscript);
    await page.click('.sk-collect-button');
    await page.waitForFunction(() => window.__post !== null ||
        (document.querySelector('.sk-status') || {}).className?.includes('sk-error'), null, { timeout: 300000 });
    const sent = await page.evaluate(() => window.__post);
    const status = await page.evaluate(() => (document.querySelector('.sk-status') || {}).textContent || '');
    if (!sent && /status 429/.test(status)) {
        console.log('::warning::Steam refused a page (429); no verdict today.');
        await browser.close();
        return;
    }
    const ids = sent ? JSON.parse(new URLSearchParams(sent).get('modIds')) : [];
    check(sent !== null, `Tampermonkey script finished${sent ? '' : ': ' + status}`);
    check(new Set(ids).size === total, `Tampermonkey script: ${new Set(ids).size} of ${total} items`);

    await browser.close();
    if (failures > 0) {
        console.log('::error::A list collector no longer reads Steam\'s profile lists completely. ' +
            'Fix both alike - see docs/steam-list-pages.md in steamcmd-generator.');
        process.exit(1);
    }
    console.log('Both list collectors read the list completely.');
})().catch(e => { console.log(`::error::${e.message}`); process.exit(1); });
