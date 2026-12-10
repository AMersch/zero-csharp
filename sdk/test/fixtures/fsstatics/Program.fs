module Program

let mutable top: string[] = null
top <- [| "top" |]
Caches.setNames [| "n" |]
System.Console.WriteLine(Caches.unitOf 1 + " " + Caches.keptOf 0 + " " + Caches.Table.Rows()[0] + " " + top[0])
Caches.addAll [ "a"; "b" ]
Caches.noteAll [ "c" ]
System.Console.WriteLine(Caches.trail + Caches.notes)
Caches.clear ()
