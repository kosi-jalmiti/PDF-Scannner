using System;
using System.Threading;
using System.Threading.Tasks;

namespace PdfScanner.UI;

/// <summary>
/// Runs a delegate on a dedicated STA thread and awaits the result. WIA COM
/// objects require an STA apartment, which thread-pool threads do not provide.
/// </summary>
internal static class StaTask
{
    public static Task<T> Run<T>(Func<T> func)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);

        var thread = new Thread(() =>
        {
            try
            {
                tcs.SetResult(func());
            }
            catch (Exception ex)
            {
                tcs.SetException(ex);
            }
        })
        {
            IsBackground = true,
            Name = "WIA-STA",
        };

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return tcs.Task;
    }
}
