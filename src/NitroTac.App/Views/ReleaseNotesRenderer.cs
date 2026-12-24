using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace NitroTac.App.Views;

public static class ReleaseNotesRenderer
{
    private static readonly Regex InlinePattern = new(@"(\*\*[^*]+\*\*|`[^`]+`|\[[^\]]+\]\([^)]+\))", RegexOptions.Compiled);

    public static void Render(StackPanel host, string? markdown)
    {
        host.Children.Clear();
        var textBrush = Res(host, "TextBrush", Brushes.White);
        var mutedBrush = Res(host, "TextMutedBrush", Brushes.LightGray);
        var accentBright = Res(host, "AccentBrightBrush", Brushes.LimeGreen);
        var accent = Res(host, "AccentBrush", Brushes.LimeGreen);
        var teal = Res(host, "TealBrush", Brushes.Turquoise);
        var borderBrush = Res(host, "BorderBrush", Brushes.DarkGreen);

        if (string.IsNullOrWhiteSpace(markdown))
        {
            host.Children.Add(new TextBlock
            {
                Text = "No release notes were published with this update.",
                FontSize = 12.5,
                Foreground = mutedBrush,
                TextWrapping = TextWrapping.Wrap
            });
            return;
        }

        var lines = markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var paragraph = new StringBuilder();
        var code = new StringBuilder();
        var inCode = false;
        var firstBlock = true;

        void FlushParagraph()
        {
            if (paragraph.Length == 0) return;
            var rtl = IsRtl(paragraph.ToString());
            var tb = CreateBlockText(paragraph.ToString(), rtl, 12.4, textBrush, 19.5, FontWeights.Normal);
            tb.Margin = new Thickness(0, 0, 0, 8);
            AddInlines(tb, paragraph.ToString(), textBrush, accent, teal);
            host.Children.Add(tb);
            paragraph.Clear();
            firstBlock = false;
        }

        void FlushCode()
        {
            if (code.Length == 0) return;
            var block = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0xFF, 0x04, 0x0A, 0x0A)),
                BorderBrush = borderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 8),
                Child = new TextBlock
                {
                    Text = code.ToString().TrimEnd(),
                    FontFamily = (FontFamily?)host.TryFindResource("MonoFont") ?? new FontFamily("Consolas"),
                    FontSize = 11.5,
                    Foreground = accentBright,
                    TextWrapping = TextWrapping.Wrap,
                    FlowDirection = FlowDirection.LeftToRight,
                    TextAlignment = TextAlignment.Left
                }
            };
            host.Children.Add(block);
            code.Clear();
            firstBlock = false;
        }

        foreach (var rawLine in lines)
        {
            var trimmed = rawLine.Trim();
            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                FlushParagraph();
                if (inCode) FlushCode();
                inCode = !inCode;
                continue;
            }
            if (inCode)
            {
                code.AppendLine(rawLine);
                continue;
            }
            if (trimmed.Length == 0)
            {
                FlushParagraph();
                continue;
            }
            if (trimmed is "---" or "***" or "___")
            {
                FlushParagraph();
                host.Children.Add(new Border
                {
                    Height = 1,
                    Background = borderBrush,
                    Margin = new Thickness(0, firstBlock ? 2 : 8, 0, 10)
                });
                firstBlock = false;
                continue;
            }

            var hashes = 0;
            while (hashes < trimmed.Length && trimmed[hashes] == '#') hashes++;
            if (hashes is >= 1 and <= 4 && hashes < trimmed.Length && trimmed[hashes] == ' ')
            {
                FlushParagraph();
                var heading = trimmed[(hashes + 1)..].Trim();
                var rtl = IsRtl(heading);
                var size = hashes == 1 ? 19.5 : hashes == 2 ? 16 : hashes == 3 ? 13.6 : 12.8;
                var brush = hashes <= 2 ? accentBright : hashes == 3 ? teal : textBrush;
                var tb = CreateBlockText(heading, rtl, size, brush, size + 5, FontWeights.Bold);
                tb.Margin = new Thickness(0, firstBlock ? 0 : 8, 0, 6);
                AddInlines(tb, heading, brush, accent, teal);
                host.Children.Add(tb);
                firstBlock = false;
                continue;
            }

            if (trimmed.StartsWith("> ", StringComparison.Ordinal))
            {
                FlushParagraph();
                var quote = trimmed[2..].Trim();
                var rtl = IsRtl(quote);
                var tb = CreateBlockText(quote, rtl, 12.2, mutedBrush, 19, FontWeights.Normal);
                tb.FontStyle = FontStyles.Italic;
                tb.Margin = new Thickness(rtl ? 0 : 10, 0, rtl ? 10 : 0, 8);
                AddInlines(tb, quote, mutedBrush, accent, teal);
                host.Children.Add(tb);
                firstBlock = false;
                continue;
            }

            var bulletText = trimmed.StartsWith("- ", StringComparison.Ordinal) || trimmed.StartsWith("* ", StringComparison.Ordinal)
                ? trimmed[2..].Trim()
                : null;
            if (bulletText == null)
            {
                var numbered = Regex.Match(trimmed, @"^(\d+\.)\s+(.*)$");
                if (numbered.Success)
                    bulletText = numbered.Groups[1].Value + "  " + numbered.Groups[2].Value.Trim();
            }
            if (bulletText != null)
            {
                FlushParagraph();
                var isBullet = !char.IsDigit(bulletText[0]);
                var fullText = isBullet ? "•  " + bulletText : bulletText;
                var rtl = IsRtl(bulletText);
                var tb = CreateBlockText(fullText, rtl, 12.3, textBrush, 19, FontWeights.Normal);
                tb.Margin = new Thickness(rtl ? 0 : 10, 0, rtl ? 10 : 0, 6);
                AddInlines(tb, fullText, textBrush, accent, teal);
                host.Children.Add(tb);
                firstBlock = false;
                continue;
            }

            if (paragraph.Length > 0) paragraph.Append(' ');
            paragraph.Append(trimmed);
        }

        FlushParagraph();
        if (inCode) FlushCode();
    }

    private static TextBlock CreateBlockText(string text, bool rtl, double size, Brush brush, double lineHeight, FontWeight weight) =>
        new()
        {
            FontSize = size,
            Foreground = brush,
            FontWeight = weight,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = lineHeight,
            FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            TextAlignment = rtl ? TextAlignment.Right : TextAlignment.Left
        };

    private static void AddInlines(TextBlock tb, string text, Brush textBrush, Brush accentBrush, Brush codeBrush)
    {
        var pos = 0;
        foreach (Match match in InlinePattern.Matches(text))
        {
            if (match.Index > pos)
                tb.Inlines.Add(new Run(text[pos..match.Index]) { Foreground = textBrush });
            var token = match.Value;
            if (token.StartsWith("**", StringComparison.Ordinal) && token.EndsWith("**", StringComparison.Ordinal) && token.Length > 4)
            {
                tb.Inlines.Add(new Run(token[2..^2]) { FontWeight = FontWeights.Bold, Foreground = textBrush });
            }
            else if (token.StartsWith('`') && token.EndsWith('`') && token.Length > 2)
            {
                tb.Inlines.Add(new Run(token[1..^1])
                {
                    FontFamily = (FontFamily?)tb.TryFindResource("MonoFont") ?? new FontFamily("Consolas"),
                    Foreground = codeBrush
                });
            }
            else if (token.StartsWith('['))
            {
                var end = token.IndexOf(']');
                var label = end > 1 ? token[1..end] : token;
                tb.Inlines.Add(new Run(label) { Foreground = accentBrush });
            }
            pos = match.Index + match.Length;
        }
        if (pos < text.Length)
            tb.Inlines.Add(new Run(text[pos..]) { Foreground = textBrush });
    }

    private static bool IsRtl(string text)
    {
        int arabic = 0, latin = 0;
        foreach (var ch in text)
        {
            if (ch is >= '\u0600' and <= '\u06FF') arabic++;
            else if ((ch is >= 'A' and <= 'Z') || (ch is >= 'a' and <= 'z')) latin++;
        }
        return arabic > latin;
    }

    private static Brush Res(FrameworkElement element, string key, Brush fallback) =>
        element.TryFindResource(key) as Brush ?? fallback;
}
