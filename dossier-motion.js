/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
(() => {
  'use strict';
  if (window.CODEX_OPENING_NO_PORTRAIT) return;
  const images = [...document.querySelectorAll('img.portrait')];
  const frames = images.map(img => {
    const canvas = document.createElement('canvas');
    canvas.className = 'portrait motion-frame';
    canvas.setAttribute('aria-hidden', 'true');
    canvas.hidden = true;
    canvas.width = 720; canvas.height = 900;
    img.after(canvas);
    return canvas;
  });
  const [welcome, archive] = frames.map(frame => frame.getContext('2d'));
  const source = images[1];
  if (!source || !archive || !welcome) return;
  const w = 720, h = 900, columns = 14, rows = 18;
  const dx = w / columns, dy = h / rows;
  const ease = x => { const t = Math.max(0, Math.min(1, x)); return t * t * (3 - 2 * t); };
  const grid = Array.from({length: (columns + 1) * (rows + 1)}, (_, i) => {
    const u = i % (columns + 1) / columns, v = Math.floor(i / (columns + 1)) / rows;
    const edge = ease(u / .045) * ease((1 - u) / .045) * ease((1 - v) / .06);
    const side = u - .51;
    return {
      u, v, x: u * w, y: v * h,
      head: (1 - ease((.28 - u) / .11)) * (1 - ease((u - .72) / .11)) * (1 - ease((v - .335) / .15)),
      chest: edge * ease((v - .35) / .15) * (1 - ease((v - .66) / .23)) * (1 - ease((Math.abs(u - .55) - .095) / .18)),
      hair: edge * ease((v - .39) / .3) * (1 - ease((Math.abs(side) - .27) / .20)) * ease((Math.abs(side) - .10) / .18),
      wing: edge * ease((v - .265) / .17) * ease((Math.abs(side) - .205) / .22)
    };
  });
  const vertices = grid.map(() => [0, 0]);
  const blinkCanvas = document.createElement('canvas');
  const lids = blinkCanvas.getContext('2d');
  // Eye corners and lid curvature in the approved portrait's pixel coordinates.
  const eyes = [
    {left: 416, right: 493, start: 370, end: 370, upper: 21, lower: 14},
    {left: 532, right: 623, start: 339, end: 312, upper: 17, lower: 23}
  ];
  let lastFrame = -1, welcomeFrame = -1, visible = false;

  function visibility(show) {
    if (visible === show) return;
    visible = show;
    images.forEach((img, i) => {
      img.hidden = show;
      frames[i].hidden = !show;
    });
  }

  function blinkTexture(blink) {
    if (!blink || !lids) return source;
    if (blinkCanvas.width !== source.naturalWidth || blinkCanvas.height !== source.naturalHeight) {
      blinkCanvas.width = source.naturalWidth;
      blinkCanvas.height = source.naturalHeight;
    }
    lids.globalCompositeOperation = 'copy';
    lids.drawImage(source, 0, 0);
    lids.globalCompositeOperation = 'source-over';
    for (const eye of eyes) {
      for (let x = eye.left; x < eye.right; x++) {
        const u = (x + .5 - eye.left) / (eye.right - eye.left);
        const curve = Math.sin(Math.PI * u);
        const corner = eye.start + (eye.end - eye.start) * u;
        const top = corner - eye.upper * curve;
        const bottom = corner + eye.lower * curve;
        const amount = blink * ease(u / .15) * ease((1 - u) / .15);
        // Stretch nearby eyelid skin over the iris, letting the upper lid do most of the travel.
        const height = bottom - top;
        const lash = Math.min(10, height * .36);
        const shutBottom = bottom - height * .07 * amount;
        const shutLash = shutBottom - (height - lash) * (1 - .98 * amount);
        const shutTop = shutLash - lash * (1 - .27 * amount);
        const from = [top - 12, top, top + lash, bottom, bottom + 10];
        const to = [from[0], shutTop, shutLash, shutBottom, from[4]];
        for (let band = 0; band < 4; band++) {
          lids.drawImage(source, x, from[band], 1, from[band + 1] - from[band],
            x, to[band], 1, to[band + 1] - to[band]);
        }
      }
    }
    return blinkCanvas;
  }

  function triangle(texture, x, y, a, b, c, flipped) {
    const margin = 2;
    const sx = source.naturalWidth / w, sy = source.naturalHeight / h;
    const l = Math.max(0, x - margin), t = Math.max(0, y - margin);
    const r = Math.min(w, x + dx + margin), bottom = Math.min(h, y + dy + margin);
    archive.save();
    archive.setTransform((b[0] - a[0]) / dx, (b[1] - a[1]) / dx,
      (c[0] - a[0]) / dy, (c[1] - a[1]) / dy, a[0], a[1]);
    // Slightly overlap adjacent triangles so antialiasing doesn't leave a grid.
    const m = .7;
    archive.beginPath();
    if (flipped) {
      archive.moveTo(dx + m, dy + m);
      archive.lineTo(-2 * m, dy + m);
      archive.lineTo(dx + m, -2 * m);
    } else {
      archive.moveTo(-m, -m);
      archive.lineTo(dx + 2 * m, -m);
      archive.lineTo(-m, dy + 2 * m);
    }
    archive.closePath();
    archive.clip();
    archive.drawImage(texture, l * sx, t * sy, (r - l) * sx, (bottom - t) * sy, l - x, t - y, r - l, bottom - t);
    archive.restore();
  }

  window.renderDossierMotion = (time, still, {loaded, ready, welcome: reveal, duration}) => {
    const frame = Math.floor(time * 30), t = frame / 30;
    const envelope = ease((t - loaded) / .55) * (1 - ease((t - duration + .95) / .95));
    if (still || !envelope || !source.complete || !source.naturalWidth) {
      visibility(false);
      return;
    }
    if (frame !== lastFrame) {
      const breath = Math.sin((t - loaded) * 1.74);
      const greeting = t - ready;
      const nod = ease(greeting / .42) * (1 - ease((greeting - .42) / .58));
      const blink = ease((greeting - .25) / .11) * (1 - ease((greeting - .40) / .15));
      const texture = blinkTexture(blink);
      for (const [i, p] of grid.entries()) {
        const sides = Math.sign(p.u - .51);
        const flutter = Math.sin(t * 2.05 - p.v * 2.3 + sides * .55);
        const drift = Math.sin(t * 2.15 - p.v * 5.6);
        // Foreshorten toward the neck to suggest a small forward nod without tipping sideways.
        const headY = p.head * (-1.4 * breath + (3 + Math.max(0, .37 * h - p.y) * .021) * nod);
        const body = 1 - p.head;
        vertices[i][0] = p.x + envelope * body * (13 * p.hair * drift + 16 * sides * p.wing * flutter + 10 * (p.u - .55) * p.chest * breath);
        vertices[i][1] = p.y + envelope * (headY + body * (-8 * p.chest * breath + 12 * p.wing * flutter + 3.5 * p.hair * drift));
      }
      archive.clearRect(0, 0, w, h);
      for (let row = 0; row < rows; row++) {
        for (let col = 0; col < columns; col++) {
          const i = row * (columns + 1) + col;
          const a = vertices[i], b = vertices[i + 1], c = vertices[i + columns + 1], d = vertices[i + columns + 2];
          triangle(texture, col * dx, row * dy, a, b, c, false);
          const corner = [b[0] + c[0] - d[0], b[1] + c[1] - d[1]];
          triangle(texture, col * dx, row * dy, corner, b, c, true);
        }
      }
      lastFrame = frame;
    }
    // Before the reveal the welcome layer is invisible and needs no extra draw.
    if (time >= reveal && welcomeFrame !== frame) {
      welcome.clearRect(0, 0, w, h);
      welcome.drawImage(frames[1], 0, 0);
      welcomeFrame = frame;
    }
    visibility(true);
  };
})();
