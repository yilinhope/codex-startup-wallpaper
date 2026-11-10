/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
(() => {
  'use strict';
  const screen = document.querySelector('.screen');
  const map = document.querySelector('#wave-map');
  if (!screen || !map || !CSS.supports('backdrop-filter', 'url(#glass-bend)')) return;
  const reduced = matchMedia('(prefers-reduced-motion: reduce)');
  const compact = matchMedia('(max-width: 660px)');
  const planes = [...screen.querySelectorAll('.water-plane')];
  const lights = planes.map(plane => plane.getContext('2d'));
  const field = document.createElement('canvas');
  const vectors = field.getContext('2d');
  if (!vectors || lights.some(light => !light)) return;

  const life = 1.45;
  const waves = [];
  let width, height, sx, sy, cols, rows, gx, gy, displacement, shine;
  let raf = 0, lastPaint = -Infinity, intro = -1, trail;

  function hide() {
    for (const plane of planes) plane.hidden = true;
  }

  function resize() {
    width = screen.clientWidth; height = screen.clientHeight;
    if (!width || !height) return false;
    cols = Math.min(224, Math.ceil(width / 4.5)); rows = Math.min(224, Math.ceil(height / 4.5));
    sx = width / cols; sy = height / rows;
    field.width = cols; field.height = rows;
    for (const plane of planes) { plane.width = cols; plane.height = rows; }
    map.setAttribute('width', width); map.setAttribute('height', height);
    gx = new Float32Array(cols * rows); gy = new Float32Array(cols * rows);
    displacement = vectors.createImageData(cols, rows);
    shine = vectors.createImageData(cols, rows);
    return true;
  }

  function addSlope(x, y, age, strength) {
    const amplitude = strength * Math.min(age / .045, 1) * Math.exp(-1.7 * age) * Math.min((life - age) / .35, 1);
    if (amplitude <= 0) return;
    const front = age * 224, span = 38 + 13 * age;
    const extent = front + span;
    const left = Math.max(0, Math.floor((x - extent) / sx)), right = Math.min(cols, Math.ceil((x + extent) / sx));
    const top = Math.max(0, Math.floor((y - extent) / sy)), bottom = Math.min(rows, Math.ceil((y + extent) / sy));
    for (let row = top; row < bottom; row++) {
      const dy = (row + .5) * sy - y;
      for (let col = left; col < right; col++) {
        const dx = (col + .5) * sx - x;
        const distance = Math.sqrt(dx * dx + dy * dy), position = distance - front;
        const q = (position + 8) / span;
        if (Math.abs(q) >= 1) continue;
        const window = 1 - q * q, phase = position * .155;
        // Match the small sample: differentiate the same traveling wave for both optics and light.
        const tilt = window * (window * Math.cos(phase) - 4 * q * Math.sin(phase) / (span * .155));
        const force = tilt * amplitude / Math.max(distance, 7), i = row * cols + col;
        gx[i] += dx * force; gy[i] += dy * force;
      }
    }
  }

  function paint(now) {
    raf = 0;
    if (document.hidden || reduced.matches) return hide();
    while (waves.length && now - waves[0].start >= life * 1000) waves.shift();
    if (intro < 0 && !waves.length) return hide();
    if (now - lastPaint < 30) { queue(); return; }
    if ((!gx || width !== screen.clientWidth || height !== screen.clientHeight) && !resize()) return;
    lastPaint = now;
    gx.fill(0); gy.fill(0);
    if (intro > 0) addSlope(width * (compact.matches ? .505 : .71), height * (compact.matches ? .53 : .49), intro, .79);
    for (const wave of waves) addSlope(wave.x, wave.y, Math.max(0, (now - wave.start) / 1000), wave.strength);
    const mapPixels = displacement.data, lightPixels = shine.data;
    for (let i = 0, j = 0; i < gx.length; i++, j += 4) {
      const damp = 1 + .48 * Math.sqrt(gx[i] * gx[i] + gy[i] * gy[i]);
      const x = gx[i] / damp, y = gy[i] / damp;
      // A scale of 16 with this encoding moves the scene about 6.4px per unit of slope.
      mapPixels[j] = 128 - x * 102; mapPixels[j + 1] = 128 - y * 102; mapPixels[j + 3] = 255;
      const facing = -.48 * x - .88 * y, lit = facing >= 0;
      lightPixels[j] = lit ? 255 : 68; lightPixels[j + 1] = lit ? 250 : 55; lightPixels[j + 2] = lit ? 245 : 73;
      lightPixels[j + 3] = Math.min(lit ? 28 : 11, Math.abs(facing) * (lit ? 49 : 12));
    }
    vectors.putImageData(displacement, 0, 0);
    map.setAttribute('href', field.toDataURL());
    planes.forEach((plane, i) => { lights[i].putImageData(shine, 0, 0); plane.hidden = false; });
    if (waves.length) queue();
  }

  function queue() {
    if (!raf) raf = requestAnimationFrame(paint);
  }

  window.renderDossierWater = time => {
    const age = !reduced.matches && time > .04 && time < life ? Math.floor(time * 30) / 30 : -1;
    if (age === intro) return;
    intro = age;
    queue();
  };

  function drop(x, y, strength) {
    waves.push({x, y, strength, start: performance.now()});
    if (waves.length > 14) waves.shift();
    queue();
  }
  function point(event) {
    const box = screen.getBoundingClientRect();
    return [event.clientX - box.left - screen.clientLeft, event.clientY - box.top - screen.clientTop];
  }
  screen.addEventListener('pointermove', event => {
    if (reduced.matches || event.pointerType === 'touch' || event.target.closest('button')) return;
    const [x, y] = point(event);
    if (!trail) { trail = [x, y]; drop(x, y, .51); return; }
    const count = Math.min(5, Math.floor(Math.hypot(x - trail[0], y - trail[1]) / 25));
    if (!count) return;
    for (let i = 1; i <= count; i++) {
      drop(trail[0] + (x - trail[0]) * i / count, trail[1] + (y - trail[1]) * i / count, .48);
    }
    trail = [x, y];
  });
  screen.addEventListener('pointerleave', () => { trail = null; });
  screen.addEventListener('pointerdown', event => {
    if (!reduced.matches && event.isPrimary && event.button === 0 && !event.target.closest('button')) drop(...point(event), 1.4);
  });
  function clearPointer() {
    waves.length = 0; trail = null;
    cancelAnimationFrame(raf); raf = 0;
    hide();
  }
  reduced.addEventListener('change', clearPointer);
  document.addEventListener('visibilitychange', () => { if (document.hidden) clearPointer(); else if (intro >= 0) queue(); });
  new ResizeObserver(() => {
    gx = null; clearPointer();
    if (intro >= 0) queue();
  }).observe(screen);
})();
