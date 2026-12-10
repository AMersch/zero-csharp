// Shapes (lib/Shapes.cs) in an SDK project: the SDK runs the [Shape]
// generator (sdk/ZeroCSharp.Shapes) for C#.
using System.Collections.Generic;
using TypeShapes;

namespace CsShapes;

public enum Suit { Hearts, Spades }

public record Card(Suit Suit, int Rank);

public class Hand
{
    public string Player { get; set; }
    public float Score { get; set; }
    public List<Card> Cards { get; set; }
}

[Shape(typeof(Hand))]
public static partial class GameShapes;

public static class Program
{
    public static int Main()
    {
        var hand = new Hand { Player = "Ann", Score = 2.5f, Cards = new List<Card> { new(Suit.Hearts, 12), new(Suit.Spades, 1) } };
        Shape.Line(new GameShapes.Hand(hand));
        Edges.Check.Run();
        return 0;
    }
}
