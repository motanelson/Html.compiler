
using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Buffers.Binary;

// HTML2BinTree Compiler
// Converts HTML into a Left-Child Right-Sibling binary tree.
// Output format: HTML signature + version + node count + nodes.

class HtmlNode
{
    public string Type = "element";
    public string Tag = "";
    public string Text = "";
    public Dictionary<string, string> Attributes = new();
    public List<HtmlNode> Children = new();
}

class BinaryTreeNode
{
    public uint Id;
    public byte Type;
    public string Tag = "";
    public string Text = "";

    public Dictionary<string, string> Attributes = new();

    public BinaryTreeNode? Left;
    public BinaryTreeNode? Right;
}

class HtmlParser
{
    private static readonly HashSet<string> VoidTags = new(
        new[]
        {
            "area", "base", "br", "col", "embed",
            "hr", "img", "input", "link", "meta",
            "param", "source", "track", "wbr"
        },
        StringComparer.OrdinalIgnoreCase
    );

    private static readonly Regex AttributeRegex = new(
        @"([^\s=/>]+)(?:\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+)))?",
        RegexOptions.Compiled
    );

    private static readonly Regex NameRegex = new(
        @"^[^\s/>]+",
        RegexOptions.Compiled
    );

    public bool IgnoreWhitespace = true;

    public HtmlNode Parse(string html)
    {
        HtmlNode document = new HtmlNode
        {
            Tag = "#document"
        };

        Stack<HtmlNode> stack = new();
        stack.Push(document);

        int position = 0;

        while (position < html.Length)
        {
            // HTML comments
            if (html.AsSpan(position).StartsWith("<!--"))
            {
                int end = html.IndexOf("-->", position + 4,
                    StringComparison.Ordinal);

                position = end < 0 ? html.Length : end + 3;
                continue;
            }

            // Doctype and declarations
            if (html[position] == '<' &&
                position + 1 < html.Length &&
                html[position + 1] == '!')
            {
                int end = FindTagEnd(html, position);

                position = end < 0 ? html.Length : end + 1;
                continue;
            }

            // HTML text
            if (html[position] != '<')
            {
                int end = html.IndexOf('<', position);

                if (end < 0)
                    end = html.Length;

                string value = WebUtility.HtmlDecode(
                    html.Substring(position, end - position)
                );

                AddText(stack.Peek(), value);

                position = end;
                continue;
            }

            // Closing tag
            if (position + 1 < html.Length &&
                html[position + 1] == '/')
            {
                int end = html.IndexOf('>', position + 2);

                if (end < 0)
                    break;

                string name = html.Substring(
                    position + 2,
                    end - position - 2
                ).Trim();

                name = name.Split(
                    new[] { ' ', '\t', '\r', '\n' },
                    StringSplitOptions.RemoveEmptyEntries
                ).FirstOrDefault() ?? "";

                name = name.ToLowerInvariant();

                // Find matching open element
                if (stack.Count > 1)
                {
                    while (stack.Count > 1)
                    {
                        HtmlNode current = stack.Pop();

                        if (current.Tag == name)
                            break;
                    }
                }

                position = end + 1;
                continue;
            }

            // Start tag
            int tagEnd = FindTagEnd(html, position);

            if (tagEnd < 0)
            {
                AddText(stack.Peek(), "<");
                position++;
                continue;
            }

            string token = html.Substring(
                position + 1,
                tagEnd - position - 1
            );

            bool selfClosing = token.TrimEnd().EndsWith("/");

            Match nameMatch = NameRegex.Match(token);

            if (!nameMatch.Success)
            {
                position = tagEnd + 1;
                continue;
            }

            string tag = nameMatch.Value.ToLowerInvariant();

            HtmlNode node = new HtmlNode
            {
                Type = "element",
                Tag = tag
            };

            // Parse attributes
            string attributePart = token.Substring(
                nameMatch.Length
            ).Trim().TrimEnd('/');

            foreach (Match match in AttributeRegex.Matches(attributePart))
            {
                string key = match.Groups[1].Value;

                if (string.IsNullOrEmpty(key))
                    continue;

                string value =
                    match.Groups[2].Success ? match.Groups[2].Value :
                    match.Groups[3].Success ? match.Groups[3].Value :
                    match.Groups[4].Success ? match.Groups[4].Value :
                    "";

                node.Attributes[key.ToLowerInvariant()] =
                    WebUtility.HtmlDecode(value);
            }

            // Add node to current parent
            stack.Peek().Children.Add(node);

            position = tagEnd + 1;

            if (!selfClosing && !VoidTags.Contains(tag))
                stack.Push(node);

            // Script and style content must be treated as raw text
            if ((tag == "script" || tag == "style") &&
                !selfClosing)
            {
                string closing = "</" + tag;

                int rawEnd = html.IndexOf(
                    closing,
                    position,
                    StringComparison.OrdinalIgnoreCase
                );

                if (rawEnd >= 0)
                {
                    string rawText = html.Substring(
                        position,
                        rawEnd - position
                    );

                    AddText(node, rawText);

                    int closeEnd = html.IndexOf('>', rawEnd);

                    position = closeEnd < 0
                        ? html.Length
                        : closeEnd + 1;

                    stack.Pop();
                }
            }
        }

        // Locate the HTML root element
        HtmlNode? htmlRoot = document.Children.FirstOrDefault(
            n => n.Tag == "html"
        );

        if (htmlRoot != null)
            return htmlRoot;

        // Create an HTML root if one was not supplied
        HtmlNode root = new HtmlNode
        {
            Tag = "html"
        };

        root.Children.AddRange(document.Children);

        return root;
    }

    private void AddText(HtmlNode parent, string value)
    {
        string trimmed = value.Trim();

        if (IgnoreWhitespace && trimmed.Length == 0)
            return;

        parent.Children.Add(new HtmlNode
        {
            Type = "text",
            Tag = "#text",
            Text = trimmed
        });
    }

    private static int FindTagEnd(string html, int start)
    {
        char quote = '\0';

        for (int i = start; i < html.Length; i++)
        {
            char c = html[i];

            if (quote != '\0')
            {
                if (c == quote)
                    quote = '\0';

                continue;
            }

            if (c == '"' || c == '\'')
            {
                quote = c;
                continue;
            }

            if (c == '>')
                return i;
        }

        return -1;
    }
}

class Html2BinTreeCompiler
{
    private readonly List<BinaryTreeNode> nodes = new();

    private uint nextId = 0;

    private BinaryTreeNode BuildNode(HtmlNode source)
    {
        BinaryTreeNode node = new BinaryTreeNode
        {
            Id = nextId++,
            Type = source.Type == "element" ? (byte)1 : (byte)3,
            Tag = source.Tag,
            Text = source.Text,
            Attributes = new Dictionary<string, string>(
                source.Attributes
            )
        };

        nodes.Add(node);

        List<HtmlNode> children = source.Children;

        string directText = "";

        // Store a single text child directly in its parent
        if (children.Count == 1 &&
            children[0].Type == "text")
        {
            directText = children[0].Text;
            children = new List<HtmlNode>();
        }

        node.Text = directText;

        // First child = Left
        // Next sibling = Right
        if (children.Count > 0)
        {
            node.Left = BuildNode(children[0]);

            BinaryTreeNode current = node.Left;

            for (int i = 1; i < children.Count; i++)
            {
                current.Right = BuildNode(children[i]);
                current = current.Right;
            }
        }

        return node;
    }

    private static void WriteUInt16(
        BinaryWriter writer, int value)
    {
        if (value > ushort.MaxValue)
            throw new InvalidDataException(
                "String or attribute count exceeds uint16 limit."
            );

        writer.Write((ushort)value);
    }

    private static void WriteString16(
        BinaryWriter writer, string value)
    {
        byte[] data = Encoding.UTF8.GetBytes(value);

        WriteUInt16(writer, data.Length);
        writer.Write(data);
    }

    public void Compile(string input, string output,
        bool ignoreWhitespace = true)
    {
        nodes.Clear();
        nextId = 0;

        string html = File.ReadAllText(
            input,
            Encoding.UTF8
        );

        HtmlParser parser = new HtmlParser
        {
            IgnoreWhitespace = ignoreWhitespace
        };

        HtmlNode root = parser.Parse(html);

        BinaryTreeNode binaryRoot = BuildNode(root);

        using FileStream stream = new FileStream(
            output,
            FileMode.Create,
            FileAccess.Write
        );

        using BinaryWriter writer = new BinaryWriter(stream);

        // 1. HTML signature
        writer.Write(new byte[]
        {
            0x48, 0x54, 0x4D, 0x4C
        });

        // 2. Version = uint32(1), little-endian
        writer.Write((uint)1);

        // 3. Number of nodes
        writer.Write((uint)nodes.Count);

        // 4. Serialize nodes
        foreach (BinaryTreeNode node in nodes)
        {
            // Node ID
            writer.Write(node.Id);

            // Node type: 1 = element, 3 = text
            writer.Write(node.Type);

            // Left pointer
            writer.Write(
                node.Left == null
                    ? -1
                    : checked((int)node.Left.Id)
            );

            // Right pointer
            writer.Write(
                node.Right == null
                    ? -1
                    : checked((int)node.Right.Id)
            );

            // Tag
            WriteString16(writer, node.Tag);

            // Text
            byte[] textBytes = Encoding.UTF8.GetBytes(
                node.Text ?? ""
            );

            writer.Write((uint)textBytes.Length);
            writer.Write(textBytes);

            // Attributes
            WriteUInt16(writer, node.Attributes.Count);

            foreach (var attribute in node.Attributes)
            {
                WriteString16(writer, attribute.Key);
                WriteString16(writer, attribute.Value);
            }
        }

        Console.WriteLine();
        Console.WriteLine("HTML2BinTree Compiler");
        Console.WriteLine("---------------------");
        Console.WriteLine("Input:       " + input);
        Console.WriteLine("Output:      " + output);
        Console.WriteLine("Nodes:       " + nodes.Count);
        Console.WriteLine("Binary size: " + stream.Length + " bytes");
        Console.WriteLine("Version:     1");
        Console.WriteLine("Root:        <" + binaryRoot.Tag + ">");
        Console.WriteLine();
        Console.WriteLine("Compilation successful!");
    }
}

class Program
{
    static int Main(string[] args)
    {
        

        Console.ForegroundColor = ConsoleColor.Black;
        Console.BackgroundColor = ConsoleColor.White;
        Console.Clear();

        if (args.Length != 2)
        {
            Console.WriteLine("HTML2BinTree Compiler");
            Console.WriteLine("---------------------");
            Console.WriteLine();
            Console.WriteLine(
                "Usage: HTML2BinTree.exe input.html output.hbt"
            );
            Console.WriteLine();
            return 1;
        }

        try
        {
            if (!File.Exists(args[0]))
            {
                Console.WriteLine(
                    "Error: Input file not found: " + args[0]
                );

                return 1;
            }

            Html2BinTreeCompiler compiler =
                new Html2BinTreeCompiler();

            compiler.Compile(
                args[0],
                args[1],
                true
            );

            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine();
            Console.WriteLine("Compilation error:");
            Console.WriteLine(ex.Message);

            return 1;
        }
    }
}
