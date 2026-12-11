// Thoth.Json.System.Text.Json for zero mode: runs Thoth.Json.Core's decoders
// on lib/'s JsonDocument and writes its encoders' Json with lib/'s
// Utf8JsonWriter. From Thoth.Json.System.Text.Json 0.5.0's Decode.fs and
// Encode.fs (MIT, fsharp/THIRD-PARTY-NOTICES.txt), with the same names, so a program written
// against the package builds here unchanged. What differs:
// - Encoders build Thoth's Json union (Types.fs), not a JsonNode, which lib/
//   doesn't have; the text written is the same.
// - fromString recovers from text that isn't JSON with lib/'s Catch.Run:
//   F#'s try ... with doesn't catch in zero mode.
namespace Thoth.Json.System.Text.Json

open System
open System.IO
open System.Text
open System.Text.Json
open System.Runtime.InteropServices
open Thoth.Json.Core

[<RequireQualifiedAccess>]
module Decode =

    /// <summary>Reads a <c>JsonElement</c>, so a decoder written against Thoth.Json.Core runs on lib/'s JsonDocument.</summary>
    let helpers =
        { new IDecoderHelpers<JsonElement> with
            member _.isString jsonValue = jsonValue.ValueKind = JsonValueKind.String
            member _.isNumber jsonValue = jsonValue.ValueKind = JsonValueKind.Number

            member _.isBoolean jsonValue =
                jsonValue.ValueKind = JsonValueKind.True || jsonValue.ValueKind = JsonValueKind.False

            member _.isNullValue jsonValue = jsonValue.ValueKind = JsonValueKind.Null
            member _.isArray jsonValue = jsonValue.ValueKind = JsonValueKind.Array
            member _.isObject jsonValue = jsonValue.ValueKind = JsonValueKind.Object

            member _.hasProperty fieldName jsonValue =
                match jsonValue.ValueKind with
                | JsonValueKind.Object -> jsonValue.TryGetProperty fieldName |> fst
                | _ -> false

            member _.isIntegralValue jsonValue =
                jsonValue.ValueKind = JsonValueKind.Number
                && JsonMarshal.GetRawUtf8Value(jsonValue).IndexOf(byte '.') = -1

            member _.asString jsonValue = jsonValue.GetString()
            member _.asBoolean jsonValue = jsonValue.GetBoolean()
            member _.asArray jsonValue =
                let items = Array.zeroCreate (jsonValue.GetArrayLength())
                let mutable i = 0
                for item in jsonValue.EnumerateArray() do
                    items.[i] <- item
                    i <- i + 1
                items
            member _.asFloat jsonValue = jsonValue.GetDouble()
            member _.asFloat32 jsonValue = jsonValue.GetSingle()
            member _.asInt jsonValue = jsonValue.GetInt32()

            member _.getProperties jsonValue =
                jsonValue.EnumerateObject() |> Seq.map (fun prop -> prop.Name)

            member _.getProperty(fieldName: string, jsonValue: JsonElement) = jsonValue.GetProperty(fieldName)

            member _.anyToString jsonValue =
                use stream = new MemoryStream()
                use writer = new Utf8JsonWriter(stream, JsonWriterOptions(Indented = true, NewLine = "\n", IndentSize = 4))
                jsonValue.WriteTo(writer)
                writer.Flush()
                Encoding.UTF8.GetString(stream.ToArray())

            member _.numberToString jsonValue =
                let mutable int64Value = 0L
                if jsonValue.TryGetInt64(&int64Value) then
                    string int64Value
                else
                    let d = jsonValue.GetDouble()
                    if Math.Floor(d) = d then
                        string (int64 d)
                    else
                        d.ToString("R", Globalization.CultureInfo.InvariantCulture)
        }

/// <summary>Runs a decoder against lib/'s JsonDocument.</summary>
type Decode =

    /// <summary>Run a decoder against a <c>JsonElement</c> which is already parsed.</summary>
    static member fromValue(decoder: Decoder<'T>) = Decode.Advanced.fromValue Decode.helpers decoder

    /// <summary>Run the decoder half of a codec against a <c>JsonElement</c> which is already parsed.</summary>
    static member fromValue(codec: Codec<'T>) = codec |> Decode.codec |> Decode.fromValue

    /// <summary>Parse a JSON string with the given options and run the decoder against it.</summary>
    static member fromStringWithOptions(options: JsonDocumentOptions, decoder: Decoder<'T>) =
        fun (value: string) ->
            let mutable document = Unchecked.defaultof<JsonDocument>
            match Catch.Run(Func<JsonDocument>(fun () -> JsonDocument.Parse(value, options)), &document) with
            | :? JsonException as ex -> Error("Given an invalid JSON: " + ex.Message)
            | null ->
                use jsonDocument = document
                match decoder.Decode(Decode.helpers, jsonDocument.RootElement) with
                | Ok success -> Ok success
                | Error error ->
                    let finalError = error |> Decode.Helpers.prependPath "$"
                    Error(Decode.errorToString Decode.helpers finalError)
            | other -> raise other

    /// <summary>Parse a JSON string with the given options and run the decoder half of a codec against it.</summary>
    static member fromStringWithOptions(options: JsonDocumentOptions, codec: Codec<'T>) =
        Decode.fromStringWithOptions (options, Decode.codec codec)

    /// <summary>Parse a JSON string and run the decoder against it.</summary>
    static member fromString(decoder: Decoder<'T>) =
        Decode.fromStringWithOptions (JsonDocumentOptions(), decoder)

    /// <summary>Parse a JSON string and run the decoder half of a codec against it.</summary>
    static member fromString(codec: Codec<'T>) = codec |> Decode.codec |> Decode.fromString

    /// <summary>Parse a JSON string and run the decoder, raising an exception carrying the message on failure.</summary>
    static member unsafeFromString(decoder: Decoder<'T>) =
        fun value ->
            match Decode.fromString decoder value with
            | Ok x -> x
            | Error e -> failwith e

    /// <summary>Parse a JSON string and run the decoder half of a codec, raising on failure.</summary>
    static member unsafeFromString(codec: Codec<'T>) = codec |> Decode.codec |> Decode.unsafeFromString

[<RequireQualifiedAccess>]
module Encode =

    /// <summary>Builds Thoth's Json values, which <c>toString</c> writes.</summary>
    let helpers =
        { new IEncoderHelpers<Json> with
            member _.encodeString value = if isNull value then Json.Null else Json.String value
            member _.encodeChar value = Json.String(string value)
            member _.encodeDecimalNumber value = Json.Number value
            member _.encodeBool value = Json.Boolean value
            member _.encodeNull() = Json.Null
            member _.encodeObject(values) = Json.Object(List.ofSeq values)
            member _.encodeArray values = Json.Array(List.ofArray values)
            member _.encodeList values = Json.Array values
            member _.encodeSeq values = Json.Array(List.ofSeq values)
            member _.encodeResizeArray values = Json.Array(List.ofSeq values)
            member _.encodeSignedIntegralNumber(value: int32) = Json.Number(float value)
            member _.encodeUnsignedIntegralNumber(value: uint32) = Json.Number(float value)
        }

    let rec private write (writer: Utf8JsonWriter) (json: Json) =
        match json with
        | Json.Null -> writer.WriteNullValue()
        | Json.String s -> writer.WriteStringValue(s)
        | Json.Number n -> writer.WriteNumberValue(n)
        | Json.Boolean b -> writer.WriteBooleanValue(b)
        | Json.Array items ->
            writer.WriteStartArray()
            for item in items do
                write writer item
            writer.WriteEndArray()
        | Json.Object properties ->
            writer.WriteStartObject()
            for name, value in properties do
                writer.WritePropertyName(name)
                write writer value
            writer.WriteEndObject()

    /// <summary>Write an encodable as a JSON string with the given options: indentation, escaping and depth.</summary>
    let toStringWithOptions (options: JsonSerializerOptions) (value: IEncodable) : string =
        let json = Encode.toJsonValue helpers value
        use stream = new MemoryStream()
        use writer =
            new Utf8JsonWriter(
                stream,
                JsonWriterOptions(
                    Indented = options.WriteIndented,
                    IndentCharacter = options.IndentCharacter,
                    IndentSize = options.IndentSize,
                    NewLine = options.NewLine,
                    Encoder = options.Encoder,
                    MaxDepth = options.MaxDepth
                )
            )
        write writer json
        writer.Flush()
        Encoding.UTF8.GetString(stream.ToArray())

    /// <summary>Write an encodable as a JSON string, indented by the given number of spaces; <c>0</c> for one line.</summary>
    let toString (space: int) (value: IEncodable) : string =
        let options =
            JsonSerializerOptions(
                WriteIndented = (space > 0),
                NewLine = "\n",
                IndentSize = space,
                Encoder = Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            )
        toStringWithOptions options value
