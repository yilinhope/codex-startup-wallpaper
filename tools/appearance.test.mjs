/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
import assert from 'node:assert/strict';
import {readFile} from 'node:fs/promises';
import {chromium} from 'playwright';
import {applyAppearance} from '../extension/appearance.mjs';
import {wallpaperId,wallpaperImages} from '../extension/wallpapers.mjs';
import {fileURLToPath} from 'node:url';
const loadImage=wallpaperImages(fileURLToPath(new URL('..',import.meta.url)));
for(const value of [undefined,null,'','../secret','unknown'])assert.equal(wallpaperId(value),'classic');
assert.equal(wallpaperId('pet-dragon'),'classic','old Pet selection migrates to the default');
const browser=await chromium.launch({headless:true,channel:process.env.PLAYWRIGHT_CHANNEL||'msedge'});
try{
 const page=await browser.newPage();
 await page.setContent('<html style="--color-surface:#ffffff;--color-text:#202020"><body><aside style="background:rgb(235,235,235);width:200px">Native sidebar</aside><main data-app-shell-main-surface="default" style="width:900px;height:600px"><div data-codex-composer style="color:rgb(20,20,20)"><button id="action">Send</button><textarea id="input">draft</textarea></div></main></body></html>');
 const css=await readFile(new URL('../extension/chat-wallpaper.css',import.meta.url),'utf8')+'\n'+await readFile(new URL('../extension/glass.css',import.meta.url),'utf8');
 const image='data:image/png;base64,'+(await readFile(new URL('../assets/codex-dragon-opening-portrait.png',import.meta.url))).toString('base64');
 const options={owner:'fixture',css,image,enabled:true,glass:true};
 const before=await page.evaluate(()=>({side:getComputedStyle(document.querySelector('aside')).backgroundColor,text:getComputedStyle(document.querySelector('[data-codex-composer]')).color}));
 const initial=await page.evaluate(applyAppearance,options);
 assert.equal(initial.applied,true);assert.equal(initial.transparency,92,'older settings keep the previous 8% visible background');
 const originalBlob=await page.evaluate(()=>document.documentElement.style.getPropertyValue('--codex-opening-wallpaper'));
 for(const [input,expected]of [[50,50],[0,0],[100,100],[-5,0],[150,100],[null,92]]){
   const result=await page.evaluate(applyAppearance,{...options,transparency:input});
   assert.equal(result.transparency,expected);
   assert.equal(await page.evaluate(()=>document.documentElement.style.getPropertyValue('--codex-opening-wash')),String(expected/100));
   assert.equal(await page.evaluate(()=>document.documentElement.style.getPropertyValue('--codex-opening-wallpaper')),originalBlob,'updates must reuse the decoded image');
 }
 assert.equal(await page.evaluate(()=>window.__codexOpeningBackground.update({glass:true,transparency:75}).transparency),75,'polling fast path uses the same update method');
 assert.equal(await page.evaluate(()=>document.documentElement.style.getPropertyValue('--codex-opening-wash')),'0.75');
 // Count outstanding Blob URLs to catch leaks after replacing, failing and disabling.
 await page.evaluate(()=>{window.released=[];const revoke=URL.revokeObjectURL.bind(URL);URL.revokeObjectURL=url=>{window.released.push(url);revoke(url);};});
 const customOptions={...options,image:await loadImage('classic'),wallpaper:'custom:'+'0'.repeat(64)};
 const changed=await page.evaluate(applyAppearance,{...customOptions,transparency:75});
 assert.equal(changed.wallpaper,customOptions.wallpaper);assert.equal(changed.transparency,75);
 const customBlob=await page.evaluate(()=>document.documentElement.style.getPropertyValue('--codex-opening-wallpaper'));
 assert.notEqual(customBlob,originalBlob);
 assert.equal(await page.evaluate(()=>document.querySelectorAll('#codex-opening-background').length),1);
 assert.equal(await page.evaluate(()=>window.released.length),1,'replacement revokes old blob');
 assert.equal((await page.evaluate(applyAppearance,{...customOptions,transparency:20})).transparency,20);
 assert.equal(await page.evaluate(()=>document.documentElement.style.getPropertyValue('--codex-opening-wallpaper')),customBlob);
 await assert.rejects(page.evaluate(applyAppearance,{...options,wallpaper:'broken',image:'data:image/png;base64,AAAA'}));
 assert.equal(await page.evaluate(()=>document.documentElement.style.getPropertyValue('--codex-opening-wallpaper')),customBlob,'bad image preserves old wallpaper');
 assert.equal(await page.evaluate(()=>window.released.length),2,'failed image revokes its unused blob');
 const layout=await page.locator('[data-codex-opening-layer]').evaluate(el=>({size:getComputedStyle(el,'::before').backgroundSize,position:getComputedStyle(el,'::before').backgroundPosition}));
 assert.deepEqual(layout,{size:'cover',position:'50% 50%'});
 assert.equal((await page.evaluate(applyAppearance,{...options,image:await loadImage('classic')})).wallpaper,'classic');
 assert.deepEqual(await page.locator('[data-codex-opening-layer]').evaluate(el=>({size:getComputedStyle(el,'::before').backgroundSize,position:getComputedStyle(el,'::before').backgroundPosition})),{size:'auto 100%',position:'100% 50%'},'switching back restores classic framing');
 assert.equal(await page.evaluate(()=>window.released.length),3);
 await page.evaluate(()=>document.querySelector('#action').onclick=()=>document.querySelector('#action').dataset.clicked='true');
 await page.click('#action');await page.fill('#input','typed normally');
 const active=await page.evaluate(()=>({side:getComputedStyle(document.querySelector('aside')).backgroundColor,text:getComputedStyle(document.querySelector('[data-codex-composer]')).color,blur:getComputedStyle(document.querySelector('[data-codex-composer]')).backdropFilter,bg:getComputedStyle(document.querySelector('[data-codex-opening-layer]'),'::before').backgroundImage,clicked:document.querySelector('#action').dataset.clicked,input:document.querySelector('#input').value}));
 assert.equal(active.side,before.side);assert.equal(active.text,before.text);assert.match(active.blur,/blur/);assert.match(active.bg,/blob:/);assert.equal(active.clicked,'true');assert.equal(active.input,'typed normally');
 await page.evaluate(applyAppearance,{...options,glass:false});
 assert.equal(await page.evaluate(()=>getComputedStyle(document.querySelector('[data-codex-composer]')).backdropFilter),'none');
 await page.evaluate(applyAppearance,{...options,owner:'restarted-helper',enabled:false});
 assert.equal(await page.evaluate(()=>document.querySelector('#codex-opening-background')),null);
 assert.equal(await page.evaluate(()=>getComputedStyle(document.querySelector('main')).backgroundImage),'none');
 assert.equal(await page.evaluate(()=>window.released.length),4,'disable releases final image');

 await page.setContent(`<style>
  .fade-fixture { height:32px; background:linear-gradient(transparent, white); }
  #top-fade { background-image:var(--app-shell-content-fade,linear-gradient(white,transparent)); }
  #footer-surface, #composer-surface { background:white; }
  #floating-footer::before { content:""; background:linear-gradient(transparent,white); }
  #floating-footer::after { content:""; background:white; }
 </style><main data-app-shell-main-surface>
  <div id="top-fade" aria-hidden="true" class="pointer-events-none absolute inset-x-0 top-0 bg-[image:var(--app-shell-content-fade,linear-gradient(to_bottom,currentColor,transparent))]"></div>
  <div class="thread-scroll-container">
   <div aria-hidden="true" class="pointer-events-none sticky bottom-0">
    <div id="end-fade" aria-hidden="true" class="background-fixture fade-fixture pointer-events-none absolute z-0 inset-x-0"></div>
   </div>
   <div data-thread-scroll-footer>
    <div id="footer-surface" aria-hidden="true" class="background-fixture pointer-events-none absolute z-0 bottom-0"></div>
   </div>
   <div id="floating-footer" class="pointer-events-none absolute inset-x-0 z-20 bottom-0">
    <div data-thread-scroll-footer><div id="composer-surface"><input aria-label="Message"></div></div>
   </div>
  </div>
 </main>`);
 const fade=()=>page.locator('#end-fade').evaluate(el=>getComputedStyle(el).backgroundImage);
 const footer=()=>page.locator('#footer-surface').evaluate(el=>getComputedStyle(el).backgroundColor);
 const topFade=()=>page.locator('#top-fade').evaluate(el=>getComputedStyle(el).backgroundImage);
 const floatingFooter=()=>page.locator('#floating-footer').evaluate(el=>[
   getComputedStyle(el,'::before').backgroundImage,
   getComputedStyle(el,'::after').backgroundColor
 ]);
 await page.evaluate(applyAppearance,{...options,glass:false,coverInput:true});
 assert.equal(await topFade(),'none','the current header fade must clear over wallpaper');
 assert.deepEqual(await floatingFooter(),['none','rgba(0, 0, 0, 0)'],'both layers under the floating composer must clear');
 assert.equal(await fade(),'none','separate scroll-area fade must clear with input coverage');
 assert.equal(await footer(),'rgba(0, 0, 0, 0)');
 assert.equal(await page.locator('#composer-surface').evaluate(el=>getComputedStyle(el).backgroundColor),'rgb(255, 255, 255)');
 await page.getByRole('textbox',{name:'Message'}).fill('Draft still editable');
 for(const state of [{coverInput:false,transparency:30},{coverInput:true,transparency:100}]){
   await page.evaluate(applyAppearance,{...options,glass:false,...state});
   assert.match(await fade(),/linear-gradient/);
   assert.equal(await footer(),'rgb(255, 255, 255)');
   const [gradient,fill]=await floatingFooter();
   assert.match(gradient,/linear-gradient/);
   assert.equal(fill,'rgb(255, 255, 255)');
   if(state.transparency===100)assert.match(await topFade(),/linear-gradient/);
   else assert.equal(await topFade(),'none','input coverage does not control the header fade');
 }
 await page.evaluate(applyAppearance,{...options,enabled:false});
 await page.setContent('<html><body>Not a chat layout</body></html>');
 assert.equal((await page.evaluate(applyAppearance,options)).reason,'waiting-chat-layout');
 assert.equal(await page.evaluate(()=>document.querySelector('#codex-opening-background')),null);
 console.log('PASS: wallpaper selection and framing, transparency, glass, sidebar and text colors, input coverage and native fade restoration, click/input, Blob cleanup, missing-layout wait');
}finally{await browser.close();}
