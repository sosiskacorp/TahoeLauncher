using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using IOPath = System.IO.Path;

namespace MacOSTahoe
{
    public partial class QuickLookWindow : Window, IThemeRefreshable
    {
        private static readonly HashSet<string> _codeExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".cs", ".json", ".ps1", ".py", ".js", ".ts", ".html", ".xml", ".css",
            ".yaml", ".yml", ".ini", ".sh", ".bat", ".cmd"
        };

        private WinRtPdfHelper _activePdfDoc;
        private int _pdfPageIndex = 0;
        private int _pdfGeneration = 0;
        private Image _pdfImageView;
        private TextBlock _pdfPageCounterText;
        private Border _pdfPrevBtn;
        private Border _pdfNextBtn;

        private void DisposeActivePdf()
        {
            _pdfGeneration++;
            if (_activePdfDoc != null)
            {
                try { _activePdfDoc.Dispose(); } catch { }
                _activePdfDoc = null;
            }
            _pdfImageView = null;
            _pdfPageCounterText = null;
            _pdfPrevBtn = null;
            _pdfNextBtn = null;
            _pdfPageIndex = 0;
        }

        private bool HandleRichPreviewKeyDown(KeyEventArgs e)
        {
            if (_activePdfDoc == null) return false;
            if (e.Key == Key.Right || e.Key == Key.PageDown)
            {
                e.Handled = true;
                StepPdfPage(1);
                return true;
            }
            if (e.Key == Key.Left || e.Key == Key.PageUp)
            {
                e.Handled = true;
                StepPdfPage(-1);
                return true;
            }
            return false;
        }

        // =====================================================================
        // 1. NATIVE WINRT PDF PREVIEW
        // =====================================================================
        private bool TryRenderPdfPreview(string path)
        {
            if (!WinRtPdfHelper.IsAvailable()) return false;
            try
            {
                FileInfo fi = new FileInfo(path);
                _metaText.Text = "PDF • " + FormatByteSize(fi.Length) + " • Загрузка...";
                _metaPill.Visibility = Visibility.Visible;

                Border well = new Border
                {
                    CornerRadius = new CornerRadius(14),
                    Background = LiquidGlassTheme.IsDarkMode ? _wellBgDark : _wellBgLight,
                    BorderBrush = LiquidGlassTheme.DividerBrush,
                    BorderThickness = new Thickness(1)
                };
                _textWellBorder = well;

                Grid root = new Grid();
                root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

                Grid toolbar = new Grid { Margin = new Thickness(12, 8, 12, 6) };
                toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                _pdfPrevBtn = CreateMiniToolbarButton("\u2190 Предыдущая", delegate { StepPdfPage(-1); });
                _pdfPrevBtn.Opacity = 0.45;
                Grid.SetColumn(_pdfPrevBtn, 0);
                toolbar.Children.Add(_pdfPrevBtn);

                _pdfPageCounterText = new TextBlock
                {
                    Text = "Загрузка PDF...",
                    FontSize = 11.5,
                    FontWeight = FontWeights.Medium,
                    Foreground = LiquidGlassTheme.SecondaryTextBrush,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                _dynamicSecondaryTexts.Add(_pdfPageCounterText);
                Grid.SetColumn(_pdfPageCounterText, 1);
                toolbar.Children.Add(_pdfPageCounterText);

                _pdfNextBtn = CreateMiniToolbarButton("Следующая \u2192", delegate { StepPdfPage(1); });
                _pdfNextBtn.Opacity = 0.45;
                Grid.SetColumn(_pdfNextBtn, 2);
                toolbar.Children.Add(_pdfNextBtn);

                Grid.SetRow(toolbar, 0);
                root.Children.Add(toolbar);

                ScrollViewer sv = new ScrollViewer
                {
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    Padding = new Thickness(12, 2, 12, 10)
                };
                _pdfImageView = new Image
                {
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                RenderOptions.SetBitmapScalingMode(_pdfImageView, BitmapScalingMode.HighQuality);
                sv.Content = _pdfImageView;
                Grid.SetRow(sv, 1);
                root.Children.Add(sv);

                well.Child = root;
                _previewHost.Children.Add(well);

                int gen = ++_pdfGeneration;
                string capPath = path;
                long len = fi.Length;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    WinRtPdfHelper doc = WinRtPdfHelper.LoadFromFile(capPath);
                    BitmapImage firstPage = (doc != null && doc.PageCount > 0) ? doc.RenderPageBitmap(0, 1200) : null;
                    if (Dispatcher.HasShutdownStarted)
                    {
                        if (doc != null) doc.Dispose();
                        return;
                    }
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (gen != _pdfGeneration)
                        {
                            if (doc != null) doc.Dispose();
                            return;
                        }
                        if (doc == null || doc.PageCount <= 0)
                        {
                            if (doc != null) doc.Dispose();
                            if (_pdfPageCounterText != null) _pdfPageCounterText.Text = "Не удалось отобразить PDF";
                            _metaText.Text = "PDF • " + FormatByteSize(len);
                            return;
                        }
                        _activePdfDoc = doc;
                        _pdfPageIndex = 0;
                        if (_pdfImageView != null && firstPage != null) _pdfImageView.Source = firstPage;
                        _metaText.Text = "PDF • " + FormatByteSize(len) + " • " + doc.PageCount.ToString(CultureInfo.InvariantCulture) + " стр.";
                        UpdatePdfControls();
                    }));
                });
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void StepPdfPage(int delta)
        {
            if (_activePdfDoc == null || _activePdfDoc.PageCount <= 0) return;
            int target = _pdfPageIndex + delta;
            if (target < 0 || target >= _activePdfDoc.PageCount) return;
            _pdfPageIndex = target;
            UpdatePdfControls();

            int gen = _pdfGeneration;
            int pageIdx = target;
            WinRtPdfHelper docRef = _activePdfDoc;
            ThreadPool.QueueUserWorkItem(delegate
            {
                BitmapImage bmp = docRef.RenderPageBitmap(pageIdx, 1200);
                if (bmp == null || Dispatcher.HasShutdownStarted) return;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (gen != _pdfGeneration || pageIdx != _pdfPageIndex || _pdfImageView == null) return;
                    _pdfImageView.Source = bmp;
                }));
            });
        }

        private void UpdatePdfControls()
        {
            if (_activePdfDoc == null) return;
            if (_pdfPageCounterText != null)
            {
                _pdfPageCounterText.Text = string.Format("Стр. {0} из {1}",
                    (_pdfPageIndex + 1).ToString(CultureInfo.InvariantCulture),
                    _activePdfDoc.PageCount.ToString(CultureInfo.InvariantCulture));
            }
            if (_pdfPrevBtn != null) _pdfPrevBtn.Opacity = _pdfPageIndex > 0 ? 1.0 : 0.45;
            if (_pdfNextBtn != null) _pdfNextBtn.Opacity = (_pdfPageIndex < _activePdfDoc.PageCount - 1) ? 1.0 : 0.45;
        }

        private Border CreateMiniToolbarButton(string text, Action onClick)
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 4, 9, 4),
                Cursor = Cursors.Hand
            };
            TextBlock tb = new TextBlock
            {
                Text = text,
                FontSize = 11.0,
                FontWeight = FontWeights.Medium,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            _dynamicPrimaryTexts.Add(tb);
            b.Child = tb;
            b.MouseEnter += delegate { b.Background = LiquidGlassTheme.IsDarkMode ? _buttonHoverDark : _buttonHoverLight; };
            b.MouseLeave += delegate { b.Background = LiquidGlassTheme.CreateGlassTileBrush(false); };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };
            return b;
        }

        // =====================================================================
        // 2. MARKDOWN PREVIEW (PREVIEW / RAW TOGGLE)
        // =====================================================================
        private bool TryRenderMarkdownPreview(string path)
        {
            try
            {
                FileInfo fi = new FileInfo(path);
                int maxBytes = Math.Min((int)fi.Length, MaxTextPreviewBytes);
                byte[] buf = new byte[Math.Max(0, maxBytes)];
                int read = 0;
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    while (read < maxBytes)
                    {
                        int n = fs.Read(buf, read, maxBytes - read);
                        if (n <= 0) break;
                        read += n;
                    }
                }
                string decoded = DecodeTextBytes(buf, read);
                _loadedTextContent = decoded;
                _metaText.Text = "MARKDOWN • " + FormatByteSize(fi.Length) + " • " + CountLines(decoded).ToString(CultureInfo.InvariantCulture) + " строк";
                _metaPill.Visibility = Visibility.Visible;

                Border well = new Border
                {
                    CornerRadius = new CornerRadius(14),
                    Background = LiquidGlassTheme.IsDarkMode ? _wellBgDark : _wellBgLight,
                    BorderBrush = LiquidGlassTheme.DividerBrush,
                    BorderThickness = new Thickness(1)
                };
                _textWellBorder = well;

                Grid root = new Grid();
                root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

                Grid toolbar = new Grid { Margin = new Thickness(12, 8, 12, 6) };
                toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                TextBlock lbl = new TextBlock
                {
                    Text = "Markdown предпросмотр",
                    FontSize = 11.0,
                    Foreground = LiquidGlassTheme.MutedTextBrush,
                    VerticalAlignment = VerticalAlignment.Center
                };
                _dynamicMutedTexts.Add(lbl);
                Grid.SetColumn(lbl, 0);
                toolbar.Children.Add(lbl);

                bool showingRaw = false;
                FlowDocumentScrollViewer mdViewer = new FlowDocumentScrollViewer
                {
                    Document = BuildMarkdownDocument(decoded, LiquidGlassTheme.IsDarkMode),
                    IsToolBarVisible = false,
                    Background = Brushes.Transparent,
                    Margin = new Thickness(8, 0, 8, 8)
                };
                TextBox rawBox = new TextBox
                {
                    Text = decoded,
                    IsReadOnly = true,
                    FontFamily = _monoFont,
                    FontSize = 12.0,
                    Foreground = LiquidGlassTheme.PrimaryTextBrush,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(12, 2, 12, 10),
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Visibility = Visibility.Collapsed
                };
                _textPreviewBox = rawBox;

                Border toggleBtn = null;
                toggleBtn = CreateMiniToolbarButton("Исходник", delegate
                {
                    showingRaw = !showingRaw;
                    mdViewer.Visibility = showingRaw ? Visibility.Collapsed : Visibility.Visible;
                    rawBox.Visibility = showingRaw ? Visibility.Visible : Visibility.Collapsed;
                    TextBlock ttb = toggleBtn != null ? (toggleBtn.Child as TextBlock) : null;
                    if (ttb != null) ttb.Text = showingRaw ? "Просмотр" : "Исходник";
                });
                Grid.SetColumn(toggleBtn, 1);
                toolbar.Children.Add(toggleBtn);

                Grid.SetRow(toolbar, 0);
                root.Children.Add(toolbar);
                Grid.SetRow(mdViewer, 1);
                root.Children.Add(mdViewer);
                Grid.SetRow(rawBox, 1);
                root.Children.Add(rawBox);

                well.Child = root;
                _previewHost.Children.Add(well);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static FlowDocument BuildMarkdownDocument(string markdown, bool dark)
        {
            FlowDocument doc = new FlowDocument();
            doc.PagePadding = new Thickness(10, 6, 10, 12);
            doc.FontFamily = LiquidGlassTheme.UiFont;
            doc.FontSize = 13.0;
            Brush fg = dark ? Brushes.White : LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(22, 26, 38));
            Brush muted = dark ? LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(190, 210, 216, 232)) : LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(190, 52, 60, 78));
            Brush codeBg = dark ? LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(80, 0, 0, 0)) : LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(30, 20, 26, 40));
            Brush accent = LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(10, 132, 255));
            doc.Foreground = fg;

            string[] lines = (markdown ?? "").Replace("\r\n", "\n").Split('\n');
            bool inCodeBlock = false;
            System.Text.StringBuilder codeBuf = new System.Text.StringBuilder();

            for (int i = 0; i < lines.Length && i < 600; i++)
            {
                string line = lines[i];
                if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
                {
                    if (inCodeBlock)
                    {
                        Paragraph cp = new Paragraph(new Run(codeBuf.ToString().TrimEnd('\n')));
                        cp.FontFamily = _monoFont;
                        cp.FontSize = 11.8;
                        cp.Background = codeBg;
                        cp.Padding = new Thickness(10, 6, 10, 6);
                        cp.Margin = new Thickness(0, 4, 0, 6);
                        doc.Blocks.Add(cp);
                        codeBuf.Clear();
                        inCodeBlock = false;
                    }
                    else
                    {
                        inCodeBlock = true;
                    }
                    continue;
                }
                if (inCodeBlock)
                {
                    codeBuf.AppendLine(line);
                    continue;
                }
                string trimmed = line.Trim();
                if (string.IsNullOrEmpty(trimmed)) continue;

                if (trimmed == "---" || trimmed == "***")
                {
                    Paragraph hr = new Paragraph();
                    hr.Margin = new Thickness(0, 6, 0, 6);
                    hr.BorderBrush = muted;
                    hr.BorderThickness = new Thickness(0, 0, 0, 0.8);
                    doc.Blocks.Add(hr);
                    continue;
                }
                if (trimmed.StartsWith("### ", StringComparison.Ordinal))
                {
                    Paragraph h = new Paragraph(new Run(trimmed.Substring(4)));
                    h.FontSize = 14.5;
                    h.FontWeight = FontWeights.SemiBold;
                    h.Margin = new Thickness(0, 8, 0, 3);
                    doc.Blocks.Add(h);
                }
                else if (trimmed.StartsWith("## ", StringComparison.Ordinal))
                {
                    Paragraph h = new Paragraph(new Run(trimmed.Substring(3)));
                    h.FontSize = 17.0;
                    h.FontWeight = FontWeights.Bold;
                    h.Margin = new Thickness(0, 10, 0, 4);
                    doc.Blocks.Add(h);
                }
                else if (trimmed.StartsWith("# ", StringComparison.Ordinal))
                {
                    Paragraph h = new Paragraph(new Run(trimmed.Substring(2)));
                    h.FontSize = 20.5;
                    h.FontWeight = FontWeights.Bold;
                    h.Margin = new Thickness(0, 6, 0, 6);
                    doc.Blocks.Add(h);
                }
                else if (trimmed.StartsWith("> ", StringComparison.Ordinal))
                {
                    Paragraph q = new Paragraph(new Run(trimmed.Substring(2)));
                    q.Foreground = muted;
                    q.BorderBrush = accent;
                    q.BorderThickness = new Thickness(3, 0, 0, 0);
                    q.Padding = new Thickness(10, 2, 4, 2);
                    q.Margin = new Thickness(0, 3, 0, 4);
                    doc.Blocks.Add(q);
                }
                else if (trimmed.StartsWith("- ", StringComparison.Ordinal) || trimmed.StartsWith("* ", StringComparison.Ordinal))
                {
                    Paragraph li = new Paragraph();
                    li.Margin = new Thickness(14, 1, 0, 2);
                    li.Inlines.Add(new Run("\u2022  "));
                    AppendMarkdownInlines(li.Inlines, trimmed.Substring(2), codeBg);
                    doc.Blocks.Add(li);
                }
                else
                {
                    Paragraph p = new Paragraph();
                    p.Margin = new Thickness(0, 2, 0, 4);
                    AppendMarkdownInlines(p.Inlines, trimmed, codeBg);
                    doc.Blocks.Add(p);
                }
            }
            return doc;
        }

        private static void AppendMarkdownInlines(InlineCollection inlines, string text, Brush codeBg)
        {
            MatchCollection mc = Regex.Matches(text, @"(`[^`]+`|\*\*[^*]+\*\*|\*[^*]+\*)");
            int pos = 0;
            for (int i = 0; i < mc.Count; i++)
            {
                Match m = mc[i];
                if (m.Index > pos) inlines.Add(new Run(text.Substring(pos, m.Index - pos)));
                string tok = m.Value;
                if (tok.StartsWith("`", StringComparison.Ordinal))
                {
                    Run r = new Run(tok.Substring(1, tok.Length - 2));
                    r.FontFamily = _monoFont;
                    r.Background = codeBg;
                    inlines.Add(r);
                }
                else if (tok.StartsWith("**", StringComparison.Ordinal))
                {
                    inlines.Add(new Bold(new Run(tok.Substring(2, tok.Length - 4))));
                }
                else
                {
                    inlines.Add(new Italic(new Run(tok.Substring(1, tok.Length - 2))));
                }
                pos = m.Index + m.Length;
            }
            if (pos < text.Length) inlines.Add(new Run(text.Substring(pos)));
        }

        // =====================================================================
        // 3. SYNTAX-HIGHLIGHTED CODE VIEWER
        // =====================================================================
        private static readonly Regex _codeTokenRegex = new Regex(
            @"(?<comment>//[^\n]*|#[^\n]*|/\*[\s\S]*?\*/)|(?<string>""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*')|(?<number>\b\d+(?:\.\d+)?\b)|(?<keyword>\b(?:public|private|protected|internal|static|readonly|const|class|struct|interface|enum|partial|sealed|void|bool|int|uint|long|double|float|byte|char|string|object|var|new|return|if|else|for|foreach|while|switch|case|break|continue|try|catch|finally|throw|using|namespace|true|false|null|this|base|out|ref|delegate|event|async|await|def|import|from|function|let|const|export|class|return|elif|pass|None|True|False)\b)",
            RegexOptions.Compiled);

        public static FlowDocument BuildHighlightedCodeDocument(string code, bool dark)
        {
            FlowDocument doc = new FlowDocument();
            doc.PagePadding = new Thickness(12, 4, 12, 10);
            doc.PageWidth = 2400;
            doc.FontFamily = _monoFont;
            doc.FontSize = 12.0;

            Brush normal = dark ? LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(232, 236, 245)) : LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(28, 32, 44));
            Brush kw = dark ? LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(126, 182, 255)) : LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(0, 92, 197));
            Brush str = dark ? LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(162, 224, 146)) : LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(22, 118, 52));
            Brush cmt = dark ? LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(138, 150, 172)) : LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(106, 115, 125));
            Brush num = dark ? LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(255, 194, 112)) : LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(176, 82, 0));

            string slice = code ?? "";
            if (slice.Length > 32768) slice = slice.Substring(0, 32768);

            Paragraph p = new Paragraph();
            p.Margin = new Thickness(0);
            p.LineHeight = 17.5;
            p.Foreground = normal;

            MatchCollection matches = _codeTokenRegex.Matches(slice);
            int pos = 0;
            for (int i = 0; i < matches.Count; i++)
            {
                Match m = matches[i];
                if (m.Index > pos) p.Inlines.Add(new Run(slice.Substring(pos, m.Index - pos)));
                Run r = new Run(m.Value);
                if (m.Groups["comment"].Success) r.Foreground = cmt;
                else if (m.Groups["string"].Success) r.Foreground = str;
                else if (m.Groups["number"].Success) r.Foreground = num;
                else if (m.Groups["keyword"].Success) r.Foreground = kw;
                p.Inlines.Add(r);
                pos = m.Index + m.Length;
            }
            if (pos < slice.Length) p.Inlines.Add(new Run(slice.Substring(pos)));

            doc.Blocks.Add(p);
            return doc;
        }

        // =====================================================================
        // 4. INTERACTIVE ZIP ARCHIVE TREE
        // =====================================================================
        private bool TryRenderZipPreview(string path)
        {
            try
            {
                FileInfo fi = new FileInfo(path);
                TreeView tree = new TreeView
                {
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(8, 4, 8, 8)
                };

                Dictionary<string, TreeViewItem> dirNodes = new Dictionary<string, TreeViewItem>(StringComparer.OrdinalIgnoreCase);
                int count = 0;
                long totalUncompressed = 0;
                long totalCompressed = 0;
                bool truncated = false;

                using (ZipArchive arch = ZipFile.OpenRead(path))
                {
                    for (int i = 0; i < arch.Entries.Count; i++)
                    {
                        if (count >= 2000)
                        {
                            truncated = true;
                            break;
                        }
                        ZipArchiveEntry entry = arch.Entries[i];
                        string fullName = (entry.FullName ?? "").Replace('\\', '/').TrimStart('/');
                        if (string.IsNullOrEmpty(fullName)) continue;

                        bool isDir = fullName.EndsWith("/", StringComparison.Ordinal);
                        string clean = fullName.TrimEnd('/');
                        string[] parts = clean.Split('/');
                        ItemCollection currentItems = tree.Items;
                        string pathKey = "";

                        for (int pi = 0; pi < parts.Length; pi++)
                        {
                            bool leaf = (pi == parts.Length - 1) && !isDir;
                            pathKey = string.IsNullOrEmpty(pathKey) ? parts[pi] : (pathKey + "/" + parts[pi]);
                            if (!leaf)
                            {
                                TreeViewItem dirNode;
                                if (!dirNodes.TryGetValue(pathKey, out dirNode))
                                {
                                    dirNode = new TreeViewItem
                                    {
                                        Header = "\uD83D\uDCC1 " + parts[pi],
                                        Foreground = LiquidGlassTheme.PrimaryTextBrush,
                                        FontSize = 12.0,
                                        IsExpanded = (pi == 0)
                                    };
                                    dirNodes[pathKey] = dirNode;
                                    currentItems.Add(dirNode);
                                }
                                currentItems = dirNode.Items;
                            }
                            else
                            {
                                totalUncompressed += entry.Length;
                                totalCompressed += entry.CompressedLength;
                                string sizeLabel = FormatByteSize(entry.Length);
                                double ratio = entry.Length > 0 ? Math.Max(0.0, (1.0 - (double)entry.CompressedLength / entry.Length) * 100.0) : 0.0;
                                string text = string.Format("{0}  ({1}, -{2}%)", parts[pi], sizeLabel, Math.Round(ratio).ToString(CultureInfo.InvariantCulture));
                                currentItems.Add(new TreeViewItem
                                {
                                    Header = text,
                                    Foreground = LiquidGlassTheme.SecondaryTextBrush,
                                    FontSize = 11.8
                                });
                            }
                        }
                        count++;
                    }
                }

                _metaText.Text = string.Format("ZIP • {0} • {1} эл.{2}",
                    FormatByteSize(fi.Length),
                    count.ToString(CultureInfo.InvariantCulture),
                    truncated ? "+" : "");
                _metaPill.Visibility = Visibility.Visible;

                Border well = new Border
                {
                    CornerRadius = new CornerRadius(14),
                    Background = LiquidGlassTheme.IsDarkMode ? _wellBgDark : _wellBgLight,
                    BorderBrush = LiquidGlassTheme.DividerBrush,
                    BorderThickness = new Thickness(1)
                };
                _textWellBorder = well;

                Grid root = new Grid();
                root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

                TextBlock hdr = new TextBlock
                {
                    Text = string.Format("Содержимое архива: {0} объектов ({1} -> {2})",
                        count, FormatByteSize(totalUncompressed), FormatByteSize(totalCompressed)),
                    FontSize = 11.2,
                    Foreground = LiquidGlassTheme.MutedTextBrush,
                    Margin = new Thickness(12, 8, 12, 6)
                };
                _dynamicMutedTexts.Add(hdr);
                Grid.SetRow(hdr, 0);
                root.Children.Add(hdr);

                Grid.SetRow(tree, 1);
                root.Children.Add(tree);
                well.Child = root;
                _previewHost.Children.Add(well);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
