/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
import {lstat,readFile,realpath} from 'node:fs/promises';
import {createReadStream} from 'node:fs';
import {join,relative} from 'node:path';
import {createHash} from 'node:crypto';

const videoName=value=>typeof value==='string'&&/^[a-f0-9]{64}\.(mp4|webm)(?![\s\S])/u.test(value);
export const builtInWallpaper='codex-dragon-dossier-silver.png';
// Custom media must be identified by a managed name, never a path.
export function wallpaperId(value,custom,video){
  if(value==='video')return videoName(video)?'video:'+video:'video:invalid';
  return value==='custom'&&typeof custom==='string'&&custom.length===68&&/^[a-f0-9]{64}\.png$/.test(custom)?'custom:'+custom.slice(0,-4):'classic';
}
export async function wallpaperVideoPath(stateRoot,id){
  if(typeof id!=='string'||!id.startsWith('video:')||!videoName(id.slice(6)))throw Error('Invalid video choice');
  const path=join(await realpath(stateRoot),'opening-videos',id.slice(6));
  const info=await lstat(path);
  if(!info.isFile()||info.size<32||relative(path,await realpath(path)))throw Error('Invalid video file');
  const hash=createHash('sha256');
  for await(const chunk of createReadStream(path))hash.update(chunk);
  if(hash.digest('hex')!==id.slice(6,70))throw Error('Video file changed');
  return path;
}
export function wallpaperImages(root,stateRoot){
  const cache=new Map();
  return async value=>{
    const id=typeof value==='string'&&value.length===71&&/^custom:[a-f0-9]{64}$/.test(value)?value:wallpaperId(value);
    if(!cache.has(id)){
      const custom=id.startsWith('custom:');
      const bytes=await readFile(custom?join(stateRoot,'wallpapers',id.slice(7)+'.png'):join(root,'assets',builtInWallpaper)).catch(error=>{
        if(!custom&&error.code==='ENOENT')return null;
        throw error;
      });
      if(bytes&&(bytes.length>16*1024*1024||custom&&createHash('sha256').update(bytes).digest('hex')!==id.slice(7)))throw Object.assign(Error('Wallpaper file invalid'),{code:'WALLPAPER_INVALID'});
      cache.set(id,bytes?'data:image/png;base64,'+bytes.toString('base64'):null);
      if(cache.size>3)cache.delete(cache.keys().next().value);
    }
    return cache.get(id);
  };
}
