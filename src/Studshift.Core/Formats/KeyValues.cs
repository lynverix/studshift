using System.Text;

namespace Studshift.Core.Formats;

/// <summary>Valve KeyValues tree. Duplicate keys are preserved in order.</summary>
public sealed class KvNode(string name, string? value = null)
{
    public string Name { get; } = name;
    public string? Value { get; } = value;
    public List<KvNode> Children { get; } = [];

    public KvNode? Child(string key) => Children.FirstOrDefault(c => c.Is(key));
    public IEnumerable<KvNode> All(string key) => Children.Where(c => c.Is(key));
    public string? Get(string key) => Children.FirstOrDefault(c => c.Is(key) && c.Value != null)?.Value;
    public bool Is(string key) => Name.Equals(key, StringComparison.OrdinalIgnoreCase);
}

public static class KeyValues
{
    private const int MaxDepth = 128;

    public static KvNode Parse(string text)
    {
        var root = new KvNode("");
        var reader = new Tokenizer(text);
        ParseBlock(reader, root, 0);
        return root;
    }

    private static void ParseBlock(Tokenizer reader, KvNode parent, int depth)
    {
        if (depth > MaxDepth) throw new InvalidDataException("KeyValues nesting is too deep.");
        while (reader.Next() is { } key)
        {
            if (key is { Text: "}", Quoted: false })
            {
                if (depth == 0) throw new InvalidDataException($"Unexpected '}}' on line {reader.Line}.");
                return;
            }
            var next = reader.Next() ?? throw new InvalidDataException($"Missing value for '{key.Text}'.");
            var condition = true;
            if (IsCondition(next))
            {
                condition = Evaluate(next.Text);
                next = reader.Next() ?? throw new InvalidDataException($"Missing value for '{key.Text}'.");
            }

            KvNode node;
            if (next is { Text: "{", Quoted: false })
            {
                node = new KvNode(key.Text);
                ParseBlock(reader, node, depth + 1);
            }
            else
            {
                node = new KvNode(key.Text, next.Text);
                if (reader.Peek() is { } after && IsCondition(after)) condition = Evaluate(reader.Next()!.Value.Text);
            }
            if (condition) parent.Children.Add(node);
        }
        if (depth != 0) throw new InvalidDataException("Unterminated KeyValues block.");
    }

    private static bool IsCondition(Token t) => !t.Quoted && t.Text.StartsWith("[") && t.Text.EndsWith("]");

    // PC platform: only $WIN32 / $WINDOWS are defined.
    private static bool Evaluate(string condition) => condition[1..^1].Split("||").Any(any =>
        any.Split("&&").All(term =>
        {
            var t = term.Trim();
            var negate = t.StartsWith('!');
            t = t.TrimStart('!');
            return (t.Equals("$WIN32", StringComparison.OrdinalIgnoreCase) || t.Equals("$WINDOWS", StringComparison.OrdinalIgnoreCase)) != negate;
        }));

    private readonly record struct Token(string Text, bool Quoted);

    private sealed class Tokenizer(string text)
    {
        private int _pos;
        private Token? _peeked;
        public int Line { get; private set; } = 1;

        public Token? Peek() => _peeked ??= Read();

        public Token? Next()
        {
            var t = Peek();
            _peeked = null;
            return t;
        }

        private Token? Read()
        {
            while (_pos < text.Length)
            {
                var c = text[_pos];
                if (c == '\n') Line++;
                if (char.IsWhiteSpace(c) || c == '\uFEFF' || c == '\0') { _pos++; continue; }
                if (c == '/' && _pos + 1 < text.Length && text[_pos + 1] == '/')
                {
                    while (_pos < text.Length && text[_pos] != '\n') _pos++;
                    continue;
                }
                break;
            }
            if (_pos >= text.Length) return null;

            if (text[_pos] is '{' or '}') return new Token(text[_pos++].ToString(), false);

            if (text[_pos] == '"')
            {
                // Source does not process escapes in these files.
                var end = text.IndexOf('"', _pos + 1);
                if (end < 0) throw new InvalidDataException($"Unterminated string on line {Line}.");
                var s = text[(_pos + 1)..end];
                Line += s.Count(ch => ch == '\n');
                _pos = end + 1;
                return new Token(s, true);
            }

            var sb = new StringBuilder();
            while (_pos < text.Length && !char.IsWhiteSpace(text[_pos]) && text[_pos] is not ('{' or '}' or '"'))
                sb.Append(text[_pos++]);
            return new Token(sb.ToString(), false);
        }
    }
}
