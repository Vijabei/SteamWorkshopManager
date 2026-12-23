using System;
using System.Threading;
using System.Threading.Tasks;

namespace WorkshopManager
{
    /// <summary>
    /// HttpClient reports a request that ran out of time with the same
    /// exception as a cancelled one. Everywhere else in the app that exception
    /// means the user pressed Cancel, so a slow image server stopped a whole
    /// archive run as "cancelled by user". Every HTTP call goes through here:
    /// a timeout comes back as what it is, and the callers treat it like any
    /// other failed request - a missing image, a page left unread.
    /// </summary>
    internal static class HttpCalls
    {
        public static async Task<T> Run<T>(Func<Task<T>> call, CancellationToken cancellationToken)
        {
            try
            {
                return await call();
            }
            catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException("The server did not answer in time", ex);
            }
        }
    }
}
