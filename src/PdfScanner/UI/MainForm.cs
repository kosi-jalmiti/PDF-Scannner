using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using PdfScanner.App;
using PdfScanner.Imaging;
using PdfScanner.Ocr;
using PdfScanner.Pdf;
using PdfScanner.Scanning;

namespace PdfScanner.UI;

public sealed class MainForm : Form
{
    private readonly string _workDir = Workspace.Current;

    // ---- palette --------------------------------------------------------
    private static readonly Color Accent = Color.FromArgb(0, 95, 184);
    private static readonly Color AccentHover = Color.FromArgb(0, 108, 209);
    private static readonly Color AccentDown = Color.FromArgb(0, 78, 152);
    private static readonly Color BandBack = Color.FromArgb(247, 248, 250);
    private static readonly Color HeaderBack = Color.FromArgb(237, 239, 242);
    private static readonly Color LineColor = Color.FromArgb(221, 224, 229);
    private static readonly Color SubtleText = Color.FromArgb(92, 97, 105);
    private static readonly Color PreviewBack = Color.FromArgb(38, 40, 44);
    private static readonly Color DisabledBack = Color.FromArgb(214, 216, 220);
    private static readonly Color DisabledText = Color.FromArgb(138, 141, 147);

    private Font _labelFont = null!;
    private Font _headerFont = null!;

    // ---- controls ------------------------------------------------------
    private MenuStrip _menu = null!;
    private Panel _toolbar = null!;
    private Panel _bottomBar = null!;
    private FlowLayoutPanel _pageOps = null!;
    private SplitContainer _split = null!;

    private ComboBox _scannerBox = null!;
    private Button _refreshScanners = null!;
    private ComboBox _colorBox = null!;
    private ComboBox _dpiBox = null!;
    private ComboBox _sourceBox = null!;
    private CheckBox _duplexBox = null!;
    private ComboBox _pageSizeBox = null!;
    private Button _scanButton = null!;
    private Button _scanDialogButton = null!;
    private CheckBox _mergeBox = null!;
    private Button _importImagesButton = null!;
    private Button _importPdfButton = null!;

    private ListView _pageList = null!;
    private ImageList _thumbnails = null!;
    private Label _pageCountLabel = null!;
    private PictureBox _preview = null!;
    private Button _rotateLeft = null!;
    private Button _rotateRight = null!;
    private Button _deletePage = null!;
    private Button _moveUp = null!;
    private Button _moveDown = null!;
    private Button _clearPages = null!;

    private CheckBox _ocrBox = null!;
    private Label _languageLabel = null!;
    private ComboBox _languageBox = null!;
    private Button _addLanguage = null!;
    private CheckBox _autoRotateBox = null!;
    private Button _saveButton = null!;

    private StatusStrip _statusStrip = null!;
    private ToolStripStatusLabel _statusLabel = null!;
    private ToolStripProgressBar _progressBar = null!;
    private ToolStripButton _cancelStripButton = null!;

    private readonly ToolTip _toolTip = new();
    private CancellationTokenSource? _cts;
    private bool _busy;
    private bool _splitInitialised;

    private static readonly IReadOnlyDictionary<string, string> LanguageNames =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["eng"] = "English", ["deu"] = "German", ["fra"] = "French", ["spa"] = "Spanish",
            ["ita"] = "Italian", ["por"] = "Portuguese", ["nld"] = "Dutch", ["rus"] = "Russian",
            ["pol"] = "Polish", ["swe"] = "Swedish", ["dan"] = "Danish", ["nor"] = "Norwegian",
            ["fin"] = "Finnish", ["ces"] = "Czech", ["ell"] = "Greek", ["tur"] = "Turkish",
            ["ara"] = "Arabic", ["heb"] = "Hebrew", ["hin"] = "Hindi", ["jpn"] = "Japanese",
            ["kor"] = "Korean", ["chi_sim"] = "Chinese (Simplified)", ["chi_tra"] = "Chinese (Traditional)",
            ["ukr"] = "Ukrainian", ["ron"] = "Romanian", ["hun"] = "Hungarian",
        };

    public MainForm()
    {
        Text = "PDF Scanner";
        MinimumSize = new Size(980, 640);
        Size = new Size(1200, 820);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.White;
        Font = new Font("Segoe UI", 9F);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { /* keep default */ }
        _labelFont = new Font("Segoe UI", 8.25F);
        _headerFont = new Font("Segoe UI", 9.75F, FontStyle.Bold);

        BuildUi();

        Load += async (_, _) => await InitializeAsync();
        Shown += (_, _) => InitialiseSplitter();
        FormClosing += OnFormClosing;
    }

    // ====================================================================
    // UI construction
    // ====================================================================

    private void BuildUi()
    {
        _menu = BuildMenu();
        _toolbar = BuildToolbar();
        _bottomBar = BuildBottomBar();
        _statusStrip = BuildStatusStrip();
        _split = BuildBody();

        // Add in this order so docking resolves to: menu (top), toolbar (top),
        // body (fill), bottom bar (bottom), status strip (bottom).
        Controls.Add(_split);
        Controls.Add(_bottomBar);
        Controls.Add(_statusStrip);
        Controls.Add(_toolbar);
        Controls.Add(_menu);
        MainMenuStrip = _menu;
    }

    private MenuStrip BuildMenu()
    {
        var menu = new MenuStrip { RenderMode = ToolStripRenderMode.System };

        var file = new ToolStripMenuItem("&File");
        file.DropDownItems.Add(new ToolStripMenuItem("Import &Images…", null, (_, _) => _ = ImportImagesAsync()));
        file.DropDownItems.Add(new ToolStripMenuItem("Import &PDF…", null, (_, _) => _ = ImportPdfAsync()));
        file.DropDownItems.Add(new ToolStripMenuItem("&Combine PDF Files…", null, (_, _) => _ = CombinePdfFilesAsync()));
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(new ToolStripMenuItem("&Save as PDF…", null, (_, _) => _ = SaveAsync())
        {
            ShortcutKeys = Keys.Control | Keys.S,
        });
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(new ToolStripMenuItem("E&xit", null, (_, _) => Close()));

        var help = new ToolStripMenuItem("&Help");
        help.DropDownItems.Add(new ToolStripMenuItem("&About PDF Scanner", null, (_, _) => ShowAbout()));

        menu.Items.Add(file);
        menu.Items.Add(help);
        return menu;
    }

    private Panel BuildToolbar()
    {
        var host = new Panel
        {
            Dock = DockStyle.Top,
            Height = 116,
            BackColor = BandBack,
            Padding = new Padding(16, 10, 16, 8),
        };

        // --- field row ---
        _scannerBox = DropList(Array.Empty<string>(), -1, 258);
        _refreshScanners = IconButton(MakeRefreshIcon(), "Refresh scanner list");
        _refreshScanners.Click += async (_, _) => await RefreshScannersAsync();

        _colorBox = DropList(new[] { "Colour", "Grayscale", "Black & white" }, 0, 128);
        _dpiBox = DropList(new[] { "150 dpi", "200 dpi", "300 dpi", "400 dpi", "600 dpi" }, 2, 96);
        _sourceBox = DropList(new[] { "Auto", "Flatbed", "Feeder (ADF)" }, 0, 132);
        _duplexBox = new CheckBox { Text = "Duplex", AutoSize = true, Margin = new Padding(0, 23, 0, 0) };
        _pageSizeBox = DropList(new[] { "Auto", "Letter", "Legal", "A4" }, 0, 96);

        var scannerInput = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        _scannerBox.Margin = new Padding(0, 0, 6, 0);
        scannerInput.Controls.Add(_scannerBox);
        scannerInput.Controls.Add(_refreshScanners);

        var fields = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 52,
            WrapContents = false,
            AutoScroll = true,
        };
        fields.Controls.Add(Field("Scanner", scannerInput, 258 + 6 + 28));
        fields.Controls.Add(Field("Mode", _colorBox, 128));
        fields.Controls.Add(Field("Resolution", _dpiBox, 96));
        fields.Controls.Add(Field("Source", _sourceBox, 132));
        fields.Controls.Add(_duplexBox);
        fields.Controls.Add(Field("Page size", _pageSizeBox, 96));

        // --- action row ---
        _scanButton = PrimaryButton("Scan");
        _scanButton.Click += async (_, _) => await ScanAsync();
        _scanDialogButton = SecondaryButton("Scan with Windows dialog…");
        _scanDialogButton.Click += async (_, _) => await ScanWithDialogAsync();
        _mergeBox = new CheckBox
        {
            Text = "Add next scan to previous page",
            AutoSize = true,
            Margin = new Padding(6, 7, 0, 0), // vertically centred against the 30px buttons
        };
        _toolTip.SetToolTip(_mergeBox,
            "The next scan is cropped to its content and placed on the last page,\n" +
            "below what is already there (e.g. the back of an ID card under its front).\n" +
            "Clears itself after one scan.");
        _importImagesButton = SecondaryButton("Import images…");
        _importImagesButton.Margin = new Padding(22, 0, 8, 0); // gap: separates "scan" actions from "import" actions
        _importImagesButton.Click += async (_, _) => await ImportImagesAsync();
        _importPdfButton = SecondaryButton("Import PDF…");
        _importPdfButton.Click += async (_, _) => await ImportPdfAsync();

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 44,
            WrapContents = false,
            Padding = new Padding(0, 4, 0, 0),
        };
        actions.Controls.Add(_scanButton);
        actions.Controls.Add(_scanDialogButton);
        actions.Controls.Add(_mergeBox);
        actions.Controls.Add(_importImagesButton);
        actions.Controls.Add(_importPdfButton);

        host.Controls.Add(actions);
        host.Controls.Add(fields);
        host.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = LineColor });
        return host;
    }

    private SplitContainer BuildBody()
    {
        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            SplitterWidth = 6,
            BackColor = LineColor,
        };
        // Panel1MinSize / Panel2MinSize / SplitterDistance are applied once the
        // control has a real width (see InitialiseSplitter) – setting large minimum
        // sizes here throws while the container is still 0-sized.

        // ---- left: pages ----
        _thumbnails = new ImageList
        {
            ColorDepth = ColorDepth.Depth32Bit,
            ImageSize = new Size(116, 150),
        };
        _pageList = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.LargeIcon,
            LargeImageList = _thumbnails,
            MultiSelect = true,
            HideSelection = false,
            AllowDrop = true,
            BorderStyle = BorderStyle.None,
            BackColor = Color.White,
            Padding = new Padding(6),
        };
        _pageList.SelectedIndexChanged += (_, _) => UpdatePreview();
        _pageList.KeyDown += PageListKeyDown;
        _pageList.ItemDrag += (_, e) => _pageList.DoDragDrop(e.Item!, DragDropEffects.Move);
        _pageList.DragEnter += (_, e) => e.Effect = DragDropEffects.Move;
        _pageList.DragOver += (_, e) => e.Effect = DragDropEffects.Move;
        _pageList.DragDrop += PageListDragDrop;

        _rotateLeft = OpButton("Rotate left", () => RotateSelected(RotateFlipType.Rotate270FlipNone));
        _rotateRight = OpButton("Rotate right", () => RotateSelected(RotateFlipType.Rotate90FlipNone));
        _moveUp = OpButton("Move up", () => MoveSelected(-1));
        _moveDown = OpButton("Move down", () => MoveSelected(1));
        _deletePage = OpButton("Delete", DeleteSelected);
        _clearPages = OpButton("Clear all", ClearPages);

        _pageOps = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            BackColor = BandBack,
            Padding = new Padding(8, 6, 8, 6),
        };
        _pageOps.Controls.AddRange(new Control[]
            { _rotateLeft, _rotateRight, _moveUp, _moveDown, _deletePage, _clearPages });

        var leftPanel = new Panel { Dock = DockStyle.Fill };
        leftPanel.Controls.Add(_pageList);
        leftPanel.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = LineColor });
        leftPanel.Controls.Add(_pageOps);
        leftPanel.Controls.Add(SectionHeader("Pages", out _pageCountLabel));

        // ---- right: preview ----
        _preview = new PictureBox
        {
            Dock = DockStyle.Fill,
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = PreviewBack,
        };
        _preview.Paint += (_, e) =>
        {
            if (_preview.Image is null)
            {
                TextRenderer.DrawText(
                    e.Graphics,
                    "Select a page to preview it here.",
                    new Font("Segoe UI", 10F),
                    _preview.ClientRectangle,
                    Color.FromArgb(150, 154, 160),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        };
        var previewHost = new Panel { Dock = DockStyle.Fill, BackColor = PreviewBack, Padding = new Padding(10) };
        previewHost.Controls.Add(_preview);

        var rightPanel = new Panel { Dock = DockStyle.Fill };
        rightPanel.Controls.Add(previewHost);
        rightPanel.Controls.Add(SectionHeader("Preview", out _));

        split.Panel1.Controls.Add(leftPanel);
        split.Panel2.Controls.Add(rightPanel);
        return split;
    }

    private Panel BuildBottomBar()
    {
        var host = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 58,
            BackColor = BandBack,
        };
        host.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 1, BackColor = LineColor });

        _ocrBox = new CheckBox { Text = "Make searchable (run OCR)", Checked = true, AutoSize = true, Anchor = AnchorStyles.None };
        _ocrBox.CheckedChanged += (_, _) => SyncOcrControls();

        _languageLabel = new Label { Text = "OCR language:", AutoSize = true, Anchor = AnchorStyles.None, ForeColor = SubtleText };
        _languageBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190, Anchor = AnchorStyles.None };
        _addLanguage = SecondaryButton("Add language…");
        _addLanguage.Anchor = AnchorStyles.None;
        _addLanguage.Margin = new Padding(0);
        _addLanguage.Click += async (_, _) => await AddLanguageAsync();

        _autoRotateBox = new CheckBox { Text = "Auto-rotate pages", Checked = true, AutoSize = true, Anchor = AnchorStyles.None };

        _saveButton = PrimaryButton("Save as PDF…");
        _saveButton.Anchor = AnchorStyles.None;
        _saveButton.Margin = new Padding(0);
        _saveButton.Click += async (_, _) => await SaveAsync();

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 6,
            RowCount = 1,
            Padding = new Padding(16, 0, 16, 0),
        };
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); // ocr
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); // lang label
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); // lang combo
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); // add language
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); // spacer + auto-rotate
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); // save

        _ocrBox.Margin = new Padding(0, 0, 18, 0);
        _languageLabel.Margin = new Padding(0, 0, 6, 0);
        _languageBox.Margin = new Padding(0, 0, 8, 0);
        _autoRotateBox.Margin = new Padding(20, 0, 0, 0);

        grid.Controls.Add(_ocrBox, 0, 0);
        grid.Controls.Add(_languageLabel, 1, 0);
        grid.Controls.Add(_languageBox, 2, 0);
        grid.Controls.Add(_addLanguage, 3, 0);
        grid.Controls.Add(_autoRotateBox, 4, 0);
        grid.Controls.Add(_saveButton, 5, 0);

        host.Controls.Add(grid);
        return host;
    }

    private StatusStrip BuildStatusStrip()
    {
        _statusLabel = new ToolStripStatusLabel
        {
            Spring = true,
            TextAlign = ContentAlignment.MiddleLeft,
            Text = "Starting…",
        };
        _progressBar = new ToolStripProgressBar
        {
            Visible = false,
            Style = ProgressBarStyle.Marquee,
            Width = 200,
        };
        _cancelStripButton = new ToolStripButton("Cancel")
        {
            Visible = false,
            DisplayStyle = ToolStripItemDisplayStyle.Text,
        };
        _cancelStripButton.Click += (_, _) => _cts?.Cancel();

        return new StatusStrip
        {
            SizingGrip = true,
            Items = { _statusLabel, _progressBar, _cancelStripButton },
        };
    }

    /// <summary>Test hook for --ui-shot (the Shown event never fires there).</summary>
    internal void InitialiseSplitterForShot() => InitialiseSplitter();

    /// <summary>Test hook for --ui-shot --with-pages: populate the page list directly.</summary>
    internal void ImportPagesForShot(IEnumerable<string> pngPaths) => AddPages(pngPaths);

    private void InitialiseSplitter()
    {
        if (_splitInitialised || _split.Width < 600)
            return;

        try
        {
            const int min1 = 230;
            const int min2 = 340;

            // Keep the current distance valid before raising the minimums.
            _split.SplitterDistance = Math.Clamp(
                _split.SplitterDistance, min1, _split.Width - min2 - _split.SplitterWidth);
            _split.Panel1MinSize = min1;
            _split.Panel2MinSize = min2;

            int desired = Math.Clamp(
                (int)(_split.Width * 0.34), min1, _split.Width - min2 - _split.SplitterWidth);
            _split.SplitterDistance = desired;
            _splitInitialised = true;
        }
        catch
        {
            // window too small right now – leave the default
        }
    }

    // ====================================================================
    // Initialisation
    // ====================================================================

    private async Task InitializeAsync()
    {
        SetBusy(true, "Preparing OCR data…");
        try
        {
            await Task.Run(TessdataManager.Initialize);
        }
        catch (Exception ex)
        {
            ErrorBox.Warn("OCR data",
                "Could not prepare the OCR data files. Searchable PDF output may not work " +
                "until this is resolved.\n\n" + ex.Message);
        }

        RefreshLanguageList();
        SyncOcrControls();

        try
        {
            await RefreshScannersAsync();
        }
        catch (Exception ex)
        {
            ErrorBox.Show("Scanner detection failed", ex);
        }

        SetBusy(false, DefaultStatus());
    }

    private async Task RefreshScannersAsync()
    {
        SetBusy(true, "Looking for scanners…");
        try
        {
            List<ScannerInfo> scanners = await StaTask.Run(WiaScanner.ListScanners);
            _scannerBox.BeginUpdate();
            _scannerBox.Items.Clear();
            foreach (ScannerInfo s in scanners)
                _scannerBox.Items.Add(s);
            _scannerBox.EndUpdate();

            if (_scannerBox.Items.Count > 0)
                _scannerBox.SelectedIndex = 0;

            _statusLabel.Text = scanners.Count switch
            {
                0 => "No scanner detected. Connect one and click the refresh button.",
                1 => $"Scanner ready: {scanners[0].Name}",
                _ => $"{scanners.Count} scanners available.",
            };
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void RefreshLanguageList()
    {
        IReadOnlyList<string> installed = TessdataManager.InstalledLanguages();
        string? previous = (_languageBox.SelectedItem as LanguageOption)?.Code;

        _languageBox.BeginUpdate();
        _languageBox.Items.Clear();
        foreach (string code in installed)
            _languageBox.Items.Add(new LanguageOption(code, DisplayName(code)));
        _languageBox.EndUpdate();

        if (_languageBox.Items.Count == 0)
        {
            _languageBox.Enabled = false;
            return;
        }

        int index = 0;
        for (int i = 0; i < _languageBox.Items.Count; i++)
        {
            if (((LanguageOption)_languageBox.Items[i]!).Code
                .Equals(previous ?? "eng", StringComparison.OrdinalIgnoreCase))
            {
                index = i;
                break;
            }
        }

        _languageBox.SelectedIndex = index;
        SyncOcrControls();
    }

    // ====================================================================
    // Scanning
    // ====================================================================

    private async Task ScanAsync()
    {
        if (_busy)
            return;

        if (_scannerBox.SelectedItem is not ScannerInfo device)
        {
            ErrorBox.Warn("Scan", "No scanner is selected.");
            return;
        }

        var request = new ScanRequest
        {
            DeviceId = device.Id,
            Dpi = SelectedDpi(),
            ColorMode = (ColorMode)(_colorBox.SelectedIndex switch { 1 => 2, 2 => 0, _ => 3 }),
            Source = (PaperSource)_sourceBox.SelectedIndex,
            Duplex = _duplexBox.Checked,
            PageSize = (PageSizePreset)_pageSizeBox.SelectedIndex,
        };

        _cts = new CancellationTokenSource();
        SetBusy(true, "Scanning…");
        var progress = new Progress<ScanProgress>(p => _statusLabel.Text = p.Message);

        try
        {
            List<string> files = await StaTask.Run(
                () => WiaScanner.Scan(request, _workDir, progress, _cts.Token));

            await AddScannedPagesAsync(files);
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Scan cancelled.";
        }
        catch (ScanException ex)
        {
            ErrorBox.Warn("Scan", ex.Message);
            _statusLabel.Text = "Scan failed.";
        }
        catch (Exception ex)
        {
            ErrorBox.Show("Scan failed", ex);
            _statusLabel.Text = "Scan failed.";
        }
        finally
        {
            EndOperation();
        }
    }

    private async Task ScanWithDialogAsync()
    {
        if (_busy)
            return;

        SetBusy(true, "Waiting for the Windows scan dialog…");
        IntPtr handle = Handle;
        int dpi = SelectedDpi();

        try
        {
            List<string> files = await StaTask.Run(
                () => WiaScanner.ScanWithWindowsDialog(_workDir, dpi, handle));

            if (files.Count == 0)
            {
                _statusLabel.Text = "Scan cancelled.";
                return;
            }

            await AddScannedPagesAsync(files);
        }
        catch (ScanException ex)
        {
            ErrorBox.Warn("Scan", ex.Message);
        }
        catch (Exception ex)
        {
            ErrorBox.Show("Scan failed", ex);
        }
        finally
        {
            EndOperation();
        }
    }

    // ====================================================================
    // Importing / binding
    // ====================================================================

    private Task ImportImagesAsync()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Import images",
            Multiselect = true,
            Filter = "Image files|*.png;*.jpg;*.jpeg;*.tif;*.tiff;*.bmp;*.gif|All files|*.*",
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return Task.CompletedTask;

        string[] files = dialog.FileNames;
        return RunPageJob("Importing images…", (progress, _) =>
        {
            var pages = new List<string>();
            for (int i = 0; i < files.Length; i++)
            {
                progress.Report($"Importing “{Path.GetFileName(files[i])}” ({i + 1} of {files.Length})…");
                pages.AddRange(ImageOps.ImportAsPages(files[i], _workDir));
            }

            return pages;
        });
    }

    private Task ImportPdfAsync()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Import PDF",
            Multiselect = true,
            Filter = "PDF documents (*.pdf)|*.pdf",
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return Task.CompletedTask;

        string[] files = dialog.FileNames;
        int dpi = SelectedDpi();

        return RunPageJob("Importing PDF pages…", (progress, token) =>
        {
            var pages = new List<string>();
            foreach (string file in files)
            {
                token.ThrowIfCancellationRequested();
                pages.AddRange(PdfRasterizer.ImportAsPages(file, _workDir, dpi, progress, token));
            }

            return pages;
        });
    }

    /// <summary>Shared plumbing for image / PDF import jobs.</summary>
    private async Task RunPageJob(
        string busyText,
        Func<IProgress<string>, CancellationToken, IReadOnlyList<string>> work)
    {
        if (_busy)
            return;

        _cts = new CancellationTokenSource();
        SetBusy(true, busyText);
        var progress = new Progress<string>(m => _statusLabel.Text = m);

        try
        {
            IReadOnlyList<string> pages = await Task.Run(() => work(progress, _cts.Token));

            if (pages.Count == 0)
            {
                _statusLabel.Text = "Nothing was added.";
                return;
            }

            AddPages(pages);
            _statusLabel.Text = $"Added {pages.Count} page(s). {_pageList.Items.Count} in document.";
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Import cancelled.";
        }
        catch (Exception ex)
        {
            ErrorBox.Show("Import failed", ex);
            _statusLabel.Text = "Import failed.";
        }
        finally
        {
            EndOperation();
        }
    }

    private async Task CombinePdfFilesAsync()
    {
        if (_busy)
            return;

        List<string> inputs;
        using (var open = new OpenFileDialog
        {
            Title = "Combine PDF files – select two or more, in order",
            Multiselect = true,
            Filter = "PDF documents (*.pdf)|*.pdf",
        })
        {
            if (open.ShowDialog(this) != DialogResult.OK)
                return;

            inputs = open.FileNames.ToList();
        }

        if (inputs.Count < 2 &&
            !ErrorBox.Confirm("Combine PDF files",
                "Only one file is selected. Combine anyway (it will just be copied)?"))
        {
            return;
        }

        // Let the user arrange the order before merging.
        inputs = FileOrderDialog.Arrange(this, inputs) ?? inputs;

        string target;
        using (var save = new SaveFileDialog
        {
            Title = "Save combined PDF",
            Filter = "PDF document (*.pdf)|*.pdf",
            DefaultExt = "pdf",
            AddExtension = true,
            FileName = $"Combined_{DateTime.Now:yyyy-MM-dd_HHmm}.pdf",
        })
        {
            if (save.ShowDialog(this) != DialogResult.OK)
                return;

            target = save.FileName;
        }

        _cts = new CancellationTokenSource();
        SetBusy(true, "Combining PDFs…");
        var progress = new Progress<string>(m => _statusLabel.Text = m);

        try
        {
            int pageCount = await Task.Run(
                () => PdfMerger.Merge(inputs, target, progress, _cts.Token));

            _statusLabel.Text = $"Combined {inputs.Count} files ({pageCount} pages): {target}";
            OfferOpen(target, $"Combined {inputs.Count} PDF(s) into {pageCount} pages:\n{target}");
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Combine cancelled.";
            Workspace.TryDeleteFile(target);
        }
        catch (Exception ex)
        {
            ErrorBox.Show("Could not combine the PDFs", ex);
            _statusLabel.Text = "Combine failed.";
        }
        finally
        {
            EndOperation();
        }
    }

    // ====================================================================
    // Saving
    // ====================================================================

    private async Task SaveAsync()
    {
        if (_busy)
            return;

        if (_pageList.Items.Count == 0)
        {
            ErrorBox.Warn("Save as PDF", "There are no pages yet. Scan or import something first.");
            return;
        }

        bool runOcr = _ocrBox.Checked;
        string language = (_languageBox.SelectedItem as LanguageOption)?.Code ?? "eng";

        if (runOcr && _languageBox.Items.Count == 0)
        {
            ErrorBox.Warn("Save as PDF",
                "No OCR language is installed. Use “Add language…”, or turn off " +
                "“Make searchable (run OCR)”.");
            return;
        }

        string target;
        using (var dialog = new SaveFileDialog
        {
            Title = "Save as PDF",
            Filter = "PDF document (*.pdf)|*.pdf",
            DefaultExt = "pdf",
            AddExtension = true,
            FileName = $"Scan_{DateTime.Now:yyyy-MM-dd_HHmm}.pdf",
        })
        {
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;

            target = dialog.FileName;
        }

        bool autoRotate = _autoRotateBox.Checked;
        List<string> pages = PagePaths().ToList();

        _cts = new CancellationTokenSource();
        SetBusy(true, runOcr ? "Running OCR…" : "Building PDF…");
        _progressBar.Style = ProgressBarStyle.Continuous;
        _progressBar.Maximum = Math.Max(1, pages.Count);
        _progressBar.Value = 0;

        try
        {
            if (runOcr && !TessdataManager.IsLanguageInstalled(language))
            {
                _statusLabel.Text = $"Downloading language pack “{language}”…";
                await Task.Run(() => TessdataManager.DownloadLanguage(language));
            }

            if (runOcr)
            {
                var progress = new Progress<OcrProgress>(p =>
                {
                    _statusLabel.Text = p.Message;
                    _progressBar.Value = Math.Min(p.Page, _progressBar.Maximum);
                });

                await Task.Run(() => OcrPdfBuilder.Build(
                    pages, target, language, autoRotate, progress, _cts.Token));
            }
            else
            {
                var progress = new Progress<string>(m => _statusLabel.Text = m);
                await Task.Run(() => ImagePdfWriter.Write(
                    pages, target, Workspace.SubFolder("jpg"), progress, _cts.Token));
            }

            _statusLabel.Text = "Saved: " + target;
            OfferOpen(target, $"Saved {pages.Count} page(s) to:\n{target}");
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Save cancelled.";
            Workspace.TryDeleteFile(target);
        }
        catch (Exception ex)
        {
            ErrorBox.Show("Could not save the PDF", ex);
            _statusLabel.Text = "Save failed.";
        }
        finally
        {
            _progressBar.Style = ProgressBarStyle.Marquee;
            EndOperation();
        }
    }

    private async Task AddLanguageAsync()
    {
        if (_busy)
            return;

        string? code = LanguagePrompt.Ask(this);
        if (string.IsNullOrWhiteSpace(code))
            return;

        code = code.Trim().ToLowerInvariant();

        SetBusy(true, $"Downloading language pack “{code}”…");
        try
        {
            await Task.Run(() => TessdataManager.DownloadLanguage(code));
            RefreshLanguageList();
            for (int i = 0; i < _languageBox.Items.Count; i++)
            {
                if (((LanguageOption)_languageBox.Items[i]!).Code.Equals(code, StringComparison.OrdinalIgnoreCase))
                {
                    _languageBox.SelectedIndex = i;
                    break;
                }
            }

            _statusLabel.Text = $"Language pack “{code}” installed.";
        }
        catch (Exception ex)
        {
            ErrorBox.Warn("Add language",
                $"Could not download the “{code}” language pack.\n\n{ex.Message}\n\n" +
                "Check the language code (for example: deu, fra, spa, chi_sim).");
        }
        finally
        {
            SetBusy(false, DefaultStatus());
        }
    }

    // ====================================================================
    // Page list operations
    // ====================================================================

    private void AddPages(IEnumerable<string> imagePaths)
    {
        _pageList.BeginUpdate();
        foreach (string path in imagePaths)
            AddPage(path);
        _pageList.EndUpdate();
        SelectLastPage();
    }

    /// <summary>
    /// Add freshly scanned pages. With "Add next scan to previous page" ticked, each
    /// scan's content is cropped and drawn onto the last page instead (one-shot).
    /// </summary>
    private async Task AddScannedPagesAsync(IReadOnlyList<string> files)
    {
        if (!_mergeBox.Checked || _pageList.Items.Count == 0)
        {
            AddPages(files);
            _statusLabel.Text = $"Scanned {files.Count} page(s). {_pageList.Items.Count} in document.";
            return;
        }

        _mergeBox.Checked = false; // applies to this one scan only

        ListViewItem target = _pageList.Items[^1];
        string targetPath = (string)target.Tag!;
        _statusLabel.Text = "Adding the scan to the previous page…";

        int merged = 0;
        var notMerged = new List<string>();
        try
        {
            await Task.Run(() =>
            {
                foreach (string file in files)
                {
                    if (PageCompositor.AppendContent(targetPath, file))
                    {
                        merged++;
                        Workspace.TryDeleteFile(file);
                    }
                    else
                    {
                        notMerged.Add(file); // looked blank – keep it as its own page
                    }
                }
            });
        }
        catch (Exception ex)
        {
            // Keep whatever wasn't merged as separate pages rather than losing the scan.
            notMerged = files.Where(System.IO.File.Exists).ToList();
            ErrorBox.Warn("Add to previous page",
                "Could not place the scan on the previous page, so it was added as a new page.\n\n" + ex.Message);
        }

        if (merged > 0)
            RefreshThumbnail(target);
        if (notMerged.Count > 0)
            AddPages(notMerged);

        if (merged > 0)
        {
            _pageList.SelectedItems.Clear();
            target.Selected = true;
            target.EnsureVisible();
            UpdatePreview();
        }

        _statusLabel.Text = merged > 0
            ? $"Added the scan to page {target.Index + 1}." +
              (notMerged.Count > 0 ? $" {notMerged.Count} blank-looking page(s) added separately." : string.Empty)
            : "The scan looked blank, so it was added as a new page.";
    }

    private void RefreshThumbnail(ListViewItem item)
    {
        // Swap in a fresh image key so the ListView reliably repaints.
        string newKey = Guid.NewGuid().ToString("N");
        using (Bitmap thumb = ImageOps.MakeThumbnail((string)item.Tag!, 116, 150))
            _thumbnails.Images.Add(newKey, thumb);
        item.ImageKey = newKey;
    }

    private void AddPage(string imagePath)
    {
        string key = Guid.NewGuid().ToString("N");
        using (Bitmap thumb = ImageOps.MakeThumbnail(imagePath, 116, 150))
            _thumbnails.Images.Add(key, thumb); // ImageList copies the bitmap bits

        _pageList.Items.Add(new ListViewItem { ImageKey = key, Tag = imagePath });
        RenumberPages();
    }

    private void RenumberPages()
    {
        for (int i = 0; i < _pageList.Items.Count; i++)
            _pageList.Items[i].Text = $"Page {i + 1}";
        _pageCountLabel.Text = _pageList.Items.Count switch
        {
            0 => string.Empty,
            1 => "1 page",
            var n => $"{n} pages",
        };
        UpdateEnabledState();
    }

    private void UpdatePreview()
    {
        Image? old = _preview.Image;

        if (_pageList.SelectedItems.Count == 0)
        {
            _preview.Image = null;
            old?.Dispose();
            _preview.Invalidate();
            return;
        }

        string path = (string)_pageList.SelectedItems[0].Tag!;
        try
        {
            _preview.Image = ImageOps.LoadForPreview(path);
        }
        catch
        {
            _preview.Image = null;
        }

        old?.Dispose();
        _preview.Invalidate();
    }

    private void PageListKeyDown(object? sender, KeyEventArgs e)
    {
        if (_busy)
            return;

        switch (e.KeyCode)
        {
            case Keys.Delete:
                DeleteSelected();
                e.Handled = true;
                break;
            case Keys.A when e.Control:
                foreach (ListViewItem item in _pageList.Items)
                    item.Selected = true;
                e.Handled = true;
                break;
        }
    }

    private void PageListDragDrop(object? sender, DragEventArgs e)
    {
        if (_busy || e.Data is null || !e.Data.GetDataPresent(typeof(ListViewItem)))
            return;

        var dragged = (ListViewItem)e.Data.GetData(typeof(ListViewItem))!;
        Point p = _pageList.PointToClient(new Point(e.X, e.Y));
        ListViewItem? targetItem = _pageList.GetItemAt(p.X, p.Y);
        int targetIndex = targetItem?.Index ?? _pageList.Items.Count - 1;

        if (dragged.Index == targetIndex)
            return;

        _pageList.BeginUpdate();
        _pageList.Items.RemoveAt(dragged.Index);
        _pageList.Items.Insert(Math.Clamp(targetIndex, 0, _pageList.Items.Count), dragged);
        _pageList.EndUpdate();

        dragged.Selected = true;
        RenumberPages();
        UpdatePreview();
    }

    private void RotateSelected(RotateFlipType how)
    {
        if (_busy || _pageList.SelectedItems.Count == 0)
            return;

        _pageList.BeginUpdate();
        foreach (ListViewItem item in _pageList.SelectedItems)
        {
            string path = (string)item.Tag!;
            try
            {
                ImageOps.Rotate(path, how);
                RefreshThumbnail(item);
            }
            catch (Exception ex)
            {
                ErrorBox.Warn("Rotate", ex.Message);
            }
        }

        _pageList.EndUpdate();
        UpdatePreview();
    }

    private void MoveSelected(int delta)
    {
        if (_busy || _pageList.SelectedItems.Count != 1)
            return;

        int index = _pageList.SelectedIndices[0];
        int newIndex = index + delta;
        if (newIndex < 0 || newIndex >= _pageList.Items.Count)
            return;

        _pageList.BeginUpdate();
        ListViewItem item = _pageList.Items[index];
        _pageList.Items.RemoveAt(index);
        _pageList.Items.Insert(newIndex, item);
        _pageList.EndUpdate();

        item.Selected = true;
        item.EnsureVisible();
        RenumberPages();
    }

    private void DeleteSelected()
    {
        if (_busy || _pageList.SelectedItems.Count == 0)
            return;

        foreach (ListViewItem item in _pageList.SelectedItems.Cast<ListViewItem>().ToList())
        {
            _pageList.Items.Remove(item);
            Workspace.TryDeleteFile((string)item.Tag!);
        }

        RenumberPages();
        UpdatePreview();
        _statusLabel.Text = $"{_pageList.Items.Count} page(s) in document.";
    }

    private void ClearPages()
    {
        if (_busy || _pageList.Items.Count == 0)
            return;

        if (!ErrorBox.Confirm("Clear all", "Remove all pages from the document?"))
            return;

        foreach (string path in PagePaths().ToList())
            Workspace.TryDeleteFile(path);

        _pageList.Items.Clear();
        _thumbnails.Images.Clear();
        RenumberPages();
        UpdatePreview();
        _statusLabel.Text = DefaultStatus();
    }

    // ====================================================================
    // Helpers
    // ====================================================================

    private void OfferOpen(string path, string message) =>
        SaveCompleteDialog.Show(this, path, message);

    private void ShowAbout() =>
        ErrorBox.Info("About PDF Scanner",
            "PDF Scanner\n\n" +
            "Scan documents and combine them into a searchable (OCR) PDF.\n" +
            "Scanning: Windows Image Acquisition (WIA)\n" +
            "OCR: Tesseract  •  PDF: PdfSharp  •  PDF rendering: PDFium\n");

    private IEnumerable<string> PagePaths() =>
        _pageList.Items.Cast<ListViewItem>().Select(i => (string)i.Tag!);

    private int SelectedDpi() => _dpiBox.SelectedIndex switch
    {
        0 => 150,
        1 => 200,
        3 => 400,
        4 => 600,
        _ => 300,
    };

    private void SelectLastPage()
    {
        if (_pageList.Items.Count == 0)
            return;

        _pageList.SelectedItems.Clear();
        ListViewItem last = _pageList.Items[^1];
        last.Selected = true;
        last.EnsureVisible();
    }

    private void SyncOcrControls()
    {
        bool ocr = _ocrBox.Checked;
        bool hasLanguages = _languageBox.Items.Count > 0;
        _languageLabel.Enabled = ocr;
        _languageBox.Enabled = ocr && hasLanguages && !_busy;
        _addLanguage.Enabled = ocr && !_busy;
        _autoRotateBox.Enabled = ocr;
    }

    private static string DisplayName(string code) =>
        LanguageNames.TryGetValue(code, out string? name) ? $"{name} ({code})" : code;

    private string DefaultStatus() =>
        _pageList.Items.Count == 0
            ? "Ready. Scan a document, or import images / PDFs to begin."
            : $"{_pageList.Items.Count} page(s) in document.";

    private void UpdateEnabledState()
    {
        bool hasScanner = _scannerBox.Items.Count > 0;
        bool hasPages = _pageList.Items.Count > 0;

        _scanButton.Enabled = hasScanner && !_busy;
        _saveButton.Enabled = hasPages && !_busy;
        _rotateLeft.Enabled = _rotateRight.Enabled = _deletePage.Enabled =
            _moveUp.Enabled = _moveDown.Enabled = _clearPages.Enabled = hasPages && !_busy;
    }

    private void SetBusy(bool busy, string? status = null)
    {
        _busy = busy;
        _progressBar.Visible = busy;
        _cancelStripButton.Visible = busy && _cts is not null;
        UseWaitCursor = busy;

        _menu.Enabled = !busy;
        _toolbar.Enabled = !busy;
        _pageList.Enabled = !busy;
        _pageOps.Enabled = !busy;
        _bottomBar.Enabled = !busy;

        if (status is not null)
            _statusLabel.Text = status;

        if (!busy)
        {
            UpdateEnabledState();
            SyncOcrControls();
        }

        _statusStrip.Refresh();
    }

    private void EndOperation()
    {
        _cts?.Dispose();
        _cts = null;
        _progressBar.Value = 0;
        SetBusy(false);
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (_busy)
        {
            if (!ErrorBox.Confirm("PDF Scanner", "A task is still running. Quit anyway?"))
            {
                e.Cancel = true;
                return;
            }

            _cts?.Cancel();
        }

        _preview.Image?.Dispose();
    }

    // ====================================================================
    // Control factories & styling
    // ====================================================================

    private static ComboBox DropList(string[] items, int selected, int width)
    {
        var box = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = width,
            DropDownWidth = Math.Max(width, 260),
            FlatStyle = FlatStyle.Standard,
        };
        box.Items.AddRange(items);
        if (selected >= 0 && selected < items.Length)
            box.SelectedIndex = selected;
        return box;
    }

    private Control Field(string caption, Control input, int width)
    {
        input.Width = width;
        var host = new Panel { Width = width, Height = 46, Margin = new Padding(0, 0, 16, 0) };

        var label = new Label
        {
            Text = caption,
            Dock = DockStyle.Top,
            Height = 17,
            ForeColor = SubtleText,
            Font = _labelFont,
        };
        input.Dock = DockStyle.Top;

        host.Controls.Add(input);
        host.Controls.Add(label);
        return host;
    }

    private Control SectionHeader(string text, out Label rightLabel)
    {
        var panel = new Panel { Dock = DockStyle.Top, Height = 34, BackColor = HeaderBack };

        var title = new Label
        {
            Text = text,
            Dock = DockStyle.Left,
            Width = 220,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(12, 0, 0, 0),
            Font = _headerFont,
        };
        rightLabel = new Label
        {
            Dock = DockStyle.Right,
            Width = 160,
            TextAlign = ContentAlignment.MiddleRight,
            Padding = new Padding(0, 0, 12, 0),
            ForeColor = SubtleText,
            Font = _labelFont,
        };

        panel.Controls.Add(title);
        panel.Controls.Add(rightLabel);
        panel.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = LineColor });
        return panel;
    }

    // The accent (primary) action button - a filled rectangle. WinForms cannot
    // render a native accent button, so this one is custom-drawn; everything
    // else uses the real OS button control (FlatStyle.System) so it matches the
    // rest of Windows exactly.
    private Button PrimaryButton(string text)
    {
        var b = new Button
        {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlatStyle = FlatStyle.Flat,
            BackColor = Accent,
            ForeColor = Color.White,
            Padding = new Padding(18, 7, 18, 7),
            Margin = new Padding(0, 0, 8, 0),
            MinimumSize = new Size(96, 30),
            UseVisualStyleBackColor = false,
        };
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.MouseOverBackColor = AccentHover;
        b.FlatAppearance.MouseDownBackColor = AccentDown;
        b.EnabledChanged += (_, _) =>
        {
            b.BackColor = b.Enabled ? Accent : DisabledBack;
            b.ForeColor = b.Enabled ? Color.White : DisabledText;
        };
        return b;
    }

    // Native themed Windows buttons (default FlatStyle + visual styles) so they
    // match the rest of the OS. Only sizing / spacing is customised.
    private static Button SecondaryButton(string text) => new()
    {
        Text = text,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Margin = new Padding(0, 0, 8, 0),
        MinimumSize = new Size(94, 30),
        Padding = new Padding(10, 0, 10, 0),
        UseVisualStyleBackColor = true,
    };

    private Button IconButton(Image image, string tooltip)
    {
        var b = new Button
        {
            Image = image,
            ImageAlign = ContentAlignment.MiddleCenter,
            AutoSize = false,
            Size = new Size(28, 24),
            Margin = new Padding(0),
            TabStop = false,
            UseVisualStyleBackColor = true,
        };
        _toolTip.SetToolTip(b, tooltip);
        return b;
    }

    private static Button OpButton(string text, Action onClick)
    {
        var b = new Button
        {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 0, 6, 4),
            MinimumSize = new Size(0, 28),
            Padding = new Padding(8, 0, 8, 0),
            UseVisualStyleBackColor = true,
        };
        b.Click += (_, _) => onClick();
        return b;
    }

    /// <summary>A crisp 16&#215;16 circular-arrow glyph for the refresh button.</summary>
    private static Image MakeRefreshIcon()
    {
        var bmp = new Bitmap(16, 16, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        Color ink = Color.FromArgb(64, 68, 78);
        const float cx = 8f, cy = 8f, r = 4.6f;
        var rect = new RectangleF(cx - r, cy - r, r * 2, r * 2);

        const float startDeg = 315f, sweepDeg = 255f;
        using (var pen = new Pen(ink, 1.7f) { StartCap = System.Drawing.Drawing2D.LineCap.Round })
            g.DrawArc(pen, rect, startDeg, sweepDeg);

        // filled triangular arrowhead at the end of the arc, along its tangent
        double a = (startDeg + sweepDeg) * Math.PI / 180.0;
        float ex = cx + r * (float)Math.Cos(a);
        float ey = cy + r * (float)Math.Sin(a);
        float tx = -(float)Math.Sin(a), ty = (float)Math.Cos(a); // clockwise tangent (y-down)
        float nx = -ty, ny = tx;
        const float len = 4.6f, half = 2.5f;
        var tip = new PointF(ex + tx * len * 0.6f, ey + ty * len * 0.6f);
        var back1 = new PointF(ex - tx * len * 0.4f + nx * half, ey - ty * len * 0.4f + ny * half);
        var back2 = new PointF(ex - tx * len * 0.4f - nx * half, ey - ty * len * 0.4f - ny * half);
        using (var brush = new SolidBrush(ink))
            g.FillPolygon(brush, new[] { tip, back1, back2 });

        return bmp;
    }

    private sealed record LanguageOption(string Code, string Label)
    {
        public override string ToString() => Label;
    }
}
