// A [JsonSerializable] context: the SDK's generator writes its code in zero
// mode and on ZeroTarget=dotnet with lib/'s types, .NET's own generator with
// ZeroDotnetTypes=Net. All three must print the same (sdk/test/run.sh,
// json_context).
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

public record Point(int X, int Y);

public class Drawing
{
    public string Name { get; set; }
    public List<Point> Points { get; set; } = new List<Point>();
    public Dictionary<string, int> Tags { get; set; }
    public int? Layer { get; set; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(Drawing))]
internal partial class DrawingJson : JsonSerializerContext
{
}

static class Program
{
    static void Main()
    {
        var drawing = new Drawing { Name = "line", Tags = new Dictionary<string, int> { ["width"] = 2 } };
        drawing.Points.Add(new Point(0, 0));
        drawing.Points.Add(new Point(3, 4));
        string json = JsonSerializer.Serialize(drawing, DrawingJson.Default.Drawing);
        Console.WriteLine(json);
        Drawing back = JsonSerializer.Deserialize(json, DrawingJson.Default.Drawing);
        Console.WriteLine($"{back.Name}: {back.Points.Count} points, last ({back.Points[1].X}, {back.Points[1].Y}), layer {back.Layer?.ToString() ?? "none"}");
    }
}
