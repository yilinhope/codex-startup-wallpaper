/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
(() => {
  'use strict';
  const video=document.querySelector('#opening-video'),film=document.querySelector('.film'),status=document.querySelector('#status'),soundControl=document.querySelector('#opening-sound'),time=document.querySelector('#time');
  const skip=document.querySelector('#skip'),skipLabel=document.querySelector('#skip-label'),progress=document.querySelector('#skip-progress'),progressLine=progress.querySelector('rect');
  const native=Boolean(window.chrome?.webview);
  if(native)document.body.classList.add('native');
  const send=(action,details={})=>{if(native)window.chrome.webview.postMessage({type:'codex-opening',action,...details});};
  const managedVideo=native&&typeof window.CODEX_OPENING_VIDEO==='string'&&/^https:\/\/opening-media\.local\/[0-9a-f]{64}\.(mp4|webm)$/.test(window.CODEX_OPENING_VIDEO);
  const seconds=window.CODEX_OPENING_SKIP_AFTER_SECONDS;
  const skipAfter=native&&Number.isSafeInteger(seconds)&&seconds>0?seconds:Infinity;
  const timed=Number.isFinite(skipAfter);
  const playbackEnd=()=>Math.min(video.duration,skipAfter);
  let ready=false,failed=false,loadingTimer=0,playing=false,completed=false,sound=!native,generation=0,frame=0,firstFrame=false,startedAt=0,lastFrame=0,lastUI=0,baseline=null;
  let intervals=[];
  const quality=()=>video.getVideoPlaybackQuality?.()||{totalVideoFrames:0,droppedVideoFrames:0};
  const percentile=p=>intervals.length?[...intervals].sort((a,b)=>a-b)[Math.min(intervals.length-1,Math.floor(intervals.length*p))]:0;
  function cancelFrame(){if(!frame)return;if(video.cancelVideoFrameCallback)video.cancelVideoFrameCallback(frame);else cancelAnimationFrame(frame);frame=0;}
  function showReady(show){skip.classList.toggle('is-ready',show);skipLabel.textContent=show?'进入 Codex':'跳过片头';}
  function workspaceReady(){if(playing&&!timed)showReady(true);}
  function setProgress(value){if(timed)progressLine.setAttribute('stroke-dashoffset',String(Math.max(0,Math.min(1,value))));}
  function stop(){playing=false;generation++;video.pause();video.muted=true;cancelFrame();showReady(false);film.dataset.state=completed?'complete':'stopped';}
  function complete(skipped=false,automatic=false){
    if(completed){if(skipped)send('complete',{skipped:true});return;}
    const q=quality();completed=true;stop();status.hidden=true;
    if(skipped&&!automatic)progress.setAttribute('hidden','');else setProgress(1);
    send('complete',{skipped,automatic,metrics:{frames:intervals.length,medianFrameMs:percentile(.5),p95FrameMs:percentile(.95),slowFrames:intervals.filter(x=>x>33.4).length,videoFrames:Math.max(0,q.totalVideoFrames-(baseline?.totalVideoFrames||0)),droppedVideoFrames:Math.max(0,q.droppedVideoFrames-(baseline?.droppedVideoFrames||0))}});
  }
  function updateTime(){time.textContent=`${video.currentTime.toFixed(1)} / ${Number.isFinite(playbackEnd())?playbackEnd().toFixed(1):'—'} 秒`;}
  function rendered(now,metadata){
    if(!playing)return;
    if(!firstFrame){firstFrame=true;send('first-frame',{waitMs:Math.max(0,performance.now()-startedAt)});}
    if(lastFrame)intervals.push(now-lastFrame);lastFrame=now;
    if(now-lastUI>100){lastUI=now;updateTime();}
    const mediaTime=metadata?.mediaTime??video.currentTime;
    setProgress(mediaTime/playbackEnd());
    if(skipAfter<video.duration&&mediaTime>=skipAfter){updateTime();complete(true,true);return;}
    const remaining=video.duration-video.currentTime;
    if(remaining<.3&&!window.CODEX_OPENING_HOLD_REVEAL)send('reveal',{amount:Math.max(0,Math.min(1,1-remaining/.3))});
    scheduleFrame();
  }
  function scheduleFrame(){frame=video.requestVideoFrameCallback?video.requestVideoFrameCallback(rendered):requestAnimationFrame(rendered);}
  function fail(){if(failed)return;failed=true;ready=false;clearTimeout(loadingTimer);stop();film.dataset.state='failed';status.hidden=false;status.textContent='视频无法播放，请关闭预览并查看日志。';send('assetError',{reason:'video-playback-failed'});}
  async function play(token){
    try{await video.play();}
    catch(error){if(token!==generation)return;if(error.name==='NotAllowedError'){video.muted=true;send('audio-blocked');try{await video.play();}catch{if(token===generation)fail();}}else if(error.name!=='AbortError')fail();}
    if(token!==generation&&!playing)video.pause();
  }
  function beginLaunch(){
    if(!ready)return false;
    stop();completed=false;firstFrame=false;intervals=[];lastFrame=0;lastUI=0;baseline=quality();video.currentTime=0;video.muted=!sound;playing=true;startedAt=performance.now();film.dataset.state='playing';status.hidden=true;
    progress.toggleAttribute('hidden',!timed);setProgress(0);scheduleFrame();play(generation);return true;
  }
  function setSound(value){sound=!native&&Boolean(value);soundControl.checked=sound;if(playing)video.muted=!sound;}
  window.launcherUI={beginLaunch,skip:()=>complete(true),stop,setSound,workspaceReady,hostVisible:visible=>{if(!visible)stop();},allowReveal:()=>{window.CODEX_OPENING_HOLD_REVEAL=false;},waiting:()=>{status.hidden=false;status.textContent='正在准备 Codex…';}};
  skip.addEventListener('click',()=>complete(true));
  document.querySelector('#replay').addEventListener('click',beginLaunch);
  soundControl.addEventListener('change',()=>setSound(soundControl.checked));
  document.addEventListener('keydown',event=>{if(event.key==='Escape'){event.preventDefault();complete(true);}});
  document.addEventListener('visibilitychange',()=>{if(document.hidden)stop();});
  window.addEventListener('pagehide',stop);
  video.addEventListener('ended',()=>{updateTime();complete();});
  video.addEventListener('error',fail);
  video.addEventListener('loadeddata',()=>{
    if(failed)return;
    clearTimeout(loadingTimer);
    if(!video.videoWidth||!video.videoHeight||!Number.isFinite(video.duration)||video.duration<1){fail();return;}
    ready=true;video.pause();video.muted=true;film.dataset.state='prepared';status.hidden=true;updateTime();
    send('ready',{durationMs:playbackEnd()*1000,mode:managedVideo?'custom':'video'});
    if(!window.CODEX_OPENING_PREWARM)beginLaunch();
  },{once:true});
  if(native)loadingTimer=setTimeout(fail,3500);
  video.src=managedVideo?window.CODEX_OPENING_VIDEO:(native&&window.CODEX_OPENING_EXTERNAL_ASSETS?'https://opening-assets.local/':'assets/')+'codex-dragon-opening.mp4';
})();
