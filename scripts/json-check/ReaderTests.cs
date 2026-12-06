using System;
using System.Text;
using Net = System.Text.Json;
using Zero = ZeroJson;

internal static class ReaderTests
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    public static void Run()
    {
        foreach (int comments in new[] { 0, 1, 2 })
        {
            string item = comments != 0
                ? "{\"a\":[\"\\\\\\\"[{}]\",/* } ] \\\" */0],// [}\n\"b\":1},[0]"
                : "{\"a\":[\"\\\\\\\"[{}]\",0],\"b\":1},[0]";
            string text = new string('[', 65) + "[" + item + "]" + new string(']', 65);
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            var net = new Net.Utf8JsonReader(bytes, new Net.JsonReaderOptions
                { MaxDepth = 200, CommentHandling = (Net.JsonCommentHandling)comments });
            var zero = new Zero.Utf8JsonReader(bytes, new Zero.JsonReaderOptions
                { MaxDepth = 200, CommentHandling = (Zero.JsonCommentHandling)comments });
            while (net.Read())
            {
                Check(zero.Read(), "reader ended early");
                Check((int)net.TokenType == (int)zero.TokenType &&
                    net.CurrentDepth == zero.CurrentDepth && net.BytesConsumed == zero.BytesConsumed,
                    "deep reader token mismatch");
            }
            Check(!zero.Read(), "extra reader token");

            var original = new Zero.Utf8JsonReader(bytes, new Zero.JsonReaderOptions
                { MaxDepth = 200, CommentHandling = (Zero.JsonCommentHandling)comments });
            while (original.Read() && original.TokenType != Zero.JsonTokenType.StartObject) { }
            var copy = original;
            while (copy.Read() && !(copy.TokenType == Zero.JsonTokenType.StartArray && copy.CurrentDepth == 66)) { }
            while (original.Read()) { }
            while (copy.Read()) { }
        }

        var deep = new StringBuilder();
        for (int i = 0; i < 5000; i++) deep.Append("{\"x\":[");
        deep.Append("0");
        for (int i = 0; i < 5000; i++) deep.Append("]}");
        byte[] deeplyNested = Encoding.UTF8.GetBytes(deep.ToString());
        var reader = new Zero.Utf8JsonReader(deeplyNested, new Zero.JsonReaderOptions { MaxDepth = 10000 });
        int tokens = 0;
        while (reader.Read()) tokens++;
        Check(tokens == 25001, "deep mixed containers");
    }
}
