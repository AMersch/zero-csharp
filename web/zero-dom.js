// Spike: real web components whose logic is a zero-mode C#/F# module.
//
//   import { load } from './zero-dom.js';
//   await load('ZeroCounter.wasm');   // then <zero-counter> works in the page
//
// The module (./build.sh --wasm ZeroCounter) imports "zero-dom": define,
// create, setText, setAttribute, getAttribute, listen, dispatch. It exports zero_start (Main),
// zero_connected(kind, host, root) -> instance, zero_disconnected(instance)
// and zero_event(callback). DOM nodes cross as handles: indexes into `nodes`.
// Strings cross as (pointer, length) of UTF-16 in the module's memory, read
// with one TextDecoder call, never JSON.
//
// The module has one shadow stack and doesn't support being entered again
// while it's running (wasm/runtime.c). Custom element reactions can run
// synchronously inside a DOM call the module makes (connectedCallback when it
// appends one of its own elements), so calls that arrive while the module is
// busy wait in a queue and run when it returns.

const utf16 = new TextDecoder('utf-16le');

export async function load(url, { log = console.log } = {}) {
  let memory, exports;
  const nodes = [null];      // handle -> node; 0 is "none"
  const handleOf = new Map(); // node -> handle
  const text = (p, n) => utf16.decode(new Uint16Array(memory.buffer, p, n));
  const free = [];            // handles given back, used again first
  const handle = node => {
    let h = handleOf.get(node);
    if (h === undefined) {
      if (free.length) nodes[h = free.pop()] = node;
      else h = nodes.push(node) - 1;
      handleOf.set(node, h);
    }
    return h;
  };
  // An element's nodes leave the table when it is disconnected (the module
  // has dropped its instance by then), so pages that add and remove
  // elements for long don't keep every node they ever had.
  const release = node => {
    const h = handleOf.get(node);
    if (h === undefined) return;
    handleOf.delete(node);
    nodes[h] = null;
    free.push(h);
  };

  let busy = 0;
  const waiting = [];
  function enter(call) {
    if (busy) return void waiting.push(call);
    busy++;
    try { return call(); }
    finally {
      busy--;
      while (!busy && waiting.length) enter(waiting.shift());
    }
  }

  const dom = {
    define(tagP, tagN, kind) {
      const tag = text(tagP, tagN);
      customElements.define(tag, class extends HTMLElement {
        // zeroInstance: undefined when not connected, null while the
        // connect waits in the queue, then the module's instance (< 0: it
        // had no room). A queued connect runs only if the element is still
        // in the page by then; one connect is queued at most.
        connectedCallback() {
          const root = this.shadowRoot ?? this.attachShadow({ mode: 'open' });
          if (this.zeroInstance !== undefined) return;
          this.zeroInstance = null;
          enter(() => {
            if (!this.isConnected) { this.zeroInstance = undefined; return; }
            this.zeroInstance = exports.zero_connected(kind, handle(this), handle(root));
          });
        }
        disconnectedCallback() {
          const instance = this.zeroInstance;
          if (instance === undefined || instance === null) return;
          this.zeroInstance = undefined;
          const root = this.shadowRoot;
          const owned = [this, root, ...root.querySelectorAll('*')];
          root.replaceChildren();
          enter(() => {
            if (instance >= 0) exports.zero_disconnected(instance);
            owned.forEach(release);
          });
        }
      });
    },
    create(parent, tagP, tagN) {
      const node = document.createElement(text(tagP, tagN));
      nodes[parent].append(node);
      return handle(node);
    },
    setText(h, p, n) { nodes[h].textContent = text(p, n); },
    setAttribute(h, np, nn, vp, vn) { nodes[h].setAttribute(text(np, nn), text(vp, vn)); },
    getAttribute(h, np, nn, bufP, bufN) {
      const value = nodes[h].getAttribute(text(np, nn));
      if (value === null) return -1;
      const out = new Uint16Array(memory.buffer, bufP, bufN);
      for (let i = 0; i < Math.min(value.length, bufN); i++) out[i] = value.charCodeAt(i);
      return value.length;
    },
    listen(h, typeP, typeN, callback) {
      nodes[h].addEventListener(text(typeP, typeN), () => enter(() => exports.zero_event(callback)));
    },
    dispatch(h, typeP, typeN, detail) {
      nodes[h].dispatchEvent(new CustomEvent(text(typeP, typeN), { detail, bubbles: true, composed: true }));
    },
  };

  // The little of WASI a console program's startup and Console need. Anything
  // else the module imports answers ENOSYS, so it still loads.
  const ENOSYS = 52, EBADF = 8;
  let pending = '';
  const out = new TextDecoder();
  const u8 = () => new Uint8Array(memory.buffer);
  const dv = () => new DataView(memory.buffer);
  const wasi = {
    args_sizes_get(c, s) { dv().setUint32(c, 0, true); dv().setUint32(s, 0, true); return 0; },
    args_get() { return 0; },
    environ_sizes_get(c, s) { dv().setUint32(c, 0, true); dv().setUint32(s, 0, true); return 0; },
    environ_get() { return 0; },
    clock_time_get(id, _precision, at) {
      const ms = id === 0 ? Date.now() : performance.now();
      dv().setBigUint64(at, BigInt(Math.round(ms * 1e6)), true);
      return 0;
    },
    random_get(p, n) { crypto.getRandomValues(u8().subarray(p, p + n)); return 0; },
    fd_write(fd, iovs, count, written) {
      if (fd !== 1 && fd !== 2) return EBADF;
      let total = 0;
      for (let i = 0; i < count; i++) {
        const p = dv().getUint32(iovs + 8 * i, true), n = dv().getUint32(iovs + 8 * i + 4, true);
        pending += out.decode(u8().subarray(p, p + n), { stream: true });
        total += n;
      }
      let nl;
      while ((nl = pending.indexOf('\n')) >= 0) { log(pending.slice(0, nl)); pending = pending.slice(nl + 1); }
      dv().setUint32(written, total, true);
      return 0;
    },
    fd_fdstat_get(fd, stat) {
      if (fd > 2) return EBADF;
      u8().fill(0, stat, stat + 24);
      dv().setUint8(stat, 2); // character device
      return 0;
    },
    fd_close() { return 0; },
    proc_exit(code) { throw new Error(`zero module exited with ${code}`); },
  };
  const stub = obj => new Proxy(obj, { get: (t, k) => t[k] ?? (() => ENOSYS) });

  const response = fetch(url);
  const { instance } = await WebAssembly.instantiateStreaming(response, {
    wasi_snapshot_preview1: stub(wasi),
    'zero-dom': dom,
  });
  exports = instance.exports;
  memory = exports.memory;
  exports._initialize?.();
  enter(() => exports.zero_start());
  return exports;
}
