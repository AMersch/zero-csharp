// JsonMarshal: the JSON text under a parsed value, as .NET has it.
using System;
namespace System.Runtime.InteropServices
{
    /// <summary>The JSON text under parsed values, without copying it.</summary>
    public static class JsonMarshal
    {
        /// <summary>The element's JSON text as UTF-8, as <c>GetRawText</c> gives it, but without a copy; valid while its document is.</summary>
        public static ReadOnlySpan<byte> GetRawUtf8Value(System.Text.Json.JsonElement element) => element.RawUtf8();
    }
}
