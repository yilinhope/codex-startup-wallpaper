/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
import assert from 'node:assert/strict';
import {copyFile,readFile,mkdir,writeFile} from 'node:fs/promises';
import {randomUUID,createHash} from 'node:crypto';
import {join} from 'node:path';
import {fileURLToPath} from 'node:url';
import {chromium} from 'playwright';
import {builtInAssetsDirectory,mediaRoots,wallpaperId,wallpaperImages,wallpaperVideoPath} from '../extension/wallpapers.mjs';
import {applyAppearance,installAppearance} from '../extension/appearance.mjs';
import {openChatChannel} from '../extension/codex-channel.mjs';
const root=fileURLToPath(new URL('..',import.meta.url));
const state=join(root,'.local-tests','custom-wallpaper-'+randomUUID());await mkdir(join(state,'wallpapers'),{recursive:true});
const bytes=await readFile(join(root,'assets/codex-dragon-opening-portrait.png')),hash=createHash('sha256').update(bytes).digest('hex'),name=hash+'.png';
await writeFile(join(state,'wallpapers',name),bytes);
const id=wallpaperId('custom',name);assert.equal(id,'custom:'+hash);
for(const value of ['../secret.png','x.png',name+'\n',null])assert.equal(wallpaperId('custom',value),'classic');
const load=wallpaperImages(root,state),image=await load(id);assert.equal(image,'data:image/png;base64,'+bytes.toString('base64'));
const selected=join(state,'selected storage');await mkdir(join(selected,'opening-videos'),{recursive:true});
const roots=mediaRoots(state,{MediaDirectory:selected,PreviousMediaDirectories:[state]});
assert.equal(await wallpaperImages(root,roots)(id),image,'images left in a previous location are still available');
const runtime=join(state,'runtime');await mkdir(runtime);
await writeFile(join(runtime,'built-in-assets.txt'),join(root,'assets'));
assert.equal(await builtInAssetsDirectory(runtime),join(root,'assets'));
assert.equal(await wallpaperImages(runtime,roots)('classic'),await load('classic'),'the package can load loose default wallpaper');
const profile=join(state,'browser-profile');
const browser=await chromium.launchPersistentContext(profile,{
 headless:true,channel:process.env.PLAYWRIGHT_CHANNEL||'msedge',viewport:{width:1000,height:600},
 args:['--remote-debugging-address=127.0.0.1','--remote-debugging-port=0']
});
let client;
try{
 const page=await browser.newPage();await page.setContent('<main data-app-shell-main-surface style="width:900px;height:600px">Fixture</main>');
 const css=await readFile(join(root,'extension/chat-wallpaper.css'),'utf8')+'\n'+await readFile(join(root,'extension/glass.css'),'utf8');
 const options={owner:'custom-fixture',css,image,enabled:true,glass:false,wallpaper:id,transparency:50};
 assert.equal((await page.evaluate(applyAppearance,options)).wallpaper,id);
 assert.equal(await page.locator('[data-codex-opening-layer]').evaluate(el=>getComputedStyle(el,'::before').backgroundSize),'cover');
 const blob=await page.evaluate(()=>document.documentElement.style.getPropertyValue('--codex-opening-wallpaper'));
 await page.evaluate(applyAppearance,{...options,transparency:70});assert.equal(await page.evaluate(()=>document.documentElement.style.getPropertyValue('--codex-opening-wallpaper')),blob);
 await page.evaluate(applyAppearance,{...options,wallpaper:'classic',image:await load('classic')});
 assert.equal(await page.locator('[data-codex-opening-layer]').evaluate(el=>getComputedStyle(el,'::before').backgroundSize),'auto 100%');
 await writeFile(join(state,'wallpapers',name),'corrupt');await assert.rejects(wallpaperImages(root,state)(id),/invalid/);
 await page.evaluate(applyAppearance,{...options,enabled:false});
 console.log('PASS: managed custom image load, hash validation, traversal rejection, decoded live preview, transparency without reload, restore-default framing, cleanup');
 const source=join(root,'assets','codex-dragon-opening.mp4');
 const videoDir=join(state,'opening-videos');await mkdir(videoDir);
 const hashOf=bytes=>createHash('sha256').update(bytes).digest('hex');
 const mp4=hashOf(await readFile(source))+'.mp4',videoId=wallpaperId('video',null,mp4);
 await copyFile(source,join(videoDir,mp4));
 assert.equal(await wallpaperVideoPath(roots,videoId),join(videoDir,mp4),'video left in the previous location is still available');
 await copyFile(source,join(selected,'opening-videos',mp4));
 const videoPath=await wallpaperVideoPath(roots,videoId);
 assert.equal(videoPath,join(selected,'opening-videos',mp4),'the chosen location takes precedence after migration');
 await assert.rejects(wallpaperVideoPath(state,wallpaperId('video',null,'../secret.mp4')));
 const videoPage=await browser.newPage();
 await videoPage.goto('about:blank#codex-opening-wallpaper-fixture');
 await videoPage.setContent(`<meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'; img-src blob:; media-src blob:">
 <style>
   .messaging-root, .messaging-root .thread-pane { background-color: white; }
   [data-app-shell-surface-backing] { position:absolute; inset:0; background:white; pointer-events:none; }
   [data-app-shell-focus-area], [data-app-shell-focus-area] .messaging-root,
   [data-app-shell-focus-area] .workspace, [data-app-shell-focus-area] .thread-pane {
     display: flex; flex-direction: column; flex: 1;
   }
 </style>
 <body style="margin:0"><div data-app-shell-frame style="display:flex;padding-top:36px;background:#f3ebff">
 <aside data-app-shell-left-panel-appearance style="width:200px;height:564px"><button class="messaging-root messaging-embedded">Native sidebar</button></aside>
 <div data-app-shell-workspace style="position:relative;width:800px">
 <div data-app-shell-surface-backing="true" aria-hidden="true"></div>
 <main data-app-shell-main-surface style="display:flex;flex-direction:column;isolation:isolate;width:800px;height:564px;background-color:white">
 <div data-app-shell-main-content-top-fade="visible"><div class="MainContentTopFade-fixture" aria-hidden="true" style="position:absolute;inset:40px 0 auto;height:20px;pointer-events:none;background:linear-gradient(white,transparent)"></div></div>
 <header style="position:relative;padding:12px">Thread title</header><button>Chat action</button>
 <div data-app-shell-focus-area="main">
 <div class="messaging-root messaging-embedded"><div class="workspace"><main class="thread-pane">
 <div class="messaging-root messaging-embedded"><div class="thread-pane thread-scroll-container">
   <div data-thread-user-message-navigation-content><p data-turn-key>Thread message</p></div>
   <div data-thread-user-message-navigation-content id="empty-thread">Empty thread</div>
 </div>
 <div data-thread-scroll-footer style="position:absolute;bottom:0;width:100%;height:86px">
   <div class="background-fixture pointer-events-none absolute z-0 bottom-0" aria-hidden="true" style="position:absolute;inset:0;pointer-events:none;background:white"></div>
   <input aria-label="Message" style="position:relative;display:block;width:50%;margin:18px auto">
 </div></div></div></main></div></div></div></main></div></div></body>`);
 const port=Number((await readFile(join(profile,'DevToolsActivePort'),'utf8')).split(/\r?\n/)[0]);
 const tabs=await (await fetch('http://127.0.0.1:'+port+'/json/list',{redirect:'error',signal:AbortSignal.timeout(2000)})).json();
 const endpoint=tabs.find(tab=>tab.url===videoPage.url())?.webSocketDebuggerUrl;
 client=await openChatChannel(endpoint,port);
 const dynamic={...options,wallpaper:videoId,image:await load('classic'),transparency:40};
 await videoPage.evaluate(()=>Object.defineProperty(document,'hidden',{configurable:true,value:true}));
 const result=await installAppearance(client,dynamic,videoPath);
 assert.equal(result.result.value.applied,true);assert.equal(result.result.value.videoError,false);
 assert.equal(result.result.value.videoLoading,true);
 assert.equal(await videoPage.locator('video').getAttribute('src'),null,'an occluded startup page must not begin the video timeout');
 await videoPage.evaluate(()=>{delete document.hidden;document.dispatchEvent(new Event('visibilitychange'));});
 await videoPage.waitForFunction(()=>document.querySelector('video').currentTime>0.2);
 assert.equal(await videoPage.locator('[data-codex-opening-playing]').count(),1,'the same wallpaper starts when the page becomes visible');
 assert.deepEqual(await videoPage.evaluate(()=>{
   const v=document.querySelector('video'),main=document.querySelector('main'),side=document.querySelector('aside');
   return {silent:v.muted,loops:v.loop,inChat:v.closest('main')===main,opacity:getComputedStyle(v).opacity,sidebarHit:document.elementFromPoint(90,90)===side};
 }),{silent:true,loops:true,inChat:true,opacity:'0.6',sidebarHit:true});
 await videoPage.locator('input').fill('typing still works');
 await videoPage.getByRole('button',{name:'Chat action'}).click();
 const original=await videoPage.locator('video').getAttribute('src');
 const reading=async(readingBackdrop,transparency=40)=>videoPage.evaluate(({readingBackdrop,transparency})=>{
   window.__codexOpeningBackground.update({transparency,readingBackdrop});
   return [...document.querySelectorAll('[data-thread-user-message-navigation-content]')].map(el=>getComputedStyle(el,'::before').maskImage);
 },{readingBackdrop,transparency});
 assert.deepEqual(await reading(false),['none','none']);
 const [messageTint,emptyTint]=await reading(true);
 assert.match(messageTint,/linear-gradient/);assert.equal(emptyTint,'none');
 assert.deepEqual(await reading(true,100),['none','none'],'hidden wallpaper must also hide the reading tint');
 assert.deepEqual(await reading(false),['none','none']);
 assert.equal(await videoPage.locator('video').getAttribute('src'),original,'comparing the reading tint reuses the video');
 await videoPage.evaluate(()=>{const v=document.querySelector('video');v.currentTime=v.duration-0.2;});
 await videoPage.waitForFunction(()=>document.querySelector('video').currentTime<1);
 const shown=await videoPage.screenshot();
 await videoPage.evaluate(()=>window.__codexOpeningBackground.update({transparency:40,coverSidebar:true}));
 const shared=await videoPage.screenshot();
 await videoPage.evaluate(()=>window.__codexOpeningBackground.update({transparency:100,coverSidebar:true}));
 assert.equal(await videoPage.locator('video').evaluate(v=>v.paused),true);
 const embeddedSurfaces=videoPage.locator('[data-app-shell-focus-area="main"] :is(.messaging-root, .thread-pane)');
 const surfaceColors=()=>embeddedSurfaces.evaluateAll(els=>els.map(el=>getComputedStyle(el).backgroundColor));
 assert.deepEqual(await surfaceColors(),Array(4).fill('rgb(255, 255, 255)'),'hidden wallpaper restores embedded chat backgrounds');
 const hidden=await videoPage.screenshot();
 const pixels=await videoPage.evaluate(async screenshots=>{
   const canvas=document.createElement('canvas');canvas.width=1000;canvas.height=600;const ctx=canvas.getContext('2d');
   const samples=[];
   for(const png of screenshots){const bitmap=await createImageBitmap(new Blob([Uint8Array.from(atob(png),c=>c.charCodeAt(0))]));ctx.drawImage(bitmap,0,0);samples.push(ctx.getImageData(0,0,1000,600).data);bitmap.close();}
   const difference=(image,left,width)=>{let count=0;for(let y=130;y<510;y+=4)for(let x=left;x<left+width;x+=4){const i=(y*1000+x)*4;if(Math.abs(samples[image][i]-samples[2][i])>8)count++;}return count;};
   return {sidebar:difference(0,0,200),chat:difference(0,200,800),sharedSidebar:difference(1,0,200),sharedChat:difference(1,200,800)};
 },[shown,shared,hidden].map(png=>png.toString('base64')));
 assert.equal(pixels.sidebar,0,'wallpaper leaves rendered sidebar pixels untouched');
 assert.ok(pixels.chat>1000,'video actually paints behind chat');
 assert.ok(pixels.sharedSidebar>100,'shared video paints behind the sidebar');
 assert.ok(pixels.sharedChat>1000,'the workspace backing must not obscure shared wallpaper pixels behind chat');
 const backing=()=>videoPage.locator('[data-app-shell-surface-backing]').evaluate(el=>getComputedStyle(el).backgroundColor);
 assert.equal(await backing(),'rgb(255, 255, 255)','hidden wallpaper restores the native workspace backing');
 await videoPage.evaluate(()=>window.__codexOpeningBackground.update({transparency:40}));
 await videoPage.waitForFunction(()=>!document.querySelector('video').paused);
 assert.equal(await videoPage.locator('video').getAttribute('src'),original,'changing transparency does not reload the video');
 const coverage=async(coverInput,coverSidebar,glass=false)=>videoPage.evaluate(({coverInput,coverSidebar,glass})=>{
   window.__codexOpeningBackground.update({transparency:40,coverInput,coverSidebar,glass});
   const layer=document.querySelector('[data-codex-opening-layer]'),box=layer.getBoundingClientRect();
   const style=selector=>getComputedStyle(document.querySelector(selector));
   return {bounds:[box.x,box.y,box.width,box.height],bottom:style('.background-fixture').backgroundColor,top:style('.MainContentTopFade-fixture').backgroundImage,blur:style('video').filter};
 },{coverInput,coverSidebar,glass});
 assert.deepEqual(await coverage(true,false),{bounds:[200,36,800,564],bottom:'rgba(0, 0, 0, 0)',top:'none',blur:'none'});
 assert.equal(await backing(),'rgb(255, 255, 255)','chat-only wallpaper paints in front of the native backing');
 assert.deepEqual(await coverage(false,true),{bounds:[0,36,1000,564],bottom:'rgb(255, 255, 255)',top:'none',blur:'none'});
 assert.deepEqual(await surfaceColors(),Array(4).fill('rgba(0, 0, 0, 0)'),'shared wallpaper shows through all embedded chat surfaces');
 assert.equal(await videoPage.getByRole('button',{name:'Native sidebar'}).evaluate(el=>getComputedStyle(el).backgroundColor),'rgb(255, 255, 255)');
 assert.deepEqual(await coverage(true,true,true),{bounds:[0,36,1000,564],bottom:'rgba(0, 0, 0, 0)',top:'none',blur:'blur(5px) saturate(0.94)'});
 assert.equal(await videoPage.locator('video').count(),1);
 assert.equal(await videoPage.locator('video').getAttribute('src'),original,'coverage shares the already loaded video');
 await videoPage.getByRole('button',{name:'Native sidebar'}).click();
 await videoPage.getByRole('textbox',{name:'Message'}).fill('still editable');
 await videoPage.locator('aside').evaluate(el=>el.style.display='none');
 await videoPage.waitForFunction(()=>document.querySelector('[data-codex-opening-layer]').parentElement.localName==='main');
 await videoPage.locator('aside').evaluate(el=>el.style.removeProperty('display'));
 await videoPage.waitForFunction(()=>document.querySelector('[data-codex-opening-layer]').parentElement.hasAttribute('data-app-shell-frame'));
 const bad=Buffer.from('This file is big enough for the hash check, but is not a video');
 const badName=hashOf(bad)+'.mp4',badId=wallpaperId('video',null,badName);await writeFile(join(videoDir,badName),bad);
 const fallback=await installAppearance(client,{...dynamic,wallpaper:badId},await wallpaperVideoPath(state,badId));
 assert.equal(fallback.result.value.applied,true);
 await videoPage.locator('video').waitFor({state:'detached'});
 const failedVideo=await videoPage.evaluate(()=>window.__codexOpeningBackground.update({transparency:40}));
 assert.equal(failedVideo.videoError,true);assert.equal(failedVideo.videoLoading,false);
 assert.match(await videoPage.locator('[data-codex-opening-layer]').evaluate(el=>getComputedStyle(el,'::before').backgroundImage),/blob:/);

 const liteImage=await wallpaperImages(state,state)('classic');
 assert.equal(liteImage,null,'a package without the default image can still use imported media');
 const empty=await videoPage.evaluate(applyAppearance,{...options,wallpaper:'classic',image:liteImage});
 assert.equal(empty.noMedia,true);
 assert.equal(await videoPage.locator('[data-codex-opening-layer]').count(),0);
 const lite={...dynamic,image:liteImage,glass:true,coverInput:true,coverSidebar:true};
 assert.equal((await installAppearance(client,lite,videoPath)).result.value.applied,true);
 await videoPage.waitForFunction(()=>document.querySelector('[data-codex-opening-layer][data-codex-opening-playing]')?.parentElement.hasAttribute('data-app-shell-frame'));
 assert.equal(await videoPage.locator('video').evaluate(el=>el.muted&&el.loop),true);
 await installAppearance(client,{...lite,wallpaper:badId},await wallpaperVideoPath(state,badId));
 await videoPage.locator('[data-codex-opening-layer]').waitFor({state:'detached'});
 const unavailable=await videoPage.evaluate(()=>window.__codexOpeningBackground.update({glass:true,coverSidebar:true,transparency:40}));
 assert.equal(unavailable.videoError,true);
 assert.equal(unavailable.applied,false,'a video error without an image restores the native surface');
 await writeFile(join(videoDir,badName),Buffer.alloc(bad.length));await assert.rejects(wallpaperVideoPath(state,badId),/changed/);
 await videoPage.evaluate(applyAppearance,{...dynamic,enabled:false});
 assert.equal(await backing(),'rgb(255, 255, 255)','disabling wallpaper restores the native workspace backing');
 assert.deepEqual(await surfaceColors(),Array(4).fill('rgb(255, 255, 255)'),'disabling wallpaper restores the native chat backgrounds');
 assert.equal(await videoPage.locator('[data-app-shell-main-surface]').evaluate(el=>getComputedStyle(el).backgroundImage),'none');
 assert.notEqual(await videoPage.locator('.MainContentTopFade-fixture').evaluate(el=>getComputedStyle(el).backgroundImage),'none');
 console.log('PASS: real CDP video handoff, coverage and glass, native controls, both editions, visibility, fallback and cleanup');
}finally{client?.close();await browser.close();}
