using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

namespace JsonTreeViewer.Models;

/// <summary>
/// Parses JSON text into a <see cref="JsonNode"/> tree and flattens its leaves.
/// </summary>
public static class JsonLoader
{
    public static JsonNode Parse(string json)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
        {
            AllowTrailingCommas = true,
            CommentHandling = JsonCommentHandling.Skip
        });

        return Build("$", "$", doc.RootElement, 0);
    }

    private static JsonNode Build(string name, string path, JsonElement element, int depth)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
            {
                var node = new JsonNode(name, path, "object", depth: depth);
                foreach (var property in element.EnumerateObject())
                {
                    var childPath = $"{path}.{property.Name}";
                    node.Children.Add(Build(property.Name, childPath, property.Value, depth + 1));
                }
                return node;
            }
            case JsonValueKind.Array:
            {
                var node = new JsonNode(name, path, "array", depth: depth);
                var index = 0;
                foreach (var item in element.EnumerateArray())
                {
                    var childPath = $"{path}[{index}]";
                    node.Children.Add(Build($"[{index}]", childPath, item, depth + 1));
                    index++;
                }
                return node;
            }
            default:
                return new JsonNode(name, path, TypeLabel(element), LeafText(element), isLeaf: true, depth: depth);
        }
    }

    private static string TypeLabel(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => "string",
        JsonValueKind.Number => "number",
        JsonValueKind.True or JsonValueKind.False => "boolean",
        JsonValueKind.Null or JsonValueKind.Undefined => "null",
        _ => "value"
    };

    private static string LeafText(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => element.GetString() ?? "",
        JsonValueKind.Number => element.GetRawText(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        _ => "null"
    };

    /// <summary>Depth-first flattening of every leaf, paired with its JSON path and depth.</summary>
    public static List<JsonLeaf> FlattenLeaves(JsonNode root)
    {
        var result = new List<JsonLeaf>();
        Walk(root, result);
        return result;
    }

    private static void Walk(JsonNode node, List<JsonLeaf> sink)
    {
        if (node.IsLeaf)
        {
            sink.Add(new JsonLeaf(node.Path, node.TypeLabel, node.Value ?? "null", node.Depth));
            return;
        }

        foreach (var child in node.Children)
        {
            Walk(child, sink);
        }
    }

    /// <summary>Deepest nesting level present in the tree (root = 0).</summary>
    public static int MaxDepth(JsonNode node)
    {
        var max = node.Depth;
        foreach (var child in node.Children)
        {
            var childMax = MaxDepth(child);
            if (childMax > max)
            {
                max = childMax;
            }
        }

        return max;
    }

}

/// <summary>A flattened leaf entry: JSON path, value type, value and depth.</summary>
public sealed record JsonLeaf(string Path, string TypeLabel, string Value, int Depth);
