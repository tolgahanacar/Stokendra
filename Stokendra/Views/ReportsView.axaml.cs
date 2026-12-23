using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Stokendra.ViewModels;
using ScottPlot;
using System;
using System.ComponentModel;
using System.Linq;
using System.Collections.Generic;

namespace Stokendra.Views;

public partial class ReportsView : UserControl
{
    public ReportsView()
    {
        InitializeComponent();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private ReportsViewModel? _viewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _viewModel = DataContext as ReportsViewModel;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_viewModel != null)
        {
            _viewModel.PropertyChanged += ViewModel_PropertyChanged;
        }
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            UpdateChart(_viewModel?.ChartData ?? new List<(string Name, double Total)>()));
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_viewModel != null)
        {
            _viewModel.PropertyChanged -= ViewModel_PropertyChanged;
        }
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ReportsViewModel.ChartData) && _viewModel != null)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() => UpdateChart(_viewModel.ChartData));
        }
    }

    private static void ApplyChartDarkTheme(ScottPlot.Avalonia.AvaPlot chart)
    {
        chart.Plot.FigureBackground.Color = Color.FromHex("#161B27");
        chart.Plot.DataBackground.Color = Color.FromHex("#161B27");
        chart.Plot.Axes.Color(Color.FromHex("#94A3B8"));
        chart.Plot.Grid.LineColor = Color.FromHex("#1E2D45");
    }

    private void UpdateChart(List<(string Name, double Total)> data)
    {
        var chart = this.FindControl<ScottPlot.Avalonia.AvaPlot>("ConsumptionChart");
        if (chart == null) return;

        chart.Plot.Clear();
        ApplyChartDarkTheme(chart);

        if (data == null || data.Count == 0)
        {
            chart.Plot.Axes.AutoScale();
            chart.Refresh();
            return;
        }

        double[] values = data.Select(x => x.Total).ToArray();
        double[] positions = Enumerable.Range(0, data.Count).Select(x => (double)x).ToArray();
        string[] labels = data.Select(x => FormatHorizontalTickLabel(x.Name, data.Count)).ToArray();

        var barPlot = chart.Plot.Add.Bars(positions, values);
        foreach (var bar in barPlot.Bars)
        {
            bar.FillColor = Color.FromHex("#3B82F6");
            bar.LineColor = Color.FromHex("#60A5FA");
            bar.LineWidth = 1;
        }

        // ScottPlot 5 yatay (0 derece) ve kesilmeyen eksen etiketleri
        chart.Plot.Axes.Bottom.SetTicks(positions, labels);
        chart.Plot.Axes.Bottom.TickLabelStyle.Rotation = 0;
        chart.Plot.Axes.Bottom.TickLabelStyle.Alignment = Alignment.UpperCenter;
        chart.Plot.Axes.Bottom.TickLabelStyle.FontSize = data.Count >= 8 ? 10 : 11;
        chart.Plot.Axes.Bottom.MinimumSize = 50;

        chart.Plot.Axes.Margins(bottom: 0, top: 0.15);
        chart.Plot.Axes.AutoScale();
        chart.Plot.Axes.SetLimitsX(-0.65, data.Count - 0.35);
        chart.Refresh();
    }

    /// <summary>
    /// Çubuk grafik altındaki etiketleri yatayda kesilmeyecek ve stok kodunu tam gösterecek şekilde biçimlendirir.
    /// </summary>
    public static string FormatHorizontalTickLabel(string? rawName, int totalBars)
    {
        if (string.IsNullOrWhiteSpace(rawName))
            return "-";

        string text = rawName.Trim();
        int maxLineChars = totalBars switch
        {
            <= 3 => 24,
            <= 5 => 18,
            <= 7 => 14,
            _ => 11
        };

        // "KOD - Ürün Adı" biçimindeyse stok kodunu koru, gerekiyorsa 2 satıra yatay sar
        int sepIdx = text.IndexOf(" - ", StringComparison.Ordinal);
        if (sepIdx > 0)
        {
            string codePart = text.Substring(0, sepIdx).Trim();
            string namePart = text.Substring(sepIdx + 3).Trim();

            if (codePart.Length > maxLineChars)
            {
                // Örn: "CRG725/CE285A" çoklu çubukta "/" veya "-" üzerinden 2 satıra bölünerek tam okunur
                return WrapSingleToken(codePart, maxLineChars);
            }

            if (string.IsNullOrEmpty(namePart))
                return codePart;

            string shortName = TruncateClean(namePart, maxLineChars);
            return $"{codePart}\n{shortName}";
        }

        if (text.Length <= maxLineChars)
            return text;

        return WrapTwoLines(text, maxLineChars);
    }

    private static string WrapSingleToken(string token, int maxLineChars)
    {
        if (token.Length <= maxLineChars)
            return token;

        int splitPos = -1;
        for (int i = Math.Min(maxLineChars, token.Length - 2); i >= 2; i--)
        {
            if (token[i - 1] is '/' or '-' or '_' or ' ')
            {
                splitPos = i;
                break;
            }
        }

        if (splitPos > 0)
        {
            string line1 = token.Substring(0, splitPos).TrimEnd();
            string line2 = TruncateClean(token.Substring(splitPos).TrimStart(), maxLineChars + 3);
            return string.IsNullOrEmpty(line2) ? line1 : $"{line1}\n{line2}";
        }

        if (token.Length <= maxLineChars + 4)
            return token;

        return $"{token.Substring(0, maxLineChars)}\n{TruncateClean(token.Substring(maxLineChars), maxLineChars)}";
    }

    private static string WrapTwoLines(string text, int maxLineChars)
    {
        int spaceIdx = text.LastIndexOf(' ', Math.Min(maxLineChars, text.Length - 1));
        if (spaceIdx >= 2)
        {
            string line1 = text.Substring(0, spaceIdx).Trim();
            string line2 = TruncateClean(text.Substring(spaceIdx + 1).Trim(), maxLineChars);
            return string.IsNullOrEmpty(line2) ? line1 : $"{line1}\n{line2}";
        }

        return WrapSingleToken(text, maxLineChars);
    }

    private static string TruncateClean(string value, int maxLen)
    {
        if (string.IsNullOrEmpty(value) || value.Length <= maxLen)
            return value;

        return maxLen <= 2 ? value.Substring(0, maxLen) : value.Substring(0, maxLen - 1).TrimEnd() + "…";
    }
}
