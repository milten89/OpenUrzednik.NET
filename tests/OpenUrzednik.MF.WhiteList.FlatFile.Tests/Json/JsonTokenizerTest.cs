using System.Globalization;
using System.Text;
using System.Text.Json;

using OpenUrzednik.MF.WhiteList.FlatFile.Json;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Json;

// The tokenizer of the JSON decoder (#483) against Utf8JsonReader, which it replaced: both read the same input in the same passes (each
// adds `chunk` bytes of the input to what the last pass left unread, the last pass adds none and is final, as JsonDayDecoder reads the
// stream), and each writes a trace of what it read: the tokens of each pass, a '|' after each pass and a '!' where it rejects the input.
// Equal traces mean the same tokens, the same raw values and depths, and a failure in the same pass. In arrays the tokenizer's trace
// takes the strings of 128 hex digits through TryReadHash, as the decoder does, and both traces write them as "Hash:<digits>".
public sealed partial class JsonTokenizerTest
{
    // A whole input in one pass, then the final one.
    private const int Whole = int.MaxValue;

    // Every kind of token, value and whitespace in a few hundred bytes: nested containers of both kinds (an array after an object at the
    // same depth), escapes of every kind, numbers of every form, the literals, hashes in arrays at two depths and in an object.
    private static readonly string Sample = "{\"naglowek\":{\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":5000},\r\n"
        + "\t\"a\\u0062\\n\": [ {\"x\":{}}, [1, -0, 0.5, -12.25e+3, 7E-2, 3e4, 10], true, false, null, \"\\\"\\\\\\/\\b\\f\\n\\r\\t\\u00e9\\uD83D\\uDE00\" ],\n"
        + "  \"h\": [\"" + new string('0', 64) + new string('f', 64) + "\", \"" + new string('A', 128) + "\", [\"" + new string('9', 128) + "\"]],\n"
        + "  \"o\": {\"k\": \"" + new string('1', 128) + "\", \"z\\u00ff\": \"tekst zażółć\"}, \"e\": [], \"n\": {} }  \n";

    // The bytes the single-byte changes put at each position: every structural character, the starts of values, the parts of numbers and
    // escapes, whitespace, and bytes no JSON may hold outside a string (a control character, DEL, a byte that isn't UTF-8).
    private static readonly byte[] Replacements = "{}[]\",:\\ \t-0.e+tfnux/"u8.ToArray().Concat(new byte[] { 0x01, 0x0C, 0x7F, 0xFF }).ToArray();

    // The tokenizer's trace.
    private static string Trace(byte[] json, int chunk)
    {
        var tokenizer = new JsonTokenizer();
        var trace = new StringBuilder();
        var arrays = new Stack<bool>();
        var rest = Array.Empty<byte>();
        var offset = 0;
        var final = false;
        while (!final)
        {
            var data = NextPass(json, chunk, rest, ref offset, out final);
            var position = 0;
            if (!TracePass(tokenizer, data, ref position, final, trace, arrays))
                return trace.Append('!').ToString();

            trace.Append('|');
            rest = data.AsSpan(position).ToArray();
        }

        return trace.ToString();
    }

    // One pass of the tokenizer's trace; false where the tokenizer rejects the input.
    private static bool TracePass(JsonTokenizer tokenizer, byte[] data, ref int position, bool final, StringBuilder trace, Stack<bool> arrays)
    {
        var hash = new byte[WhiteListFlatFileHash.Size];
        while (true)
        {
            while (arrays.Count > 0 && arrays.Peek() && TryReadHashOn(tokenizer, data, ref position, hash))
                trace.Append("Hash:").Append(FlatFileSamples.Hex(hash).ToUpperInvariant()).Append(' ');

            var read = ReadOn(tokenizer, data, ref position, final);
            if (read != JsonRead.Token)
                return read == JsonRead.None;

            var type = tokenizer.TokenType;
            var value = type is JsonTokenType.String or JsonTokenType.PropertyName or JsonTokenType.Number
                ? data.AsSpan(tokenizer.ValueStart, tokenizer.ValueLength)
                : default;
            Describe(trace, type, tokenizer.TokenDepth, value, arrays, hashes: false);
        }
    }

    // Read, failing at once on a token that took no byte: a driver would read it again forever, and under Stryker.NET such a mutant
    // would cost the shard its time limit instead of failing (ADR-0028).
    private static JsonRead ReadOn(JsonTokenizer tokenizer, byte[] data, ref int position, bool final)
    {
        var start = position;
        var read = tokenizer.Read(data, ref position, final);
        if (read == JsonRead.Token && position == start)
            Assert.Fail("Read returned a token at " + start + " without moving on.");
        return read;
    }

    // TryReadHash, failing at once on a hash that took no byte, as ReadOn does.
    private static bool TryReadHashOn(JsonTokenizer tokenizer, byte[] data, ref int position, byte[] hash)
    {
        var start = position;
        var read = tokenizer.TryReadHash(data, ref position, hash);
        if (read && position == start)
            Assert.Fail("TryReadHash returned a hash at " + start + " without moving on.");
        return read;
    }

    // Utf8JsonReader's trace, with its defaults, as JsonDayDecoder read the JSON before #483.
    private static string ReferenceTrace(byte[] json, int chunk)
    {
        var trace = new StringBuilder();
        var arrays = new Stack<bool>();
        var state = default(JsonReaderState);
        var rest = Array.Empty<byte>();
        var offset = 0;
        var final = false;
        while (!final)
        {
            var data = NextPass(json, chunk, rest, ref offset, out final);
            var reader = new Utf8JsonReader(data, final, state);
            try
            {
                while (reader.Read())
                {
                    var value = reader.TokenType is JsonTokenType.String or JsonTokenType.PropertyName or JsonTokenType.Number ? reader.ValueSpan : default;
                    Describe(trace, reader.TokenType, reader.CurrentDepth, value, arrays, hashes: true);
                }
            }
            catch (JsonException)
            {
                return trace.Append('!').ToString();
            }

            trace.Append('|');
            state = reader.CurrentState;
            rest = data.AsSpan((int)reader.BytesConsumed).ToArray();
        }

        return trace.ToString();
    }

    // The unread rest of the last pass and the input's next chunk; final once the input has nothing left.
    private static byte[] NextPass(byte[] json, int chunk, byte[] rest, ref int offset, out bool final)
    {
        var take = Math.Min(chunk, json.Length - offset);
        final = take == 0;
        var data = new byte[rest.Length + take];
        rest.CopyTo(data, 0);
        Array.Copy(json, offset, data, rest.Length, take);
        offset += take;
        return data;
    }

    // One token: containers with their depth, values with their raw text and, with `hashes`, a string of 128 hex digits in an array as
    // a hash (the tokenizer's trace takes those only from TryReadHash, so a hash it misses shows as a string).
    private static void Describe(StringBuilder trace, JsonTokenType type, int depth, ReadOnlySpan<byte> value, Stack<bool> arrays, bool hashes)
    {
        switch (type)
        {
            case JsonTokenType.StartObject or JsonTokenType.StartArray:
                arrays.Push(type == JsonTokenType.StartArray);
                trace.Append(type).Append('@').Append(depth.ToString(CultureInfo.InvariantCulture));
                break;
            case JsonTokenType.EndObject or JsonTokenType.EndArray:
                arrays.Pop();
                trace.Append(type).Append('@').Append(depth.ToString(CultureInfo.InvariantCulture));
                break;
            case JsonTokenType.String when hashes && arrays.Count > 0 && arrays.Peek() && IsHash(value):
                trace.Append("Hash:").Append(Encoding.ASCII.GetString(value.ToArray()).ToUpperInvariant());
                break;
            case JsonTokenType.String or JsonTokenType.PropertyName or JsonTokenType.Number:
                trace.Append(type).Append(':').Append(FlatFileSamples.Hex(value.ToArray()));
                break;
            default:
                trace.Append(type);
                break;
        }

        trace.Append(' ');
    }

    private static bool IsHash(ReadOnlySpan<byte> value)
    {
        if (value.Length != WhiteListFlatFileHash.HexLength)
            return false;

        foreach (var c in value)
        {
            if (!Uri.IsHexDigit((char)c))
                return false;
        }

        return true;
    }

    // Both traces of each input, by each chunk size; the inputs whose traces differ, with both traces.
    private static List<string> Differences(IEnumerable<byte[]> inputs, params int[] chunks)
    {
        var differences = new List<string>();
        foreach (var input in inputs)
        {
            foreach (var chunk in chunks)
            {
                var expected = ReferenceTrace(input, chunk);
                var actual = Trace(input, chunk);
                if (actual != expected)
                    differences.Add(Show(input) + " by " + chunk.ToString(CultureInfo.InvariantCulture) + ":\n  reference " + expected + "\n  tokenizer " + actual);
            }
        }

        return differences;
    }

    private static string Show(byte[] input) => Encoding.UTF8.GetString(input).Replace("\n", "\\n", StringComparison.Ordinal).Replace("\r", "\\r", StringComparison.Ordinal);

    // Every prefix of the input, the empty one and the whole input included.
    private static IEnumerable<byte[]> Truncations(byte[] input)
    {
        for (var length = 0; length <= input.Length; length++)
            yield return input.AsSpan(0, length).ToArray();
    }

    // The input with each of its bytes in turn replaced by each of the replacements.
    private static IEnumerable<byte[]> SingleByteChanges(byte[] input)
    {
        for (var position = 0; position < input.Length; position++)
        {
            foreach (var replacement in Replacements)
            {
                if (input[position] == replacement)
                    continue;

                var changed = (byte[])input.Clone();
                changed[position] = replacement;
                yield return changed;
            }
        }
    }

    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);
}
