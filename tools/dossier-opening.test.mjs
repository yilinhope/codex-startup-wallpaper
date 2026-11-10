/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
import assert from 'node:assert/strict';
import {resolve} from 'node:path';
import {pathToFileURL} from 'node:url';
import {chromium} from 'playwright';

const url = pathToFileURL(resolve('dossier-preview.html')).href;
const browser = await chromium.launch({headless: true, channel: process.env.PLAYWRIGHT_CHANNEL || 'msedge'});
try {
  const page = await browser.newPage({offline: true});
  const errors = [], media = [], imageRequests = [];
  const customUrl = 'https://opening-portrait.local/' + 'a'.repeat(64) + '.png';
  const sceneImage = Buffer.from(await page.evaluate(() => {
    const canvas = document.createElement('canvas');
    canvas.width = 320; canvas.height = 160;
    canvas.getContext('2d').fillRect(32, 20, 256, 120);
    return canvas.toDataURL().split(',')[1];
  }), 'base64');
  let customAvailable = true;
  let photo = false;
  await page.route(customUrl, route => {
    if (!customAvailable) return route.fulfill({status: 404, body: ''});
    const image = photo ? {body: sceneImage} : {path: resolve('assets/codex-dragon-opening-portrait.png')};
    return route.fulfill({...image, contentType: 'image/png'});
  });
  page.on('pageerror', e => errors.push(e.message));
  page.on('request', r => {
    if (r.resourceType() === 'media') media.push(r.url());
    if (r.url().endsWith('codex-dragon-dossier-silver.png')) imageRequests.push(r.url());
  });
  await page.addInitScript(customUrl => {
    window.CODEX_OPENING_PREWARM = true;
    window.CODEX_OPENING_HOLD_REVEAL = !location.hash;
    window.CODEX_OPENING_NO_PORTRAIT = location.hash.endsWith('lite');
    if (location.hash.startsWith('#custom')) window.CODEX_OPENING_CUSTOM_PORTRAIT = customUrl;
    if (location.hash.includes('scene')) window.CODEX_OPENING_PORTRAIT_SCENE = [.1, .125, .9, .875];
    window.messages = [];
    window.chrome.webview = {postMessage: m => window.messages.push(m)};
    if (location.hash === '#missing') HTMLImageElement.prototype.decode = () => Promise.reject(new Error('missing asset'));
  }, customUrl);
  const message = action => page.waitForFunction(action => window.messages.some(m => m.action === action), action);
  const begin = () => page.evaluate(() => window.launcherUI.beginLaunch());
  await page.goto(url);
  await message('ready');
  assert.deepEqual(await page.evaluate(() => window.messages), [{type: 'codex-opening', action: 'ready', durationMs: 8400, mode: 'dossier'}]);
  assert(await page.locator('.controls').isHidden());
  assert.equal(Number(await page.locator('#seek').inputValue()), 0);
  assert.equal(await begin(), true);
  await message('complete');
  const history = await page.evaluate(() => window.messages);
  assert.deepEqual(history.map(m => m.action), ['ready', 'first-frame', 'complete']);
  assert.equal(history.at(-1).skipped, false);
  assert(history.at(-1).metrics.frames > 0);
  assert.equal(await page.locator('.screen').getAttribute('data-phase'), 'complete');
  await page.evaluate(() => window.launcherUI.waiting());
  assert(await page.locator('.host-status').isVisible());
  await page.keyboard.press('Escape');
  assert.equal(await page.evaluate(() => window.messages.at(-1).skipped), true);

  // Reload the file to exercise a fresh native host instead of changing only the fragment.
  await page.goto('about:blank');
  await page.goto(`${url}#native`);
  await message('ready');
  assert.equal(await begin(), true);
  await message('reveal');
  await message('complete');
  assert.equal(await page.evaluate(() => window.messages.at(-1).skipped), false);

  await page.goto('about:blank');
  await page.goto(`${url}#missing`);
  await message('assetError');
  assert.equal(await begin(), false);
  assert.equal(await page.evaluate(() => window.messages.some(m => m.action === 'ready')), false);
  assert(imageRequests.length > 0);
  imageRequests.length = 0;
  await page.goto('about:blank');
  await page.goto(url+'#lite');
  await message('ready');
  assert.equal(await begin(),true);
  await message('first-frame');
  assert.equal(await page.locator('.screen').getAttribute('data-portrait'),'off');
  assert.equal(await page.locator('img.portrait[src]').count(),0);
  assert.match(await page.locator('.portrait-reveal').evaluate(el=>getComputedStyle(el,'::after').backgroundImage),/radial-gradient/);
  await page.keyboard.press('Escape');
  await message('complete');
  assert.deepEqual(imageRequests,[]);
  const go = async fragment => {
    await page.goto('about:blank');
    await page.goto(url+fragment);
    await message('ready');
  };
  await go('#custom-lite');
  assert.equal(await page.locator('.screen').getAttribute('data-portrait'),'custom');
  assert.equal(await page.locator('[data-portrait-scene]').count(), 0);
  assert(await page.locator('img.portrait').last().evaluate((image,source) => image.currentSrc===source &&
    image.naturalWidth>0 && getComputedStyle(image).objectFit==='contain',customUrl));
  assert.deepEqual(imageRequests,[],'Lite with a custom portrait never requests a built-in image');
  assert.equal(await begin(),true);
  await message('first-frame');
  await page.keyboard.press('Escape');
  await message('complete');

  photo = true;
  await go('#custom-scene-lite');
  assert.equal(await page.locator('.screen[data-portrait="custom"][data-portrait-scene]').count(), 1);
  for (const picture of await page.locator('img.portrait').all()) {
    assert(await picture.evaluate(img => {
      const {width, height} = img.getBoundingClientRect();
      return Math.abs(width / height - 2) < .01 && getComputedStyle(img).maskComposite.includes('intersect');
    }), 'scene mask covers the actual image aspect in each stage');
  }
  assert.deepEqual(imageRequests,[]);
  customAvailable = false;
  await go('#custom-scene-missing-full');
  assert.equal(await page.locator('.screen').getAttribute('data-portrait'),'builtin');
  assert.equal(await page.locator('[data-portrait-scene]').count(), 0);
  assert(await page.locator('img.portrait').last().evaluate(image => image.naturalWidth>0 && image.currentSrc.includes('codex-dragon-dossier-silver.png')));
  await go('#custom-missing-lite');
  assert.equal(await page.locator('.screen').getAttribute('data-portrait'),'off');
  assert.equal(await page.locator('img.portrait[src]').count(),0);
  assert.deepEqual(errors, []);
  assert.deepEqual(media, []);
  console.log('PASS: dossier handoff, Escape, scene and transparent portrait on Lite, built-in and no-image fallback');
} finally {
  await browser.close();
}
