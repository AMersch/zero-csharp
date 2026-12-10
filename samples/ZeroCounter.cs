// Spike: a real web component, <zero-counter>, whose state and logic are C#
// compiled to WebAssembly. web/zero-dom.js defines the custom element and
// hands its lifecycle and events to the module; the module changes the DOM
// through a handful of imports. No framework, no .NET runtime in the page.
// Build: ./build.sh --wasm ZeroCounter, then cp bin/wasm/ZeroCounter.wasm web/
// and serve web/ (python3 -m http.server -d web), opening counter.html.

using System;
using System.Runtime.InteropServices;

namespace ZeroCounterSample;

// The DOM as the page's JavaScript offers it (web/zero-dom.js). Nodes are
// handles, small integers into a table there; strings go as UTF-16 straight
// out of this module's memory, no copying into JSON.
static class Dom
{
    [DllImport("zero-dom", EntryPoint = "define"), WasmImportLinkage]
    static unsafe extern void DefineImport(char* tag, int tagLength, int kind);

    // docs:import
    // A function of the page's JavaScript: WasmImportLinkage makes it an
    // import of the module ("zero-dom" "create") instead of a C function.
    [DllImport("zero-dom", EntryPoint = "create"), WasmImportLinkage]
    static unsafe extern int CreateImport(int parent, char* tag, int length);
    // docs:end

    [DllImport("zero-dom", EntryPoint = "setText"), WasmImportLinkage]
    static unsafe extern void SetTextImport(int node, char* text, int length);

    [DllImport("zero-dom", EntryPoint = "setAttribute"), WasmImportLinkage]
    static unsafe extern void SetAttributeImport(int node, char* name, int nameLength, char* value, int valueLength);

    [DllImport("zero-dom", EntryPoint = "getAttribute"), WasmImportLinkage]
    static unsafe extern int GetAttributeImport(int node, char* name, int nameLength, char* buffer, int bufferLength);

    [DllImport("zero-dom", EntryPoint = "listen"), WasmImportLinkage]
    static unsafe extern void ListenImport(int node, char* type, int typeLength, int callback);

    [DllImport("zero-dom", EntryPoint = "dispatch"), WasmImportLinkage]
    static unsafe extern void DispatchImport(int node, char* type, int typeLength, int detail);

    public static void Define(string tag, int kind)
    {
        unsafe
        {
            // SAFETY: the pointers are pinned strings and spans, read during the call.
            fixed (char* t = tag)
                DefineImport(t, tag.Length, kind);
        }
    }

    // docs:import-wrapper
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
    // docs:end

    public static void SetText(int node, ReadOnlySpan<char> text)
    {
        unsafe
        {
            // SAFETY: the pointers are pinned strings and spans, read during the call.
            fixed (char* t = text)
                SetTextImport(node, t, text.Length);
        }
    }

    public static void SetAttribute(int node, string name, string value)
    {
        unsafe
        {
            // SAFETY: the pointers are pinned strings and spans, read during the call.
            fixed (char* n = name)
            fixed (char* v = value)
                SetAttributeImport(node, n, name.Length, v, value.Length);
        }
    }

    // The attribute's value into buffer; -1 when the element has none.
    public static int GetAttribute(int node, string name, Span<char> buffer)
    {
        unsafe
        {
            // SAFETY: the pointers are pinned strings and spans, read during the call.
            fixed (char* n = name)
            fixed (char* b = buffer)
                return GetAttributeImport(node, n, name.Length, b, buffer.Length);
        }
    }

    public static void Listen(int node, string type, int callback)
    {
        unsafe
        {
            // SAFETY: the pointers are pinned strings and spans, read during the call.
            fixed (char* t = type)
                ListenImport(node, t, type.Length, callback);
        }
    }

    public static void Dispatch(int node, string type, int detail)
    {
        unsafe
        {
            // SAFETY: the pointers are pinned strings and spans, read during the call.
            fixed (char* t = type)
                DispatchImport(node, t, type.Length, detail);
        }
    }
}

// One counter element. Plain struct in a table made once: a click allocates
// nothing, so no arena grows however long the page stays open.
struct Counter
{
    public int Host, Value, Label, Minus, Plus;
    public bool Live;
}

public static class Program
{
    const int KindCounter = 1;
    const int MaxCounters = 64;

    static readonly Counter[] s_counters = new Counter[MaxCounters];

    const string Style =
        ":host{display:inline-flex;gap:.5em;align-items:center;font:16px system-ui}" +
        "button{width:2em;height:2em;font-size:1em;cursor:pointer}" +
        "span{min-width:3ch;text-align:center;font-variant-numeric:tabular-nums}";

    // Runs once, from zero_start: tells the page which elements this module
    // implements. Main returning doesn't end the module; it stays loaded and
    // answers the page's calls.
    // docs:main
    public static void Main()
    {
        Dom.Define("zero-counter", KindCounter);
        Console.WriteLine("zero-counter defined");
    }
    // docs:end

    // docs:connected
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
    // docs:end

    [UnmanagedCallersOnly(EntryPoint = "zero_disconnected")]
    static void Disconnected(int slot)
    {
        if ((uint)slot < MaxCounters)
            s_counters[slot].Live = false;
    }

    // docs:event
    [UnmanagedCallersOnly(EntryPoint = "zero_event")]
    static void Event(int callback)
    {
        ref Counter c = ref s_counters[callback >> 1];
        c.Value += (callback & 1) != 0 ? 1 : -1;
        Show(ref c);
        // A real DOM event the page can listen to, like any element's.
        Dom.Dispatch(c.Host, "change", c.Value);
    }
    // docs:end

    static void Show(ref Counter c)
    {
        Span<char> text = stackalloc char[12];
        c.Value.TryFormat(text, out int length);
        Dom.SetText(c.Label, text[..length]);
    }

    // The start="…" attribute, as in <zero-counter start="5">. One longer
    // than any int is not a number (only its start would fit the buffer),
    // so it counts from 0 like any other bad value.
    static int Start(int host)
    {
        Span<char> buffer = stackalloc char[12];
        int length = Dom.GetAttribute(host, "start", buffer);
        return length > 0 && length <= buffer.Length
            && int.TryParse(buffer[..length], out int value) ? value : 0;
    }
}
