# Window layout

```
┌─ PDF Scanner ─────────────────────────────────────────────────────────────┐
│ File   Help                                                               │
│ Scanner [HP Smart Tank 580-590 ▾][⟳]  Mode [Colour ▾]  Resolution [300▾] │
│ Source [Auto ▾] [□ Duplex]  Page size [Auto ▾]                            │
│ [ Scan ] [ Scan with Windows dialog… ] │ [ Import images… ] [ Import PDF… ]│
├──────────────────────────┬───────────────────────────────────────────────┤
│ Pages                3 pg│ Preview                                       │
│ ┌──────┐ ┌──────┐        │                                               │
│ │ pg 1 │ │ pg 2 │        │        ┌───────────────────────┐              │
│ └──────┘ └──────┘        │        │                       │              │
│ ┌──────┐                 │        │   (selected page,     │              │
│ │ pg 3 │ (selected)       │        │    zoom to fit)       │              │
│ └──────┘                 │        │                       │              │
│                          │        └───────────────────────┘              │
│ [Rotate ↺][Rotate ↻][Move up][Move down]                                 │
│ [Delete][Clear all]      │                                               │
├──────────────────────────┴───────────────────────────────────────────────┤
│ [✔ Make searchable (run OCR)]  OCR language: [English (eng) ▾]            │
│ [Add language…]         [✔ Auto-rotate pages]        [ Save as PDF… ]     │
├──────────────────────────────────────────────────────────────────────────┤
│ 3 page(s) in document.                                  [▓▓▓▓░░░░][Cancel]│
└──────────────────────────────────────────────────────────────────────────┘
```

The **File** menu also has **Combine PDF Files…** – a lossless merge of whole
PDFs (no OCR, no re-rendering) with a reorder step, for when you just want to
staple finished PDFs together rather than rescan them.

## Typical flow

1. Put a page on the glass (or a stack in the feeder).
2. Pick colour mode / resolution / source, then click **Scan**.
   Repeat to add more pages, or **Import images…** to add existing files.
3. Reorder / rotate / delete pages as needed using the toolbar under *Pages*.
4. Leave **Make searchable (run OCR)** ticked, choose the OCR language, and
   click **Save as PDF…**.
5. The status bar shows OCR progress; when it finishes you are offered to open
   the PDF.

## Headless smoke test

```
> PdfScanner.exe --self-test
Working folder: ...\PdfScanner_selftest_xxxxxxxx
Tesseract data: ...\AppData\Local\PdfScanner\tessdata
Languages installed: eng
OCR result: The quick brown fox jumps over the lazy dog 0123456789
Recognised 5/5 key words.
Searchable PDF: 11799 bytes  ...\searchable.pdf
Image-only PDF: 27397 bytes  ...\image-only.pdf
SELF-TEST PASSED
```
