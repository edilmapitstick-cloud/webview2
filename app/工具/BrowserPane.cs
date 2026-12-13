// BrowserPane.cs
// 单个网页视图：控件内只有一个铺满的 WebView2，负责初始化、导航与安全限制。
// 工具栏、标签页、持久化均由宿主实现。编译目标：.NET Framework 4.8 / C# 5。
//
// 安全边界：
//   1. 只允许 https 页面与 about:blank，其余导航一率取消；
//   2. 新窗口请求一律拦截，安全的 https 地址交给宿主 openTab 打开新标签页；
//   3. 关闭宿主对象（AreHostObjectsAllowed=false）与网页消息桥（IsWebMessageEnabled=false），
//      不注册 WebMessageReceived、不调用 AddHostObjectToScript；
//   4. 不注入脚本、不执行脚本、不提取页面内容、不改用户代理、不加调试端口；
//   5. 文件下载一律拦截，不写入磁盘；
//   6. 日志只给固定中文诊断，不带网址、标题或任何页面内容。

using System;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

/// <summary>
/// 承载单个网页的 WebView2 宿主控件。首次显示时初始化并导航到初始地址。
/// </summary>
public class BrowserPane : UserControl
{
    private const string BlankPage = "about:blank";

    private readonly CoreWebView2Environment _environment;
    private readonly string _initialUrl;
    private readonly Action<string, string> _openTab;
    private readonly Action<string, string> _onChanged;
    private readonly Action<string> _log;

    private WebView2 _webView;
    private CoreWebView2 _core;
    private bool _initStarted;
    private bool _disposed;

    // 初始化完成前收到的导航请求，只保留最后一次。
    private string _pendingUrl;

    // 上一次上报的地址与标题，用于去重，避免同一状态重复回调宿主。
    private string _lastUrl;
    private string _lastTitle;

    /// <summary>
    /// 创建网页视图。构造阶段不初始化 WebView2，也不访问网络。
    /// </summary>
    /// <param name="env">宿主创建好的 WebView2 环境。</param>
    /// <param name="initialUrl">首次显示后要打开的地址，不合法时改为 about:blank。</param>
    /// <param name="openTab">新窗口回调：交给宿主按普通标签页打开 (url, title)。</param>
    /// <param name="onChanged">当前页面变化回调：(url, title)。</param>
    /// <param name="log">诊断日志回调，内容不含网址与页面数据。</param>
    public BrowserPane(
        CoreWebView2Environment env,
        string initialUrl,
        Action<string, string> openTab,
        Action<string, string> onChanged,
        Action<string> log)
    {
        if (env == null)
        {
            throw new ArgumentNullException("env");
        }

        _environment = env;
        _initialUrl = initialUrl;
        _openTab = openTab;
        _onChanged = onChanged;
        _log = log;

        BackColor = System.Drawing.Color.FromArgb(12,23,42);
        _webView = new WebView2();
        _webView.DefaultBackgroundColor = BackColor;
        _webView.Dock = DockStyle.Fill;
        Controls.Add(_webView);
    }

    /// <summary>
    /// 导航到指定地址。只接受 https 与 about:blank，其余地址记录诊断后忽略。
    /// 初始化未完成时记录为待导航地址，初始化完成后执行。
    /// </summary>
    public System.Threading.Tasks.Task SavePreview(System.IO.Stream dest){
        if(_core==null)throw new InvalidOperationException("请等待页面加载");
        return _core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,dest);
    }
    public void Go(string url)
    {
        if (_disposed)
        {
            return;
        }

        if (!IsAllowedUri(url))
        {
            Log("已阻止非 https 地址导航");
            return;
        }

        RunOnUi(delegate { NavigateInternal(url); });
    }

    /// <summary>后退。</summary>
    public void Back()
    {
        RunOnUi(delegate
        {
            if (_disposed)
            {
                return;
            }

            CoreWebView2 core = _core;
            if (core == null)
            {
                return;
            }

            try
            {
                if (core.CanGoBack)
                {
                    core.GoBack();
                }
            }
            catch (Exception)
            {
                Log("后退失败：浏览器组件不可用");
            }
        });
    }

    /// <summary>前进。</summary>
    public void Forward()
    {
        RunOnUi(delegate
        {
            if (_disposed)
            {
                return;
            }

            CoreWebView2 core = _core;
            if (core == null)
            {
                return;
            }

            try
            {
                if (core.CanGoForward)
                {
                    core.GoForward();
                }
            }
            catch (Exception)
            {
                Log("前进失败：浏览器组件不可用");
            }
        });
    }

    /// <summary>刷新当前页面。</summary>
    public void ReloadPage()
    {
        RunOnUi(delegate
        {
            if (_disposed)
            {
                return;
            }

            CoreWebView2 core = _core;
            if (core == null)
            {
                return;
            }

            try
            {
                core.Reload();
            }
            catch (Exception)
            {
                Log("刷新失败：浏览器组件不可用");
            }
        });
    }

    /// <summary>停止加载。</summary>
    public void StopPage()
    {
        RunOnUi(delegate
        {
            if (_disposed)
            {
                return;
            }

            CoreWebView2 core = _core;
            if (core == null)
            {
                return;
            }

            try
            {
                core.Stop();
            }
            catch (Exception)
            {
                Log("停止加载失败：浏览器组件不可用");
            }
        });
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        // 已被明确要求导航，或已经可见：此时才启动初始化。
        if (Visible || _pendingUrl != null)
        {
            StartInitialization();
        }
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);

        if (Visible)
        {
            StartInitialization();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _disposed = true;

            DetachCoreEvents();

            WebView2 view = _webView;
            _webView = null;
            if (view != null)
            {
                try
                {
                    Controls.Remove(view);
                }
                catch (Exception)
                {
                }

                try
                {
                    view.Dispose();
                }
                catch (Exception)
                {
                }
            }
        }

        base.Dispose(disposing);
    }

    private void StartInitialization()
    {
        if (_disposed || _initStarted || !IsHandleCreated)
        {
            return;
        }

        if (_webView == null || _webView.IsDisposed)
        {
            return;
        }

        _initStarted = true;
        InitializeAsync();
    }

    private async void InitializeAsync()
    {
        WebView2 view = _webView;
        if (view == null)
        {
            return;
        }

        try
        {
            await view.EnsureCoreWebView2Async(_environment);
        }
        catch (Exception)
        {
            if (!_disposed)
            {
                Stage(0); Log("WebView2 初始化失败，浏览器组件不可用");
            }

            return;
        }

        // 初始化是异步的，期间控件可能已经被销毁。
        if (_disposed || IsDisposed || view.IsDisposed)
        {
            return;
        }

        CoreWebView2 core;
        try
        {
            core = view.CoreWebView2;
        }
        catch (Exception)
        {
            core = null;
        }

        if (core == null)
        {
            Stage(0); Log("WebView2 初始化失败，浏览器组件不可用");
            return;
        }

        try
        {
            ApplySafetySettings(core);
            StartPage.Attach(core,_environment);
            core.Settings.IsPasswordAutosaveEnabled=false;
            core.Settings.IsGeneralAutofillEnabled=false;
            AttachCoreEvents(core);
        }
        catch (Exception)
        {
            Stage(0); Log("WebView2 初始化失败，浏览器组件不可用");
            return;
        }

        _core = core;

        string target = _pendingUrl;
        _pendingUrl = null;
        if (target == null)
        {
            target = _initialUrl;
        }

        if (!IsAllowedUri(target))
        {
            if (!string.IsNullOrEmpty(target))
            {
                Log("初始地址不是 https 页面，已改为空白页");
            }

            target = BlankPage;
        }

        try
        {
            core.Navigate(target);
        }
        catch (Exception)
        {
            Stage(0); Log("导航失败：浏览器组件不可用");
        }
    }

    private static void ApplySafetySettings(CoreWebView2 core)
    {
        CoreWebView2Settings settings = core.Settings;
        if (settings == null)
        {
            return;
        }

        settings.AreHostObjectsAllowed = false;
        settings.IsWebMessageEnabled = false;
        settings.AreDevToolsEnabled = false;
    }

    private void AttachCoreEvents(CoreWebView2 core)
    {
        core.NavigationStarting += OnNavigationStarting;
        core.ContentLoading += ContentArrived;
        core.DOMContentLoaded += DomReady;
        core.NavigationCompleted += OnNavigationCompleted;
        core.SourceChanged += OnSourceChanged;
        core.DocumentTitleChanged += OnDocumentTitleChanged;
        core.NewWindowRequested += OnNewWindowRequested;
        core.ProcessFailed += OnProcessFailed;
        core.DownloadStarting += OnDownloadStarting;
    }

    private void DetachCoreEvents()
    {
        CoreWebView2 core = _core;
        _core = null;
        if (core == null)
        {
            return;
        }

        try
        {
            core.NavigationStarting -= OnNavigationStarting;
            core.ContentLoading -= ContentArrived;
            core.DOMContentLoaded -= DomReady;
            core.NavigationCompleted -= OnNavigationCompleted;
            core.SourceChanged -= OnSourceChanged;
            core.DocumentTitleChanged -= OnDocumentTitleChanged;
            core.NewWindowRequested -= OnNewWindowRequested;
            core.ProcessFailed -= OnProcessFailed;
            core.DownloadStarting -= OnDownloadStarting;
        }
        catch (Exception)
        {
        }
    }

    private void NavigateInternal(string url)
    {
        if (_disposed)
        {
            return;
        }

        CoreWebView2 core = _core;
        if (core == null)
        {
            // 初始化尚未完成：记录目标，等初始化完成后导航。
            _pendingUrl = url;
            StartInitialization();
            return;
        }

        try
        {
            core.Navigate(url);
        }
        catch (Exception)
        {
            Stage(0); Log("导航失败：浏览器组件不可用");
        }
    }

    public Action<int> LoadingStage;
    private ulong lastNavigation;
    private void Stage(int stage){
        if (_disposed) return;
        if(LoadingStage!=null) LoadingStage(stage);
    }
    private void ContentArrived(object sender,CoreWebView2ContentLoadingEventArgs e){
        if (!_disposed && e.NavigationId==lastNavigation) Stage(2);
    }
    private void DomReady(object sender,CoreWebView2DOMContentLoadedEventArgs e){
        if (_disposed||e.NavigationId!=lastNavigation)return;
        Stage(3);
        _webView.DefaultBackgroundColor=System.Drawing.Color.White;
    }
    public bool PinnedHome { get; set; }
    private void OnNavigationStarting(object sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (_disposed)
        {
            e.Cancel = true;
            return;
        }

        if (!IsAllowedUri(e.Uri))
        {
            e.Cancel = true;
            Log("已阻止非 https 页面导航");
            return;
        }

        if (PinnedHome && e.Uri != StartPage.Url)
        {
            e.Cancel = true;
            if (IsHttpsUri(e.Uri)) OpenInHost(e.Uri, string.Empty);
            return;
        }

        // 新页面开始加载，先清掉旧标题，等 DocumentTitleChanged 再补上。
        lastNavigation=e.NavigationId;
        Stage(1);
        Publish(e.Uri, string.Empty);
    }

    private void OnNavigationCompleted(object sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        if(e.NavigationId!=lastNavigation)return;
        lastNavigation=0;
        Stage(0);
        _webView.DefaultBackgroundColor=System.Drawing.Color.White;
        try
        {
            if (!e.IsSuccess && e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
            {
                Log("页面加载失败：" + e.WebErrorStatus.ToString());
            }
        }
        catch (Exception)
        {
        }

        if(e.IsSuccess) Log("页面已加载");
        ReportCurrent();
    }

    private void OnSourceChanged(object sender, CoreWebView2SourceChangedEventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        ReportCurrent();
    }

    private void OnDocumentTitleChanged(object sender, object e)
    {
        if (_disposed)
        {
            return;
        }

        ReportCurrent();
    }

    private void OnNewWindowRequested(object sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        // 无论目标是否合法都不让 WebView 自己开窗。
        e.Handled = true;

        if (_disposed)
        {
            return;
        }

        if (IsHttpsUri(e.Uri))
        {
            OpenInHost(e.Uri, string.Empty);
        }
        else
        {
            Log("已阻止非 https 新窗口");
        }
    }

    private void OnProcessFailed(object sender, CoreWebView2ProcessFailedEventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        string kind;
        try
        {
            kind = e.ProcessFailedKind.ToString();
        }
        catch (Exception)
        {
            kind = "Unknown";
        }

        // 只回传诊断，不自动重载，避免意外重复请求页面。
        Stage(0); Log("页面进程异常退出：" + kind);
    }

    private void OnDownloadStarting(object sender, CoreWebView2DownloadStartingEventArgs e)
    {
        e.Cancel = true;

        if (!_disposed)
        {
            Log("已阻止文件下载");
        }
    }

    private void ReportCurrent()
    {
        CoreWebView2 core = _core;
        if (core == null)
        {
            return;
        }

        string url = string.Empty;
        string title = string.Empty;

        try
        {
            if (core.Source != null)
            {
                url = core.Source;
            }
        }
        catch (Exception)
        {
        }

        try
        {
            title = core.DocumentTitle;
        }
        catch (Exception)
        {
        }

        Publish(url, title);
    }

    private void Publish(string url, string title)
    {
        if (_disposed)
        {
            return;
        }

        if (url == null)
        {
            url = string.Empty;
        }

        if (title == null)
        {
            title = string.Empty;
        }

        if (string.Equals(url, _lastUrl, StringComparison.Ordinal)
            && string.Equals(title, _lastTitle, StringComparison.Ordinal))
        {
            return;
        }

        _lastUrl = url;
        _lastTitle = title;

        Action<string, string> sink = _onChanged;
        if (sink == null)
        {
            return;
        }

        try
        {
            sink(url, title);
        }
        catch (Exception)
        {
            // 宿主回调异常不能影响浏览器事件处理。
        }
    }

    private void OpenInHost(string url, string title)
    {
        Action<string, string> sink = _openTab;
        if (sink == null)
        {
            return;
        }

        try
        {
            sink(url, title);
        }
        catch (Exception)
        {
            Log("打开新标签页失败");
        }
    }

    private static bool IsAllowedUri(string uri)
    {
        if (string.IsNullOrEmpty(uri))
        {
            return false;
        }

        string text = uri.Trim();
        if (string.Equals(text, BlankPage, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return IsHttpsUri(text);
    }

    private static bool IsHttpsUri(string uri)
    {
        if (string.IsNullOrEmpty(uri))
        {
            return false;
        }

        Uri parsed;
        if (!Uri.TryCreate(uri.Trim(), UriKind.Absolute, out parsed))
        {
            return false;
        }

        if (!string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (string.IsNullOrEmpty(parsed.Host))
        {
            return false;
        }

        // 带用户信息的地址一律不放行。
        if (!string.IsNullOrEmpty(parsed.UserInfo))
        {
            return false;
        }

        return true;
    }

    private void RunOnUi(MethodInvoker action)
    {
        if (action == null || _disposed || IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(action);
            }
            catch (InvalidOperationException)
            {
            }


            return;
        }

        action();
    }

    private void Log(string message)
    {
        if (string.IsNullOrEmpty(message) || _disposed)
        {
            return;
        }

        Action<string> sink = _log;
        if (sink == null)
        {
            return;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke((MethodInvoker)delegate { Log(message); });
            }
            catch (InvalidOperationException)
            {
            }


            return;
        }

        try
        {
            sink(message);
        }
        catch (Exception)
        {
        }
    }
}

