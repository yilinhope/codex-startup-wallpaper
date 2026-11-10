/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
import assert from 'node:assert/strict';
import {chromium} from 'playwright';
import {pathToFileURL} from 'node:url';
import {resolve} from 'node:path';
import {workspaceReady} from '../extension/appearance.mjs';
const browser=await chromium.launch({headless:true,channel:process.env.PLAYWRIGHT_CHANNEL||'msedge'});
try{
 const page=await browser.newPage();
 await page.addInitScript(()=>{window.CODEX_OPENING_PREWARM=true;window.CODEX_OPENING_HOLD_REVEAL=true;window.messages=[];window.chrome={webview:{postMessage:m=>window.messages.push(m)}};});
 await page.goto(pathToFileURL(resolve('dossier-preview.html')).href);
 await page.waitForFunction(()=>window.messages.some(m=>m.action==='ready'));
 await page.evaluate(()=>window.launcherUI.beginLaunch());
 await page.waitForFunction(()=>window.messages.some(m=>m.action==='complete'),null,{timeout:14000});
 assert.equal(await page.evaluate(()=>window.messages.filter(m=>m.action==='first-frame').length),1);
 assert.equal(await page.evaluate(()=>window.messages.find(m=>m.action==='complete').metrics.frames>0),true);
 assert.equal(await page.locator('.screen').getAttribute('data-phase'),'complete');
 assert.equal(await page.evaluate(()=>window.messages.some(m=>m.action==='reveal')),false,'the film must not expose the workspace without host permission');
 await page.keyboard.press('Escape');
 assert.equal(await page.evaluate(()=>window.messages.at(-1).skipped),true,'Esc must reach the host during the readiness hold');
 await page.evaluate(()=>window.launcherUI.waiting());
 assert.equal(await page.locator('.host-status').isVisible(),true);
 await page.evaluate(()=>window.launcherUI.allowReveal());
 assert.equal(await page.evaluate(()=>window.CODEX_OPENING_HOLD_REVEAL),false);
 console.log('PASS: the finished film holds its last scene and shows the waiting state');

 await page.setContent('<div data-app-shell-main-surface><p>Loading</p></div>');
 assert.equal(await page.evaluate(()=>document.readyState),'complete');
 assert.equal(await page.evaluate(workspaceReady),false,'loaded document and layout alone do not indicate readiness');
 await page.locator('[data-app-shell-main-surface]').evaluate(main=>{
   main.innerHTML='<section data-app-shell-active-page="false"><form data-thread-find-composer><div data-composer-input contenteditable="true">Draft</div></form></section>';
 });
 assert.equal(await page.evaluate(workspaceReady),false,'a cached inactive page must not reveal the app');
 await page.locator('section').evaluate(section=>{section.dataset.appShellActivePage='true';section.inert=true;});
 assert.equal(await page.evaluate(workspaceReady),false,'an inert editor must not reveal the app');
 await page.locator('section').evaluate(section=>{section.inert=false;});
 assert.equal(await page.evaluate(workspaceReady),true);
 console.log('PASS: only the visible editor in the active workspace signals readiness');
}finally{await browser.close();}
