using System.Text;

namespace Svm.Common.SvmJson;


public class JsonSvmSerizalizer()
{
    public static void Deserialize(string content, out JsonSection root, out Dictionary<string, JsonSection> flat)
    {
        root = new JsonSection(0) { Type = JsonSectionType.Root, Name = "$" };
        var currentItem = root;
        flat = new Dictionary<string, JsonSection>();
        for (int i = 0; i < content.Length; i++)
        {
            var currentChar = content[i];

            if (currentItem.Type is JsonSectionType.LineComment)
            {
                if (currentChar == '\r' || currentChar == '\n') // line comment ends
                {
                    currentItem.OriginalValue = content.Substring(currentItem.Start, i - currentItem.Start);
                    currentItem = currentItem.Parent!;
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
                if (currentChar == '*' && content[i + 1] == '/') // block comment ends
                {
                    i++;
                    currentItem.OriginalValue = content.Substring(currentItem.Start, i - currentItem.Start + 1);
                    currentItem = currentItem.Parent!;
                    continue;
                }
                else
                {
                    continue;
                }
            }
            else if (currentItem.Type is JsonSectionType.Whitespace)
            {
                if (!char.IsWhiteSpace(currentChar)) // whitespace ends
                {
                    currentItem.OriginalValue = content.Substring(currentItem.Start, i - currentItem.Start);
                    currentItem = currentItem.Parent!;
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

                    var limit = 100;
                    var counter = 0;
                    char s = currentChar;
                    do
                    {
                        counter++;
                        s = content[++i];
                    } while (s != ':' && counter < limit && i < content.Length - 1);
                    if (counter == limit || i == content.Length - 1)
                    {
                        throw new Exception();
                    }
                    newItem.OriginalValue = content.Substring(newItem.Start, i - newItem.Start + 1);

                    currentItem.Add(newItem);
                    currentItem = newItem;
                    continue;
                }
                else if (currentChar == ',')
                {
                    var newItem = new JsonSection(i) { Type = JsonSectionType.Comma, Parent = currentItem, OriginalValue = "," };
                    currentItem.Add(newItem);
                    continue;
                }
                else if (currentChar == '}')
                {
                    currentItem.After = "}";
                    currentItem = currentItem.Parent!;
                    if (currentItem.Type is JsonSectionType.Property)
                    {
                        currentItem = currentItem.Parent!;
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
                        var limit = 10000;
                        var counter = 0;
                        char s = currentChar;
                        var escaping = false;
                        while (counter < limit && i < content.Length - 1)
                        {
                            i++;
                            if (content[i] == '\\' && !escaping)
                            {
                                escaping = true;
                                continue;
                            }

                            if (content[i] == '"' && !escaping)
                            {
                                break;
                            }
                            if (escaping)
                            {
                                escaping = false;
                            }
                        }
                        if (counter == limit || i == content.Length - 1)
                        {
                            throw new Exception();
                        }
                        currentItem.OriginalValue = content.Substring(currentItem.Start, i - currentItem.Start + 1);
                        flat.Add(currentItem.FullName, currentItem);
                        currentItem = currentItem.Parent!;
                        if (currentItem.Type is JsonSectionType.Property)
                        {
                            currentItem = currentItem.Parent!;
                        }
                        continue;
                    }
                    else
                    {
                        var limit = 10000;
                        var counter = 0;
                        char s = currentChar;
                        while (counter < limit && i < content.Length - 1)
                        {
                            i++;
                            if (char.IsWhiteSpace(content[i]) || content[i] == '}' || content[i] == ',' || content[i] == ']')
                            {
                                break;
                            }
                        }
                        if (counter == limit || i == content.Length - 1)
                        {
                            throw new Exception();
                        }
                        currentItem.OriginalValue = content.Substring(currentItem.Start, i - currentItem.Start);
                        flat.Add(currentItem.FullName, currentItem);
                        i--;
                        currentItem = currentItem.Parent!;
                        if (currentItem.Type is JsonSectionType.Property)
                        {
                            currentItem = currentItem.Parent!;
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
                    currentItem = currentItem.Parent!;
                    if (currentItem.Type is JsonSectionType.Property)
                    {
                        currentItem = currentItem.Parent!;
                    }
                }
                else if (currentChar == ',')
                {
                    var newItem = new JsonSection(i) { Type = JsonSectionType.Comma, Parent = currentItem, OriginalValue = "," };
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
                        var limit = 10000;
                        var counter = 0;
                        char s = currentChar;
                        var escaping = false;
                        while (counter < limit && i < content.Length - 1)
                        {
                            i++;
                            if (content[i] == '\\' && !escaping)
                            {
                                escaping = true;
                                continue;
                            }

                            if (content[i] == '"' && !escaping)
                            {
                                break;
                            }
                            if (escaping)
                            {
                                escaping = false;
                            }
                        }
                        if (counter == limit || i == content.Length - 1)
                        {
                            throw new Exception();
                        }
                        currentItem.OriginalValue = content.Substring(currentItem.Start, i - currentItem.Start + 1);

                        flat.Add(currentItem.FullName, currentItem);

                        currentItem = currentItem.Parent!;
                        if (currentItem.Type is JsonSectionType.Property)
                        {
                            currentItem = currentItem.Parent!;
                        }
                        continue;
                    }
                    else
                    {
                        var limit = 10000;
                        var counter = 0;
                        char s = currentChar;
                        while (counter < limit && i < content.Length - 1)
                        {
                            i++;
                            if (char.IsWhiteSpace(content[i]) || content[i] == '}' || content[i] == ',' || content[i] == ']')
                            {
                                break;
                            }
                        }
                        if (counter == limit || i == content.Length - 1)
                        {
                            throw new Exception();
                        }
                        currentItem.OriginalValue = content.Substring(currentItem.Start, i - currentItem.Start);
                        i--;
                        currentItem = currentItem.Parent!;
                        if (currentItem.Type is JsonSectionType.Property)
                        {
                            currentItem = currentItem.Parent!;
                        }
                        continue;
                    }
                }

            }



            if (currentChar == '/' && content[i + 1] == '/')
            {
                var newItem = new JsonSection(i) { Type = JsonSectionType.LineComment, Parent = currentItem };
                currentItem.Add(newItem);
                currentItem = newItem;
            }
            else if (currentChar == '/' && content[i + 1] == '*')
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
            else if (char.IsWhiteSpace(currentChar))
            {
                var newItem = new JsonSection(i) { Type = JsonSectionType.Whitespace, Parent = currentItem };
                currentItem.Add(newItem);
                currentItem = newItem;
            }
        }
    }

    public static string Serialize(JsonSection root)
    {
        var sb = new StringBuilder();
        Concat(root, sb);
        return sb.ToString();
    }

    static void Concat(JsonSection ji, StringBuilder sb)
    {
        sb.Append(ji.Before);
        sb.Append(ji.OriginalValue);
        foreach (var item in ji.Children)
        {
            Concat(item, sb);
        }
        sb.Append(ji.After);
    }
}
