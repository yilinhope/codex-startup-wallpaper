/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
import {readFile, writeFile} from 'node:fs/promises';
import {chromium} from 'playwright';

// Windows selects the nearest frame for the title bar, taskbar and Explorer.
const source = new URL('../assets/icons/launch.svg', import.meta.url);
const svg = await readFile(source, 'utf8');
const sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];
const directory = Buffer.alloc(6 + 16 * sizes.length);
directory.writeUInt16LE(1, 2);
directory.writeUInt16LE(sizes.length, 4);
const frames = [];
// Classic GDI readers expect small ICO frames as bottom-up DIBs, not PNGs.
function dib(size, rgba) {
  const stride = Math.ceil(size / 32) * 4;
  const mask = 40 + size * size * 4;
  const frame = Buffer.alloc(mask + stride * size);
  frame.writeUInt32LE(40, 0);
  frame.writeInt32LE(size, 4);
  frame.writeInt32LE(size * 2, 8);
  frame.writeUInt16LE(1, 12);
  frame.writeUInt16LE(32, 14);
  for (let y = 0; y < size; y++) {
    const row = size - 1 - y;
    for (let x = 0; x < size; x++) {
      const src = (y * size + x) * 4;
      const dst = 40 + (row * size + x) * 4;
      frame[dst] = rgba[src + 2];
      frame[dst + 1] = rgba[src + 1];
      frame[dst + 2] = rgba[src];
      frame[dst + 3] = rgba[src + 3];
      if (!rgba[src + 3]) frame[mask + row * stride + (x >> 3)] |= 0x80 >> (x & 7);
    }
  }
  return frame;
}
const browser = await chromium.launch({channel: process.env.PLAYWRIGHT_CHANNEL || 'msedge'});
try {
  const page = await browser.newPage({viewport: {width: 320, height: 320}});
  const encoded = await page.evaluate(async ({svg, sizes}) => {
    const mark = new DOMParser().parseFromString(svg, 'image/svg+xml').documentElement;
    mark.setAttribute('width', 256);
    mark.setAttribute('height', 256);
    const image = new Image();
    image.src = 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(new XMLSerializer().serializeToString(mark));
    await image.decode();
    return sizes.map(size => {
      const canvas = document.createElement('canvas');
      canvas.width = canvas.height = size;
      const context = canvas.getContext('2d');
      context.drawImage(image, 0, 0, size, size);
      return size < 128 ? Array.from(context.getImageData(0, 0, size, size).data)
        : canvas.toDataURL('image/png').split(',')[1];
    });
  }, {svg, sizes});
  let offset = directory.length;
  for (const [index, size] of sizes.entries()) {
    const frame = size < 128 ? dib(size, encoded[index]) : Buffer.from(encoded[index], 'base64');
    const entry = 6 + 16 * index;
    directory[entry] = directory[entry + 1] = size % 256;
    directory.writeUInt16LE(1, entry + 4);
    directory.writeUInt16LE(32, entry + 6);
    directory.writeUInt32LE(frame.length, entry + 8);
    directory.writeUInt32LE(offset, entry + 12);
    frames.push(frame);
    offset += frame.length;
  }
  await writeFile(new URL('launch.ico', source), Buffer.concat([directory, ...frames]));
  await writeFile(new URL('launch-mark.png', source), frames[sizes.indexOf(128)]);
} finally {
  await browser.close();
}
