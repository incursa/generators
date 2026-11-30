namespace Incursa.Generators.Engine;

using System.Text;
using System.Text.Json;

internal static class JsonSourceMapBuilder
{
    public static SourceMap Build(byte[] utf8, string path)
    {
        var reader = new Utf8JsonReader(utf8, new JsonReaderOptions
        {
            AllowTrailingCommas = false,
            CommentHandling = JsonCommentHandling.Disallow,
            MaxDepth = 128,
        });
        var locations = new List<SourceLocation>();
        var frames = new Stack<Frame>();
        var rootConsumed = false;
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.PropertyName)
            {
                var frame = frames.Peek();
                var pointer = $"{frame.Pointer}/{EscapePointer(reader.GetString()!)}";
                frame.PendingProperty = pointer;
                locations.Add(Location(path, pointer, utf8, reader.TokenStartIndex, PropertyEnd(utf8, reader.BytesConsumed)));
                continue;
            }

            if (reader.TokenType is JsonTokenType.EndArray or JsonTokenType.EndObject)
            {
                frames.Pop();
                continue;
            }

            var valuePointer = GetValuePointer(frames, ref rootConsumed);
            if (!locations.Any(item => string.Equals(item.Pointer, valuePointer, StringComparison.Ordinal)))
            {
                locations.Add(Location(path, valuePointer, utf8, reader.TokenStartIndex, reader.BytesConsumed));
            }

            if (reader.TokenType is JsonTokenType.StartArray or JsonTokenType.StartObject)
            {
                frames.Push(new Frame(valuePointer, reader.TokenType == JsonTokenType.StartArray));
            }
        }

        return SourceMap.Create(locations);
    }

    private static string GetValuePointer(Stack<Frame> frames, ref bool rootConsumed)
    {
        if (!rootConsumed)
        {
            rootConsumed = true;
            return string.Empty;
        }

        var parent = frames.Peek();
        if (parent.IsArray) return $"{parent.Pointer}/{parent.NextIndex++}";
        var pointer = parent.PendingProperty ?? parent.Pointer;
        parent.PendingProperty = null;
        return pointer;
    }

    private static SourceLocation Location(string path, string pointer, byte[] bytes, long tokenStart, long bytesConsumed)
    {
        var offset = checked((int)tokenStart);
        var byteLength = checked((int)(bytesConsumed - tokenStart));
        var line = 1;
        var lineStart = 0;
        for (var index = 0; index < offset; index++)
        {
            if (bytes[index] != (byte)'\n') continue;
            line++;
            lineStart = index + 1;
        }

        return new SourceLocation(
            path,
            pointer,
            line,
            Encoding.UTF8.GetCharCount(bytes, lineStart, offset - lineStart) + 1,
            Encoding.UTF8.GetCharCount(bytes, 0, offset),
            Encoding.UTF8.GetCharCount(bytes, offset, byteLength));
    }

    private static long PropertyEnd(byte[] bytes, long bytesConsumed)
    {
        var end = checked((int)bytesConsumed);
        while (end > 0 && (bytes[end - 1] == (byte)':' || char.IsWhiteSpace((char)bytes[end - 1]))) end--;
        return end;
    }

    private static string EscapePointer(string value) => value.Replace("~", "~0").Replace("/", "~1");

    private sealed class Frame
    {
        public Frame(string pointer, bool isArray)
        {
            Pointer = pointer;
            IsArray = isArray;
        }

        public string Pointer { get; }

        public bool IsArray { get; }

        public int NextIndex { get; set; }

        public string? PendingProperty { get; set; }
    }
}
