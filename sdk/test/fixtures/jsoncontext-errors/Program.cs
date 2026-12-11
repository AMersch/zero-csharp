// Members zero mode's JsonSerializer can't do yet: the generator names each
// (ZERO019) instead of leaving a gap (sdk/test/run.sh, json_context).
using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

public class Event
{
    public DateTime When { get; set; }
    public object Payload { get; set; }
    public IList<int> Counts { get; set; }
    public Dictionary<int, string> ById { get; set; }
    public int[,] Grid { get; set; }
}

[JsonSerializable(typeof(Event))]
internal partial class EventJson : JsonSerializerContext
{
}

static class Program
{
    static void Main() { }
}
