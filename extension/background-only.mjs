/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
import {access,readFile,writeFile,rename} from 'node:fs/promises';
import {join} from 'node:path';
import {execFile} from 'node:child_process';
import {promisify} from 'node:util';
import {setTimeout as delay} from 'node:timers/promises';
import {randomUUID} from 'node:crypto';
import {findChatSockets,openChatChannel} from './codex-channel.mjs';
import {trustedInterfaceOwners,connectionPort} from './background-policy.mjs';
import {installAppearance,workspaceReady} from './appearance.mjs';
import {builtInAssetsDirectory,builtInWallpaper,mediaRoots,wallpaperId,wallpaperImages,wallpaperVideoPath} from './wallpapers.mjs';

const [root,stateRoot,pidText='0',statusName='background-status.json',portText]=process.argv.slice(2);
if(!/^(background-status|enhanced-background-status)\.json$/.test(statusName))throw Error('Invalid status filename');
const expectedPid=Number(pidText),port=connectionPort(portText),owner=randomUUID(),run=promisify(execFile);
const css=await readFile(join(root,'extension/chat-wallpaper.css'),'utf8')+'\n'+await readFile(join(root,'extension/glass.css'),'utf8');
let activeStorageKey=null,loadImage;
const hasDefaultWallpaper=await access(join(await builtInAssetsDirectory(root),builtInWallpaper)).then(()=>true,()=>false);
let stopping=false,applied=false,workspaceSeen=false;
process.stdin.on('data',()=>{stopping=true;});process.stdin.on('end',()=>{stopping=true;});process.stdin.resume();
async function status(state,details={}){const file=join(stateRoot,statusName),tmp=file+'.'+owner+'.tmp';await writeFile(tmp,JSON.stringify({state,time:new Date().toISOString(),pid:expectedPid,workspaceReady:workspaceSeen,...details}));await rename(tmp,file);}
async function targets(){
  {
    const script=`$rows=@(Get-NetTCPConnection -State Listen -LocalPort ${port} -ErrorAction SilentlyContinue); $rows | ForEach-Object {$p=Get-Process -Id $_.OwningProcess -ErrorAction SilentlyContinue;[pscustomobject]@{address=$_.LocalAddress;pid=$_.OwningProcess;path=$p.Path;ticks=$(if($p){$p.StartTime.ToUniversalTime().Ticks.ToString()}else{''})}} | ConvertTo-Json -Compress; exit 0`;
    const {stdout}=await run('powershell.exe',['-NoProfile','-NonInteractive','-Command',script],{windowsHide:true,timeout:5000});
    if(!stdout.trim())throw Object.assign(Error('Local interface unavailable'),{code:'NO_INTERFACE'});
    const rows=[JSON.parse(stdout)].flat();
    if(!trustedInterfaceOwners(rows)||(expectedPid&&!rows.every(r=>r.pid===expectedPid)))throw Object.assign(Error('Unexpected or exited interface owner'),{code:'UNTRUSTED_INTERFACE'});
    if(!expectedPid){try{const managed=JSON.parse(await readFile(join(stateRoot,'managed-session.json'),'utf8'));if(rows.some(r=>r.pid===managed.pid&&r.ticks===managed.startTicks)){stopping=true;return [];}}catch{}}
  }
  return findChatSockets(port);
}
async function update(expression){const results=[];for(const endpoint of await targets()){const c=await openChatChannel(endpoint,port);try{const r=await c.call('Runtime.evaluate',{expression,returnByValue:true});if(r.exceptionDetails)throw Error('Appearance evaluation failed');results.push(r.result?.value);}finally{c.close();}}return results;}
async function synchronize(settings){
  const {Wallpaper:selection,CustomWallpaper:custom,VideoWallpaper:video}=settings;
  const roots=mediaRoots(stateRoot,settings),storageKey=JSON.stringify(roots);
  if(activeStorageKey!==storageKey){activeStorageKey=storageKey;loadImage=wallpaperImages(root,roots);}
  const options={enabled:!!settings.Enabled&&!!settings.BackgroundEnabled,glass:settings.GlassEnabled!==false,
    transparency:settings.BackgroundTransparency,coverInput:settings.CoverInput===true,coverSidebar:settings.CoverSidebar===true,
    readingBackdrop:settings.ReadingBackdrop===true,storageKey};
  const wallpaper=wallpaperId(selection,custom,video);
  const noMedia=options.enabled&&wallpaper==='classic'&&!hasDefaultWallpaper;
  const results=[];
  for(const endpoint of await targets()){
    const c=await openChatChannel(endpoint,port);
    try{
      const probe=`(()=>{
        const workspace=${expectedPid&&!workspaceSeen?`(${workspaceReady.toString()})()`:'false'};
        const current=window.__codexOpeningBackground,owned=current?.owner===${JSON.stringify(owner)},pageReady=document.readyState==='complete';
        if(!${options.enabled}||${noMedia}){current?.dispose?.();return {workspace,appearance:{pageReady,applied:false,noMedia:${noMedia}}}}
        if(owned&&current.wallpaper===${JSON.stringify(wallpaper)}&&current.storageKey===${JSON.stringify(storageKey)})return {workspace,appearance:{...current.update(${JSON.stringify(options)}),pageReady}};
        const hasLayout=[...document.querySelectorAll('[data-app-shell-main-surface]')].some(x=>x.getBoundingClientRect().width>0);
        return {workspace,appearance:hasLayout?null:{pageReady,applied:false}};
      })()`;
      const r=await c.call('Runtime.evaluate',{expression:probe,returnByValue:true});
      if(r.exceptionDetails)throw Error('Appearance update failed');
      const {workspace,appearance}=r.result.value;
      if(workspace){
        workspaceSeen=true;
        // Publish readiness before opening media files; wallpaper and startup are independent.
        if(appearance===null)await status('waiting-layout',{pageReady:true});
      }
      if(appearance===null){
        const isVideo=selection==='video',image=await loadImage(isVideo?'classic':wallpaper);
        const videoPath=isVideo?await wallpaperVideoPath(roots,wallpaper).catch(()=>null):null;
        const installed=await installAppearance(c,{owner,css,image,wallpaper,...options},videoPath);
        if(installed.exceptionDetails)throw Error('Appearance installation failed');
        results.push(installed.result?.value);
      }else results.push(appearance);
    }finally{c.close();}
  }
  return results;
}
try{
  while(!stopping){
    try{
      const settings=JSON.parse(await readFile(join(stateRoot,'manager-settings.json'),'utf8'));
      const enabled=!!settings.Enabled&&!!settings.BackgroundEnabled;
      const result=await synchronize(settings);
      applied||=result.some(x=>x?.applied);
      const current=result.find(x=>x?.applied&&!x.videoError&&!x.videoLoading)??result.find(x=>x?.applied||x?.videoError);
      const phase=current?(current.videoError?'video-error':current.videoLoading?'video-loading':'applied'):
        result.some(x=>x?.noMedia)?'no-media':enabled?'waiting-layout':'disabled';
      await status(phase,{pageReady:result.some(x=>x?.pageReady),transparency:current?.transparency,wallpaper:current?.wallpaper,reason:current?.videoFailure||undefined});
    }catch(error){await status(['WALLPAPER_INVALID','ENOENT'].includes(error.code)?'image-error':['NO_INTERFACE','UNTRUSTED_INTERFACE'].includes(error.code)?'unavailable':'waiting',{reason:error.code||'CONNECTION_PENDING',port});}
    for(let i=0;i<4&&!stopping;i++)await delay(250);
  }
}finally{
  if(applied)try{await update(`if(window.__codexOpeningBackground?.owner===${JSON.stringify(owner)})window.__codexOpeningBackground.dispose()`);}catch{}
  await status('off');process.exit(0);
}
