using Microsoft.Web.WebView2.Core;

namespace OneStepLess.Services;

public static class WebViewEnvironment
{
    private static Task<CoreWebView2Environment>? _task;

    public static Task<CoreWebView2Environment> GetAsync()
    {
        if (_task == null)
        {
            var dir = AppServices.Config.WebViewDir;
            _task = CoreWebView2Environment.CreateAsync(null, dir);
        }
        return _task;
    }
}
