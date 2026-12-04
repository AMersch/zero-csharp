using System;

// docs:use
Console.WriteLine(Day1Input.Sum);
int squares = 0;
foreach (int n in Day1Input.Numbers)
    squares += n * n;
Console.WriteLine(squares);
// docs:end
