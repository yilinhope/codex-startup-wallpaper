/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
import assert from 'node:assert/strict';
import {mkdir,copyFile} from 'node:fs/promises';
import {randomUUID} from 'node:crypto';
import {resolve,join} from 'node:path';
import {pathToFileURL} from 'node:url';
import {chromium} from 'playwright';
const root=process.cwd(),browser=await chromium.launch({headless:true,channel:process.env.PLAYWRIGHT_CHANNEL||'msedge',args:['--autoplay-policy=no-user-gesture-required']});
try{
 const context=await browser.newContext({viewport:{width:1280,height:740}});await context.addInitScript(()=>{window.CODEX_OPENING_PREWARM=true;window.CODEX_OPENING_HOLD_REVEAL=true;window.messages=[];window.chrome={webview:{postMessage:m=>window.messages.push(m)}};});
 const page=await context.newPage();await page.goto(pathToFileURL(resolve('opening.html')).href);
 await page.waitForFunction(()=>window.messages.some(m=>m.action==='ready'));
 const duration=await page.evaluate(()=>document.querySelector('video').duration);assert(duration>24&&duration<26);
 await page.waitForTimeout(500);assert.deepEqual(await page.evaluate(()=>{const v=document.querySelector('video');return {time:v.currentTime,paused:v.paused,muted:v.muted}}),{time:0,paused:true,muted:true});
 assert.equal(await page.evaluate(()=>window.launcherUI.beginLaunch()),true);
 await page.waitForFunction(()=>window.messages.some(m=>m.action==='first-frame'));
 assert.equal(await page.locator('#skip-label').textContent(),'跳过片头','do not announce before the host confirms readiness');
 assert.equal(await page.locator('#skip-progress').isVisible(),false,'the unbounded video has no countdown border');
 await page.evaluate(()=>window.launcherUI.workspaceReady());
 assert.equal(await page.locator('#workspace-ready').count(),0,'readiness does not add another visible notice');
 assert.equal(await page.locator('#skip.is-ready').isVisible(),true);
 assert.equal(await page.locator('#skip-label').textContent(),'进入 Codex');
 await page.evaluate(()=>window.launcherUI.setSound(true));
 assert.equal(await page.evaluate(()=>document.querySelector('video').muted),true,'the Windows host stays silent even if sound is requested');
 await page.waitForFunction(()=>document.querySelector('video').currentTime>3);
 const shot=join(root,'.local-tests','video-playback.png');await page.screenshot({path:shot});
 await page.waitForFunction(()=>window.messages.some(m=>m.action==='complete'&&!m.skipped),null,{timeout:35000});
 const result=await page.evaluate(()=>({time:document.querySelector('video').currentTime,paused:document.querySelector('video').paused,muted:document.querySelector('video').muted,complete:window.messages.find(m=>m.action==='complete'),state:document.querySelector('.film').dataset.state}));
 assert(result.time>24,'full clip is not cut at the old 14-second limit');assert.equal(result.paused,true);assert.equal(result.muted,true);assert.equal(result.state,'complete');assert(result.complete.metrics.videoFrames>0);assert(Number.isFinite(result.complete.metrics.p95FrameMs));
 assert.equal(await page.locator('#skip.is-ready').count(),0,'clear readiness styling at handoff');
 await page.evaluate(()=>window.launcherUI.waiting());assert.equal(await page.locator('#status').textContent(),'正在准备 Codex…');
 await page.keyboard.press('Escape');assert.equal(await page.evaluate(()=>window.messages.at(-1).skipped),true,'skip works while holding last frame');
 await page.evaluate(()=>{window.launcherUI.setSound(false);window.launcherUI.beginLaunch();});await page.waitForFunction(()=>document.querySelector('video').currentTime>.1);
 assert.equal(await page.evaluate(()=>document.querySelector('video').muted),true);
 await page.keyboard.press('Escape');assert.equal(await page.evaluate(()=>document.querySelector('video').paused&&document.querySelector('video').muted),true);
 await page.evaluate(()=>{window.launcherUI.setSound(true);window.launcherUI.beginLaunch();});await page.waitForFunction(()=>document.querySelector('video').currentTime>.1);await page.evaluate(()=>window.launcherUI.stop());
 assert.equal(await page.evaluate(()=>document.querySelector('video').paused&&document.querySelector('video').muted),true,'host release stops audio and video');
 await page.evaluate(()=>{const v=document.querySelector('video');window.originalPlay=v.play.bind(v);window.playResolvers=[];v.play=()=>window.originalPlay().then(()=>new Promise(resolve=>window.playResolvers.push(resolve)));window.launcherUI.setSound(false);window.launcherUI.beginLaunch();});
 await page.waitForFunction(()=>window.playResolvers.length===1);
 await page.evaluate(()=>{window.launcherUI.stop();window.launcherUI.beginLaunch();});await page.waitForFunction(()=>window.playResolvers.length===2);
 await page.evaluate(()=>window.playResolvers[0]());await page.waitForTimeout(150);
 assert.equal(await page.evaluate(()=>document.querySelector('video').paused),false,'a stale playback promise must not pause a newer replay');
 await page.evaluate(()=>{window.playResolvers[1]();document.querySelector('video').play=window.originalPlay;window.launcherUI.stop();});
 const limited=await context.newPage();
 await limited.addInitScript(()=>{window.CODEX_OPENING_SKIP_AFTER_SECONDS=2;});
 await limited.goto(pathToFileURL(resolve('opening.html')).href);
 await limited.waitForFunction(()=>window.messages.some(m=>m.action==='ready'));
 assert.equal(await limited.evaluate(()=>window.messages.find(m=>m.action==='ready').durationMs),2000,'host receives the configured play length');
 const start=await limited.evaluate(()=>{
   window.launcherUI.beginLaunch();window.launcherUI.workspaceReady();
   const rect=document.querySelector('#skip-progress rect');
   return {visible:getComputedStyle(rect.ownerSVGElement).display!=='none',offset:Number(rect.getAttribute('stroke-dashoffset')),width:rect.getBBox().width};
 });
 assert(start.visible&&start.offset===0&&start.width>0,'show a full countdown border at the start');
 assert.equal(await limited.locator('#skip-label').textContent(),'跳过片头','a configured countdown does not change the label');
 await limited.waitForFunction(()=>{
   const rect=document.querySelector('#skip-progress rect');
   const offset=Number(rect.getAttribute('stroke-dashoffset'));
   return offset>.4&&offset<.7&&Math.abs(offset-document.querySelector('video').currentTime/2)<.08;
 });
 await limited.waitForFunction(()=>window.messages.some(m=>m.action==='complete'),null,{timeout:6000});
 const cutoff=await limited.evaluate(()=>{
   const video=document.querySelector('video'),result=window.messages.find(m=>m.action==='complete');
   return {time:video.currentTime,paused:video.paused,skipped:result.skipped,automatic:result.automatic,
     border:Number(document.querySelector('#skip-progress rect').getAttribute('stroke-dashoffset'))};
 });
 assert(cutoff.time>=1.95&&cutoff.time<2.35,'auto skip follows the video clock');
 assert(cutoff.paused&&cutoff.skipped&&cutoff.automatic,'auto skip ends playback through the normal skip event');
 assert.equal(cutoff.border,1,'the countdown border is completely gone when auto skip fires');
 await limited.close();
 const longerLimit=await context.newPage();
 await longerLimit.addInitScript(()=>{window.CODEX_OPENING_SKIP_AFTER_SECONDS=180;});
 await longerLimit.goto(pathToFileURL(resolve('opening.html')).href);
 await longerLimit.waitForFunction(()=>window.messages.some(m=>m.action==='ready'));
 assert.equal(await longerLimit.evaluate(()=>window.messages.find(m=>m.action==='ready').durationMs),duration*1000);
 await longerLimit.evaluate(()=>{window.launcherUI.beginLaunch();const video=document.querySelector('video');video.currentTime=video.duration-.3;});
 await longerLimit.waitForFunction(()=>window.messages.some(m=>m.action==='complete'),null,{timeout:6000});
 assert.equal(await longerLimit.evaluate(()=>window.messages.find(m=>m.action==='complete').skipped),false,'a short clip ends normally even with a limit enabled');
 await longerLimit.close();
 const missing=join(root,'.local-tests','video-missing-'+randomUUID());await mkdir(missing,{recursive:true});for(const file of ['opening.html','opening.css','opening-video.js'])await copyFile(join(root,file),join(missing,file));
 const broken=await context.newPage();await broken.goto(pathToFileURL(join(missing,'opening.html')).href);await broken.waitForFunction(()=>window.messages.some(m=>m.action==='assetError'));
 assert.equal(await broken.evaluate(()=>document.querySelector('.film').dataset.state),'failed');
 console.log('PASS: video prewarm, full '+duration.toFixed(2)+'s playback, timed skip at '+cutoff.time.toFixed(2)+'s, natural end, audio/mute, hold, stop and missing media');
}finally{await browser.close();}
