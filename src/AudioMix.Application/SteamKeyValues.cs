using System.Text;

namespace AudioMix.Application;

// Steam stores the library index and app manifests as text KeyValues.
internal static class SteamKeyValues
{
    public static Dictionary<string, object> Read(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        var buffer = new char[4096];
        var text = new StringBuilder();
        int read;
        while ((read = reader.Read(buffer, 0, buffer.Length)) != 0)
        {
            if (text.Length + read > 1024 * 1024)
                throw new FormatException("Steam metadata exceeds the supported size.");
            text.Append(buffer, 0, read);
        }
        return new Parser(text.ToString()).ReadObject(nested: false, depth: 0);
    }

    private sealed class Parser(string text)
    {
        private int index;

        public Dictionary<string, object> ReadObject(bool nested, int depth)
        {
            if (depth > 32)
                throw new FormatException("Steam metadata is nested too deeply.");

            var result = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            while (true)
            {
                SkipWhitespace();
                if (index == text.Length && !nested)
                    return result;
                if (nested && index < text.Length && text[index] == '}')
                {
                    index++;
                    return result;
                }

                var name = ReadText();
                SkipWhitespace();
                if (index < text.Length && text[index] == '{')
                {
                    index++;
                    result[name] = ReadObject(nested: true, depth + 1);
                }
                else
                    result[name] = ReadText();
            }
        }

        private string ReadText()
        {
            if (index == text.Length || text[index] is '{' or '}')
                throw new FormatException("Expected a Steam metadata key or value.");
            if (text[index] != '"')
            {
                var start = index++;
                while (index < text.Length && !char.IsWhiteSpace(text[index]) && text[index] is not ('{' or '}' or '"'))
                    index++;
                return text[start..index];
            }

            index++;
            var value = new StringBuilder();
            while (index < text.Length)
            {
                var character = text[index++];
                if (character == '"')
                    return value.ToString();
                if (character == '\\' && index < text.Length && text[index] is '\\' or '"')
                    character = text[index++];
                value.Append(character);
            }

            throw new FormatException("Unterminated Steam metadata string.");
        }

        private void SkipWhitespace()
        {
            while (index < text.Length)
            {
                if (char.IsWhiteSpace(text[index]))
                    index++;
                else if (text[index] == '/' && index + 1 < text.Length && text[index + 1] == '/')
                {
                    while (index < text.Length && text[index] is not ('\r' or '\n'))
                        index++;
                }
                else
                    return;
            }
        }
    }
}
