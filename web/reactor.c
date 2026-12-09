// The entry point of a module that lives in a web page: build.sh links it
// into the samples in WEB_SAMPLES (./build.sh --wasm ZeroCounter).
//
// A WASI command (./build.sh --wasm) runs main and exits: its memory is gone
// when Main returns. A page's module has to stay: Main sets things up, and
// after that the page calls the module's exports (events, custom element
// lifecycle) for as long as it is open. So it is linked as a WASI "reactor":
// _initialize runs the C library's constructors, and zero_start, called once
// by web/zero-dom.js, runs Main through zerocore's usual startup (static
// fields, then Main, then Shutdown, which writes pending output). Nothing
// calls exit.

int __managed__Main(int argc, char **argv);

__attribute__((export_name("zero_start"))) int zero_start(void)
{
    static char name[] = "zero";
    static char *argv[] = { name, 0 };
    return __managed__Main(1, argv);
}
