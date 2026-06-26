using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace MarsThrusterDemo;

/// <summary>
/// 依存ライブラリ無しの、ごく簡易な C# シンタックスハイライタ。
/// コードを行ごとに走査し、コメント/文字列/キーワード/型/数値に色を付ける。
/// </summary>
public static class CodeHighlighter
{
    static readonly Brush CommentBrush = New("#6A9955");
    static readonly Brush StringBrush  = New("#CE9178");
    static readonly Brush KeywordBrush = New("#569CD6");
    static readonly Brush TypeBrush    = New("#4EC9B0");
    static readonly Brush NumberBrush  = New("#B5CEA8");
    static readonly Brush MethodBrush  = New("#DCDCAA");
    static readonly Brush DefaultBrush = New("#D4D4D4");

    static readonly HashSet<string> Keywords = new()
    {
        "using", "double", "var", "if", "else", "return", "true", "false",
        "new", "public", "static", "class", "void", "const", "namespace",
        "bool", "int", "string", "this", "record", "out", "foreach", "in"
    };

    static readonly HashSet<string> Types = new()
    {
        "Impulse", "Force", "Length", "Mass", "Duration", "Speed",
        "Console", "Simulation", "LengthUnit",
        "Acceleration", "Area", "Volume", "Power", "Energy", "Density", "Pressure",
        "Temperature", "UnitConverter", "Quantity", "CultureInfo",
        "UnitAbbreviationsCache"
    };

    static Brush New(string hex)
    {
        var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        b.Freeze();
        return b;
    }

    /// <summary>コード文字列を色付けして TextBlock の Inlines に流し込む。</summary>
    public static void Render(TextBlock target, string code)
    {
        target.Inlines.Clear();

        foreach (var rawLine in code.Replace("\r\n", "\n").Split('\n'))
        {
            HighlightLine(target, rawLine);
            target.Inlines.Add(new LineBreak());
        }
    }

    static void HighlightLine(TextBlock target, string line)
    {
        // 行コメントは丸ごと緑に
        int comment = FindLineComment(line);
        string codePart = comment >= 0 ? line[..comment] : line;
        string commentPart = comment >= 0 ? line[comment..] : "";

        // トークン分割: 単語 / 文字列 / それ以外の記号や空白
        var tokenRegex = new Regex("(@?\"(?:[^\"]|\"\")*\"|\\$?\"(?:[^\"])*\"|[A-Za-z_][A-Za-z0-9_]*|\\d+\\.?\\d*|\\s+|.)");
        var matches = tokenRegex.Matches(codePart);

        for (int i = 0; i < matches.Count; i++)
        {
            string tok = matches[i].Value;
            Brush brush;

            if (tok.StartsWith('"') || tok.StartsWith("$\"") || tok.StartsWith("@\""))
                brush = StringBrush;
            else if (Keywords.Contains(tok))
                brush = KeywordBrush;
            else if (Types.Contains(tok))
                brush = TypeBrush;
            else if (tok.Length > 0 && (char.IsDigit(tok[0])))
                brush = NumberBrush;
            else if (char.IsLetter(tok.Length > 0 ? tok[0] : ' ') && NextNonSpaceIsParen(matches, i))
                brush = MethodBrush;
            else
                brush = DefaultBrush;

            target.Inlines.Add(new Run(tok) { Foreground = brush });
        }

        if (commentPart.Length > 0)
            target.Inlines.Add(new Run(commentPart) { Foreground = CommentBrush });
    }

    // 文字列リテラルの外にある "//" を探す
    static int FindLineComment(string line)
    {
        bool inString = false;
        char stringChar = '"';
        for (int i = 0; i < line.Length - 1; i++)
        {
            char c = line[i];
            if (inString)
            {
                if (c == stringChar) inString = false;
            }
            else if (c == '"')
            {
                inString = true; stringChar = '"';
            }
            else if (c == '/' && line[i + 1] == '/')
            {
                return i;
            }
        }
        return -1;
    }

    static bool NextNonSpaceIsParen(MatchCollection matches, int i)
    {
        for (int j = i + 1; j < matches.Count; j++)
        {
            string t = matches[j].Value;
            if (string.IsNullOrWhiteSpace(t)) continue;
            return t.StartsWith('(');
        }
        return false;
    }
}
