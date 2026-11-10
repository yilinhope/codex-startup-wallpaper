/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
(() => {
  'use strict';
  const screen = document.querySelector('.screen');
  const cue = document.querySelector('#cue');
  const readout = document.querySelector('#readout');
  const markers = document.querySelectorAll('.sequence i');
  const pause = document.querySelector('#pause');
  const replay = document.querySelector('#replay');
  const skip = document.querySelector('.skip');
  const seek = document.querySelector('#seek');
  const portraits = [...screen.querySelectorAll('img.portrait')];
  const supplied = window.CODEX_OPENING_CUSTOM_PORTRAIT;
  const customPortrait = typeof supplied === 'string' && /^https:\/\/opening-portrait\.local\/[0-9a-f]{64}\.png(?![\s\S])/u.test(supplied) ? supplied : null;
  const scene = window.CODEX_OPENING_PORTRAIT_SCENE;
  const defaultPortrait = window.CODEX_OPENING_NO_PORTRAIT ? null :
    (window.CODEX_OPENING_EXTERNAL_ASSETS ? 'https://opening-assets.local/' : 'assets/') + 'codex-dragon-dossier-silver.png';
  function showPortrait(source) {
    screen.dataset.portrait = !source ? 'off' : source === customPortrait ? 'custom' : 'builtin';
    delete screen.dataset.portraitScene;
    for (const image of portraits) {
      if (source) image.src = source;
      else image.removeAttribute('src');
    }
  }
  showPortrait(customPortrait || defaultPortrait);
  const host = window.CODEX_OPENING_PREWARM ? window.chrome?.webview : null;
  const status = document.querySelector('.host-status');
  const send = (action, detail = {}) => host?.postMessage({type: 'codex-opening', action, ...detail});
  if (host) document.body.classList.add('native');
  const reduced = window.matchMedia('(prefers-reduced-motion: reduce)');
  const loading = 1.05;
  const timing = { loaded: 2.32, ready: 3.9, welcome: 5.68, duration: Number(seek.max) };
  const {loaded, ready, welcome, duration} = timing;
  const confirmAt = welcome - .37;
  const portraitCues = [[loading, '形象载入', 'LOADING PORTRAIT'], [loaded, '形象载入完成', 'PORTRAIT LOADED']];
  const emptyCues = [[loading, '档案解码', 'DECODING ARCHIVE'], [loaded, '档案已同步', 'ARCHIVE SYNCED']];
  const cues = [[0, '光场校准', 'ALIGNING LIGHT FIELD'],
    ...(screen.dataset.portrait === 'off' ? emptyCues : portraitCues), [ready, '工作台就绪', 'READY TO BEGIN']];
  async function preparePortrait() {
    if (screen.dataset.portrait === 'off') return;
    const decode = () => Promise.all(portraits.map(img => img.decode()));
    try {
      await decode();
      if (customPortrait && Array.isArray(scene) && scene.length === 4 &&
        scene.every(value => Number.isFinite(value) && value >= 0 && value <= 1)) {
        const [left, top, right, bottom] = scene;
        if (right > left && bottom > top) {
          const {naturalWidth, naturalHeight} = portraits[0];
          const values = {left, top, right, bottom, width: right - left, height: bottom - top};
          for (const [name, value] of Object.entries(values)) screen.style.setProperty('--scene-' + name, value * 100 + '%');
          screen.style.setProperty('--scene-aspect', naturalWidth / naturalHeight);
          screen.dataset.portraitScene = '';
        }
      }
    } catch (error) {
      if (!customPortrait) throw error;
      if (defaultPortrait) {
        showPortrait(defaultPortrait);
        try { await decode(); return; } catch {}
      }
      showPortrait(null);
      cues.splice(1, 2, ...emptyCues);
    }
  }
  const limit = value => Math.max(0, Math.min(1, value));
  const smooth = value => { const t = limit(value); return t * t * (3 - 2 * t); };
  let time = 0, origin = 0, frame = 0, playing = false, resumeOnReturn = false;
  let activeCue = -1;
  let prepared = false, lastFrame = null, intervals = [];

  function render(seconds) {
    time = Math.max(0, Math.min(duration, seconds));
    const still = reduced.matches;
    const calibration = limit(time / loading);
    const scan = still ? Number(time >= loaded) : limit((time - loading) / (loaded - loading));
    const reveal = smooth((time - welcome) / .7);
    const sinceConfirm = time - confirmAt;
    const confirmed = sinceConfirm >= 0;
    const align = still ? 0 : smooth((sinceConfirm + .35) / .35);
    const catches = smooth((sinceConfirm + .18) / .18);
    const click = still ? 0 : smooth(sinceConfirm / .04) * (1 - smooth((sinceConfirm - .04) / .15));
    const angle = 18 * smooth(calibration) + Math.max(0, time - loading) * 6.8;
    const chapter = time >= ready ? 3 : time >= loaded ? 2 : time >= loading ? 1 : 0;
    const phase = time >= duration ? 'complete' : reveal >= 1 ? 'welcome' : reveal > 0 ? 'opening' : 'archive';
    if (screen.dataset.phase !== phase) screen.dataset.phase = phase;
    // The head and blink rig uses the default portrait's fixed feature coordinates.
    if (screen.dataset.portrait === 'builtin') window.renderDossierMotion?.(time, still, timing);
    window.renderDossierWater?.(time);
    const values = {
      '--paper': still ? 1 - reveal : Number(reveal < 1),
      '--welcome': still ? reveal : Number(reveal > 0),
      '--archive-copy': still ? 1 : 1 - smooth((time - welcome) / .14),
      '--welcome-copy': still ? 1 : smooth((reveal - .65) / .35),
      '--release': 114 * reveal + '%',
      '--release-light': still ? 0 : Math.sin(Math.PI * reveal) * .8,
      '--align': align,
      '--latch': align * (1 - reveal),
      '--catch-scale': 1.045 - .045 * catches,
      '--click': click,
      '--angle': (still ? 0 : angle + (90 - angle) * align) + 'deg',
      '--reticle': still ? 1 : (.62 + .38 * smooth(calibration)) * (1 - smooth(reveal / .68)),
      '--field': still ? 0 : 1 - smooth((time - loading + .12) / .23),
      '--field-wave': .35 + 1.12 * calibration,
      '--field-turn': (-125 + 250 * calibration) + 'deg',
      '--field-focus': 1.65 - .65 * smooth(calibration),
      '--scan': 112 * scan + '%',
      '--scan-opacity': still ? 0 : smooth(scan / .1) * (1 - smooth((scan - .84) / .16))
    };
    for (const [name, value] of Object.entries(values)) screen.style.setProperty(name, value);
    if (chapter !== activeCue) {
      activeCue = chapter;
      markers.forEach((marker, i) => marker.classList.toggle('active', i <= chapter));
    }
    const title = confirmed ? '解锁确认' : cues[chapter][1];
    if (cue.textContent !== title) cue.textContent = title;
    const caption = confirmed ? 'ACCESS GRANTED' : cues[chapter][2];
    const typed = still || confirmed ? caption : caption.slice(0, Math.max(0, Math.floor((time - cues[chapter][0]) * 32)));
    if (readout.textContent !== typed) readout.textContent = typed;
    seek.value = time.toFixed(2);
    skip.hidden = !host && time >= duration;
  }

  function stop() {
    cancelAnimationFrame(frame);
    playing = false;
    pause.textContent = '继续';
  }

  function tick(now) {
    const first = host && lastFrame === null;
    const waitMs = first ? Math.max(0, now - origin) : 0;
    if (first) origin = now;
    render((now - origin) / 1000);
    if (host) {
      if (first) send('first-frame', {waitMs});
      else intervals.push(now - lastFrame);
      lastFrame = now;
      if (time >= duration - .3 && !window.CODEX_OPENING_HOLD_REVEAL) {
        send('reveal', {amount: limit((time - duration + .3) / .3)});
      }
    }
    if (time < duration) frame = requestAnimationFrame(tick);
    else { stop(); reportComplete(false); }
  }

  function reportComplete(skipped) {
    if (!host) return;
    const sorted = [...intervals].sort((a, b) => a - b);
    const quantile = p => sorted[Math.ceil(sorted.length * p) - 1] ?? 0;
    send('complete', {skipped, metrics: {frames: intervals.length, medianFrameMs: quantile(.5), p95FrameMs: quantile(.95), slowFrames: intervals.filter(ms => ms > 33.4).length}});
  }

  function play() {
    stop();
    if (time >= duration) render(0);
    origin = performance.now() - time * 1000;
    playing = true;
    pause.textContent = '暂停';
    frame = requestAnimationFrame(tick);
  }

  function finish() {
    stop();
    if (!host && document.activeElement === skip) replay.focus({preventScroll: true});
    render(duration);
    reportComplete(true);
  }

  replay.addEventListener('click', () => { render(0); play(); });
  pause.addEventListener('click', () => playing ? stop() : play());
  skip.addEventListener('click', finish);
  seek.addEventListener('input', () => { stop(); render(Number(seek.value)); });
  document.addEventListener('keydown', event => {
    if (event.key === 'Escape') { event.preventDefault(); finish(); }
    if (!host && event.code === 'Space' && !event.repeat && !event.target.closest?.('button, input')) {
      event.preventDefault();
      if (playing) stop(); else play();
    }
  });
  document.addEventListener('visibilitychange', () => {
    if (document.hidden) { resumeOnReturn = !host && playing; stop(); }
    else if (resumeOnReturn) { resumeOnReturn = false; play(); }
  });
  reduced.addEventListener('change', () => render(time));
  if (host) {
    window.launcherUI = {
      beginLaunch() {
        if (!prepared) return false;
        status.hidden = true;
        intervals = []; lastFrame = null;
        render(0); play();
        return true;
      },
      stop,
      skip: finish,
      allowReveal: () => { window.CODEX_OPENING_HOLD_REVEAL = false; },
      waiting: () => { status.hidden = false; }
    };
    window.addEventListener('pagehide', stop);
    preparePortrait().then(() => {
      render(0); prepared = true;
      send('ready', {durationMs: duration * 1000, mode: 'dossier'});
    }).catch(() => send('assetError', {reason: 'portrait-unavailable'}));
  } else if (reduced.matches) finish();
  else if (document.hidden) { render(0); resumeOnReturn = true; }
  else { render(0); play(); }
})();
