---
title: Make web components
index: 5
---

# Make web components

A page that wants C# in the browser usually gets a whole runtime with it: several megabytes to
download and start before anything shows, and a framework between the code and the DOM, so using an
ordinary custom element, an attribute or a DOM event means going through its interop layer.

A zero-mode module is small enough to skip all that. It can implement real
[custom elements](https://developer.mozilla.org/docs/Web/API/Web_components): the page uses them as
it uses any HTML element, and the module changes the DOM through a few imports of its own. The
`<zero-counter>` sample is about 33 KB and starts in a few milliseconds:

```html
<script type="module">
  import { load } from './zero-dom.js';
  await load('ZeroCounter.wasm');
</script>

<zero-counter start="10"></zero-counter>
```

This is an early version: what's here is one sample, `samples/ZeroCounter.cs`, and
`web/zero-dom.js`, the JavaScript half. It builds only in a clone of this repository, with
`./build.sh` and the [WebAssembly toolchain](build-for-webassembly.html); `ZeroCSharp.Sdk` can't
build a page module yet.

## How a page module differs

A [WebAssembly program](build-for-webassembly.html) is a WASI command: it runs `Main` and exits, and
its memory goes with it. A page's module has to stay: `Main` sets things up, and after that the page
calls the module for as long as it's open, when an element is added or removed and when the user
clicks. So `build.sh` builds the samples in its `WEB_SAMPLES` list differently:

```text
WASI command (./build.sh --wasm Hello)   page module (./build.sh --wasm ZeroCounter)

  _start: Main, then exit                  _initialize: the C library
                                           zero_start:  Main, which defines elements
                                           zero_connected, zero_event, ...: the page
                                             calls these, any number of times
```

- **Exports.** Each `[UnmanagedCallersOnly(EntryPoint = "...")]` method is exported under that name.
- **Imports.** `[WasmImportLinkage]` on a `DllImport` makes it an import of the module, with the
  library name as the module and `EntryPoint` as the name, which the page's JavaScript supplies.
  Without it, a `DllImport` is a C function linked in at build time.
- **WASI.** Startup and `Console` still use a little of WASI; `zero-dom.js` supplies that much, and
  `Console.WriteLine` goes to the `log` function `load` is given (the browser console by default).

## The DOM from C#

The DOM is reached through seven imports: define, create, setText, setAttribute, getAttribute,
listen and dispatch. Each takes the strings as UTF-16 straight out of the module's memory, which
`zero-dom.js` reads with one `TextDecoder` call, never JSON. DOM nodes cross as small integers,
handles into a table in `zero-dom.js`:

<!-- sample: samples/ZeroCounter.cs import -->
```csharp
// A function of the page's JavaScript: WasmImportLinkage makes it an
// import of the module ("zero-dom" "create") instead of a C function.
[DllImport("zero-dom", EntryPoint = "create"), WasmImportLinkage]
static unsafe extern int CreateImport(int parent, char* tag, int length);
```

The sample wraps each import in a method that takes a `string`:

<!-- sample: samples/ZeroCounter.cs import-wrapper -->
```csharp
// A new element, child of parent; nodes are handles into a table in
// zero-dom.js. The string goes as UTF-16 out of the module's memory.
public static int Create(int parent, string tag)
{
    unsafe
    {
        // SAFETY: tag is pinned and read only during the call.
        fixed (char* t = tag)
            return CreateImport(parent, t, tag.Length);
    }
}
```

`Main` tells the page which elements the module implements. Defining `zero-counter` makes
`zero-dom.js` register a custom element class for it, whose lifecycle callbacks call the module:

<!-- sample: samples/ZeroCounter.cs main -->
```csharp
public static void Main()
{
    Dom.Define("zero-counter", KindCounter);
    Console.WriteLine("zero-counter defined");
}
```

When an element is put in the page, `zero_connected` gets the element and its shadow root, and builds
the contents. The counters live in a table of structs made once, so a click allocates nothing and no
arena grows however long the page stays open:

<!-- sample: samples/ZeroCounter.cs connected -->
```csharp
// An element of ours was put in the page. root: its shadow root.
[UnmanagedCallersOnly(EntryPoint = "zero_connected")]
static int Connected(int kind, int host, int root)
{
    int slot = 0;
    while (slot < MaxCounters && s_counters[slot].Live)
        slot++;
    if (slot == MaxCounters)
        return -1;

    ref Counter c = ref s_counters[slot];
    c.Live = true;
    c.Host = host;
    c.Value = Start(host);

    Dom.SetText(Dom.Create(root, "style"), Style);
    c.Minus = Dom.Create(root, "button");
    Dom.SetText(c.Minus, "−");
    Dom.SetAttribute(c.Minus, "aria-label", "decrement");
    c.Label = Dom.Create(root, "span");
    c.Plus = Dom.Create(root, "button");
    Dom.SetText(c.Plus, "+");
    Dom.SetAttribute(c.Plus, "aria-label", "increment");

    // Callback ids: the slot, and which button (sign in the low bit).
    Dom.Listen(c.Minus, "click", slot * 2);
    Dom.Listen(c.Plus, "click", slot * 2 + 1);
    Show(ref c);
    return slot;
}
```

A click calls `zero_event` with the number given to `listen`. The handler updates the label and sends
a real DOM event from the element, which the page can listen to as it does for any element:

<!-- sample: samples/ZeroCounter.cs event -->
```csharp
[UnmanagedCallersOnly(EntryPoint = "zero_event")]
static void Event(int callback)
{
    ref Counter c = ref s_counters[callback >> 1];
    c.Value += (callback & 1) != 0 ? 1 : -1;
    Show(ref c);
    // A real DOM event the page can listen to, like any element's.
    Dom.Dispatch(c.Host, "change", c.Value);
}
```

```js
document.addEventListener('change', e => console.log(e.target, e.detail));
```

When the element is removed, `zero_disconnected` frees its slot, and `zero-dom.js` empties its shadow
root and gives its node handles back.

## Build and run

```bash
./build.sh --wasm ZeroCounter        # bin/wasm/ZeroCounter.wasm
cp bin/wasm/ZeroCounter.wasm web/
python3 -m http.server -d web        # open http://localhost:8000/counter.html
```

`web/counter.html` shows three counters, adds and removes them, and prints the last `change` event.
The page must come from a server: browsers don't fetch a module from a `file:` URL.

`./test.sh --wasm` tests the sample under Node, with a small fake DOM (`tests/web-counter.mjs`):
attributes, clicks, events leaving the shadow root, elements removed and added again, and elements
added while the module is busy.

## What to watch out for

- **The module isn't re-entrant.** It has one shadow stack, so it can't be entered again while it's
  running. A DOM call the module makes can run page code synchronously: appending one of its own
  elements calls `connectedCallback`, and `dispatch` runs the page's event listeners. `zero-dom.js`
  queues such calls and runs them when the module returns, so they happen later than they would in
  JavaScript. An element removed before its queued connect runs is never connected.
- **Memory is yours to manage.** There is no collector in the page either. State that lives as long
  as the page belongs in tables made once, as in the sample, or in an arena that is reset. A value
  rebuilt on every change can move between two arenas with
  [`Arena.CopyOut`](../concepts/memory.html#keeping-a-value-while-its-arena-is-emptied).
- **No fibers, timers or tasks.** WebAssembly doesn't run fibers ([what's
  different](build-for-webassembly.html#whats-different)), so a handler runs to the end and returns.
- **F# through a C# file.** The exports and imports are C#. An F# program can keep its logic in F#:
  compile it into `bin/web/<Name>/` (with the FSharp.Core it was built against), and put the C#
  that exports it in `web/<Name>/`. `build.sh` builds such a folder as a page module with
  `--wasm`, and natively too, to test the same code with guard pages first. There's no F# sample
  of this in the repository yet.
