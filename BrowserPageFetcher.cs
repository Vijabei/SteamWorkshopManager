using System;
using System.Collections.Concurrent;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace WorkshopManager
{
    /// <summary>
    /// Reads Workshop pages through the built-in browser's session instead of
    /// the app's own web client.
    ///
    /// Observed on 2026-12-21: while Steam refused the app's page requests
    /// with 429, the same pages opened in the built-in browser, signed in to
    /// Steam. So the limit is not on the address alone. This runs a second,
    /// invisible browser on the same profile - same cookies, same sign-in -
    /// and fetches each page there, as the browser itself would.
    ///
    /// The page is fetched from a document on steamcommunity.com, so the
    /// request is same-origin and carries the session. Nothing of the session
    /// passes through this class: the browser sends it, the app only gets the
    /// page back.
    /// </summary>
    public sealed class BrowserPageFetcher : IDisposable
    {
        /// <summary>A small document on the Workshop's own site to fetch from.</summary>
        private const string OriginUrl = "https://steamcommunity.com/robots.txt";

        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(45);

        private readonly Control owner;
        private readonly ConcurrentDictionary<string, TaskCompletionSource<(HttpStatusCode, string)>> waiting = new();
        private CoreWebView2Controller controller;
        private CoreWebView2 core;

        private BrowserPageFetcher(Control owner)
        {
            this.owner = owner;
        }

        /// <summary>
        /// Starts the invisible browser on the given environment - the one the
        /// visible browser uses, so both share the profile. Returns null if it
        /// cannot reach steamcommunity.com; the app then reads pages itself.
        /// Call on the UI thread.
        /// </summary>
        public static async Task<BrowserPageFetcher> CreateAsync(Control owner, CoreWebView2Environment environment)
        {
            var fetcher = new BrowserPageFetcher(owner);
            try
            {
                fetcher.controller = await environment.CreateCoreWebView2ControllerAsync(owner.Handle);
                fetcher.controller.IsVisible = false;
                fetcher.core = fetcher.controller.CoreWebView2;
                fetcher.core.Settings.AreDefaultContextMenusEnabled = false;
                fetcher.core.Settings.IsStatusBarEnabled = false;
                fetcher.core.WebMessageReceived += fetcher.OnMessage;

                var loaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                void Done(object s, CoreWebView2NavigationCompletedEventArgs e) => loaded.TrySetResult(e.IsSuccess);
                fetcher.core.NavigationCompleted += Done;
                fetcher.core.Navigate(OriginUrl);

                var finished = await Task.WhenAny(loaded.Task, Task.Delay(RequestTimeout));
                fetcher.core.NavigationCompleted -= Done;

                if (finished == loaded.Task && loaded.Task.Result)
                {
                    // The answer travels back as a web message; make sure the
                    // document offers it before relying on it.
                    var probe = await fetcher.core.ExecuteScriptAsync(
                        "typeof (window.chrome && window.chrome.webview && window.chrome.webview.postMessage)");
                    if (probe == "\"function\"") return fetcher;
                }
            }
            catch (Exception)
            {
                // No second browser - the app's own client still works
            }

            fetcher.Dispose();
            return null;
        }

        /// <summary>
        /// The status and text of a page on steamcommunity.com, fetched in the
        /// browser session. Throws on a failure of the browser itself and when
        /// cancelled; a refusal by Steam comes back as status 429.
        /// </summary>
        public async Task<(HttpStatusCode Status, string Html)> FetchAsync(string url, CancellationToken cancellationToken)
        {
            var id = Guid.NewGuid().ToString("N");
            var reply = new TaskCompletionSource<(HttpStatusCode, string)>(TaskCreationOptions.RunContinuationsAsynchronously);
            waiting[id] = reply;

            // The id and the URL go in as JSON strings, so nothing in them can
            // break out of the script.
            var script =
                "(async () => { const id = " + JsonConvert.SerializeObject(id) + "; try {" +
                " const r = await fetch(" + JsonConvert.SerializeObject(url) + ", { credentials: 'same-origin' });" +
                " const t = await r.text();" +
                " window.chrome.webview.postMessage(JSON.stringify({ id, status: r.status, html: t }));" +
                " } catch (e) { window.chrome.webview.postMessage(JSON.stringify({ id, error: String(e) })); } })();";

            try
            {
                await OnUiThreadAsync(() => core.ExecuteScriptAsync(script));

                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(RequestTimeout);
                using (timeout.Token.Register(() => reply.TrySetCanceled()))
                {
                    try
                    {
                        return await reply.Task;
                    }
                    catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
                    {
                        throw new TimeoutException("The built-in browser did not answer in time");
                    }
                }
            }
            finally
            {
                waiting.TryRemove(id, out _);
            }
        }

        private void OnMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                var message = JObject.Parse(e.TryGetWebMessageAsString());
                var id = (string)message["id"];
                if (id == null || !waiting.TryGetValue(id, out var reply)) return;

                var error = (string)message["error"];
                if (error != null)
                {
                    reply.TrySetException(new InvalidOperationException("The built-in browser could not fetch the page: " + error));
                    return;
                }

                reply.TrySetResult(((HttpStatusCode)((int?)message["status"] ?? 0), (string)message["html"] ?? ""));
            }
            catch (Exception)
            {
                // Not one of ours, or not readable - its request times out
            }
        }

        /// <summary>WebView2 only takes calls on the thread that created it.</summary>
        private Task OnUiThreadAsync(Func<Task> action)
        {
            if (!owner.InvokeRequired) return action();

            var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            owner.BeginInvoke(new Action(async () =>
            {
                try
                {
                    await action();
                    done.TrySetResult(true);
                }
                catch (Exception ex)
                {
                    done.TrySetException(ex);
                }
            }));
            return done.Task;
        }

        public void Dispose()
        {
            foreach (var reply in waiting.Values) reply.TrySetCanceled();
            waiting.Clear();

            try { controller?.Close(); } catch { }
            controller = null;
            core = null;
        }
    }
}
