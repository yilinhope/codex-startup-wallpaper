/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
const loopback = '127.0.0.1';
const auxiliaryRoute = /avatar|quick[^a-z0-9]*chat|detached|mini|popover|notification/i;

function parseURL(value) {
  if (typeof value !== 'string') return null;
  try { return new URL(value); } catch { return null; }
}

function checkedPort(port) {
  if (!Number.isInteger(port) || port < 1 || port > 65535) throw new RangeError('调试端口无效');
  return port;
}

function pageEndpoint(value, port) {
  const url = parseURL(value);
  if (!url || url.protocol !== 'ws:' || url.hostname !== loopback || Number(url.port || 80) !== port ||
      url.username || url.password || url.search || url.hash ||
      !/^\/devtools\/page\/[a-z0-9_-]+$/i.test(url.pathname)) return null;
  return url.href;
}

export function chatSockets(targets, port) {
  checkedPort(port);
  if (!Array.isArray(targets)) throw new TypeError('调试页面列表无效');
  const sockets = new Set();
  for (const item of targets) {
    if (item?.type !== 'page') continue;
    const page = parseURL(item.url);
    if (!page || page.protocol !== 'app:' || page.host !== '-' || page.pathname !== '/index.html' ||
        page.username || page.password || auxiliaryRoute.test(page.searchParams.get('initialRoute') ?? '')) continue;
    const endpoint = pageEndpoint(item.webSocketDebuggerUrl, port);
    if (endpoint) sockets.add(endpoint);
  }
  return [...sockets];
}

export async function findChatSockets(port) {
  const response = await fetch('http://' + loopback + ':' + checkedPort(port) + '/json/list', {
    redirect: 'error',
    signal: AbortSignal.timeout(1500)
  });
  if (!response.ok) throw new Error('读取调试页面失败（' + response.status + '）');
  return chatSockets(await response.json(), port);
}

function waitForHandshake(socket, timeout) {
  return new Promise((resolve, reject) => {
    const listeners = new AbortController();
    const options = { signal: listeners.signal };
    const finish = error => {
      listeners.abort();
      clearTimeout(deadline);
      if (error) {
        socket.close();
        reject(error);
      } else resolve();
    };
    const deadline = setTimeout(() => finish(new Error('调试握手超时')), timeout);
    socket.addEventListener('open', () => finish(), options);
    socket.addEventListener('error', () => finish(new Error('调试握手失败')), options);
    socket.addEventListener('close', () => finish(new Error('调试握手被关闭')), options);
  });
}

class ChatChannel {
  #transport;
  #next = 0;
  #commands = new Map();
  #failure;

  constructor(transport) {
    this.#transport = transport;
    transport.addEventListener('message', event => {
      if (typeof event.data !== 'string') return;
      let reply;
      try { reply = JSON.parse(event.data); } catch { return; }
      if (!Number.isSafeInteger(reply?.id)) return;
      if (reply.error) this.#complete(reply.id, new Error(reply.error.message || '调试命令失败'));
      else this.#complete(reply.id, null, reply.result);
    });
    transport.addEventListener('close', () => this.#retire(new Error('调试通道已关闭')), { once: true });
    transport.addEventListener('error', () => this.#retire(new Error('调试通道中断')), { once: true });
  }

  #complete(id, error, value) {
    const command = this.#commands.get(id);
    if (!command) return;
    this.#commands.delete(id);
    clearTimeout(command.deadline);
    if (error) command.reject(error);
    else command.resolve(value);
  }

  #retire(error) {
    this.#failure ??= error;
    for (const id of this.#commands.keys()) this.#complete(id, this.#failure);
  }

  call(method, params = {}, timeout = 10000) {
    if (this.#failure) return Promise.reject(this.#failure);
    const id = ++this.#next;
    return new Promise((resolve, reject) => {
      const deadline = setTimeout(() => this.#complete(id, new Error(method + ' 超时')), timeout);
      this.#commands.set(id, { resolve, reject, deadline });
      try {
        this.#transport.send(JSON.stringify({ id, method, params }));
      } catch (error) {
        this.#complete(id, error);
      }
    });
  }

  close() {
    this.#retire(new Error('调试通道已关闭'));
    this.#transport.close();
  }
}

export async function openChatChannel(endpoint, port, { Socket = WebSocket, handshakeTimeout = 5000 } = {}) {
  const url = pageEndpoint(endpoint, checkedPort(port));
  if (!url) throw new Error('拒绝非本机聊天页面的调试地址');
  const transport = new Socket(url);
  await waitForHandshake(transport, handshakeTimeout);
  return new ChatChannel(transport);
}
