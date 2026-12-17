using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Sode.Core;
using Sode.Kit;

namespace Sode;

/// <summary>
/// ランチャーの行の一覧。項目は <see cref="LauncherRow"/>。
/// </summary>
/// <remarks>
/// 行の見た目は、画面に入る行の分だけ作る。履歴は 1000 件まであり、キー入力のたびに並べ直す。
/// </remarks>
internal sealed class LauncherRowList : ListBox
{
    private static readonly Brush QuietText = Freeze(new SolidColorBrush(Color.FromRgb(0x6B, 0x6B, 0x6B)));
    private static readonly Brush BadgeBackground = Freeze(new SolidColorBrush(Color.FromRgb(0xE6, 0xE6, 0xE6)));

    /// <summary>Segoe MDL2 Assets の、電卓の絵。</summary>
    private const string CalculatorGlyph = "\uE8EF";

    private readonly AppIcons _icons;

    public LauncherRowList(AppIcons icons)
    {
        _icons = icons;

        BorderThickness = new Thickness(0);
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        Focusable = false;

        // 横に広がれると、長い行が省略されずに横スクロールになる。
        ScrollViewer.SetHorizontalScrollBarVisibility(this, ScrollBarVisibility.Disabled);
    }

    /// <summary>
    /// 式の結果の行に添える、計算した式。行を入れ替える前に設定する。
    /// </summary>
    public string Expression { get; set; } = "";

    /// <summary>
    /// キーワードで入るモードの、一覧に見せる名前。
    /// </summary>
    public static string TitleOf(LauncherMode mode) => mode switch
    {
        LauncherMode.Root => "",
        LauncherMode.History => "クリップボード履歴",
        LauncherMode.Snippets => "スニペット",
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
    {
        base.PrepareContainerForItemOverride(element, item);

        if (element is ListBoxItem container && item is LauncherRow row)
        {
            container.Content = Present(row);
            container.Padding = new Thickness(12, 6, 12, 6);
            container.Focusable = false;
        }
    }

    private UIElement Present(LauncherRow row) => row switch
    {
        LauncherRow.Keyword keyword => PresentKeyword(keyword.Value),
        LauncherRow.App app => PresentApp(app.Value),
        LauncherRow.HistoryEntry entry => PresentEntry(EntrySummary.Of(entry.Value.Text)),
        LauncherRow.SnippetEntry snippet => PresentSnippet(snippet.Value),
        LauncherRow.OpenSnippetManager => PresentNamed(
            "スニペットはまだありません", Line("スニペットの管理を開いて、追加する")),
        LauncherRow.CalculationResult result => PresentCalculation(ResultText(result.Value)),
        LauncherRow.CalculationFailure failure => PresentCalculation(FailureText(failure.Problem)),
        _ => throw new ArgumentOutOfRangeException(nameof(row)),
    };

    private static UIElement PresentKeyword(LauncherKeyword keyword)
    {
        var badge = new Border
        {
            Background = BadgeBackground,
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 1, 6, 1),
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = keyword.Word, FontFamily = new FontFamily("Consolas") },
        };

        var panel = new DockPanel();
        DockPanel.SetDock(badge, Dock.Left);
        panel.Children.Add(badge);
        panel.Children.Add(Line(TitleOf(keyword.Mode)));

        return panel;
    }

    private UIElement PresentApp(InstalledApp app)
    {
        var icon = new Image
        {
            Width = 24,
            Height = 24,
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
        _icons.Load(app, source => icon.Source = source);

        var panel = new DockPanel();
        DockPanel.SetDock(icon, Dock.Left);
        panel.Children.Add(icon);
        panel.Children.Add(Line(app.Name));

        return panel;
    }

    private static UIElement PresentSnippet(Snippet snippet) =>
        PresentNamed(snippet.Name, PresentEntry(EntrySummary.Of(snippet.Body)));

    private static UIElement PresentNamed(string name, UIElement detail)
    {
        var nameLine = Line(name);
        nameLine.FontWeight = FontWeights.SemiBold;
        nameLine.Margin = new Thickness(0, 0, 12, 0);
        // 長い名前が、本文の先頭を押し出さないようにする。
        nameLine.MaxWidth = 250;

        var panel = new DockPanel();
        DockPanel.SetDock(nameLine, Dock.Left);
        panel.Children.Add(nameLine);
        panel.Children.Add(detail);

        return panel;
    }

    private static UIElement PresentEntry(EntrySummary summary)
    {
        var panel = new DockPanel();

        if (summary.LineCount > 1)
        {
            var lineCount = new TextBlock
            {
                Text = $"{summary.LineCount} 行",
                Foreground = QuietText,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            DockPanel.SetDock(lineCount, Dock.Right);
            panel.Children.Add(lineCount);
        }

        var line = Line(summary.Line.Length > 0 ? summary.Line : "（空白だけ）");
        if (summary.Line.Length == 0)
        {
            line.Foreground = QuietText;
        }
        panel.Children.Add(line);

        return panel;
    }

    private UIElement PresentCalculation(TextBlock result)
    {
        var icon = new TextBlock
        {
            Text = CalculatorGlyph,
            FontFamily = new FontFamily("Segoe MDL2 Assets"),
            FontSize = 18,
            Width = 24,
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };

        result.Margin = new Thickness(8, 0, 0, 0);
        result.VerticalAlignment = VerticalAlignment.Center;

        // 幅が足りないときは、式を省いて、結果を残す。
        var panel = new DockPanel { HorizontalAlignment = HorizontalAlignment.Left };
        DockPanel.SetDock(icon, Dock.Left);
        DockPanel.SetDock(result, Dock.Right);
        panel.Children.Add(icon);
        panel.Children.Add(result);
        panel.Children.Add(Line(Expression.Trim()));

        return panel;
    }

    private static TextBlock ResultText(Calculation calculation) => new()
    {
        Text = $"{(calculation.IsRounded ? "≈" : "=")} {calculation.Display}",
        FontWeight = FontWeights.SemiBold,
    };

    private static TextBlock FailureText(CalculationProblem problem) => new()
    {
        Text = problem switch
        {
            CalculationProblem.DivisionByZero => "0 では割れません",
            CalculationProblem.OutOfRange => "桁が多すぎて計算できません",
            _ => throw new ArgumentOutOfRangeException(nameof(problem)),
        },
        Foreground = QuietText,
    };

    private static TextBlock Line(string text) => new()
    {
        Text = text,
        TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private static Brush Freeze(Brush brush)
    {
        brush.Freeze();
        return brush;
    }
}
