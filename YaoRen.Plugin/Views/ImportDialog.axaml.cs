using Avalonia.Controls;
using Avalonia.Interactivity;
using YaoRen.Plugin.Models;
using YaoRen.Plugin.Services;

namespace YaoRen.Plugin.Views;

/// <summary>
/// 导入对话框：解析文档 → 展示分析报告与预览 → 用户确认后返回 ImportReport。
/// </summary>
public partial class ImportDialog : Window
{
    private readonly string _fileName;
    private readonly string? _content;
    private readonly byte[]? _binary;
    private ImportReport? _report;

    /// <param name="fileName">文件名（决定解析方式）。</param>
    /// <param name="content">文本内容（txt / csv / json）。</param>
    /// <param name="binary">二进制内容（xlsx / xls），提供时优先使用。</param>
    public ImportDialog(string fileName, string? content, byte[]? binary = null)
    {
        InitializeComponent();
        _fileName = fileName;
        _content = content;
        _binary = binary;

        FileText.Text = fileName;
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        switch (ext)
        {
            case ".csv":
            case ".xlsx":
            case ".xls":
                CsvOptions.IsVisible = true;
                break;
            case ".json":
                JsonOptions.IsVisible = true;
                break;
            default:
                TxtOptions.IsVisible = true;
                break;
        }

        Reparse();

        // 选项变化时自动重新解析
        WholeLineAsName.IsCheckedChanged += (_, _) => Reparse();
        NameColumnBox.ValueChanged += (_, _) => Reparse();
        GenderColumnBox.ValueChanged += (_, _) => Reparse();
        HasGender.IsCheckedChanged += (_, _) =>
        {
            GenderColumnBox.IsEnabled = HasGender.IsChecked == true;
            Reparse();
        };
        MaleKeywordBox.TextChanged += (_, _) => Reparse();
        FemaleKeywordBox.TextChanged += (_, _) => Reparse();
        MaleKeywordBox2.TextChanged += (_, _) => Reparse();
        FemaleKeywordBox2.TextChanged += (_, _) => Reparse();
        HasHeader.IsCheckedChanged += (_, _) => Reparse();
    }

    private void OnReparseClick(object? sender, RoutedEventArgs e) => Reparse();

    private void OnAutoDetectChanged(object? sender, RoutedEventArgs e)
    {
        ManualColumnsPanel.IsEnabled = AutoDetectColumns.IsChecked != true;
    }

    private void Reparse()
    {
        var autoColumns = AutoDetectColumns.IsChecked == true;
        var nameColumn = (int)(NameColumnBox.Value ?? 1);
        var genderColumn = HasGender.IsChecked == true ? (int)(GenderColumnBox.Value ?? 1) : 0;
        try
        {
            var ext = Path.GetExtension(_fileName).ToLowerInvariant();
            if (ext is ".xlsx" or ".xls")
            {
                using var stream = new MemoryStream(_binary ?? Array.Empty<byte>());
                _report = RosterImporter.ParseExcel(
                    stream,
                    _fileName,
                    nameColumn,
                    genderColumn,
                    MaleKeywordBox.Text ?? "男",
                    FemaleKeywordBox.Text ?? "女",
                    HasHeader.IsChecked == true,
                    autoColumns);
            }
            else
            {
                _report = ext switch
                {
                    ".csv" => RosterImporter.ParseCsv(
                        _content ?? "",
                        nameColumn,
                        genderColumn,
                        MaleKeywordBox.Text ?? "男",
                        FemaleKeywordBox.Text ?? "女",
                        HasHeader.IsChecked == true,
                        autoColumns),
                    ".json" => RosterImporter.ParseSecRandomJson(
                        _content ?? "",
                        MaleKeywordBox2.Text ?? "男",
                        FemaleKeywordBox2.Text ?? "女"),
                    _ => RosterImporter.ParseText(_content ?? "", WholeLineAsName.IsChecked == true)
                };
            }
        }
        catch (Exception ex)
        {
            _report = new ImportReport { FileName = _fileName };
            _report.SkippedLines.Add($"解析失败：{ex.Message}");
        }

        _report.FileName = _fileName;
        SummaryText.Text = _report.Summarize();

        SkippedList.Items.Clear();
        if (_report.SkippedLines.Count > 0)
        {
            SkippedList.IsVisible = true;
            foreach (var line in _report.SkippedLines.Take(12))
            {
                SkippedList.Items.Add(line);
            }
        }
        else
        {
            SkippedList.IsVisible = false;
        }

        PreviewList.Items.Clear();
        foreach (var student in _report.Students.Take(200))
        {
            var genderText = student.Gender switch
            {
                Gender.Male => "男",
                Gender.Female => "女",
                _ => ""
            };
            var weightText = student.Weight != 1.0 ? $" ×{student.Weight:0.##}" : "";
            PreviewList.Items.Add(
                string.IsNullOrEmpty(genderText) ? $"{student.Name}{weightText}" : $"{student.Name}（{genderText}）{weightText}");
        }

        ConfirmButton.IsEnabled = _report.TotalCount > 0;
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(null);

    private void OnConfirmClick(object? sender, RoutedEventArgs e) => Close(_report);
}
