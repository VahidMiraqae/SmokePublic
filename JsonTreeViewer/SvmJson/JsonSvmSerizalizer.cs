using System.Text;

namespace Svm.Common.SvmJson;


public class JsonSvmSerizalizer()
{
    public static void Deserialize(string content, out JsonSection root, out Dictionary<string, JsonSection> flat)
    {
        root = new JsonSection(0) { Type = JsonSectionType.Root, Name = "$", FullName = "$" };
        var currentItem = root;
        flat = new Dictionary<string, JsonSection>();
        for (int i = 0; i < content.Length; i++)
        {
            var currentChar = content[i];

            if (currentItem.Type is JsonSectionType.LineComment)
            {
                if (currentChar == '\r' || currentChar == '\n') // line comment ends
                {
                    currentItem.SetOriginal(content, i);
                    currentItem = currentItem.Parent;
                    i--;
                    continue;
                }
                else
                {
                    continue;
                }
            }
            else if (currentItem.Type is JsonSectionType.BlockComment)
            {
                if (currentChar == '*' && i + 1 < content.Length && content[i + 1] == '/') // block comment ends
                {
                    i++;
                    currentItem.SetOriginal(content, i + 1);
                    currentItem = currentItem.Parent;
                    continue;
                }
                else
                {
                    continue;
                }
            }
            else if (currentItem.Type is JsonSectionType.Whitespace)
            {
                if (!IsWhitespace(currentChar)) // whitespace ends
                {
                    currentItem.SetOriginal(content, i);
                    currentItem = currentItem.Parent;
                    i--;
                    continue;
                }
                else
                {
                    continue;
                }
            }
            else if (currentItem.Type is JsonSectionType.Object)
            {
                if (currentChar == '"')
                {
                    var newItem = new JsonSection(i) { Type = JsonSectionType.Property, Parent = currentItem };

                    // Skip the quoted key (respecting escapes), then find ':'.
                    i++;
                    var escaping = false;
                    while (i < content.Length)
                    {
                        var c = content[i];
                        if (escaping) { escaping = false; }
                        else if (c == '\\') { escaping = true; }
                        else if (c == '"') { break; }
                        i++;
                    }
                    while (i < content.Length - 1 && content[i + 1] != ':')
                    {
                        i++;
                    }
                    i++;
                    if (i >= content.Length || content[i] != ':')
                    {
                        throw new FormatException($"Missing ':' after property key at position {newItem.Start}.");
                    }
                    newItem.SetOriginal(content, i + 1);

                    currentItem.Add(newItem);
                    currentItem = newItem;
                    continue;
                }
                else if (currentChar == ',')
                {
                    var newItem = new JsonSection(i) { Type = JsonSectionType.Comma, Parent = currentItem, End = i + 1, OriginalValue = "," };
                    currentItem.Add(newItem);
                    continue;
                }
                else if (currentChar == '}')
                {
                    currentItem.After = "}";
                    currentItem.End = i + 1;
                    currentItem = currentItem.Parent;
                    if (currentItem.Type is JsonSectionType.Property)
                    {
                        currentItem = currentItem.Parent;
                    }
                    continue;
                }
            }
            else if (currentItem.Type is JsonSectionType.Property)
            {
                if (!char.IsWhiteSpace(currentChar) && currentChar != '[' && currentChar != '{')
                {
                    var newItem = new JsonSection(i) { Type = JsonSectionType.Value, Parent = currentItem };
                    currentItem.Add(newItem);
                    currentItem = newItem;
                    if (currentChar == '"')
                    {
                        var escaping = false;
                        while (i < content.Length - 1)
                        {
                            i++;
                            var c = content[i];
                            if (c == '\\' && !escaping)
                            {
                                escaping = true;
                                continue;
                            }

                            if (c == '"' && !escaping)
                            {
                                break;
                            }
                            if (escaping)
                            {
                                escaping = false;
                            }
                        }
                        currentItem.SetOriginal(content, i + 1);
                        flat[currentItem.FullName] = currentItem;
                        currentItem = currentItem.Parent;
                        if (currentItem.Type is JsonSectionType.Property)
                        {
                            currentItem = currentItem.Parent;
                        }
                        continue;
                    }
                    else
                    {
                        var valueEnd = i;
                        while (valueEnd < content.Length - 1)
                        {
                            var next = content[valueEnd + 1];
                            if (char.IsWhiteSpace(next) || next == '}' || next == ',' || next == ']')
                            {
                                break;
                            }
                            valueEnd++;
                        }
                        var stop = valueEnd + 1;
                        currentItem.SetOriginal(content, stop);
                        i = stop;
                        flat[currentItem.FullName] = currentItem;
                        i--;
                        currentItem = currentItem.Parent;
                        if (currentItem.Type is JsonSectionType.Property)
                        {
                            currentItem = currentItem.Parent;
                        }
                        continue;
                    }
                }
            }
            else if (currentItem.Type is JsonSectionType.Array)
            {
                if (currentChar == ']')
                {
                    currentItem.After = "]";
                    currentItem.End = i + 1;
                    currentItem = currentItem.Parent;
                    if (currentItem.Type is JsonSectionType.Property)
                    {
                        currentItem = currentItem.Parent;
                    }
                }
                else if (currentChar == ',')
                {
                    var newItem = new JsonSection(i) { Type = JsonSectionType.Comma, Parent = currentItem, End = i + 1, OriginalValue = "," };
                    currentItem.Add(newItem);
                    continue;
                }
                else if (!char.IsWhiteSpace(currentChar) && currentChar != '[' && currentChar != '{')
                {
                    var newItem = new JsonSection(i) { Type = JsonSectionType.Value, Parent = currentItem };
                    currentItem.Add(newItem);

                    currentItem = newItem;
                    if (currentChar == '"')
                    {
                        var escaping = false;
                        while (i < content.Length - 1)
                        {
                            i++;
                            var c = content[i];
                            if (c == '\\' && !escaping)
                            {
                                escaping = true;
                                continue;
                            }

                            if (c == '"' && !escaping)
                            {
                                break;
                            }
                            if (escaping)
                            {
                                escaping = false;
                            }
                        }
                        currentItem.SetOriginal(content, i + 1);

                        flat[currentItem.FullName] = currentItem;

                        currentItem = currentItem.Parent;
                        if (currentItem.Type is JsonSectionType.Property)
                        {
                            currentItem = currentItem.Parent;
                        }
                        continue;
                    }
                    else
                    {
                        var valueEnd = i;
                        while (valueEnd < content.Length - 1)
                        {
                            var next = content[valueEnd + 1];
                            if (char.IsWhiteSpace(next) || next == '}' || next == ',' || next == ']')
                            {
                                break;
                            }
                            valueEnd++;
                        }
                        var stop = valueEnd + 1;
                        currentItem.SetOriginal(content, stop);
                        i = stop;
                        i--;
                        currentItem = currentItem.Parent;
                        if (currentItem.Type is JsonSectionType.Property)
                        {
                            currentItem = currentItem.Parent;
                        }
                        continue;
                    }
                }

            }



            if (currentChar == '/' && i + 1 < content.Length && content[i + 1] == '/')
            {
                var newItem = new JsonSection(i) { Type = JsonSectionType.LineComment, Parent = currentItem };
                currentItem.Add(newItem);
                currentItem = newItem;
            }
            else if (currentChar == '/' && i + 1 < content.Length && content[i + 1] == '*')
            {
                var newItem = new JsonSection(i) { Type = JsonSectionType.BlockComment, Parent = currentItem };
                currentItem.Add(newItem);
                currentItem = newItem;
            }
            else if (currentChar == '[')
            {
                var newItem = new JsonSection(i) { Type = JsonSectionType.Array, Parent = currentItem, Before = "[" };
                currentItem.Add(newItem);
                currentItem = newItem;
            }
            else if (currentChar == '{')
            {
                var newItem = new JsonSection(i) { Type = JsonSectionType.Object, Parent = currentItem, Before = "{" };
                currentItem.Add(newItem);
                currentItem = newItem;
            }
            else if (IsWhitespace(currentChar))
            {
                var newItem = new JsonSection(i) { Type = JsonSectionType.Whitespace, Parent = currentItem };
                currentItem.Add(newItem);
                currentItem = newItem;
            }
        }

        // Flush any section still open at EOF (e.g. a trailing comment or
        // whitespace with no terminating character) so nothing is dropped.
        while (currentItem is not null && currentItem != root)
        {
            if (!currentItem.HasOriginal &&
                currentItem.Type is JsonSectionType.LineComment or JsonSectionType.BlockComment or JsonSectionType.Whitespace)
            {
                currentItem.SetOriginal(content, content.Length);
            }
            currentItem = currentItem.Parent;
        }
    }

    /// <summary>Leading BOM is treated like whitespace so it round-trips.</summary>
    private static bool IsWhitespace(char c) => char.IsWhiteSpace(c) || c == '\uFEFF';

    /// <summary>Rebuilds the document from the section tree (iterative; no deep recursion).</summary>
    public static string Serialize(JsonSection root)
    {
        var sb = new StringBuilder();
        var stack = new Stack<(JsonSection Node, int ChildIndex)>();
        stack.Push((root, 0));
        while (stack.Count > 0)
        {
            var (node, index) = stack.Pop();
            if (index == 0)
            {
                sb.Append(node.Before);
                sb.Append(node.OriginalValue);
            }

            if (index < node.Children.Count)
            {
                stack.Push((node, index + 1));
                stack.Push((node.Children[index], 0));
            }
            else
            {
                sb.Append(node.After);
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// Produces the output by splicing only the edited sections back into the
    /// original source. Everything not edited is copied byte-for-byte, so all
    /// other whitespace, formatting and comments are guaranteed unchanged.
    /// </summary>
    public static string Serialize(JsonSection root, string originalSource)
    {
        var edits = new List<(int Start, int End, string Text)>();
        CollectEdits(root, edits);
        if (edits.Count == 0)
        {
            return originalSource;
        }

        edits.Sort((a, b) => a.Start.CompareTo(b.Start));

        var sb = new StringBuilder(originalSource.Length);
        var pos = 0;
        foreach (var (start, end, text) in edits)
        {
            if (start < pos || end > originalSource.Length)
            {
                continue; // defensive: skip malformed/overlapping ranges
            }

            sb.Append(originalSource, pos, start - pos);
            sb.Append(text);
            pos = end;
        }

        sb.Append(originalSource, pos, originalSource.Length - pos);
        return sb.ToString();
    }

    private static void CollectEdits(JsonSection root, List<(int Start, int End, string Text)> edits)
    {
        var stack = new Stack<JsonSection>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (node.IsEdited)
            {
                edits.Add((node.Start, node.End, node.OriginalValue));
            }

            foreach (var child in node.Children)
            {
                stack.Push(child);
            }
        }
    }
}
