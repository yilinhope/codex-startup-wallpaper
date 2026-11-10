/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
export function connectionPort(value='19341'){
  if(!/^\d+$/.test(String(value)))throw Error('Invalid loopback port');
  const port=Number(value);if(!Number.isInteger(port)||port<19341||port>19360)throw Error('Invalid loopback port');return port;
}
export function trustedInterfaceOwners(rows){
  return Array.isArray(rows)&&rows.length>0&&rows.every(r=>r.address==='127.0.0.1'&&typeof r.path==='string'&&/^C:\\Program Files\\WindowsApps\\OpenAI\.Codex_[^\\]+__2p2nqsd0c76g0\\app\\ChatGPT\.exe$/i.test(r.path));
}
