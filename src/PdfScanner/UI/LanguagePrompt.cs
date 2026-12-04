using System;
using System.Drawing;
using System.Windows.Forms;

namespace PdfScanner.UI;

/// <summary>A tiny modal prompt for a Tesseract language code.</summary>
internal static class LanguagePrompt
{
    private static readonly (string Code, string Name)[] Common =
    {
        ("eng", "English"),
        ("deu", "German"),
        ("fra", "French"),
        ("spa", "Spanish"),
        ("ita", "Italian"),
        ("por", "Portuguese"),
        ("nld", "Dutch"),
        ("rus", "Russian"),
        ("pol", "Polish"),
        ("ukr", "Ukrainian"),
        ("ces", "Czech"),
        ("swe", "Swedish"),
        ("dan", "Danish"),
        ("nor", "Norwegian"),
        ("fin", "Finnish"),
        ("tur", "Turkish"),
        ("ell", "Greek"),
        ("ara", "Arabic"),
        ("heb", "Hebrew"),
        ("hin", "Hindi"),
        ("jpn", "Japanese"),
        ("kor", "Korean"),
        ("chi_sim", "Chinese (Simplified)"),
        ("chi_tra", "Chinese (Traditional)"),
    };

    public static string? Ask(IWin32Window owner)
    {
        using var form = new Form
        {
            Text = "Add OCR language",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            ClientSize = new Size(360, 150),
        };

        var info = new Label
        {
            Text = "Pick a language, or type a Tesseract language code.\n" +
                   "Packs are downloaded from the tessdata_fast repository.",
            AutoSize = false,
            Bounds = new Rectangle(12, 10, 336, 40),
        };

        var combo = new ComboBox
        {
            Bounds = new Rectangle(12, 56, 336, 24),
            DropDownStyle = ComboBoxStyle.DropDown,
            AutoCompleteMode = AutoCompleteMode.SuggestAppend,
            AutoCompleteSource = AutoCompleteSource.ListItems,
        };
        foreach ((string code, string name) in Common)
            combo.Items.Add($"{code}  –  {name}");

        var ok = new Button
        {
            Text = "Download",
            DialogResult = DialogResult.OK,
            Bounds = new Rectangle(174, 104, 84, 30),
        };
        var cancel = new Button
        {
            Text = "Cancel",
            DialogResult = DialogResult.Cancel,
            Bounds = new Rectangle(264, 104, 84, 30),
        };

        form.Controls.AddRange(new Control[] { info, combo, ok, cancel });
        form.AcceptButton = ok;
        form.CancelButton = cancel;

        if (form.ShowDialog(owner) != DialogResult.OK)
            return null;

        string text = combo.Text.Trim();
        int separator = text.IndexOf(' ');
        if (separator > 0)
            text = text[..separator];

        return string.IsNullOrWhiteSpace(text) ? null : text;
    }
}
