/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
// Self-contained page function for CDP. Keep the wallpaper behind native controls.
export async function applyAppearance({owner,css,image,videoFile,wallpaper='classic',storageKey='',enabled,glass,transparency=92,coverInput=false,coverSidebar=false,readingBackdrop=false}) {
  const key='__codexOpeningBackground';
  const findMain=()=>[...document.querySelectorAll('[data-app-shell-main-surface]')].find(el=>el.getBoundingClientRect().width>0);
  const pageReady=document.readyState==='complete'&&!!document.body;
  if(!enabled){window[key]?.dispose?.();return {pageReady,applied:false,disabled:true};}
  if(!findMain())return {pageReady,applied:false,reason:'waiting-chat-layout'};
  const existing=window[key];
  const isVideo=wallpaper.startsWith('video:');
  if(!image&&!(isVideo&&videoFile)){
    existing?.dispose?.();
    return {pageReady,applied:false,noMedia:!isVideo,videoError:isVideo,videoFailure:isVideo?'file-unavailable':null};
  }
  const options={glass,transparency,coverInput,coverSidebar,readingBackdrop};
  if(existing?.owner===owner&&existing.wallpaper===wallpaper&&existing.storageKey===storageKey&&existing.update)return {pageReady,applied:true,...existing.update(options)};
  let url=null;
  if(image){
    const [header,body]=image.split(',');
    const bytes=Uint8Array.from(atob(body),c=>c.charCodeAt(0));
    url=URL.createObjectURL(new Blob([bytes],{type:header.slice(5,header.indexOf(';'))}));
    try{const decoded=new Image();decoded.src=url;await decoded.decode();}catch(error){URL.revokeObjectURL(url);throw error;}
  }
  let video,videoUrl,layer,videoTimer,value=92;
  let videoFailure=isVideo&&!videoFile?'file-unavailable':null;
  function releaseVideo(){
    clearTimeout(videoTimer);
    document.removeEventListener('visibilitychange',syncPlayback);
    if(!video)return;
    video.onplaying=video.onerror=null;video.pause();video.removeAttribute('src');video.load();video.remove();video=null;
    layer?.removeAttribute('data-codex-opening-playing');
    URL.revokeObjectURL(videoUrl);
  }
  function failVideo(reason){videoFailure=reason;releaseVideo();layout();}
  function syncPlayback(){
    if(!video)return;
    const ready=layer.hasAttribute('data-codex-opening-playing');
    if(document.hidden||value===100||!video.isConnected){
      clearTimeout(videoTimer);videoTimer=null;video.pause();
      if(!ready&&video.hasAttribute('src')){video.removeAttribute('src');video.load();}
      return;
    }
    // An occluded Electron page may suspend media before metadata or a frame arrives.
    if(!video.hasAttribute('src'))video.src=videoUrl;
    if(!ready&&!videoTimer)videoTimer=setTimeout(()=>failVideo('first-frame-timeout'),12000);
    if(video.paused)video.play().catch(error=>{if(error.name!=='AbortError'&&video)failVideo('play-'+error.name);});
  }
  if(isVideo&&videoFile){
    video=document.createElement('video');videoUrl=URL.createObjectURL(videoFile);
    video.loop=video.muted=video.defaultMuted=video.playsInline=video.disablePictureInPicture=video.disableRemotePlayback=true;
    video.setAttribute('aria-hidden','true');video.setAttribute('data-codex-opening-video','');video.inert=true;
    video.onplaying=()=>{
      if(!video.videoWidth||!Number.isFinite(video.duration)||video.duration<=0){failVideo('invalid-video-track');return;}
      clearTimeout(videoTimer);videoTimer=null;
      if(!layer.hasAttribute('data-codex-opening-playing')){layer.setAttribute('data-codex-opening-playing','');if(!url)layout();}
    };
    video.onerror=()=>failVideo('media-'+(video.error?.code||0));
  }
  // Decode the replacement first: a failed image must leave the current background intact.
  if(window[key]!==existing||!findMain()){releaseVideo();if(url)URL.revokeObjectURL(url);return {pageReady,applied:false,reason:'appearance-changed'};}
  existing?.dispose();
  const root=document.documentElement;
  const attributes=['background','glass','visible','input','sidebar','reading'].map(name=>'data-codex-opening-'+name);
  const properties=['--codex-opening-wallpaper','--codex-opening-wash'];
  const before=attributes.map(name=>[name,root.getAttribute(name)]);
  const priorStyles=properties.map(name=>[name,root.style.getPropertyValue(name),root.style.getPropertyPriority(name)]);
  const style=document.createElement('style');style.id='codex-opening-background';style.textContent=css;document.head.appendChild(style);
  root.style.setProperty('--codex-opening-wallpaper',url?`url(${JSON.stringify(url)})`:'none');
  root.setAttribute('data-codex-opening-background',isVideo?'classic':wallpaper);
  layer=document.createElement('div');layer.setAttribute('data-codex-opening-layer','');layer.setAttribute('aria-hidden','true');layer.inert=true;
  if(video){layer.append(video);document.addEventListener('visibilitychange',syncPlayback);}
  let sharedMain=null,observed=[];
  function layout(){
    const main=findMain();
    const painted=!!url||layer.hasAttribute('data-codex-opening-playing'),visible=painted&&value<100;
    root.toggleAttribute('data-codex-opening-glass',painted&&!!glass);
    root.toggleAttribute('data-codex-opening-visible',visible);
    root.toggleAttribute('data-codex-opening-input',coverInput&&visible);
    root.toggleAttribute('data-codex-opening-reading',readingBackdrop&&visible);
    const frame=main?.closest('[data-app-shell-frame]');
    const side=coverSidebar&&visible&&frame?.querySelector('aside[data-app-shell-left-panel-appearance]');
    const bounds=main?.getBoundingClientRect(),left=side&&side.getBoundingClientRect();
    const shared=!!(left?.width>0&&left.height>0&&left.right>0&&left.left<=bounds.left);
    const host=url||video?(shared?frame:main):null;
    if(sharedMain!==(shared?main:null)){
      sharedMain?.removeAttribute('data-codex-opening-shared-main');
      sharedMain=shared?main:null;
      sharedMain?.setAttribute('data-codex-opening-shared-main','');
    }
    root.toggleAttribute('data-codex-opening-sidebar',shared);
    layer.toggleAttribute('data-codex-opening-wide',shared);
    if(layer.parentElement!==host){
      layer.remove();
      if(host){layer.toggleAttribute('data-codex-opening-position',getComputedStyle(host).position==='static');host.prepend(layer);}
    }
    if(shared){
      const area=frame.getBoundingClientRect();
      const sx=area.width/frame.offsetWidth||1,sy=area.height/frame.offsetHeight||1;
      layer.style.inset=`${(bounds.top-area.top)/sy}px ${Math.max(0,area.right-bounds.right)/sx}px ${Math.max(0,area.bottom-bounds.bottom)/sy}px ${Math.max(0,left.left-area.left)/sx}px`;
    }else layer.style.removeProperty('inset');
    const next=[main,side||null,shared?frame:null];
    if(next.some((el,i)=>el!==observed[i])){
      observer.disconnect();for(const el of next)if(el)observer.observe(el);observed=next;
    }
    syncPlayback();
    return !!host;
  }
  const observer=new ResizeObserver(layout);
  function update({glass:glassEnabled,transparency,coverInput:input=false,coverSidebar:sidebar=false,readingBackdrop:reading=false}){
    value=Number.isFinite(transparency)?Math.max(0,Math.min(100,Math.round(transparency))):92;
    glass=glassEnabled;coverInput=input;coverSidebar=sidebar;readingBackdrop=reading;
    root.style.setProperty('--codex-opening-wash',String(value/100));
    const applied=layout();
    return {transparency:value,wallpaper,applied,videoError:!!videoFailure,videoLoading:!!video&&!layer.hasAttribute('data-codex-opening-playing'),videoFailure};
  }
  window[key]={owner,wallpaper,storageKey,update,dispose(){
    observer.disconnect();sharedMain?.removeAttribute('data-codex-opening-shared-main');
    releaseVideo();layer.remove();style.remove();if(url)URL.revokeObjectURL(url);
    for(const [name,value]of before)value===null?root.removeAttribute(name):root.setAttribute(name,value);
    for(const [name,value,priority]of priorStyles)value?root.style.setProperty(name,value,priority):root.style.removeProperty(name);
    delete window[key];
  }};
  return {pageReady,...update(options)};
}

export async function installAppearance(client,options,videoPath){
  if(videoPath){
    // Let Chromium read the managed File directly; no second listener or video-sized CDP messages.
    let input;
    try{
      input=(await client.call('Runtime.evaluate',{expression:`Object.assign(document.createElement('input'),{type:'file'})`})).result.objectId;
      await client.call('DOM.setFileInputFiles',{objectId:input,files:[videoPath]});
      const result=await client.call('Runtime.callFunctionOn',{objectId:input,functionDeclaration:`function(options){return (${applyAppearance.toString()})({...options,videoFile:this.files[0]})}`,arguments:[{value:options}],returnByValue:true,awaitPromise:true});
      if(!result.exceptionDetails)return result;
    }catch{}finally{if(input)await client.call('Runtime.releaseObject',{objectId:input}).catch(()=>{});}
  }
  return client.call('Runtime.evaluate',{expression:`(${applyAppearance.toString()})(${JSON.stringify(options)})`,returnByValue:true,awaitPromise:true});
}
// Electron can finish loading the document while Codex is still showing its
// startup page. A mounted, visible editor in the main surface is a later signal.
export function workspaceReady(){
  const editors=document.querySelectorAll('[data-app-shell-main-surface] [data-thread-find-composer] [data-composer-input]');
  return [...editors].some(editor=>!editor.closest('[data-app-shell-active-page="false"],[inert]')&&
    editor.checkVisibility({checkOpacity:true,checkVisibilityCSS:true})&&
    editor.getBoundingClientRect().height>0);
}
