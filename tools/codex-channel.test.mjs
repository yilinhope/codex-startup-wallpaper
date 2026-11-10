/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
import assert from 'node:assert/strict';
import test from 'node:test';
import {chatSockets,openChatChannel} from '../extension/codex-channel.mjs';

const port = 19341;
const workspace = {
  type: 'page',
  url: 'app://-/index.html',
  webSocketDebuggerUrl: 'ws://127.0.0.1:19341/devtools/page/WORKSPACE-1'
};

test('discovery accepts only the chat page on the selected local endpoint', () => {
  const unrelated = [
    null, { ...workspace, type: 'worker' },
    ...['https://example.com/index.html','app://-/other.html','app://-/index.html?initialRoute=%2Fquick-chat','app://-/index.html?initialRoute=avatar']
      .map(url => ({ ...workspace, url })),
    ...['ws://example.com:19341/devtools/page/1','ws://127.0.0.1:19342/devtools/page/1','ws://127.0.0.1:19341/devtools/browser/1',
      'ws://user@127.0.0.1:19341/devtools/page/1','ws://127.0.0.1:19341/devtools/page/1/other']
      .map(webSocketDebuggerUrl => ({ ...workspace, webSocketDebuggerUrl }))
  ];
  assert.deepEqual(chatSockets([...unrelated,workspace,workspace],port),[workspace.webSocketDebuggerUrl]);
  assert.throws(() => chatSockets({error:true},port),/页面列表/);
  assert.throws(() => chatSockets([workspace],'19341'),/端口/);
});

test('commands handle out-of-order replies, faults, deadlines and closure', async () => {
  let peer;
  class FixtureSocket extends EventTarget {
    commands = [];
    constructor() {
      super();
      peer = this;
      queueMicrotask(() => this.dispatchEvent(new Event('open')));
    }
    send(value) { this.commands.push(JSON.parse(value)); }
    reply(index, content) {
      const id = this.commands[index].id;
      this.dispatchEvent(new MessageEvent('message',{data:JSON.stringify({id,...content})}));
    }
    close() { this.dispatchEvent(new Event('close')); }
  }
  const channel = await openChatChannel(workspace.webSocketDebuggerUrl,port,{Socket:FixtureSocket});
  const first = channel.call('First',{value:1}), second = channel.call('Second');
  peer.reply(1,{result:{value:2}});
  peer.dispatchEvent(new MessageEvent('message',{data:'null'}));
  peer.reply(0,{result:{value:1}});
  assert.deepEqual(await Promise.all([first,second]),[{value:1},{value:2}]);
  const failed = channel.call('Rejected');
  peer.reply(2,{error:{message:'fixture rejection'}});
  await assert.rejects(failed,/fixture rejection/);
  await assert.rejects(channel.call('NoReply',{},10),/超时/);
  const lost = channel.call('Pending');
  peer.close();
  await assert.rejects(lost,/已关闭/);
  await assert.rejects(channel.call('AfterClose'),/已关闭/);
  await assert.rejects(openChatChannel('ws://example.com:19341/devtools/page/1',port,{Socket:FixtureSocket}),/拒绝/);
});

test('a handshake deadline closes an idle socket', async () => {
  let closed = false;
  class SilentSocket extends EventTarget {
    close() { closed = true; }
  }
  await assert.rejects(openChatChannel(workspace.webSocketDebuggerUrl,port,{Socket:SilentSocket,handshakeTimeout:10}),/握手超时/);
  assert.equal(closed,true);
});
