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
    /// <summary>Segoe MDL2 Assets の、電卓の絵。</summary>
    private const string CalculatorGlyph = "\uE8EF";

    /// <summary>Segoe MDL2 Assets の、写真の絵。</summary>
    private const string PictureGlyph = "\uE8B9";

    /// <summary>Segoe MDL2 Assets の、書類の絵。</summary>
    private const string DocumentGlyph = "\uE8A5";

    /// <summary>Segoe MDL2 Assets の、重なった書類の絵。</summary>
    private const string DocumentsGlyph = "\uE8C8";

    /// <summary>Segoe MDL2 Assets の、月の絵。</summary>
    private const string MoonGlyph = "\uE708";

    /// <summary>Segoe MDL2 Assets の、錠の絵。</summary>
    private const string LockGlyph = "\uE72E";

    /// <summary>Segoe MDL2 Assets の、人の絵。</summary>
    private const string PersonGlyph = "\uE77B";

    /// <summary>Segoe MDL2 Assets の、回る矢印の絵。</summary>
    private const string RefreshGlyph = "\uE72C";

    /// <summary>Segoe MDL2 Assets の、電源の絵。</summary>
    private const string PowerGlyph = "\uE7E8";

    /// <summary>Segoe MDL2 Assets の、音を切ったスピーカーの絵。</summary>
    private const string MuteGlyph = "\uE74F";

    private readonly AppIcons _icons;
    private readonly ImageThumbnails<ImageSource> _thumbnails;

    /// <summary>見た目を作ってある、画像の項目の行。並びの順とは限らない。</summary>
    private readonly List<ImageRow> _imageRows = [];

    private sealed record ImageRow(ulong Id, DependencyObject Container, Action<ImageSource> Show);

    public LauncherRowList(AppIcons icons, ImageThumbnails<ImageSource> thumbnails)
    {
        _icons = icons;
        _thumbnails = thumbnails;
        _thumbnails.Loaded += (id, thumbnail) =>
        {
            foreach (var row in _imageRows.Where(row => row.Id == id))
            {
                row.Show(thumbnail);
            }
        };

        // テーマの見た目は型ごとに当たり、継承した型には当たらない。当たらないと、古い既定の白い背景になり、
        // ダークのときの明るい文字が読めなくなる。
        SetResourceReference(StyleProperty, typeof(ListBox));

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
            container.Content = Present(row, container);
            container.Padding = new Thickness(12, 6, 12, 6);
            container.Focusable = false;
        }
    }

    protected override void ClearContainerForItemOverride(DependencyObject element, object item)
    {
        base.ClearContainerForItemOverride(element, item);

        if (_imageRows.RemoveAll(row => row.Container == element) > 0)
        {
            LoadThumbnails();
        }
    }

    private void LoadThumbnails() => _thumbnails.Load([.. _imageRows.Select(row => row.Id)]);

    private UIElement Present(LauncherRow row, ListBoxItem container) => row switch
    {
        LauncherRow.Keyword keyword => PresentKeyword(keyword.KeywordValue),
        LauncherRow.Application application => PresentApp(application.ApplicationValue),
        LauncherRow.Folder folder => PresentFolder(folder.FolderValue),
        LauncherRow.HistoryEntry entry => entry.Entry.Content switch
        {
            Content.Text text => PresentText(EntrySummary.Of(text.TextValue)),
            Content.Image image => PresentImage(entry.Entry.Id, image, container),
            Content.Files files => PresentFiles(FilesSummary.Of(files.Paths)),
            _ => throw new ArgumentOutOfRangeException(nameof(row)),
        },
        LauncherRow.SnippetEntry snippet => PresentSnippet(snippet.Snippet),
        LauncherRow.OpenSnippetManager => PresentNamed(
            "スニペットはまだありません", Line("スニペットの管理を開いて、追加する")),
        LauncherRow.CalculationResult result => PresentCalculation(ResultText(result.Calculation)),
        LauncherRow.CalculationFailure failure => PresentCalculation(FailureText(failure.Problem)),
        LauncherRow.Command command => PresentCommand(command.CommandValue),
        LauncherRow.Item item => PresentItem(item.ItemValue),
        _ => throw new ArgumentOutOfRangeException(nameof(row)),
    };

    private static UIElement PresentKeyword(LauncherKeyword keyword)
    {
        var badge = new Border
        {
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 1, 6, 1),
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = keyword.Word, FontFamily = new FontFamily("Consolas") },
        };
        badge.SetResourceReference(Border.BackgroundProperty, ThemeBrush.SubtleFill);

        var panel = new DockPanel();
        DockPanel.SetDock(badge, Dock.Left);
        panel.Children.Add(badge);
        panel.Children.Add(Line(TitleOf(keyword.Mode)));

        return panel;
    }

    private UIElement PresentApp(LauncherApplication app)
    {
        var panel = new DockPanel();
        panel.Children.Add(ShellIcon(app.Id));
        panel.Children.Add(Line(app.Name));

        return panel;
    }

    /// <summary>アプリと見分けられるよう、右端に「フォルダ」と添える。</summary>
    private UIElement PresentFolder(LauncherFolder folder)
    {
        var panel = new DockPanel();
        panel.Children.Add(ShellIcon(folder.Path));
        panel.Children.Add(Count("フォルダ"));
        panel.Children.Add(Line(folder.Name));

        return panel;
    }

    private UIElement PresentItem(LauncherItem item)
    {
        var panel = new DockPanel();
        panel.Children.Add(item.Icon switch
        {
            LauncherIcon.File file => ShellIcon(file.Path),
            LauncherIcon.Folder folder => ShellIcon(folder.Path),
            LauncherIcon.Symbol symbol => Glyph(symbol.Name),
            _ => throw new ArgumentOutOfRangeException(nameof(item)),
        });
        if (item.Detail is { } detail)
        {
            panel.Children.Add(Count(detail));
        }
        panel.Children.Add(Line(item.Name));

        return panel;
    }

    private Image ShellIcon(string path)
    {
        var icon = new Image
        {
            Width = 24,
            Height = 24,
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
        _icons.Load(path, source => icon.Source = source);
        DockPanel.SetDock(icon, Dock.Left);

        return icon;
    }

    private static UIElement PresentCommand(SystemCommand command)
    {
        var icon = Glyph(command switch
        {
            SystemCommand.Sleep => MoonGlyph,
            SystemCommand.LockScreen => LockGlyph,
            SystemCommand.LogOut => PersonGlyph,
            SystemCommand.Restart => RefreshGlyph,
            SystemCommand.ShutDown => PowerGlyph,
            SystemCommand.ToggleMute => MuteGlyph,
            _ => throw new ArgumentOutOfRangeException(nameof(command)),
        });
        DockPanel.SetDock(icon, Dock.Left);

        var panel = new DockPanel();
        panel.Children.Add(icon);
        panel.Children.Add(Line(command.Name()));

        return panel;
    }

    private static UIElement PresentSnippet(Snippet snippet) =>
        PresentNamed(snippet.Name, PresentText(EntrySummary.Of(snippet.Body)));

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

    private static UIElement PresentText(EntrySummary summary)
    {
        var line = Line(summary.Line.Length > 0 ? summary.Line : "（空白だけ）");
        if (summary.Line.Length == 0)
        {
            line.SetResourceReference(TextBlock.ForegroundProperty, ThemeBrush.QuietText);
        }

        var panel = new DockPanel();
        if (summary.LineCount > 1)
        {
            panel.Children.Add(Count($"{summary.LineCount} 行"));
        }
        panel.Children.Add(line);

        return panel;
    }

    private static UIElement PresentFiles(FilesSummary summary)
    {
        var icon = Glyph(summary.Count > 1 ? DocumentsGlyph : DocumentGlyph);
        DockPanel.SetDock(icon, Dock.Left);

        var panel = new DockPanel();
        panel.Children.Add(icon);
        if (summary.Count > 1)
        {
            panel.Children.Add(Count($"{summary.Count} 件"));
        }
        panel.Children.Add(Line(summary.Line));

        return panel;
    }

    private UIElement PresentImage(ulong id, Content.Image content, ListBoxItem container)
    {
        var placeholder = Glyph(PictureGlyph);
        placeholder.Margin = new Thickness(0);
        placeholder.SetResourceReference(TextBlock.ForegroundProperty, ThemeBrush.QuietText);
        placeholder.TextAlignment = TextAlignment.Center;
        placeholder.HorizontalAlignment = HorizontalAlignment.Center;

        // 画像に書かれた解像度によらず、ピクセル数から大きさを決める。
        var scale = Math.Min(
            1, Math.Min(
                (double)HistoryThumbnails.FrameWidth / content.Width,
                (double)HistoryThumbnails.FrameHeight / content.Height));
        var picture = new Image
        {
            Width = Math.Max(1, content.Width * scale),
            Height = Math.Max(1, content.Height * scale),
            Stretch = Stretch.Fill,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);

        void Show(ImageSource thumbnail)
        {
            picture.Source = thumbnail;
            placeholder.Visibility = Visibility.Collapsed;
        }

        if (_thumbnails.Find(id) is { } loaded)
        {
            Show(loaded);
        }
        _imageRows.Add(new ImageRow(id, container, Show));
        LoadThumbnails();

        var layers = new Grid();
        layers.Children.Add(placeholder);
        layers.Children.Add(picture);

        // 白い画像や透明な画像でも、どこまでが画像の場所かが分かるようにする。
        var frame = new Border
        {
            Width = HistoryThumbnails.FrameWidth,
            Height = HistoryThumbnails.FrameHeight,
            Margin = new Thickness(0, 0, 10, 0),
            Child = layers,
        };
        frame.SetResourceReference(Border.BackgroundProperty, ThemeBrush.SubtleFill);
        DockPanel.SetDock(frame, Dock.Left);

        var panel = new DockPanel();
        panel.Children.Add(frame);
        panel.Children.Add(Line($"{content.Width}×{content.Height}"));

        return panel;
    }

    private UIElement PresentCalculation(TextBlock result)
    {
        var icon = Glyph(CalculatorGlyph);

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

    private static TextBlock FailureText(CalculationProblem problem)
    {
        var text = new TextBlock
        {
            Text = problem switch
            {
                CalculationProblem.DivisionByZero => "0 では割れません",
                CalculationProblem.OutOfRange => "桁が多すぎて計算できません",
                _ => throw new ArgumentOutOfRangeException(nameof(problem)),
            },
        };
        text.SetResourceReference(TextBlock.ForegroundProperty, ThemeBrush.QuietText);

        return text;
    }

    private static TextBlock Glyph(string glyph) => new()
    {
        Text = glyph,
        FontFamily = new FontFamily("Segoe MDL2 Assets"),
        FontSize = 18,
        Width = 24,
        Margin = new Thickness(0, 0, 8, 0),
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>行の右端に添える、控えめな文字。</summary>
    private static TextBlock Count(string text)
    {
        var count = new TextBlock
        {
            Text = text,
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        count.SetResourceReference(TextBlock.ForegroundProperty, ThemeBrush.QuietText);
        DockPanel.SetDock(count, Dock.Right);

        return count;
    }

    private static TextBlock Line(string text) => new()
    {
        Text = text,
        TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center,
    };
}
