using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace PdfScanner.Pdf;

/// <summary>
/// Losslessly combines existing PDF files into one – the original pages are
/// copied through untouched (no rasterisation, no OCR). Use this to "bind"
/// several finished PDFs together.
/// </summary>
public static class PdfMerger
{
    public static int Merge(
        IReadOnlyList<string> inputPdfPaths,
        string outputPdfPath,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        if (inputPdfPaths.Count == 0)
            throw new InvalidOperationException("Select at least one PDF to combine.");

        using var output = new PdfDocument();
        output.Info.Title = Path.GetFileNameWithoutExtension(outputPdfPath);
        output.Info.Creator = "PDF Scanner";

        int totalPages = 0;

        for (int i = 0; i < inputPdfPaths.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string path = inputPdfPaths[i];
            progress?.Report($"Adding “{Path.GetFileName(path)}” ({i + 1} of {inputPdfPaths.Count})…");

            PdfDocument input;
            try
            {
                input = PdfReader.Open(path, PdfDocumentOpenMode.Import);
            }
            catch (PdfReaderException ex)
            {
                throw new InvalidOperationException(
                    $"“{Path.GetFileName(path)}” could not be opened – it may be encrypted or damaged.", ex);
            }

            using (input)
            {
                for (int p = 0; p < input.PageCount; p++)
                {
                    output.AddPage(input.Pages[p]);
                    totalPages++;
                }
            }
        }

        if (totalPages == 0)
            throw new InvalidOperationException("The selected PDFs contain no pages.");

        output.Save(outputPdfPath);
        progress?.Report("Finished.");
        return totalPages;
    }
}
