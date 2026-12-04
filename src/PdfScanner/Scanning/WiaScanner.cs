using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using PdfScanner.Imaging;

namespace PdfScanner.Scanning;

/// <summary>
/// Talks to the scanner through the WIA (Windows Image Acquisition) automation
/// layer via COM late binding, so no interop assembly / type library import is
/// needed. All members must be called from an STA thread.
/// </summary>
public static class WiaScanner
{
    // ---- WiaImgFmt_* GUIDs -------------------------------------------------
    private const string FormatBmp = "{B96B3CAB-0728-11D3-9D7B-0000F81EF32E}";
    private const string FormatPng = "{B96B3CAF-0728-11D3-9D7B-0000F81EF32E}";
    private const string FormatJpeg = "{B96B3CAE-0728-11D3-9D7B-0000F81EF32E}";

    // ---- WIA property IDs -------------------------------------------------
    private const int WIA_DIP_DEV_NAME = 7;

    private const int WIA_DPS_DOCUMENT_HANDLING_SELECT = 3088;
    private const int WIA_DPS_DOCUMENT_HANDLING_STATUS = 3087;
    private const int WIA_DPS_DOCUMENT_HANDLING_CAPABILITIES = 3086;
    private const int WIA_DPS_PAGES = 3096;

    private const int WIA_IPS_XRES = 6147;
    private const int WIA_IPS_YRES = 6148;
    private const int WIA_IPS_XPOS = 6149;
    private const int WIA_IPS_YPOS = 6150;
    private const int WIA_IPS_XEXTENT = 6151;
    private const int WIA_IPS_YEXTENT = 6152;
    private const int WIA_IPS_BRIGHTNESS = 6154;
    private const int WIA_IPS_CONTRAST = 6155;
    private const int WIA_IPA_DATATYPE = 4103;
    private const int WIA_IPA_DEPTH = 4104;

    // ---- DOCUMENT_HANDLING_SELECT flags --------------------------------
    private const int FEEDER = 0x001;
    private const int FLATBED = 0x002;
    private const int DUPLEX = 0x004;

    // ---- DOCUMENT_HANDLING_STATUS flags --------------------------------
    private const int FEED_READY = 0x001;

    // ---- DOCUMENT_HANDLING_CAPABILITIES flags --------------------------
    private const int FEEDER_CAP = 0x001;
    private const int FLATBED_CAP = 0x002;
    private const int DUPLEX_CAP = 0x004;

    // ---- WIA data types -------------------------------------------------
    private const int DATATYPE_THRESHOLD = 0;
    private const int DATATYPE_GRAYSCALE = 2;
    private const int DATATYPE_COLOR = 3;

    // ---- HRESULTs -----------------------------------------------------
    private const uint WIA_ERROR_GENERAL = 0x80210001;
    private const uint WIA_ERROR_PAPER_JAM = 0x80210002;
    private const uint WIA_ERROR_PAPER_EMPTY = 0x80210003;
    private const uint WIA_ERROR_PAPER_PROBLEM = 0x80210004;
    private const uint WIA_ERROR_OFFLINE = 0x80210005;
    private const uint WIA_ERROR_BUSY = 0x80210006;
    private const uint WIA_ERROR_WARMING_UP = 0x80210007;
    private const uint WIA_ERROR_USER_INTERVENTION = 0x80210008;
    private const uint WIA_ERROR_ITEM_DELETED = 0x80210009;
    private const uint WIA_ERROR_DEVICE_COMMUNICATION = 0x8021000A;
    private const uint WIA_ERROR_INVALID_COMMAND = 0x8021000B;
    private const uint WIA_ERROR_INCORRECT_HARDWARE_SETTING = 0x8021000C;
    private const uint WIA_ERROR_DEVICE_LOCKED = 0x8021000D;
    private const uint WIA_ERROR_EXCEPTION_IN_DRIVER = 0x8021000E;
    private const uint WIA_ERROR_INVALID_DRIVER_RESPONSE = 0x8021000F;
    private const uint WIA_S_NO_DEVICE_AVAILABLE = 0x80210015;
    private const uint WIA_ERROR_COVER_OPEN = 0x80210016;

    private const int SCANNER_DEVICE_TYPE = 1;

    // =====================================================================

    public static List<ScannerInfo> ListScanners()
    {
        var result = new List<ScannerInfo>();
        dynamic manager = CreateCom("WIA.DeviceManager");
        try
        {
            dynamic infos = manager.DeviceInfos;
            int count = infos.Count;
            for (int i = 1; i <= count; i++)
            {
                dynamic info = infos[i];
                try
                {
                    if ((int)info.Type != SCANNER_DEVICE_TYPE)
                        continue;

                    string id = info.DeviceID;
                    string name = ReadPropertyString(info.Properties, WIA_DIP_DEV_NAME) ?? id;
                    result.Add(new ScannerInfo { Id = id, Name = name });
                }
                catch
                {
                    // skip a device that will not describe itself
                }
            }
        }
        finally
        {
            Release(manager);
        }

        return result;
    }

    /// <summary>
    /// Scan one or more pages using explicit settings (no driver UI). Returns the
    /// paths of the captured PNG files, in order.
    /// </summary>
    public static List<string> Scan(
        ScanRequest request,
        string outputDir,
        IProgress<ScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(outputDir);

        dynamic manager = CreateCom("WIA.DeviceManager");
        dynamic? device = null;
        try
        {
            dynamic info = FindDevice(manager, request.DeviceId)
                ?? throw new ScanException(
                    "No scanner was found. Connect a scanner, turn it on, and try again.");

            try
            {
                device = info.Connect();
            }
            catch (COMException ex)
            {
                throw Translate(ex, "connect to the scanner");
            }

            dynamic item = device.Items[1];

            bool usingFeeder = ConfigureSource(device, request);
            ConfigureItem(item.Properties, request);

            var files = new List<string>();
            int pageNumber = 0;

            while (!cancellationToken.IsCancellationRequested)
            {
                progress?.Report(new ScanProgress
                {
                    PagesCaptured = pageNumber,
                    Message = usingFeeder
                        ? $"Scanning page {pageNumber + 1} from the feeder…"
                        : "Scanning…",
                });

                dynamic imageFile;
                try
                {
                    imageFile = item.Transfer(FormatBmp);
                }
                catch (COMException ex) when (HResult(ex) == WIA_ERROR_PAPER_EMPTY)
                {
                    break; // feeder exhausted (normal end of an ADF batch)
                }
                catch (COMException ex)
                {
                    if (files.Count > 0)
                        break; // keep the pages we already have

                    throw Translate(ex, "scan the page");
                }

                string rawBmp = Path.Combine(outputDir, $"raw_{Guid.NewGuid():N}.bmp");
                try
                {
                    imageFile.SaveFile(rawBmp);
                }
                finally
                {
                    Release(imageFile);
                }

                pageNumber++;
                string png = Path.Combine(
                    outputDir,
                    $"page_{DateTime.Now:yyyyMMdd_HHmmss}_{pageNumber:D3}_{Guid.NewGuid():N}.png");
                ImageOps.ReencodeAsPng(rawBmp, png, request.Dpi);
                Workspace_TryDelete(rawBmp);
                files.Add(png);

                progress?.Report(new ScanProgress
                {
                    PagesCaptured = pageNumber,
                    Message = $"Captured {pageNumber} page(s).",
                });

                if (!usingFeeder || pageNumber >= request.MaxPages)
                    break;
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (files.Count == 0)
            {
                throw new ScanException(usingFeeder
                    ? "The document feeder was empty."
                    : "No page was captured. Place a document on the glass and try again.");
            }

            return files;
        }
        finally
        {
            if (device is not null)
                Release(device);
            Release(manager);
        }
    }

    /// <summary>
    /// Scan a single page using the built-in Windows scan dialog (WIA CommonDialog).
    /// Returns an empty list if the user cancels.
    /// </summary>
    public static List<string> ScanWithWindowsDialog(
        string outputDir,
        int assumedDpi,
        IntPtr ownerHandle)
    {
        Directory.CreateDirectory(outputDir);

        dynamic dialog = CreateCom("WIA.CommonDialog");
        dynamic? imageFile;
        try
        {
            imageFile = dialog.ShowAcquireImage(
                SCANNER_DEVICE_TYPE, // DeviceType
                0,                   // Intent = unspecified
                0,                   // Bias = unspecified
                FormatBmp,           // FormatID
                false,               // AlwaysSelectDevice
                true,                // UseCommonUI
                false);              // CancelError -> returns null on cancel
        }
        catch (COMException ex) when (HResult(ex) == WIA_S_NO_DEVICE_AVAILABLE)
        {
            throw new ScanException("No scanner is available.", ex);
        }
        catch (COMException ex)
        {
            throw Translate(ex, "scan the page");
        }
        finally
        {
            Release(dialog);
        }

        if (imageFile is null)
            return new List<string>(); // cancelled

        string rawBmp = Path.Combine(outputDir, $"raw_{Guid.NewGuid():N}.bmp");
        try
        {
            imageFile.SaveFile(rawBmp);
        }
        finally
        {
            Release(imageFile);
        }

        string png = Path.Combine(
            outputDir,
            $"page_{DateTime.Now:yyyyMMdd_HHmmss}_dlg_{Guid.NewGuid():N}.png");
        ImageOps.ReencodeAsPng(rawBmp, png, assumedDpi);
        Workspace_TryDelete(rawBmp);

        return new List<string> { png };
    }

    // =====================================================================
    // Configuration helpers
    // =====================================================================

    private static bool ConfigureSource(dynamic device, ScanRequest request)
    {
        dynamic props = device.Properties;

        int caps = ReadPropertyInt(props, WIA_DPS_DOCUMENT_HANDLING_CAPABILITIES) ?? 0;
        int status = ReadPropertyInt(props, WIA_DPS_DOCUMENT_HANDLING_STATUS) ?? 0;

        bool hasFeeder = (caps & FEEDER_CAP) != 0;
        bool hasFlatbed = (caps & FLATBED_CAP) != 0;
        bool feederLoaded = (status & FEED_READY) != 0;

        bool useFeeder = request.Source switch
        {
            PaperSource.Feeder => hasFeeder,
            PaperSource.Flatbed => false,
            _ => hasFeeder && (feederLoaded || !hasFlatbed),
        };

        if (useFeeder)
        {
            int select = FEEDER;
            if (request.Duplex && (caps & DUPLEX_CAP) != 0)
                select |= DUPLEX;

            TrySetProperty(props, WIA_DPS_DOCUMENT_HANDLING_SELECT, select);
            // One page per Transfer(); we loop until the feeder reports empty.
            TrySetProperty(props, WIA_DPS_PAGES, 1);
            return true;
        }

        if (hasFlatbed)
            TrySetProperty(props, WIA_DPS_DOCUMENT_HANDLING_SELECT, FLATBED);

        return false;
    }

    private static void ConfigureItem(dynamic itemProps, ScanRequest request)
    {
        int dataType = request.ColorMode switch
        {
            ColorMode.Color => DATATYPE_COLOR,
            ColorMode.Grayscale => DATATYPE_GRAYSCALE,
            _ => DATATYPE_THRESHOLD,
        };
        int depth = request.ColorMode switch
        {
            ColorMode.Color => 24,
            ColorMode.Grayscale => 8,
            _ => 1,
        };

        // Order matters: data type, then resolution, then extents.
        TrySetProperty(itemProps, WIA_IPA_DATATYPE, dataType);
        TrySetProperty(itemProps, WIA_IPA_DEPTH, depth);

        TrySetProperty(itemProps, WIA_IPS_XRES, request.Dpi);
        TrySetProperty(itemProps, WIA_IPS_YRES, request.Dpi);
        TrySetProperty(itemProps, WIA_IPS_XPOS, 0);
        TrySetProperty(itemProps, WIA_IPS_YPOS, 0);

        (double widthIn, double heightIn)? size = request.PageSize switch
        {
            PageSizePreset.Letter => (8.5, 11.0),
            PageSizePreset.Legal => (8.5, 14.0),
            PageSizePreset.A4 => (8.27, 11.69),
            _ => null,
        };

        if (size is { } s)
        {
            TrySetProperty(itemProps, WIA_IPS_XEXTENT, (int)Math.Round(s.widthIn * request.Dpi));
            TrySetProperty(itemProps, WIA_IPS_YEXTENT, (int)Math.Round(s.heightIn * request.Dpi));
        }
        else
        {
            // Auto: ask for the largest area the device supports at this resolution.
            SetPropertyToMax(itemProps, WIA_IPS_XEXTENT);
            SetPropertyToMax(itemProps, WIA_IPS_YEXTENT);
        }

        if (request.Brightness != 0)
            TrySetProperty(itemProps, WIA_IPS_BRIGHTNESS, Math.Clamp(request.Brightness, -1000, 1000));
        if (request.Contrast != 0)
            TrySetProperty(itemProps, WIA_IPS_CONTRAST, Math.Clamp(request.Contrast, -1000, 1000));
    }

    // =====================================================================
    // COM / property plumbing
    // =====================================================================

    private static dynamic CreateCom(string progId)
    {
        Type? type = Type.GetTypeFromProgID(progId, throwOnError: false);
        if (type is null)
        {
            throw new ScanException(
                "Windows Image Acquisition is not available on this computer " +
                $"(cannot create '{progId}'). Make sure the 'Windows Image Acquisition (WIA)' " +
                "service is running.");
        }

        return Activator.CreateInstance(type)
               ?? throw new ScanException($"Could not start Windows Image Acquisition ('{progId}').");
    }

    private static dynamic? FindDevice(dynamic manager, string? deviceId)
    {
        dynamic infos = manager.DeviceInfos;
        int count = infos.Count;
        dynamic? firstScanner = null;

        for (int i = 1; i <= count; i++)
        {
            dynamic info = infos[i];
            try
            {
                if ((int)info.Type != SCANNER_DEVICE_TYPE)
                    continue;

                if (deviceId is not null &&
                    string.Equals((string)info.DeviceID, deviceId, StringComparison.OrdinalIgnoreCase))
                {
                    return info;
                }

                firstScanner ??= info;
            }
            catch
            {
                // ignore an undescribable device
            }
        }

        return firstScanner;
    }

    private static dynamic? FindProperty(dynamic properties, int propertyId)
    {
        int count = properties.Count;
        for (int i = 1; i <= count; i++)
        {
            dynamic p = properties[i];
            int id;
            try
            {
                id = (int)p.PropertyID;
            }
            catch
            {
                continue;
            }

            if (id == propertyId)
                return p;
        }

        return null;
    }

    private static string? ReadPropertyString(dynamic properties, int propertyId)
    {
        dynamic? p = FindProperty(properties, propertyId);
        if (p is null)
            return null;

        try
        {
            return Convert.ToString((object)p.Value);
        }
        catch
        {
            return null;
        }
    }

    private static int? ReadPropertyInt(dynamic properties, int propertyId)
    {
        dynamic? p = FindProperty(properties, propertyId);
        if (p is null)
            return null;

        try
        {
            return Convert.ToInt32((object)p.Value);
        }
        catch
        {
            return null;
        }
    }

    private static void TrySetProperty(dynamic properties, int propertyId, object value)
    {
        dynamic? p = FindProperty(properties, propertyId);
        if (p is null)
            return;

        try
        {
            if ((bool)p.IsReadOnly)
                return;
        }
        catch
        {
            // some drivers do not expose IsReadOnly – just try to set it
        }

        try
        {
            p.Value = value;
            return;
        }
        catch
        {
            // fall through and try to clamp
        }

        try
        {
            double min = Convert.ToDouble((object)p.SubTypeMin);
            double max = Convert.ToDouble((object)p.SubTypeMax);
            double clamped = Math.Clamp(Convert.ToDouble(value), min, max);
            p.Value = (int)Math.Round(clamped);
        }
        catch
        {
            // give up on this one property; the scan can still proceed
        }
    }

    private static void SetPropertyToMax(dynamic properties, int propertyId)
    {
        dynamic? p = FindProperty(properties, propertyId);
        if (p is null)
            return;

        try
        {
            object max = p.SubTypeMax;
            p.Value = Convert.ToInt32(max);
        }
        catch
        {
            // leave at default
        }
    }

    private static uint HResult(COMException ex) => unchecked((uint)ex.HResult);

    private static ScanException Translate(COMException ex, string action)
    {
        string reason = HResult(ex) switch
        {
            WIA_ERROR_PAPER_EMPTY => "the feeder is empty",
            WIA_ERROR_PAPER_JAM => "there is a paper jam",
            WIA_ERROR_PAPER_PROBLEM => "there is a problem with the paper",
            WIA_ERROR_OFFLINE => "the scanner is offline or switched off",
            WIA_ERROR_BUSY => "the scanner is busy with another job",
            WIA_ERROR_WARMING_UP => "the scanner is still warming up",
            WIA_ERROR_USER_INTERVENTION => "the scanner needs attention (check the device)",
            WIA_ERROR_COVER_OPEN => "the scanner cover is open",
            WIA_ERROR_DEVICE_LOCKED => "the scanner is in use by another program",
            WIA_ERROR_DEVICE_COMMUNICATION => "the computer cannot communicate with the scanner",
            WIA_ERROR_EXCEPTION_IN_DRIVER => "the scanner driver reported an error",
            WIA_ERROR_INVALID_DRIVER_RESPONSE => "the scanner driver returned an invalid response",
            WIA_ERROR_INCORRECT_HARDWARE_SETTING => "a scan setting is not supported by this scanner",
            WIA_ERROR_INVALID_COMMAND => "the scanner does not support this operation",
            WIA_S_NO_DEVICE_AVAILABLE => "no scanner is available",
            WIA_ERROR_GENERAL => "the scanner reported a general error",
            _ => $"of an unexpected error (0x{HResult(ex):X8})",
        };

        return new ScanException($"Could not {action} because {reason}.", ex);
    }

    private static void Release(object? comObject)
    {
        try
        {
            if (comObject is not null && Marshal.IsComObject(comObject))
                Marshal.ReleaseComObject(comObject);
        }
        catch
        {
            // ignore
        }
    }

    private static void Workspace_TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // best-effort
        }
    }
}
