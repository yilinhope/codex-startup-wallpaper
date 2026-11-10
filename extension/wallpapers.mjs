/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
import {lstat,readFile,realpath} from 'node:fs/promises';
import {createReadStream} from 'node:fs';
import {isAbsolute,join,relative} from 'node:path';
import {createHash} from 'node:crypto';

const videoName=value=>typeof value==='string'&&/^[a-f0-9]{64}\.(mp4|webm)(?![\s\S])/u.test(value);
export const builtInWallpaper='codex-dragon-dossier-silver.png';
export async function builtInAssetsDirectory(root){
  const marker=join(root,'built-in-assets.txt');
  try{
    const info=await lstat(marker);
    if(info.isFile()&&info.size<=4096){
      const path=(await readFile(marker,'utf8')).trim();
      if(isAbsolute(path))return path;
    }
  }catch{}
  return join(root,'assets');
}
export function mediaRoots(state,settings){
  const valid=value=>typeof value==='string'&&isAbsolute(value);
  const selected=valid(settings.MediaDirectory)?settings.MediaDirectory:state;
  return [...new Set([selected,...(Array.isArray(settings.PreviousMediaDirectories)?settings.PreviousMediaDirectories.filter(valid):[])])];
}
async function managedFile(roots,folder,name){
  for(const root of Array.isArray(roots)?roots:[roots]){
    try{
      const path=join(await realpath(root),folder,name),info=await lstat(path);
      if(!info.isFile()||relative(path,await realpath(path)))continue;
      return {path,info};
    }catch(error){if(!['ENOENT','ENOTDIR','EACCES','EPERM'].includes(error.code))throw error;}
  }
  throw Object.assign(Error('Managed media not found'),{code:'ENOENT'});
}
// Custom media must be identified by a managed name, never a path.
export function wallpaperId(value,custom,video){
  if(value==='video')return videoName(video)?'video:'+video:'video:invalid';
  return value==='custom'&&typeof custom==='string'&&custom.length===68&&/^[a-f0-9]{64}\.png$/.test(custom)?'custom:'+custom.slice(0,-4):'classic';
}
export async function wallpaperVideoPath(stateRoot,id){
  if(typeof id!=='string'||!id.startsWith('video:')||!videoName(id.slice(6)))throw Error('Invalid video choice');
  const {path,info}=await managedFile(stateRoot,'opening-videos',id.slice(6));
  if(info.size<32)throw Error('Invalid video file');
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
      const path=custom?(await managedFile(stateRoot,'wallpapers',id.slice(7)+'.png')).path:join(await builtInAssetsDirectory(root),builtInWallpaper);
      const bytes=await readFile(path).catch(error=>{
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
