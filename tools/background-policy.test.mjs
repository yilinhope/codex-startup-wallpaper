/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
import test from 'node:test';
import assert from 'node:assert/strict';
import {trustedInterfaceOwners,connectionPort} from '../extension/background-policy.mjs';
const row={address:'127.0.0.1',path:'C:\\Program Files\\WindowsApps\\OpenAI.Codex_26.1023.6123.0_x64__2p2nqsd0c76g0\\app\\ChatGPT.exe'};
test('background port accepts only the local launcher range',()=>{assert.equal(connectionPort(),19341);assert.equal(connectionPort('19342'),19342);assert.equal(connectionPort(19360),19360);for(const value of [null,0,19340,19361,'19342;exit','19342.5','',NaN])assert.throws(()=>connectionPort(value));});
test('background only trusts official Codex on loopback',()=>{assert.equal(trustedInterfaceOwners([row]),true);assert.equal(trustedInterfaceOwners([]),false);assert.equal(trustedInterfaceOwners([{...row,address:'0.0.0.0'}]),false);assert.equal(trustedInterfaceOwners([{...row,path:'C:\\Temp\\ChatGPT.exe'}]),false);assert.equal(trustedInterfaceOwners([row,{...row,path:null}]),false);});
